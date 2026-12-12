using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

// ======================================================================
//  Онлайн-сервіси карти. Усі запити - лише на дію користувача (Enter у пошуку, «Маршрут дорогами»,
//  увімкнені «Відомі місця» для видимої ділянки), не частіше одного на секунду до кожного сервісу,
//  з кешем на диску. Сервіси: Photon (пошук, дані OpenStreetMap), Вікіпедія (статті з координатами
//  поруч), FOSSGIS OSRM (маршрути авто / велосипед / пішки, routing.openstreetmap.de).
// ======================================================================
struct LL
{
    public double Lat, Lon;
    public LL(double lat, double lon) { Lat = lat; Lon = lon; }
}

static class MapOnline
{
    public sealed class Hit { public string Name = "", Detail = ""; public LL At; public int Zoom = 15; }
    public sealed class Place { public string Title = "", Desc = "", Lang = ""; public long Id; public LL At; public string Url { get { return "https://" + Lang + ".wikipedia.org/?curid=" + Id; } } }
    public sealed class Route { public List<LL> Line = new List<LL>(); public double Meters = double.NaN, Seconds = double.NaN; public string Err = ""; }

    // ---------- не частіше одного запиту на секунду до сервісу ----------
    static readonly Dictionary<string, DateTime> lastAt = new Dictionary<string, DateTime>();

    static void Polite(string host)
    {
        while (true)
        {
            int wait;
            lock (lastAt)
            {
                DateTime t;
                double since = lastAt.TryGetValue(host, out t) ? (DateTime.UtcNow - t).TotalMilliseconds : 1e9;
                if (since >= 1100) { lastAt[host] = DateTime.UtcNow; return; }
                wait = (int)(1100 - since);
            }
            Thread.Sleep(Math.Max(20, wait));
        }
    }

    // текст із кешу, якщо свіжий; інакше запит (з паузою для сервісу) і в кеш
    static string Get(string host, string url, TimeSpan ttl)
    {
        if (DateTime.Now - NetCache.SavedAt(url) >= ttl) Polite(host);
        return NetCache.GetText(url, ttl);
    }

    static string N(double d) { return d.ToString("0.#####", CultureInfo.InvariantCulture); }

    // мова Вікіпедії з мови NeoBar: uk, en-US → en, pt-BR → pt
    public static string WikiLang
    {
        get
        {
            string c = (L.Code ?? "uk").ToLowerInvariant();
            int d = c.IndexOf('-');
            return d > 0 ? c.Substring(0, d) : (c.Length > 0 ? c : "uk");
        }
    }

    // ---------- пошук (Photon) ----------
    // «50.45, 30.52» - одразу координати, без мережі
    public static bool ParseCoords(string q, out LL at)
    {
        at = new LL();
        string[] p = (q ?? "").Replace(';', ',').Split(new char[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        double a, b;
        if (p.Length != 2) return false;
        if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b)) return false;
        if (Math.Abs(a) > 90 || Math.Abs(b) > 180) return false;
        at = new LL(a, b);
        return true;
    }

    // places - лише населені пункти (підказки під час введення; Photon це дозволяє, на відміну від Nominatim)
    public static List<Hit> Search(string q, LL near) { return Search(q, near, false); }

    public static List<Hit> Search(string q, LL near, bool places)
    {
        List<Hit> r = new List<Hit>();
        // Photon знає назви англійською, німецькою й французькою; решта - місцеві назви
        string wl = WikiLang, pl = wl == "en" || wl == "de" || wl == "fr" ? wl : "default";
        string url = "https://photon.komoot.io/api/?limit=" + (places ? "6&osm_tag=place" : "8") + "&lang=" + pl + "&q=" + Js.Esc(q.Trim());
        if (!double.IsNaN(near.Lat)) url += "&lat=" + N(Math.Round(near.Lat, 2)) + "&lon=" + N(Math.Round(near.Lon, 2));
        object js = JsonLite.Parse(Get("photon", url, TimeSpan.FromDays(30)));
        foreach (object f in JsonLite.Arr(js, "features"))
        {
            List<object> c = JsonLite.Arr(f, "geometry", "coordinates");
            if (c.Count < 2 || !(c[0] is double) || !(c[1] is double)) continue;
            object pr = JsonLite.Get(f, "properties");
            Hit h = new Hit();
            h.At = new LL((double)c[1], (double)c[0]);
            string name = JsonLite.Str(pr, "name"), street = JsonLite.Str(pr, "street"), num = JsonLite.Str(pr, "housenumber");
            string addr = (street + " " + num).Trim();
            h.Name = name.Length > 0 ? name : (addr.Length > 0 ? addr : JsonLite.Str(pr, "city"));
            List<string> d = new List<string>();
            if (name.Length > 0 && addr.Length > 0) d.Add(addr);
            foreach (string k in new string[] { "district", "city", "county", "state", "country" })
            {
                string v = JsonLite.Str(pr, k);
                if (v.Length > 0 && v != h.Name && !d.Contains(v)) d.Add(v);
            }
            h.Detail = string.Join(", ", d.ToArray());
            // масштаб за типом: будинок ближче, країна - далі
            switch (JsonLite.Str(pr, "type"))
            {
                case "house": h.Zoom = 18; break;
                case "street": h.Zoom = 16; break;
                case "locality": case "district": h.Zoom = 14; break;
                case "city": h.Zoom = 12; break;
                case "county": h.Zoom = 10; break;
                case "state": h.Zoom = 7; break;
                case "country": h.Zoom = 5; break;
            }
            if (places && h.Zoom == 15) h.Zoom = 13;
            if (h.Name.Length > 0) r.Add(h);
        }
        return r;
    }

