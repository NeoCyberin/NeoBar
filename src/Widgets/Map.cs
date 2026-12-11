using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// ======================================================================
//  Карти: проєкція Web Mercator, джерела тайлів і спільний завантажувач із кешем.
//  Один кеш у пам'яті на всі карти (вибір місця в налаштуваннях, геоточка QR, вікно «Карти»);
//  щойно карт на екрані немає - пам'ять звільняється. На диску тайли лежать у cache\tiles.
//  Правила відкритих сервісів: застосунок себе називає (User-Agent), вантажаться лише видимі тайли
//  (без попереднього завантаження районів), кеш живе щонайменше тиждень, а прострочене
//  перевіряється умовним запитом (If-Modified-Since), підпис джерела - завжди на карті.
// ======================================================================
static class MapMath
{
    public const double TS = 256.0;

    public static double WX(double lon, int z) { return (lon + 180.0) / 360.0 * TS * (1 << z); }
    public static double WY(double lat, int z)
    {
        lat = Math.Max(-85.0511, Math.Min(85.0511, lat));
        double r = lat * Math.PI / 180.0;
        return (1.0 - Math.Log(Math.Tan(r) + 1.0 / Math.Cos(r)) / Math.PI) / 2.0 * TS * (1 << z);
    }
    public static double Lon(double x, int z)
    {
        double lon = x / (TS * (1 << z)) * 360.0 - 180.0;
        while (lon < -180) lon += 360;
        while (lon > 180) lon -= 360;
        return lon;
    }
    public static double Lat(double y, int z)
    {
        double n = Math.PI - 2.0 * Math.PI * y / (TS * (1 << z));
        return 180.0 / Math.PI * Math.Atan(0.5 * (Math.Exp(n) - Math.Exp(-n)));
    }