    // ---------- відомі місця поруч (Вікіпедія: статті з координатами) ----------
    public static List<Place> Places(LL c, int radius)
    {
        string wl = WikiLang;
        // округлення до ~1 км - сусідні запити беруться з кешу
        string url = "https://" + wl + ".wikipedia.org/w/api.php?action=query&format=json&formatversion=2&generator=geosearch" +
            "&ggscoord=" + N(Math.Round(c.Lat, 2)) + "%7C" + N(Math.Round(c.Lon, 2)) + "&ggsradius=" + radius + "&ggslimit=60" +
            "&prop=coordinates%7Cdescription&colimit=max";
        object js = JsonLite.Parse(Get("wikipedia", url, TimeSpan.FromDays(7)));
        List<Place> r = new List<Place>();
        foreach (object p in JsonLite.Arr(js, "query", "pages"))
        {
            List<object> co = JsonLite.Arr(p, "coordinates");
            if (co.Count == 0) continue;
            double la = JsonLite.Num(co[0], "lat"), lo = JsonLite.Num(co[0], "lon");
            if (double.IsNaN(la) || double.IsNaN(lo)) continue;
            Place pl = new Place();
            pl.Title = JsonLite.Str(p, "title");
            pl.Desc = JsonLite.Str(p, "description");
            pl.Id = (long)JsonLite.Num(p, "pageid");
            pl.Lang = wl;
            pl.At = new LL(la, lo);
            r.Add(pl);
        }
        return r;
    }

    // ---------- маршрут (FOSSGIS OSRM): prof 0 - авто, 1 - велосипед, 2 - пішки ----------
    public static readonly string[] Profiles = { "car", "bike", "foot" };

    public static Route RouteVia(List<LL> pts, int prof)
    {
        Route r = new Route();
        StringBuilder sb = new StringBuilder();
        foreach (LL p in pts)
        {
            if (sb.Length > 0) sb.Append(';');
            sb.Append(N(Math.Round(p.Lon, 5))).Append(',').Append(N(Math.Round(p.Lat, 5)));
        }
        string url = "https://routing.openstreetmap.de/routed-" + Profiles[Math.Max(0, Math.Min(2, prof))] + "/route/v1/driving/" + sb + "?overview=full&geometries=polyline&steps=false";
        string txt;
        try { txt = Get("fossgis", url, TimeSpan.FromDays(1)); }
        catch (System.Net.WebException ex)
        {
            // 400 - маршруту немає (точка далеко від доріг, між континентами тощо)
            System.Net.HttpWebResponse hr = ex.Response as System.Net.HttpWebResponse;
            r.Err = hr != null && (int)hr.StatusCode == 400 ? L.T("між цими точками маршруту не знайдено") : L.T("немає зв'язку з сервісом маршрутів");
            return r;
        }
        object js = JsonLite.Parse(txt);
        if (JsonLite.Str(js, "code") != "Ok") { r.Err = L.T("між цими точками маршруту не знайдено"); return r; }
        List<object> routes = JsonLite.Arr(js, "routes");
        if (routes.Count == 0) { r.Err = L.T("між цими точками маршруту не знайдено"); return r; }
        r.Meters = JsonLite.Num(routes[0], "distance");
        r.Seconds = JsonLite.Num(routes[0], "duration");
        r.Line = Polyline(JsonLite.Str(routes[0], "geometry"));
        return r;
    }

    // Google Encoded Polyline, точність 5 знаків
    static List<LL> Polyline(string s)
    {
        List<LL> l = new List<LL>();
        int i = 0, lat = 0, lon = 0;
        while (i < s.Length)
        {
            int[] v = new int[2];
            for (int k = 0; k < 2; k++)
            {
                int shift = 0, res = 0, b;
                do
                {
                    if (i >= s.Length) return l;
                    b = s[i++] - 63;
                    res |= (b & 0x1f) << shift;
                    shift += 5;
                } while (b >= 0x20);
                v[k] = (res & 1) != 0 ? ~(res >> 1) : (res >> 1);
            }
            lat += v[0]; lon += v[1];
            l.Add(new LL(lat / 1e5, lon / 1e5));
        }
        return l;
    }

    // ---------- приблизний час за відстанню по прямій (без мережі) ----------
    // шлях дорогами довший за пряму; швидкість - середня з урахуванням зупинок
    public static double Estimate(double meters, int prof)
    {
        if (prof == 2) return meters * 1.2 / (5.0 / 3.6);
        if (prof == 1) return meters * 1.25 / (16.0 / 3.6);
        double road = meters * 1.3, kmh = road < 10000 ? 30 : (road < 50000 ? 50 : (road < 200000 ? 70 : 85));
        return road / (kmh / 3.6);
    }

    // ---------- ключ ArcGIS для детального супутника (як ключ VirusTotal - окремий файл профілю) ----------
    static string KeyPath { get { return Path.Combine(Prof.Root, "arcgis.key"); } }

    static string keyCache;         // читається з диска один раз (карта питає ключ щоразу під час малювання)

    public static string EsriKey
    {
        get
        {
            if (keyCache != null) return keyCache;
            try { keyCache = File.Exists(KeyPath) ? File.ReadAllText(KeyPath).Trim() : ""; } catch { keyCache = ""; }
            return keyCache;
        }
        set
        {
            keyCache = (value ?? "").Trim();
            try
            {
                if (keyCache.Length == 0) { if (File.Exists(KeyPath)) File.Delete(KeyPath); }
                else File.WriteAllText(KeyPath, keyCache);
            }
            catch (Exception ex) { Util.ErrorLog(ex); }
        }
    }
}