    // відстань по великому колу, м
    public static double Dist(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371008.8;
        double p1 = lat1 * Math.PI / 180, p2 = lat2 * Math.PI / 180;
        double dp = p2 - p1, dl = (lon2 - lon1) * Math.PI / 180;
        double a = Math.Sin(dp / 2) * Math.Sin(dp / 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
        return 2 * R * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    // висота Сонця над обрієм, градуси (наближення NOAA, точність ~0.5° - для «день чи ніч» досить)
    public static double SunElevation(double lat, double lon, DateTime utc)
    {
        double d = (utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays, rad = Math.PI / 180;
        double g = (357.529 + 0.98560028 * d) * rad, q = 280.459 + 0.98564736 * d;
        double ecl = (q + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g)) * rad, e = (23.439 - 0.00000036 * d) * rad;
        double ra = Math.Atan2(Math.Cos(e) * Math.Sin(ecl), Math.Cos(ecl)), dec = Math.Asin(Math.Sin(e) * Math.Sin(ecl));
        double gmst = (18.697374558 + 24.06570982441908 * d) % 24 * 15;
        double ha = (gmst + lon) * rad - ra;
        return Math.Asin(Math.Sin(lat * rad) * Math.Sin(dec) + Math.Cos(lat * rad) * Math.Cos(dec) * Math.Cos(ha)) / rad;
    }

    // Темна карта доріг: «Авто» (типово) - за часом на ПК: після заходу Сонця в місці з налаштувань
    // (сутінки, Сонце нижче -4°); місця немає - з 19:00 до 7:00. 1 - завжди світла, 2 - завжди темна.
    public static bool DarkMap(Cfg c)
    {
        if (c == null) return false;
        if (c.MapTheme == 1) return false;
        if (c.MapTheme == 2) return true;
        if (!double.IsNaN(c.Lat) && !double.IsNaN(c.Lon)) return SunElevation(c.Lat, c.Lon, DateTime.UtcNow) < -4;
        int h = DateTime.Now.Hour;
        return h >= 19 || h < 7;
    }

    // метрів в одному пікселі на широті lat
    public static double MetersPerPx(double lat, int z) { return Math.Cos(lat * Math.PI / 180) * 2 * Math.PI * 6378137.0 / (TS * (1 << z)); }

    // одиниці країни системи: милі й фути там, де метричну систему не прийнято
    public static bool Imperial { get { try { return !System.Globalization.RegionInfo.CurrentRegion.IsMetric; } catch { return false; } } }

    public static string FmtDist(double m)
    {
        if (Imperial)
        {
            double mi = m / 1609.344;
            if (mi < 0.2) return L.F("{0} фт", Math.Round(m / 0.3048).ToString("0"));
            return L.F("{0} миль", mi.ToString(mi < 10 ? "0.0" : "0"));
        }
        if (m < 1000) return L.F("{0} м", Math.Round(m).ToString("0"));
        double km = m / 1000;
        return L.F("{0} км", km.ToString(km < 10 ? "0.00" : (km < 100 ? "0.0" : "0")));
    }

    // підпис масштабної лінійки: круглі числа без зайвих нулів (1 км, 500 м, 2 милі)
    public static string FmtScale(double m)
    {
        if (Imperial)
        {
            double mi = m / 1609.344;
            return mi >= 0.99 ? L.F("{0} миль", Math.Round(mi).ToString("0")) : L.F("{0} фт", Math.Round(m / 0.3048).ToString("0"));
        }
        return m >= 1000 ? L.F("{0} км", Math.Round(m / 1000, 1).ToString("0.#")) : L.F("{0} м", Math.Round(m).ToString("0"));
    }

    public static string FmtTime(double sec)
    {
        if (double.IsNaN(sec)) return "—";
        int min = (int)Math.Round(sec / 60);
        if (min < 1) return L.T("< 1 хв");
        if (min < 60) return L.F("{0} хв", min);
        int h = min / 60, mm = min % 60;
        if (h >= 48) return L.F("{0} д {1} год", h / 24, h % 24);
        return mm == 0 ? L.F("{0} год", h) : L.F("{0} год {1} хв", h, mm);
    }

    public static string FmtCoord(double lat, double lon)
    {
        return lat.ToString("0.00000", System.Globalization.CultureInfo.InvariantCulture) + ", " + lon.ToString("0.00000", System.Globalization.CultureInfo.InvariantCulture);
    }
}

// джерело тайлів
sealed class TileSrc
{
    public string Id;           // папка кешу
    public int MaxZ;            // найбільший власний масштаб; далі - збільшення клієнтом
    public TimeSpan Ttl;        // скільки тайл на диску вважається свіжим
    public bool Disk = true;    // чи можна зберігати на диск (умови Esri - лише в пам'яті)
    public Func<int, int, int, string> Url;
    public string Attr;         // підпис джерела на карті
    public string AttrUrl;      // клік по підпису
}

// хто показує тайли: чи ще потрібен тайл (за останнім малюванням) і «тайл готовий» (з фонового потоку)
interface ITileOwner
{
    bool Wants(string key);
    void TileReady();
}

static class MapTiles
{
    public static readonly TileSrc Roads = new TileSrc
    {
        Id = "osm", MaxZ = 19, Ttl = TimeSpan.FromDays(30),
        Url = delegate (int z, int x, int y) { return "https://tile.openstreetmap.org/" + z + "/" + x + "/" + y + ".png"; },
        Attr = L.T("© учасники OpenStreetMap"), AttrUrl = "https://www.openstreetmap.org/copyright"
    };

    // Sentinel-2 без хмар (EOX, CC BY-NC-SA 4.0): ~10 м на піксель, далі - збільшення
    public static readonly TileSrc Sentinel = new TileSrc
    {
        Id = "s2", MaxZ = 14, Ttl = TimeSpan.FromDays(180),
        Url = delegate (int z, int x, int y) { return "https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless-2024_3857/default/g/" + z + "/" + y + "/" + x + ".jpg"; },
        Attr = "EOxCloudless 2024 · EOX IT Services GmbH (Contains modified Copernicus Sentinel data 2024)", AttrUrl = "https://cloudless.eox.at"
    };

    static TileSrc esri;
    static string esriKey;

    // детальний супутник Esri World Imagery - лише з власним ключем ArcGIS (безкоштовний обліковий запис розробника)
    public static TileSrc Esri(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (esri != null && esriKey == key) return esri;
        string k = Uri.EscapeDataString(key);
        esriKey = key;
        esri = new TileSrc
        {
            Id = "esri", MaxZ = 19, Ttl = TimeSpan.FromDays(1), Disk = false,
            Url = delegate (int z, int x, int y) { return "https://ibasemaps-api.arcgis.com/arcgis/rest/services/World_Imagery/MapServer/tile/" + z + "/" + y + "/" + x + "?token=" + k; },
            Attr = "Powered by Esri · Esri, Maxar, Earthstar Geographics, GIS User Community", AttrUrl = "https://www.esri.com"
        };
        return esri;
    }

    // ---------- пам'ять ----------
    sealed class Req { public TileSrc Src; public int Z, X, Y; public bool Dark; public string Key; public ITileOwner Owner; }

    static readonly object gate = new object();
    static readonly Dictionary<string, Bitmap> mem = new Dictionary<string, Bitmap>();
    static readonly LinkedList<string> lru = new LinkedList<string>();
    static readonly Dictionary<string, LinkedListNode<string>> nodes = new Dictionary<string, LinkedListNode<string>>();
    static readonly HashSet<string> loading = new HashSet<string>();
    static readonly HashSet<string> missing = new HashSet<string>();        // 404: такого тайла в джерела немає
    static readonly Dictionary<string, DateTime> failed = new Dictionary<string, DateTime>();   // немає мережі - повтор не раніше ніж за 30 с
    static readonly List<Req> queue = new List<Req>();
    static int workers, owners;
    const int MaxWorkers = 4, Cap = 120, MaxQueue = 80;

    public static string Key(TileSrc s, int z, int x, int y, bool dark) { return s.Id + (dark ? "d/" : "/") + z + "/" + x + "/" + y; }

    // вікна з картою реєструються: коли не лишилось жодного - пам'ять звільняється
    public static void Attach() { lock (gate) owners++; }
    public static void Detach()
    {
        lock (gate)
        {
            owners = Math.Max(0, owners - 1);
            if (owners > 0) return;
            foreach (Bitmap b in mem.Values) b.Dispose();
            mem.Clear(); lru.Clear(); nodes.Clear(); queue.Clear();
            failed.Clear();
        }
    }

    static void Touch(string key)
    {
        LinkedListNode<string> n;
        if (nodes.TryGetValue(key, out n)) { lru.Remove(n); lru.AddLast(n); }
    }

    static void Put(string key, Bitmap b)
    {
        Bitmap old;
        if (mem.TryGetValue(key, out old)) { old.Dispose(); Touch(key); }
        else nodes[key] = lru.AddLast(key);
        mem[key] = b;
        while (lru.Count > Cap)
        {
            string k = lru.First.Value;
            lru.RemoveFirst();
            nodes.Remove(k);
            Bitmap ob;
            if (mem.TryGetValue(k, out ob)) { mem.Remove(k); ob.Dispose(); }
        }
    }

    public static Bitmap Cached(string key)
    {
        lock (gate)
        {
            Bitmap b;
            if (mem.TryGetValue(key, out b)) { Touch(key); return b; }
            return null;
        }
    }

    public static bool Missing(string key) { lock (gate) return missing.Contains(key); }

    // тайл, якщо є; інакше - у чергу (новіші запити першими) і null
    public static Bitmap Get(TileSrc s, int z, int x, int y, bool dark, ITileOwner owner)
    {
        string key = Key(s, z, x, y, dark);
        lock (gate)
        {
            Bitmap b;
            if (mem.TryGetValue(key, out b)) { Touch(key); return b; }
            if (missing.Contains(key) || loading.Contains(key)) return null;
            DateTime ft;
            if (failed.TryGetValue(key, out ft) && (DateTime.UtcNow - ft).TotalSeconds < 30) return null;
            loading.Add(key);
            Req r = new Req();
            r.Src = s; r.Z = z; r.X = x; r.Y = y; r.Dark = dark; r.Key = key; r.Owner = owner;
            queue.Add(r);
            while (queue.Count > MaxQueue) { loading.Remove(queue[0].Key); queue.RemoveAt(0); }
        }
        Pump();
        return null;
    }

    static void Pump()
    {
        lock (gate)
        {
            while (workers < MaxWorkers && queue.Count > 0)
            {
                Req r = queue[queue.Count - 1];
                queue.RemoveAt(queue.Count - 1);
                // перегорнули далі чи змінили масштаб - тайл уже не видно, не вантажимо
                bool want = true;
                try { want = r.Owner == null || r.Owner.Wants(r.Key); } catch (Exception skipEx) { SbLog.Skip(skipEx); }
                if (!want) { loading.Remove(r.Key); continue; }
                workers++;
                Req rr = r;
                ThreadPool.QueueUserWorkItem(delegate { Load(rr); });
            }
        }
    }

    static void Load(Req r)
    {
        Bitmap bmp = null;
        bool notFound = false;
        try
        {
            string file = r.Src.Disk ? Path.Combine(NetCache.Dir("tiles"), r.Src.Id, r.Z.ToString(), r.X.ToString(), r.Y + ".img") : null;
            byte[] data = null;
            bool have = file != null && File.Exists(file);
            if (have && DateTime.Now - File.GetLastWriteTime(file) < r.Src.Ttl) data = File.ReadAllBytes(file);
            else
            {
                try
                {
                    bool notMod;
                    data = Fetch(r.Src.Url(r.Z, r.X, r.Y), have ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue, out notMod, out notFound);
                    if (notMod) { File.SetLastWriteTime(file, DateTime.Now); data = File.ReadAllBytes(file); }
                    else if (data != null && file != null) NetCache.Save(file, data);
                }
                catch (Exception ex)
                {
                    if (SbLog.On(SbLog.Widgets)) SbLog.W(SbLog.Widgets, "карта: тайл " + r.Src.Id + "/" + r.Z + "/" + r.X + "/" + r.Y + " - " + ex.Message);
                    if (have) data = File.ReadAllBytes(file);       // без мережі - стара копія
                }
            }
            if (data != null) bmp = Decode(data, r.Dark);
        }
        catch (Exception skipEx) { SbLog.Skip(skipEx); }
        lock (gate)
        {
            workers--;
            loading.Remove(r.Key);
            if (bmp != null)
            {
                if (owners > 0) Put(r.Key, bmp); else bmp.Dispose();
            }
            else if (notFound) missing.Add(r.Key);
            else failed[r.Key] = DateTime.UtcNow;
        }
        try { if (r.Owner != null) r.Owner.TileReady(); } catch (Exception skipEx) { SbLog.Skip(skipEx); }
        Pump();
    }

    // запит тайла; since - дата збереженої копії (умовний запит); 304 - notMod, 404 - notFound
    static byte[] Fetch(string url, DateTime since, out bool notMod, out bool notFound)
    {
        notMod = notFound = false;
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
        rq.Timeout = 12000;
        rq.ReadWriteTimeout = 12000;
        rq.UserAgent = NetCache.UserAgent;
        if (since > DateTime.MinValue) rq.IfModifiedSince = since;
        try
        {
            using (WebResponse rs = rq.GetResponse())
            using (Stream s = rs.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }
        catch (WebException ex)
        {
            HttpWebResponse hr = ex.Response as HttpWebResponse;
            if (hr != null)
            {
                int code = (int)hr.StatusCode;
                hr.Close();
                if (code == 304) { notMod = true; return null; }
                if (code == 404 || code == 400) { notFound = true; return null; }
            }
            throw;
        }
    }

    // тайл - у 32-бітний PArgb (найшвидше малюється); темна карта - інверсія з поворотом відтінку
    // (вода лишається синьою, парки - зеленими), один раз під час завантаження
    static Bitmap Decode(byte[] data, bool dark)
    {
        using (MemoryStream ms = new MemoryStream(data))
        using (Image im = Image.FromStream(ms))
        {
            Bitmap b = new Bitmap(256, 256, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(im, new Rectangle(0, 0, 256, 256));
            }
            if (dark) Darken(b);
            return b;
        }
    }

    static void Darken(Bitmap b)
    {
        BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int n = d.Stride * d.Height;
            byte[] px = new byte[n];
            Marshal.Copy(d.Scan0, px, 0, n);
            for (int i = 0; i + 3 < n; i += 4)
            {
                if (px[i + 3] != 255) continue;
                // інверсія, поворот відтінку на 180° (матриця CSS hue-rotate) і трохи темніше
                float bb = 255 - px[i], gg = 255 - px[i + 1], rr = 255 - px[i + 2];
                float r2 = -0.574f * rr + 1.430f * gg + 0.144f * bb;
                float g2 = 0.426f * rr + 0.430f * gg + 0.144f * bb;
                float b2 = 0.426f * rr + 1.430f * gg - 0.856f * bb;
                px[i + 2] = Clamp(r2 * 0.86f + 8);
                px[i + 1] = Clamp(g2 * 0.86f + 10);
                px[i] = Clamp(b2 * 0.86f + 14);
            }
            Marshal.Copy(px, 0, d.Scan0, n);
        }
        finally { b.UnlockBits(d); }
    }

    static byte Clamp(float v) { return v < 0 ? (byte)0 : (v > 255 ? (byte)255 : (byte)v); }

    // ---------- малювання шару ----------

    // Тайли джерела на прямокутник view (left, top - світові пікселі лівого верхнього кута на масштабі z).
    // want - ключі тайлів, які зараз видно (для ITileOwner.Wants). Поки тайл вантажиться - збільшений
    // шматок меншого масштабу з пам'яті; вище власного масштабу джерела - збільшений тайл.
    public static void Paint(Graphics g, TileSrc src, bool dark, int z, double left, double top, Rectangle view, ITileOwner owner, HashSet<string> want)
    {
        int tz = Math.Min(z, src.MaxZ);
        int k = z - tz;
        double S = 256.0 * (1 << k);                     // розмір тайла джерела на екрані
        int n = 1 << tz;
        int tx0 = (int)Math.Floor(left / S), ty0 = (int)Math.Floor(top / S);
        int tx1 = (int)Math.Floor((left + view.Width - 1) / S), ty1 = (int)Math.Floor((top + view.Height - 1) / S);
        InterpolationMode im0 = g.InterpolationMode;
        PixelOffsetMode po0 = g.PixelOffsetMode;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        for (int ty = ty0; ty <= ty1; ty++)
        {
            if (ty < 0 || ty >= n) continue;
            for (int tx = tx0; tx <= tx1; tx++)
            {
                int wx = ((tx % n) + n) % n;
                RectangleF dest = new RectangleF((float)(view.X + tx * S - left), (float)(view.Y + ty * S - top), (float)S, (float)S);
                string key = Key(src, tz, wx, ty, dark);
                if (want != null) want.Add(key);
                Bitmap b = Get(src, tz, wx, ty, dark, owner);
                if (b != null)
                {
                    if (k == 0)
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImage(b, (int)Math.Round(dest.X), (int)Math.Round(dest.Y), 256, 256);
                    }
                    else
                    {
                        g.InterpolationMode = InterpolationMode.Bilinear;
                        DrawPart(g, b, new RectangleF(0, 0, 256, 256), dest, view);
                    }
                    continue;
                }
                // заміна: найближчий менший масштаб, що є в пам'яті
                for (int az = tz - 1; az >= Math.Max(0, tz - 8); az--)
                {
                    int d = tz - az;
                    Bitmap a = Cached(Key(src, az, wx >> d, ty >> d, dark));
                    if (a == null) continue;
                    float part = 256f / (1 << d);
                    RectangleF sr = new RectangleF((wx & ((1 << d) - 1)) * part, (ty & ((1 << d) - 1)) * part, part, part);
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    DrawPart(g, a, sr, dest, view);
                    break;
                }
            }
        }
        g.InterpolationMode = im0;
        g.PixelOffsetMode = po0;
    }

    // лише видима частина великого збільшеного тайла (GDI+ інакше масштабує весь)
    static void DrawPart(Graphics g, Bitmap b, RectangleF src, RectangleF dest, Rectangle view)
    {
        RectangleF vis = RectangleF.Intersect(dest, view);
        if (vis.Width <= 0 || vis.Height <= 0) return;
        float kx = src.Width / dest.Width, ky = src.Height / dest.Height;
        RectangleF s2 = new RectangleF(src.X + (vis.X - dest.X) * kx, src.Y + (vis.Y - dest.Y) * ky, vis.Width * kx, vis.Height * ky);
        g.DrawImage(b, vis, s2, GraphicsUnit.Pixel);
    }

    // ---------- диск: стара схема кешу й межа розміру ----------
    static bool tidied;

    // раз за запуск, у фоні: прибрати старий кеш (tiles\z\x\y.png до 2.1.1) і найстаріші тайли понад 300 МБ
    public static void Tidy()
    {
        if (tidied) return;
        tidied = true;
        Util.Bg(delegate
        {
            try
            {
                string root = NetCache.Dir("tiles");
                foreach (string d in Directory.GetDirectories(root))
                {
                    int zz;
                    if (int.TryParse(Path.GetFileName(d), out zz)) try { Directory.Delete(d, true); } catch (Exception skipEx) { SbLog.Skip(skipEx); }
                }
                List<FileInfo> all = new List<FileInfo>();
                long total = 0;
                foreach (string f in Directory.GetFiles(root, "*.img", SearchOption.AllDirectories))
                {
                    FileInfo fi = new FileInfo(f);
                    all.Add(fi);
                    total += fi.Length;
                }
                const long Limit = 300L << 20;
                if (total <= Limit) return;
                all.Sort(delegate (FileInfo a, FileInfo b) { return a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc); });
                foreach (FileInfo fi in all)
                {
                    if (total <= Limit * 8 / 10) break;
                    try { long len = fi.Length; fi.Delete(); total -= len; } catch (Exception skipEx) { SbLog.Skip(skipEx); }
                }
            }
            catch (Exception skipEx) { SbLog.Skip(skipEx); }
        });
    }
}

// ======================================================================
//  Карта OpenStreetMap для вибору місця (налаштування, геоточка QR-коду)
// ======================================================================
sealed class MapView : Control, ITileOwner
{
    public double MarkLat = double.NaN, MarkLon = double.NaN;
    double cx, cy;                  // центр у світових пікселях поточного масштабу
    int zoom = 5;
    public event Action Picked;

    HashSet<string> want = new HashSet<string>();
    readonly object wantLock = new object();
    bool drag, moved, ready;
    Point downAt, last;

    public MapView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.FromArgb(170, 211, 223);
        Cursor = Cursors.Hand;
        CenterOn(50.45, 30.52, 5);
        MapTiles.Attach();
    }

    public bool Wants(string key) { lock (wantLock) return want.Contains(key); }

    public void TileReady()
    {
        if (ready) return;
        ready = true;
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { ready = false; Invalidate(); })); else ready = false; }
        catch (Exception skipEx) { ready = false; SbLog.Skip(skipEx); }
    }

    public void CenterOn(double lat, double lon, int z)
    {
        if (double.IsNaN(lat) || double.IsNaN(lon)) return;
        zoom = Math.Max(2, Math.Min(17, z));
        cx = MapMath.WX(lon, zoom); cy = MapMath.WY(lat, zoom);
        Invalidate();
    }

    public void SetMark(double lat, double lon, bool center)
    {
        MarkLat = lat; MarkLon = lon;
        if (center) CenterOn(lat, lon, Math.Max(zoom, 9));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        NeoBar bar = ClockData.Bar;
        bool dark = bar != null && MapMath.DarkMap(bar.Config);
        g.Clear(dark ? Color.FromArgb(36, 40, 46) : BackColor);
        double left = cx - Width / 2.0, top = cy - Height / 2.0;
        HashSet<string> w = new HashSet<string>();
        MapTiles.Paint(g, MapTiles.Roads, dark, zoom, left, top, ClientRectangle, this, w);
        lock (wantLock) want = w;
        if (!double.IsNaN(MarkLat))
        {
            float mx = (float)(MapMath.WX(MarkLon, zoom) - left), my = (float)(MapMath.WY(MarkLat, zoom) - top);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            MapPin.Draw(g, mx, my, 1f, Color.FromArgb(225, 45, 45));
        }
        string attr = MapTiles.Roads.Attr;
        Size s = TextRenderer.MeasureText(attr, Font);
        Rectangle ar = new Rectangle(Width - s.Width - 6, Height - s.Height - 2, s.Width + 6, s.Height + 2);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.FillRectangle(b, ar);
        TextRenderer.DrawText(g, attr, Font, ar, Color.FromArgb(60, 60, 60), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        string zh = L.T("Коліщатко - масштаб, перетягування - рух, клік - вибрати місце");
        Size zs = TextRenderer.MeasureText(zh, Font);
        Rectangle zr = new Rectangle(0, 0, Math.Min(Width, zs.Width + 8), zs.Height + 4);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.FillRectangle(b, zr);
        TextRenderer.DrawText(g, zh, Font, zr, Color.FromArgb(50, 50, 50), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        using (Pen bp = new Pen(Color.FromArgb(120, 120, 120))) g.DrawRectangle(bp, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        drag = true; moved = false;
        downAt = last = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!drag) return;
        if (Math.Abs(e.X - downAt.X) + Math.Abs(e.Y - downAt.Y) > 4) moved = true;
        if (!moved) return;
        cx -= e.X - last.X; cy -= e.Y - last.Y;
        double max = MapMath.TS * (1 << zoom);
        cy = Math.Max(0, Math.Min(max, cy));
        last = e.Location;
        Cursor = Cursors.SizeAll;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!drag) return;
        drag = false;
        Cursor = Cursors.Hand;
        if (moved) return;
        double left = cx - Width / 2.0, top = cy - Height / 2.0;
        MarkLat = Math.Round(MapMath.Lat(top + e.Y, zoom), 4); MarkLon = Math.Round(MapMath.Lon(left + e.X, zoom), 4);
        Invalidate();
        Action p = Picked;
        if (p != null) p();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        WheelAt(e.Delta, e.Location);
    }

    // масштаб коліщатком у точці p (координати карти); викликає й вікно-хазяїн, коли фокус не на карті
    public void WheelAt(int delta, Point p)
    {
        int nz = Math.Max(2, Math.Min(17, zoom + (delta > 0 ? 1 : -1)));
        if (nz == zoom) return;
        double left = cx - Width / 2.0, top = cy - Height / 2.0;
        double lon = MapMath.Lon(left + p.X, zoom), lat = MapMath.Lat(top + p.Y, zoom);
        zoom = nz;
        cx = MapMath.WX(lon, zoom) - p.X + Width / 2.0;
        cy = MapMath.WY(lat, zoom) - p.Y + Height / 2.0;
        Invalidate();
    }

    bool detached;
    protected override void Dispose(bool disposing)
    {
        if (disposing && !detached) { detached = true; MapTiles.Detach(); }
        base.Dispose(disposing);
    }
}

// шпилька-позначка місця: вістря в (x, y)
static class MapPin
{
    public static void Draw(Graphics g, float x, float y, float k, Color c)
    {
        using (GraphicsPath p = new GraphicsPath())
        {
            p.AddArc(x - 9 * k, y - 30 * k, 18 * k, 18 * k, 150, 240);
            p.AddLine(x + 7.8f * k, y - 16.5f * k, x, y);
            p.CloseFigure();
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
            using (Pen pn = new Pen(Color.FromArgb(120, 0, 0, 0), 1.2f)) g.DrawPath(pn, p);
        }
        g.FillEllipse(Brushes.White, x - 3.5f * k, y - 24.5f * k, 7 * k, 7 * k);
    }
}
