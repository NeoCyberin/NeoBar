using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// ======================================================================
//  Вікно «Карти»: дороги (OpenStreetMap) або супутник, пошук місць, лінійка з приблизним часом
//  у дорозі, маршрут дорогами (авто, велосипед, пішки), відомі місця поруч (статті Вікіпедії).
//  Мережа - лише для видимого й на дію користувача; карта не працює, поки вікно закрите.
// ======================================================================
sealed class MapWindow : SbWindow
{
    readonly MapCanvas map;
    readonly TextBox tbSearch;
    readonly System.Windows.Forms.Timer placesLater;

    // лінійка й маршрут
    internal readonly List<LL> pts = new List<LL>();
    internal bool ruler;
    internal int prof;                          // 0 - авто, 1 - велосипед, 2 - пішки
    internal MapOnline.Route route;
    internal bool routeBusy;
    string routeErr = "";

    // відомі місця
    internal List<MapOnline.Place> places = new List<MapOnline.Place>();
    string placesKey = "";
    internal bool placesBusy;
    bool placesAgain;
    internal string placesErr = "";

    // пошук і вибране
    internal List<MapOnline.Hit> hits;
    internal bool searchBusy;
    internal string searchErr = "";
    internal MapOnline.Hit mark;                // знайдене місце (червона шпилька)
    internal MapOnline.Place selPlace;
    internal bool selPoint;                     // клікнута точка карти
    internal LL selAt;

    Rectangle infoRect;

    readonly Cfg cfg0;                          // вікно без панелі (самоперевірка вигляду)
    internal Cfg C { get { return Bar != null ? Bar.Config : cfg0; } }

    internal bool Sat { get { return C.MapSat; } }
    internal bool Dark { get { return !C.MapSat && MapMath.DarkMap(C); } }
    bool darkWas;
    internal bool hitsSuggest;                  // у списку - підказки під час введення, а не результати Enter
    int suggestSeq;
    System.Windows.Forms.Timer suggestLater;

    // раз на хвилину: «Авто» перемикає карту на темну після заходу Сонця й назад уранці
    protected override void OnTick()
    {
        if (DateTime.Now.Second != 0) return;
        bool d = Dark;
        if (d != darkWas) { darkWas = d; Redraw(); }
    }

    // джерело шару: супутник Esri з ключем, інакше Sentinel-2; дороги - OpenStreetMap
    internal TileSrc Src
    {
        get
        {
            if (!Sat) return MapTiles.Roads;
            TileSrc e = MapTiles.Esri(MapOnline.EsriKey);
            return e ?? MapTiles.Sentinel;
        }
    }

    internal bool HasHome { get { return !double.IsNaN(C.Lat) && !double.IsNaN(C.Lon); } }
    internal LL Home { get { return new LL(C.Lat, C.Lon); } }

    public MapWindow(NeoBar bar) : base(bar, L.T("Карти"), 1060, 740)
    {
        Init(out tbSearch, out map, out placesLater);
    }

    internal MapWindow(Theme t, float sc, Cfg c) : base(t, sc, L.T("Карти"), 1060, 740)
    {
        cfg0 = c;
        Init(out tbSearch, out map, out placesLater);
    }

    internal MapCanvas Canvas { get { return map; } }

    void Init(out TextBox tbSearch, out MapCanvas map, out System.Windows.Forms.Timer placesLater)
    {
        Glyph = "\uE707";
        tbSearch = MakeInput();
        tbSearch.KeyDown += delegate (object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; suggestLater.Stop(); DoSearch(); }
        };
        // від 3 літер - підказки населених пунктів (пауза в наборі 450 мс, не частіше разу на секунду)
        suggestLater = new System.Windows.Forms.Timer();
        suggestLater.Interval = 450;
        suggestLater.Tick += delegate { suggestLater.Stop(); Suggest(); };
        TextBox tb = tbSearch;
        tb.TextChanged += delegate
        {
            suggestLater.Stop();
            suggestSeq++;
            if (tb.Text.Trim().Length >= 3) suggestLater.Start();
            else if (hitsSuggest) { hits = null; hitsSuggest = false; Redraw(); }
        };
        darkWas = !C.MapSat && MapMath.DarkMap(C);
        map = new MapCanvas(this);
        Controls.Add(map);
        System.Windows.Forms.Timer pl = placesLater = new System.Windows.Forms.Timer();
        pl.Interval = 700;
        pl.Tick += delegate { pl.Stop(); LoadPlaces(); };
        MapTiles.Tidy();

        // останній вигляд; уперше - дім (місце погоди) або вся Європа
        Cfg cf = Bar != null ? Bar.Config : cfg0;
        if (cf.MapZoom > 0 && !double.IsNaN(cf.MapLat)) map.CenterOn(new LL(cf.MapLat, cf.MapLon), cf.MapZoom);
        else if (!double.IsNaN(cf.Lat) && !double.IsNaN(cf.Lon)) map.CenterOn(new LL(cf.Lat, cf.Lon), 12);
        else map.CenterOn(new LL(48, 15), 4);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (C.MapPlaces) ViewChanged();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        placesLater.Stop();
        placesLater.Dispose();
        suggestLater.Stop();
        suggestLater.Dispose();
        if (infoLater != null) { infoLater.Stop(); infoLater.Dispose(); }
        LL c = map.Center;
        C.MapLat = Math.Round(c.Lat, 5); C.MapLon = Math.Round(c.Lon, 5); C.MapZoom = map.Zoom;
        Save();
        base.OnFormClosed(e);
    }

    void Save() { try { if (Bar != null) Bar.SaveState(); } catch (Exception skipEx) { SbLog.Skip(skipEx); } }

    // нова тема панелі - картки й кнопки поверх карти теж перемальовуються
    protected override void ThemeUpdated() { if (map != null) map.Invalidate(); }

    // ---------- дії ----------

    internal void ViewChanged()
    {
        if (!C.MapPlaces) return;
        placesLater.Stop();
        placesLater.Start();
    }

    internal void Redraw() { map.Invalidate(); Invalidate(infoRect); }

    void Ui(Action a)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (!IsDisposed) a(); })); }
        catch (Exception skipEx) { SbLog.Skip(skipEx); }
    }

    void LoadPlaces()
    {
        if (!C.MapPlaces || map.Zoom < MapCanvas.PlacesZoom) return;
        if (placesBusy) { placesAgain = true; return; }
        LL c = map.Center;
        double half = MapMath.MetersPerPx(c.Lat, map.Zoom) * Math.Sqrt(map.Width * (double)map.Width + map.Height * (double)map.Height) / 2;
        int radius = (int)Math.Max(1000, Math.Min(10000, Math.Ceiling(half / 1000) * 1000));
        string key = Math.Round(c.Lat, 2) + "|" + Math.Round(c.Lon, 2) + "|" + radius + "|" + MapOnline.WikiLang;
        if (key == placesKey) return;
        placesBusy = true;
        placesErr = "";
        map.Invalidate();
        Util.Bg(delegate
        {
            List<MapOnline.Place> got = null;
            string err = "";
            try { got = MapOnline.Places(c, radius); }
            catch (Exception ex) { err = L.T("Відомі місця: немає зв'язку з Вікіпедією"); SbLog.W(SbLog.Widgets, "карта: Вікіпедія - " + ex.Message); }
            Ui(delegate
            {
                placesBusy = false;
                if (got != null) { places = got; placesKey = key; if (selPlace != null && !places.Contains(selPlace)) selPlace = null; }
                placesErr = err;
                if (placesAgain) { placesAgain = false; ViewChanged(); }
                map.Invalidate();
            });
        });
    }

    void Suggest()
    {
        string q = tbSearch.Text.Trim();
        LL at;
        if (q.Length < 3 || searchBusy || MapOnline.ParseCoords(q, out at)) return;
        int seq = suggestSeq;
        LL near = map.Center;
        Util.Bg(delegate
        {
            List<MapOnline.Hit> got = null;
            try { got = MapOnline.Search(q, near, true); }
            catch (Exception ex) { SbLog.W(SbLog.Widgets, "карта: підказки - " + ex.Message); }
            Ui(delegate
            {
                // поки чекали відповіді, текст змінився чи вже натиснули Enter - ці підказки застаріли
                if (seq != suggestSeq || searchBusy || got == null) return;
                if (got.Count == 0) { if (hitsSuggest) { hits = null; hitsSuggest = false; Redraw(); } return; }
                hits = got;
                hitsSuggest = true;
                searchErr = "";
                Redraw();
            });
        });
    }

    void DoSearch()
    {
        suggestSeq++;
        hitsSuggest = false;
        string q = tbSearch.Text.Trim();
        if (q.Length == 0 || searchBusy) return;
        LL at;
        if (MapOnline.ParseCoords(q, out at))
        {
            MapOnline.Hit h = new MapOnline.Hit();
            h.Name = MapMath.FmtCoord(at.Lat, at.Lon);
            h.At = at;
            h.Zoom = 16;
            Go(h);
            return;
        }
        searchBusy = true;
        searchErr = "";
        hits = null;
        LL near = map.Center;
        Redraw();
        Util.Bg(delegate
        {
            List<MapOnline.Hit> got = null;
            string err = "";
            try { got = MapOnline.Search(q, near); if (got.Count == 0) err = L.T("Нічого не знайдено"); }
            catch (Exception ex) { err = L.T("Немає зв'язку зі службою пошуку"); SbLog.W(SbLog.Widgets, "карта: пошук - " + ex.Message); }
            Ui(delegate
            {
                searchBusy = false;
                searchErr = err;
                hits = got != null && got.Count > 0 ? got : null;
                if (hits != null && hits.Count == 1) Go(hits[0]);
                Redraw();
            });
        });
    }

    // перейти до знайденого: шпилька й картка
    internal void Go(MapOnline.Hit h)
    {
        hits = null;
        hitsSuggest = false;
        searchErr = "";
        mark = h;
        selPlace = null;
        selPoint = false;
        map.CenterOn(h.At, h.Zoom);
        ViewChanged();
        Redraw();
    }

    internal void ClearSearch() { hits = null; hitsSuggest = false; searchErr = ""; Redraw(); }

    internal void SelectPlace(MapOnline.Place p) { selPlace = p; selPoint = false; Redraw(); }

    internal void SelectPoint(LL at) { selPoint = true; selAt = at; selPlace = null; Redraw(); }

    internal void CloseCard() { selPlace = null; selPoint = false; if (mark != null) mark = null; Redraw(); }

    internal bool CardOpen { get { return selPlace != null || selPoint || mark != null; } }

    internal void SetRuler(bool on)
    {
        ruler = on;
        if (!on) { pts.Clear(); route = null; routeErr = ""; }
        Redraw();
    }

    internal void AddPoint(LL p)
    {
        if (!ruler) ruler = true;
        if (pts.Count >= 25) return;            // межа сервісу маршрутів
        pts.Add(p);
        RouteStale();
        Redraw();
    }

    internal void RemoveLast()
    {
        if (pts.Count == 0) return;
        pts.RemoveAt(pts.Count - 1);
        RouteStale();
        Redraw();
    }

    internal void ClearPoints() { pts.Clear(); RouteStale(); Redraw(); }

    // точки змінилися - старий маршрут уже не про них
    void RouteStale() { route = null; routeErr = ""; }

    internal double Straight
    {
        get
        {
            double d = 0;
            for (int i = 1; i < pts.Count; i++) d += MapMath.Dist(pts[i - 1].Lat, pts[i - 1].Lon, pts[i].Lat, pts[i].Lon);
            return d;
        }
    }

    void BuildRoute()
    {
        if (pts.Count < 2 || routeBusy) return;
        routeBusy = true;
        routeErr = "";
        List<LL> via = new List<LL>(pts);
        int pr = prof;
        Redraw();
        Util.Bg(delegate
        {
            MapOnline.Route r = null;
            try { r = MapOnline.RouteVia(via, pr); }
            catch (Exception ex) { SbLog.W(SbLog.Widgets, "карта: маршрут - " + ex.Message); }
            Ui(delegate
            {
                routeBusy = false;
                // поки рахувалося, точки чи вид транспорту змінили - результат уже не той
                if (pts.Count != via.Count || pr != prof) { Redraw(); return; }
                if (r == null) routeErr = L.T("немає зв'язку з сервісом маршрутів");
                else if (r.Err.Length > 0) routeErr = r.Err;
                else route = r;
                Redraw();
            });
        });
    }

    void SetProf(int p)
    {
        if (prof == p) return;
        bool had = route != null;
        prof = p;
        route = null;
        routeErr = "";
        if (had) BuildRoute();
        Redraw();
    }

    void AskKey()
    {
        string k = InputDialog.Ask(Bar, T, Sc, this, L.T("Детальний супутник"),
            L.T("Знімки Esri World Imagery (до окремих будинків) потребують власного безкоштовного ключа ArcGIS: developers.arcgis.com → API keys, доступ «Basemaps». Порожньо - знову Sentinel-2 (≈10 м на піксель, без ключа)."),
            MapOnline.EsriKey);
        if (k == null) return;
        MapOnline.EsriKey = k;
        if (k.Length > 0 && !C.MapSat) { C.MapSat = true; Save(); }
        Redraw();
    }

    // ---------- клавіатура ----------
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            // спершу закриваємо те, що відкрито на карті, і лише потім саме вікно
            if (hits != null || searchErr.Length > 0) { ClearSearch(); e.Handled = true; return; }
            if (selPlace != null || selPoint) { selPlace = null; selPoint = false; Redraw(); e.Handled = true; return; }
            if (pts.Count > 0) { ClearPoints(); e.Handled = true; return; }
            if (ruler) { SetRuler(false); e.Handled = true; return; }
        }
        if (ActiveControl != tbSearch)
        {
            int step = Px(140);
            switch (e.KeyCode)
            {
                case Keys.Add: case Keys.Oemplus: map.ZoomBy(1); e.Handled = true; return;
                case Keys.Subtract: case Keys.OemMinus: map.ZoomBy(-1); e.Handled = true; return;
                case Keys.Left: map.PanBy(-step, 0); e.Handled = true; return;
                case Keys.Right: map.PanBy(step, 0); e.Handled = true; return;
                case Keys.Up: map.PanBy(0, -step); e.Handled = true; return;
                case Keys.Down: map.PanBy(0, step); e.Handled = true; return;
                case Keys.Back: if (ruler) { RemoveLast(); e.Handled = true; return; } break;
            }
        }
        base.OnKeyDown(e);
    }

    // ---------- вікно: панель інструментів угорі, карта, рядок відстані внизу ----------

    // чип із піктограмою: «#ключ» - ProfileArt, інакше Ico
    void GChip(Graphics g, Rectangle r, string icon, string text, bool sel, Action click)
    {
        Chip(g, r, "", sel, click);
        Color c = sel ? P.Fg : P.Sub;
        int isz = Px(15);
        int tw = TextRenderer.MeasureText(text, sel ? FB : F).Width;
        int x0 = r.X + (r.Width - isz - Px(6) - tw) / 2;
        RectangleF ir = new RectangleF(x0, r.Y + (r.Height - isz) / 2f, isz, isz);
        if (icon.StartsWith("#")) ProfileArt.Glyph(g, icon.Substring(1), ir, c); else Ico.Draw(g, icon, ir, c);
        TxtL(g, text, sel ? FB : F, new Rectangle(x0 + isz + Px(4), r.Y, tw + Px(6), r.Height), c);
    }

    int ChipW(string text) { return TextRenderer.MeasureText(text, FB).Width + Px(46); }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        int th = Px(34), x = r.X;
        // пошук
        int sw = Math.Min(Px(300), r.Width / 3);
        PlaceInput(g, tbSearch, new Rectangle(x, r.Y, sw, th));
        if (tbSearch.Text.Length == 0 && !tbSearch.Focused)
            TxtL(g, L.T("Місто, адреса, місце чи координати"), F, new Rectangle(x + Px(10), r.Y, sw - Px(20), th), Util.Blend(P.Field, P.Sub, 0.8f));
        x += sw + Px(6);
        IconBtn(g, new Rectangle(x, r.Y, th, th), "search", DoSearch, true);
        Tip(new Rectangle(x, r.Y, th, th), L.T("Знайти (Enter)"));
        x += th + Px(18);
        // шар
        string t1 = L.T("Дороги"), t2 = L.T("Супутник");
        int w1 = ChipW(t1), w2 = ChipW(t2);
        GChip(g, new Rectangle(x, r.Y, w1, th), "map", t1, !Sat, delegate { C.MapSat = false; Save(); Redraw(); });
        x += w1 + Px(4);
        GChip(g, new Rectangle(x, r.Y, w2, th), "sat", t2, Sat, delegate { C.MapSat = true; Save(); Redraw(); });
        x += w2 + Px(2);
        Rectangle kb = new Rectangle(x, r.Y + Px(2), th - Px(4), th - Px(4));
        IconBtn(g, kb, "key", AskKey, false);
        Tip(kb, MapOnline.EsriKey.Length > 0 ? L.T("Детальний супутник Esri увімкнено (ваш ключ ArcGIS). Клік - змінити чи прибрати ключ") : L.T("Детальніший супутник: власний безкоштовний ключ ArcGIS…"));
        x += kb.Width + Px(18);
        // інструменти
        string t3 = L.T("Лінійка"), t4 = L.T("Відомі місця");
        int w3 = ChipW(t3), w4 = ChipW(t4);
        GChip(g, new Rectangle(x, r.Y, w3, th), "ruler", t3, ruler, delegate { SetRuler(!ruler); });
        Tip(new Rectangle(x, r.Y, w3, th), L.T("Клік по карті ставить точки: відстань і приблизний час у дорозі. Права кнопка чи Backspace - прибрати останню, Esc - очистити"));
        x += w3 + Px(4);
        GChip(g, new Rectangle(x, r.Y, w4, th), "star", t4, C.MapPlaces, delegate
        {
            C.MapPlaces = !C.MapPlaces;
            Save();
            if (C.MapPlaces) { placesKey = ""; LoadPlaces(); }
            Redraw();
        });
        Tip(new Rectangle(x, r.Y, w4, th), L.T("Пам'ятки, музеї, парки й інші місця, про які є статті у Вікіпедії, - на видимій ділянці"));
        x += w4 + Px(4);
        // карта доріг: за часом / світла / темна - праворуч, клік перемикає по колу
        string t5 = C.MapTheme == 1 ? L.T("Світла") : (C.MapTheme == 2 ? L.T("Темна") : L.T("За часом"));
        int w5 = ChipW(t5);
        if (x + w5 <= r.Right)
        {
            Rectangle dr = new Rectangle(r.Right - w5, r.Y, w5, th);
            if (Sat)
            {
                using (SolidBrush b = new SolidBrush(Util.Blend(P.Bg, P.Card, 0.5f))) Util.FillRound(g, b, dr, Math.Min(P.Rad, dr.Height / 2));
                TxtC(g, t5, F, dr, Util.Blend(P.Bg, P.Sub, 0.5f));
            }
            else GChip(g, dr, C.MapTheme == 1 ? "sun" : "#moon", t5, Dark, delegate { C.MapTheme = (C.MapTheme + 1) % 3; darkWas = Dark; Save(); Redraw(); });
            Tip(dr, L.T("Карта доріг: «За часом» - темна після заходу Сонця в місці з налаштувань погоди, світла вдень; або завжди світла чи темна. Клік - перемкнути"));
        }

        // карта
        int ih = Px(58);
        Rectangle mr = new Rectangle(r.X, r.Y + th + Px(10), r.Width, r.Height - th - ih - Px(20));
        using (GraphicsPath gp = Util.Round(Rectangle.Inflate(mr, 1, 1), Math.Min(P.Rad, Px(10))))
        using (Pen pn = new Pen(P.Line, 1f)) g.DrawPath(pn, gp);
        if (map.Bounds != mr) map.Bounds = mr;

        // рядок відстані й часу
        infoRect = new Rectangle(r.X, mr.Bottom + Px(10), r.Width, ih);
        PaintInfo(g, infoRect);
    }

    void PaintInfo(Graphics g, Rectangle r)
    {
        int bh = Px(32), by = r.Y + (r.Height - bh) / 2;
        int right = r.Right;
        bool measure = ruler && pts.Count >= 2;
        if (measure)
        {
            // праворуч: очистити, маршрут дорогами, вид транспорту
            int cw = Px(104);
            Btn(g, new Rectangle(right - cw, by, cw, bh), L.T("Очистити"), ClearPoints, 0, true);
            right -= cw + Px(8);
            string rb = routeBusy ? L.T("Будую…") : L.T("Маршрут дорогами");
            int rw = Math.Max(Px(150), TextRenderer.MeasureText(rb, FB).Width + Px(28));
            Btn(g, new Rectangle(right - rw, by, rw, bh), rb, BuildRoute, 1, !routeBusy);
            right -= rw + Px(14);
            string[] pn = { L.T("Автомобіль"), L.T("Велосипед"), L.T("Пішки") };
            string[] pi = { "car", "bike", "walk" };
            for (int i = 2; i >= 0; i--)
            {
                int w = ChipW(pn[i]);
                int k = i;
                GChip(g, new Rectangle(right - w, by, w, bh), pi[i], pn[i], prof == i, delegate { SetProf(k); });
                right -= w + Px(4);
            }
            right -= Px(10);
        }
        Rectangle tr = new Rectangle(r.X + Px(4), r.Y, Math.Max(Px(120), right - r.X - Px(4)), r.Height);
        if (measure)
        {
            double d = Straight;
            string l1;
            if (route != null)
                l1 = L.F("Дорогами ({0}): {1} · {2}", new string[] { L.T("авто"), L.T("велосипедом"), L.T("пішки") }[prof], MapMath.FmtDist(route.Meters), MapMath.FmtTime(route.Seconds));
            else l1 = L.F("По прямій: {0}", MapMath.FmtDist(d)) + (pts.Count > 2 ? L.F(" · точок: {0}", pts.Count) : "");
            string l2 = routeErr.Length > 0 ? L.T("Маршрут: ") + routeErr
                : (route != null ? L.F("По прямій: {0}", MapMath.FmtDist(d))
                : L.F("Приблизно: пішки {0} · велосипедом {1} · авто {2}", MapMath.FmtTime(MapOnline.Estimate(d, 2)), MapMath.FmtTime(MapOnline.Estimate(d, 1)), MapMath.FmtTime(MapOnline.Estimate(d, 0))));
            TxtL(g, l1, FH, new Rectangle(tr.X, tr.Y + Px(4), tr.Width, Px(26)), P.Fg);
            TxtL(g, l2, FS, new Rectangle(tr.X, tr.Y + Px(30), tr.Width, Px(20)), routeErr.Length > 0 ? P.Warn : P.Sub);
            return;
        }
        string hint = ruler
            ? (pts.Count == 0 ? L.T("Клацніть на карті, щоб поставити першу точку.") : L.T("Поставте ще точку - з'явиться відстань і час у дорозі."))
            : L.T("Перетягуйте карту, коліщатко - масштаб. «Лінійка» - відстань і час у дорозі; права кнопка на карті - інші дії.");
        TxtL(g, hint, F, new Rectangle(tr.X, tr.Y + Px(4), tr.Width, Px(24)), P.Fg);
        string sub = map.HasMouse ? MapMath.FmtCoord(map.MouseAt.Lat, map.MouseAt.Lon) + (HasHome ? "  ·  " + L.F("від дому {0}", MapMath.FmtDist(MapMath.Dist(C.Lat, C.Lon, map.MouseAt.Lat, map.MouseAt.Lon))) : "") : "";
        TxtL(g, sub, FS, new Rectangle(tr.X, tr.Y + Px(30), tr.Width, Px(20)), P.Sub);
    }

    // координати під мишею змінилися - перемалювати лише рядок унизу
    // координати під мишею внизу - не частіше ~7 разів на секунду (а не на кожен піксель руху)
    System.Windows.Forms.Timer infoLater;
    internal void MouseMoved()
    {
        if (ruler && pts.Count >= 2) return;
        if (infoLater == null)
        {
            infoLater = new System.Windows.Forms.Timer();
            infoLater.Interval = 150;
            infoLater.Tick += delegate { infoLater.Stop(); Invalidate(infoRect); };
        }
        if (!infoLater.Enabled) infoLater.Start();
    }

    // ---------- спільне з картою ----------
    internal Pal Pl { get { return P; } }
    internal Font FontN { get { return F; } }
    internal Font FontB { get { return FB; } }
    internal Font FontS { get { return FS; } }
    internal int PxI(float v) { return Px(v); }

    internal void ContextAt(Point p, LL at)
    {
        ContextMenuStrip m = new ContextMenuStrip();
        m.Items.Add(L.T("Копіювати координати"), null, delegate
        {
            try { Clipboard.SetText(MapMath.FmtCoord(at.Lat, at.Lon)); } catch (Exception skipEx) { SbLog.Skip(skipEx); }
        });
        m.Items.Add(L.T("Виміряти звідси"), null, delegate { pts.Clear(); RouteStale(); ruler = true; AddPoint(at); });
        if (HasHome)
            m.Items.Add(L.T("Від дому сюди"), null, delegate { pts.Clear(); RouteStale(); ruler = true; AddPoint(Home); AddPoint(at); });
        if (ruler && pts.Count > 0)
            m.Items.Add(L.T("Додати точку"), null, delegate { AddPoint(at); });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(L.T("Центрувати тут"), null, delegate { map.CenterOn(at, map.Zoom); ViewChanged(); });
        Color bg = P.Bg, tx = P.Fg;
        RoundMenu.Apply(m, bg, tx, P.Acc, Util.Blend(bg, tx, 0.22f), Px(10));
        m.Closed += delegate { BeginInvoke(new Action(m.Dispose)); };
        m.Show(map, p);
    }
}

// ======================================================================
//  Сама карта: тайли, маршрут, лінійка, позначки й кнопки поверх
// ======================================================================
sealed class MapCanvas : Control, ITileOwner
{
    public const int PlacesZoom = 11;           // відомі місця - з цього масштабу (раніше - надто густо й далеко)
    const int MinZ = 2, MaxZ = 19;

    readonly MapWindow w;
    double cx, cy;
    int zoom = 11;
    HashSet<string> want = new HashSet<string>();
    readonly object wantLock = new object();
    bool drag, moved, readyQueued, skipUp;
    Point downAt, last, mouse = new Point(-1, -1);

    // кнопки поверх карти (перебудовуються щоразу під час малювання)
    readonly List<KeyValuePair<Rectangle, Action>> chits = new List<KeyValuePair<Rectangle, Action>>();
    int chitDown = -1;
    MapOnline.Place hover;

    // властивості, а не поля: вікно читає їх у чужого Control (MarshalByRefObject) - поле-структура дає CS1690
    public bool HasMouse { get; private set; }
    public LL MouseAt { get; private set; }

    public int Zoom { get { return zoom; } }

    public LL Center { get { return new LL(MapMath.Lat(cy, zoom), MapMath.Lon(cx, zoom)); } }

    public MapCanvas(MapWindow w)
    {
        this.w = w;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        MapTiles.Attach();
    }

    bool detached;
    protected override void Dispose(bool disposing)
    {
        if (disposing && !detached) { detached = true; MapTiles.Detach(); }
        base.Dispose(disposing);
    }

    public bool Wants(string key) { lock (wantLock) return want.Contains(key); }

    // тайли приходять пачками - одне перемальовування на пачку
    public void TileReady()
    {
        if (readyQueued) return;
        readyQueued = true;
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(delegate { readyQueued = false; Invalidate(); })); else readyQueued = false; }
        catch (Exception skipEx) { readyQueued = false; SbLog.Skip(skipEx); }
    }

    public void CenterOn(LL p, int z)
    {
        zoom = Math.Max(MinZ, Math.Min(MaxZ, z));
        cx = MapMath.WX(p.Lon, zoom); cy = MapMath.WY(p.Lat, zoom);
        Invalidate();
    }

    public void ZoomBy(int d) { ZoomAt(d, new Point(Width / 2, Height / 2)); }

    void ZoomAt(int d, Point p)
    {
        int nz = Math.Max(MinZ, Math.Min(MaxZ, zoom + d));
        if (nz == zoom) return;
        LL at = LLAt(p);
        zoom = nz;
        cx = MapMath.WX(at.Lon, zoom) - p.X + Width / 2.0;
        cy = MapMath.WY(at.Lat, zoom) - p.Y + Height / 2.0;
        Clamp();
        Invalidate();
        w.ViewChanged();
    }

    public void PanBy(int dx, int dy) { cx += dx; cy += dy; Clamp(); Invalidate(); w.ViewChanged(); }

    void Clamp()
    {
        double world = MapMath.TS * (1 << zoom);
        cy = Math.Max(0, Math.Min(world, cy));
        cx = ((cx % world) + world) % world;
    }

    double Left0 { get { return cx - Width / 2.0; } }
    double Top0 { get { return cy - Height / 2.0; } }

    LL LLAt(Point p) { return new LL(MapMath.Lat(Top0 + p.Y, zoom), MapMath.Lon(Left0 + p.X, zoom)); }

    // точка на екрані; по горизонталі - найближча копія світу (карта повторюється)
    PointF Scr(LL p)
    {
        double world = MapMath.TS * (1 << zoom);
        double x = MapMath.WX(p.Lon, zoom) - Left0, y = MapMath.WY(p.Lat, zoom) - Top0;
        while (x < Width / 2.0 - world / 2) x += world;
        while (x > Width / 2.0 + world / 2) x -= world;
        return new PointF((float)x, (float)y);
    }

    int Px(float v) { return w.PxI(v); }

    // ---------- малювання ----------
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Pal P = w.Pl;
        TileSrc src = w.Src;
        bool dark = w.Dark;
        g.Clear(w.Sat ? Color.FromArgb(18, 22, 30) : (dark ? Color.FromArgb(36, 40, 46) : Color.FromArgb(236, 232, 224)));
        HashSet<string> nw = new HashSet<string>();
        MapTiles.Paint(g, src, dark, zoom, Left0, Top0, ClientRectangle, this, nw);
        lock (wantLock) want = nw;
        chits.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        PaintRoute(g, P);
        PaintRuler(g, P);
        PaintPlaces(g, P);
        if (w.HasHome) PaintHome(g, P, Scr(w.Home));
        if (w.mark != null) { PointF m = Scr(w.mark.At); MapPin.Draw(g, m.X, m.Y, w.PxI(100) / 100f, Color.FromArgb(225, 45, 45)); }
        if (w.selPoint) { PointF s = Scr(w.selAt); MapPin.Draw(g, s.X, s.Y, w.PxI(100) / 100f, P.Acc); }

        PaintButtons(g, P);
        PaintScale(g, P);
        PaintAttr(g, P);
        if (w.hits != null || w.searchBusy || w.searchErr.Length > 0) PaintHits(g, P);
        else if (w.selPlace != null || w.selPoint || w.mark != null) PaintCard(g, P);
        PaintNote(g, P);
    }

    void PaintHome(Graphics g, Pal P, PointF h)
    {
        float r = Px(9);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(70, P.Acc))) g.FillEllipse(b, h.X - r * 1.8f, h.Y - r * 1.8f, r * 3.6f, r * 3.6f);
        using (SolidBrush b = new SolidBrush(P.Acc)) g.FillEllipse(b, h.X - r, h.Y - r, r * 2, r * 2);
        using (Pen pn = new Pen(Color.White, Math.Max(1.5f, Px(2)))) g.DrawEllipse(pn, h.X - r, h.Y - r, r * 2, r * 2);
        Ico.Draw(g, "home", new RectangleF(h.X - r * 0.62f, h.Y - r * 0.66f, r * 1.24f, r * 1.24f), Color.White);
    }

    // довгий відрізок лінійки - дугою великого кола (так справді коротше), короткий - прямою
    List<PointF> Seg(LL a, LL b)
    {
        List<PointF> l = new List<PointF>();
        double d = MapMath.Dist(a.Lat, a.Lon, b.Lat, b.Lon);
        int n = d > 50000 ? 48 : 1;
        double la1 = a.Lat * Math.PI / 180, lo1 = a.Lon * Math.PI / 180, la2 = b.Lat * Math.PI / 180, lo2 = b.Lon * Math.PI / 180;
        double ang = d / 6371008.8;
        PointF prev = Scr(a);
        l.Add(prev);
        for (int i = 1; i <= n; i++)
        {
            LL p;
            if (n == 1 || ang < 1e-9) p = b;
            else
            {
                double f = i / (double)n, A = Math.Sin((1 - f) * ang) / Math.Sin(ang), B = Math.Sin(f * ang) / Math.Sin(ang);
                double x = A * Math.Cos(la1) * Math.Cos(lo1) + B * Math.Cos(la2) * Math.Cos(lo2);
                double y = A * Math.Cos(la1) * Math.Sin(lo1) + B * Math.Cos(la2) * Math.Sin(lo2);
                double z = A * Math.Sin(la1) + B * Math.Sin(la2);
                p = new LL(Math.Atan2(z, Math.Sqrt(x * x + y * y)) * 180 / Math.PI, Math.Atan2(y, x) * 180 / Math.PI);
            }
            PointF q = Scr(p);
            // через лінію зміни дат - не тягнути лінію через увесь екран
            double world = MapMath.TS * (1 << zoom);
            while (q.X - prev.X > world / 2) q.X -= (float)world;
            while (prev.X - q.X > world / 2) q.X += (float)world;
            l.Add(q);
            prev = q;
        }
        return l;
    }

    void PaintRuler(Graphics g, Pal P)
    {
        List<LL> pts = w.pts;
        if (pts.Count == 0) return;
        // лінійка - темна на світлій карті й жовта на супутнику чи темній (маршрут - синій, не сплутати)
        Color lc = w.Sat || w.Dark ? Color.FromArgb(255, 214, 92) : Color.FromArgb(45, 45, 50);
        Color halo = w.Sat || w.Dark ? Color.FromArgb(160, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255);
        if (pts.Count >= 2)
        {
            List<PointF> line = new List<PointF>();
            for (int i = 1; i < pts.Count; i++)
            {
                List<PointF> s = Seg(pts[i - 1], pts[i]);
                if (line.Count > 0) s.RemoveAt(0);
                line.AddRange(s);
            }
            bool over = w.route != null;
            using (Pen o = new Pen(over ? Color.FromArgb(halo.A / 2, halo) : halo, Px(over ? 3.5f : 5)))
            using (Pen pn = new Pen(over ? Color.FromArgb(170, lc) : lc, Px(over ? 1.6f : 2.6f)))
            {
                o.LineJoin = pn.LineJoin = LineJoin.Round;
                if (over) pn.DashPattern = new float[] { 3f, 3f };                  // поверх маршруту - тонким пунктиром
                g.DrawLines(o, line.ToArray());
                g.DrawLines(pn, line.ToArray());
            }
        }
        double acc = 0;
        Font fs = w.FontS;
        for (int i = 0; i < pts.Count; i++)
        {
            if (i > 0) acc += MapMath.Dist(pts[i - 1].Lat, pts[i - 1].Lon, pts[i].Lat, pts[i].Lon);
            PointF p = Scr(pts[i]);
            float r = Px(5.5f);
            g.FillEllipse(Brushes.White, p.X - r, p.Y - r, r * 2, r * 2);
            using (Pen pn = new Pen(lc, Px(2.5f))) g.DrawEllipse(pn, p.X - r, p.Y - r, r * 2, r * 2);
            if (i == 0) continue;
            string s = MapMath.FmtDist(acc);
            Size ts = TextRenderer.MeasureText(s, fs);
            Rectangle lr = new Rectangle((int)p.X + Px(9), (int)p.Y - ts.Height / 2 - Px(2), ts.Width + Px(6), ts.Height + Px(4));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 255, 255, 255))) Util.FillRound(g, b, lr, lr.Height / 2);
            TextRenderer.DrawText(g, s, fs, lr, Color.FromArgb(30, 30, 30), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    void PaintRoute(Graphics g, Pal P)
    {
        MapOnline.Route r = w.route;
        if (r == null || r.Line.Count < 2) return;
        List<PointF> l = new List<PointF>();
        PointF prev = new PointF(float.NaN, 0);
        double world = MapMath.TS * (1 << zoom);
        foreach (LL p in r.Line)
        {
            PointF q = Scr(p);
            if (!float.IsNaN(prev.X))
            {
                while (q.X - prev.X > world / 2) q.X -= (float)world;
                while (prev.X - q.X > world / 2) q.X += (float)world;
                // на дрібному масштабі тисячі точок - лише ті, що зсуваються хоч на піксель
                if (Math.Abs(q.X - prev.X) + Math.Abs(q.Y - prev.Y) < 1.5f) continue;
            }
            l.Add(q);
            prev = q;
        }
        if (l.Count < 2) return;
        Color rc = w.Sat || w.Dark ? Color.FromArgb(80, 200, 255) : Color.FromArgb(25, 115, 232);
        using (Pen o = new Pen(Color.FromArgb(170, 0, 0, 0), Px(8)))
        using (Pen pn = new Pen(rc, Px(5)))
        {
            o.LineJoin = pn.LineJoin = LineJoin.Round;
            o.StartCap = o.EndCap = pn.StartCap = pn.EndCap = LineCap.Round;
            g.DrawLines(o, l.ToArray());
            g.DrawLines(pn, l.ToArray());
        }
    }

    void PaintPlaces(Graphics g, Pal P)
    {
        if (!w.C.MapPlaces || zoom < PlacesZoom) return;
        List<Rectangle> taken = new List<Rectangle>();
        Font fs = w.FontS;
        Color fill = Color.FromArgb(245, 170, 40);
        bool labels = zoom >= 14 || w.places.Count <= 12;
        Rectangle view = ClientRectangle;
        foreach (MapOnline.Place p in w.places)
        {
            PointF s = Scr(p.At);
            if (!view.Contains((int)s.X, (int)s.Y)) continue;
            bool sel = p == w.selPlace, hv = p == hover;
            float r = Px(sel || hv ? 8 : 6);
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, s.X - r, s.Y - r, r * 2, r * 2);
            using (Pen pn = new Pen(Color.FromArgb(220, 255, 255, 255), Math.Max(1.2f, Px(1.6f)))) g.DrawEllipse(pn, s.X - r, s.Y - r, r * 2, r * 2);
            Ico.Draw(g, "star", new RectangleF(s.X - r * 0.62f, s.Y - r * 0.66f, r * 1.24f, r * 1.24f), Color.FromArgb(90, 50, 0));
            if (!labels && !sel && !hv) continue;
            string t = p.Title.Length > 32 ? p.Title.Substring(0, 31) + "…" : p.Title;
            Size ts = TextRenderer.MeasureText(t, fs);
            Rectangle lr = new Rectangle((int)(s.X + r + Px(3)), (int)s.Y - ts.Height / 2 - Px(1), ts.Width + Px(6), ts.Height + Px(2));
            bool clash = false;
            if (!sel && !hv) foreach (Rectangle o in taken) if (o.IntersectsWith(lr)) { clash = true; break; }
            if (clash) continue;
            taken.Add(lr);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(215, 255, 255, 255))) Util.FillRound(g, b, lr, Px(4));
            TextRenderer.DrawText(g, t, fs, lr, Color.FromArgb(40, 30, 10), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // кнопка поверх карти
    void OverBtn(Graphics g, Pal P, Rectangle r, string icon, Action click, string tip)
    {
        bool h = click != null && r.Contains(mouse);
        using (SolidBrush b = new SolidBrush(h ? Util.Blend(P.Bg, P.Fg, 0.12f) : Color.FromArgb(235, P.Bg.R, P.Bg.G, P.Bg.B))) Util.FillRound(g, b, r, Px(8));
        using (Pen pn = new Pen(Color.FromArgb(60, 0, 0, 0), 1f)) using (GraphicsPath gp = Util.Round(r, Px(8))) g.DrawPath(pn, gp);
        float m = r.Width * 0.28f;
        Ico.Draw(g, icon, new RectangleF(r.X + m, r.Y + m, r.Width - m * 2, r.Height - m * 2), click == null ? Util.Blend(P.Bg, P.Sub, 0.5f) : P.Fg);
        if (click != null) chits.Add(new KeyValuePair<Rectangle, Action>(r, click));
    }

    void PaintButtons(Graphics g, Pal P)
    {
        int s = Px(34), x = Width - s - Px(10), y = Px(10);
        OverBtn(g, P, new Rectangle(x, y, s, s), "plus", zoom < MaxZ ? (Action)delegate { ZoomBy(1); } : null, null);
        OverBtn(g, P, new Rectangle(x, y + s + Px(4), s, s), "minus", zoom > MinZ ? (Action)delegate { ZoomBy(-1); } : null, null);
        OverBtn(g, P, new Rectangle(x, y + (s + Px(4)) * 2 + Px(8), s, s), "home", w.HasHome ? (Action)delegate { CenterOn(w.Home, Math.Max(zoom, 13)); w.ViewChanged(); } : null, null);
    }

    void PaintScale(Graphics g, Pal P)
    {
        double mpp = MapMath.MetersPerPx(Center.Lat, zoom);
        bool imp = MapMath.Imperial;
        double unit = imp ? 0.3048 : 1;                 // фут чи метр
        double maxU = Px(110) * mpp / unit;
        double nice = Math.Pow(10, Math.Floor(Math.Log10(maxU)));
        foreach (double k in new double[] { 5, 2, 1 }) if (nice * k <= maxU) { nice *= k; break; }
        double meters = nice * unit;
        if (imp && nice >= 5280) { double mi = Math.Pow(10, Math.Floor(Math.Log10(maxU / 5280))); foreach (double k in new double[] { 5, 2, 1 }) if (mi * k <= maxU / 5280) { mi *= k; break; } meters = mi * 1609.344; }
        int len = (int)(meters / mpp);
        string txt = MapMath.FmtScale(meters);
        Font fs = w.FontS;
        Size ts = TextRenderer.MeasureText(txt, fs);
        Rectangle box = new Rectangle(Px(10), Height - Px(10) - ts.Height - Px(12), Math.Max(len, ts.Width) + Px(12), ts.Height + Px(12));
        using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) Util.FillRound(g, b, box, Px(5));
        TextRenderer.DrawText(g, txt, fs, new Point(box.X + Px(6), box.Y + Px(1)), Color.FromArgb(30, 30, 30), TextFormatFlags.NoPadding);
        int by = box.Bottom - Px(5);
        using (Pen pn = new Pen(Color.FromArgb(30, 30, 30), Math.Max(1.5f, Px(2))))
        {
            g.DrawLine(pn, box.X + Px(6), by, box.X + Px(6) + len, by);
            g.DrawLine(pn, box.X + Px(6), by - Px(5), box.X + Px(6), by);
            g.DrawLine(pn, box.X + Px(6) + len, by - Px(5), box.X + Px(6) + len, by);
        }
    }

    // підписи джерел - обов'язкові за умовами сервісів; клік відкриває їхні сторінки
    void PaintAttr(Graphics g, Pal P)
    {
        List<KeyValuePair<string, string>> lines = new List<KeyValuePair<string, string>>();
        TileSrc src = w.Src;
        lines.Add(new KeyValuePair<string, string>(src.Attr, src.AttrUrl));
        if (w.route != null) lines.Add(new KeyValuePair<string, string>(L.T("Маршрути: FOSSGIS (routing.openstreetmap.de), дані © OpenStreetMap · виправити карту"), "https://www.openstreetmap.org/fixthemap"));
        if (w.C.MapPlaces && zoom >= PlacesZoom) lines.Add(new KeyValuePair<string, string>(L.T("Відомі місця: Вікіпедія"), "https://" + MapOnline.WikiLang + ".wikipedia.org"));
        if (w.mark != null || w.hits != null) lines.Add(new KeyValuePair<string, string>(L.T("Пошук: Photon (komoot), дані © OpenStreetMap"), "https://photon.komoot.io"));
        Font fs = w.FontS;
        int y = Height - Px(4);
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            string t = lines[i].Key;
            Size ts = TextRenderer.MeasureText(t, fs);
            int tw = Math.Min(ts.Width + Px(8), Width - Px(200));
            Rectangle r = new Rectangle(Width - tw - Px(4), y - ts.Height - Px(2), tw, ts.Height + Px(2));
            bool h = r.Contains(mouse);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(205, 255, 255, 255))) g.FillRectangle(b, r);
            TextRenderer.DrawText(g, t, fs, r, h ? Color.FromArgb(20, 80, 180) : Color.FromArgb(50, 50, 50), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            string url = lines[i].Value;
            chits.Add(new KeyValuePair<Rectangle, Action>(r, delegate { NoteForm.OpenLink(url); }));
            y = r.Y - Px(1);
        }
    }

    // картка поверх карти (ліворуч угорі): фон, повернутий прямокутник вмісту
    Rectangle CardBox(Graphics g, Pal P, int h)
    {
        Rectangle r = new Rectangle(Px(10), Px(10), Math.Min(Px(340), Width - Px(70)), h);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(245, P.Bg.R, P.Bg.G, P.Bg.B))) Util.FillRound(g, b, r, Px(10));
        using (Pen pn = new Pen(Color.FromArgb(70, 0, 0, 0), 1f)) using (GraphicsPath gp = Util.Round(r, Px(10))) g.DrawPath(pn, gp);
        chits.Add(new KeyValuePair<Rectangle, Action>(r, delegate { }));      // клік по картці не йде на карту
        return r;
    }

    void CardBtn(Graphics g, Pal P, Rectangle r, string text, Action click, bool accent)
    {
        bool h = r.Contains(mouse);
        Color fill = accent ? Util.Blend(P.Bg, P.Acc, h ? 0.62f : 0.48f) : Util.Blend(P.Card, P.Fg, h ? 0.12f : 0.05f);
        using (SolidBrush b = new SolidBrush(fill)) Util.FillRound(g, b, r, Math.Min(P.Rad, r.Height / 2));
        TextRenderer.DrawText(g, text, accent ? w.FontB : w.FontN, r, accent ? Util.Readable(P.Fg, fill, 110) : P.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        chits.Add(new KeyValuePair<Rectangle, Action>(r, click));
    }

    void CloseX(Graphics g, Pal P, Rectangle card, Action click)
    {
        Rectangle x = new Rectangle(card.Right - Px(30), card.Y + Px(6), Px(24), Px(24));
        if (x.Contains(mouse)) using (SolidBrush b = new SolidBrush(P.Card)) g.FillEllipse(b, x);
        Ico.Draw(g, "close", new RectangleF(x.X + Px(7), x.Y + Px(7), Px(10), Px(10)), P.Sub);
        chits.Add(new KeyValuePair<Rectangle, Action>(x, click));
    }

    void PaintHits(Graphics g, Pal P)
    {
        List<MapOnline.Hit> hits = w.hits;
        int rh = Px(46), n = hits != null ? Math.Min(6, hits.Count) : 0;
        Rectangle card = CardBox(g, P, Px(38) + Math.Max(1, n) * rh + Px(6));
        string head = w.searchBusy ? L.T("Шукаю…") : (n > 0 ? (w.hitsSuggest ? L.T("Населені пункти (Enter - шукати все)") : L.F("Знайдено: {0}", hits.Count)) : w.searchErr);
        TextRenderer.DrawText(g, head, w.FontB, new Rectangle(card.X + Px(12), card.Y + Px(6), card.Width - Px(48), Px(26)), w.searchErr.Length > 0 && n == 0 ? P.Warn : P.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        CloseX(g, P, card, w.ClearSearch);
        for (int i = 0; i < n; i++)
        {
            MapOnline.Hit h = hits[i];
            Rectangle r = new Rectangle(card.X + Px(6), card.Y + Px(36) + i * rh, card.Width - Px(12), rh - Px(2));
            if (r.Contains(mouse)) using (SolidBrush b = new SolidBrush(P.Card)) Util.FillRound(g, b, r, Px(8));
            TextRenderer.DrawText(g, h.Name, w.FontB, new Rectangle(r.X + Px(8), r.Y + Px(3), r.Width - Px(16), Px(22)), P.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, h.Detail, w.FontS, new Rectangle(r.X + Px(8), r.Y + Px(24), r.Width - Px(16), Px(18)), P.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            MapOnline.Hit hh = h;
            chits.Add(new KeyValuePair<Rectangle, Action>(r, delegate { w.Go(hh); }));
        }
    }

    void PaintCard(Graphics g, Pal P)
    {
        string title, sub = "";
        LL at;
        MapOnline.Place pl = w.selPlace;
        if (pl != null) { title = pl.Title; sub = pl.Desc; at = pl.At; }
        else if (w.selPoint) { title = L.T("Точка на карті"); at = w.selAt; }
        else { title = w.mark.Name; sub = w.mark.Detail; at = w.mark.At; }
        string coord = MapMath.FmtCoord(at.Lat, at.Lon);
        if (w.HasHome) coord += "  ·  " + L.F("від дому {0}", MapMath.FmtDist(MapMath.Dist(w.C.Lat, w.C.Lon, at.Lat, at.Lon)));
        int tw = Math.Min(Px(340), Width - Px(70)) - Px(24);
        int subH = sub.Length > 0 ? Math.Min(Px(54), TextRenderer.MeasureText(sub, w.FontS, new Size(tw, 0), TextFormatFlags.WordBreak).Height + Px(2)) : 0;
        Rectangle card = CardBox(g, P, Px(40) + subH + Px(24) + Px(44));
        int y = card.Y + Px(8);
        TextRenderer.DrawText(g, title, w.FontB, new Rectangle(card.X + Px(12), y, tw - Px(28), Px(26)), P.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        CloseX(g, P, card, w.CloseCard);
        y += Px(30);
        if (subH > 0)
        {
            TextRenderer.DrawText(g, sub, w.FontS, new Rectangle(card.X + Px(12), y, tw, subH), P.Sub, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            y += subH;
        }
        TextRenderer.DrawText(g, coord, w.FontS, new Rectangle(card.X + Px(12), y, tw, Px(20)), P.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        y += Px(26);
        int bx = card.X + Px(12), bh = Px(32);
        LL target = at;
        if (pl != null)
        {
            string url = pl.Url;
            int bw0 = TextRenderer.MeasureText(L.T("Вікіпедія"), w.FontN).Width + Px(24);
            CardBtn(g, P, new Rectangle(bx, y, bw0, bh), L.T("Вікіпедія"), delegate { NoteForm.OpenLink(url); }, false);
            bx += bw0 + Px(6);
        }
        string add = w.ruler && w.pts.Count > 0 ? L.T("Додати точку") : (w.HasHome ? L.T("Від дому сюди") : L.T("Виміряти звідси"));
        int bw = TextRenderer.MeasureText(add, w.FontB).Width + Px(24);
        CardBtn(g, P, new Rectangle(bx, y, bw, bh), add, delegate
        {
            if (w.ruler && w.pts.Count > 0) w.AddPoint(target);
            else
            {
                w.pts.Clear();
                w.ruler = true;
                if (w.HasHome) w.AddPoint(w.Home);
                w.AddPoint(target);
            }
            w.CloseCard();
        }, true);
        bx += bw + Px(6);
        string cp = L.T("Копіювати");
        int bw2 = TextRenderer.MeasureText(cp, w.FontN).Width + Px(24);
        if (bx + bw2 <= card.Right - Px(10))
            CardBtn(g, P, new Rectangle(bx, y, bw2, bh), cp, delegate { try { Clipboard.SetText(MapMath.FmtCoord(target.Lat, target.Lon)); } catch (Exception skipEx) { SbLog.Skip(skipEx); } }, false);
    }

    // стан угорі посередині: що вантажиться, чому не видно відомих місць
    void PaintNote(Graphics g, Pal P)
    {
        string t = "";
        bool warn = false;
        if (w.routeBusy) t = L.T("Будую маршрут…");
        else if (w.placesBusy) t = L.T("Завантажую відомі місця…");
        else if (w.placesErr.Length > 0 && w.C.MapPlaces) { t = w.placesErr; warn = true; }
        else if (w.C.MapPlaces && zoom < PlacesZoom) t = L.T("Наблизьте карту, щоб побачити відомі місця");
        else if (w.Sat && w.Src == MapTiles.Sentinel && zoom > MapTiles.Sentinel.MaxZ + 1) t = L.T("Супутник Sentinel-2 - близько 10 м на піксель; детальніше - з ключем ArcGIS (кнопка з ключем угорі)");
        if (t.Length == 0) return;
        Font f = w.FontN;
        Size ts = TextRenderer.MeasureText(t, f);
        int tw = Math.Min(ts.Width + Px(24), Width - Px(420));
        if (tw < Px(120)) return;
        Rectangle r = new Rectangle((Width - tw) / 2, Px(10), tw, ts.Height + Px(10));
        using (SolidBrush b = new SolidBrush(Color.FromArgb(235, P.Bg.R, P.Bg.G, P.Bg.B))) Util.FillRound(g, b, r, r.Height / 2);
        TextRenderer.DrawText(g, t, f, r, warn ? P.Warn : P.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    // ---------- миша ----------
    int ChitAt(Point p)
    {
        for (int i = chits.Count - 1; i >= 0; i--) if (chits[i].Key.Contains(p)) return i;
        return -1;
    }

    // перешкоди для «відомого місця» під курсором: найближче в межах кількох пікселів
    MapOnline.Place PlaceAt(Point p)
    {
        if (!w.C.MapPlaces || zoom < PlacesZoom) return null;
        MapOnline.Place best = null;
        double bd = Px(10) * Px(10);
        foreach (MapOnline.Place pl in w.places)
        {
            PointF s = Scr(pl.At);
            double d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (d < bd) { bd = d; best = pl; }
        }
        return best;
    }

    bool MarkAt(Point p)
    {
        if (w.mark == null) return false;
        PointF s = Scr(w.mark.At);
        return p.X > s.X - Px(10) && p.X < s.X + Px(10) && p.Y > s.Y - Px(32) && p.Y < s.Y + Px(2);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        downAt = last = e.Location;
        moved = false;
        chitDown = ChitAt(e.Location);
        if (e.Button == MouseButtons.Left) drag = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point old = mouse;
        mouse = e.Location;
        HasMouse = true;
        MouseAt = LLAt(e.Location);
        w.MouseMoved();
        if (drag && chitDown < 0)
        {
            if (Math.Abs(e.X - downAt.X) + Math.Abs(e.Y - downAt.Y) > 4) moved = true;
            if (moved)
            {
                cx -= e.X - last.X; cy -= e.Y - last.Y;
                Clamp();
                last = e.Location;
                Cursor = Cursors.SizeAll;
                Invalidate();
                return;
            }
        }
        // підсвітка кнопок і відомих місць під курсором
        MapOnline.Place hv = PlaceAt(e.Location);
        // перемальовуємо лише тоді, коли змінилося те, що під курсором (кнопка, картка, місце), а не на кожен рух
        int ci = ChitAt(e.Location), co = ChitAt(old);
        bool overChit = ci >= 0;
        if (hv != hover || ci != co) { hover = hv; Invalidate(); }
        Cursor = overChit || hv != null || MarkAt(e.Location) ? Cursors.Hand : (w.ruler ? Cursors.Cross : Cursors.Default);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        mouse = new Point(-1, -1);
        HasMouse = false;
        hover = null;
        w.MouseMoved();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool wasDrag = drag;
        drag = false;
        if (skipUp) { skipUp = false; return; }       // другий клік подвійного - уже наближення
        if (moved) { Cursor = w.ruler ? Cursors.Cross : Cursors.Default; moved = false; w.ViewChanged(); return; }
        int ch = ChitAt(e.Location);
        if (e.Button == MouseButtons.Left && wasDrag)
        {
            if (ch >= 0 && ch == chitDown) { chits[ch].Value(); Invalidate(); return; }
            if (chitDown >= 0) return;
            MapOnline.Place pl = PlaceAt(e.Location);
            if (pl != null) { w.SelectPlace(pl); return; }
            if (MarkAt(e.Location)) { w.selPlace = null; w.selPoint = false; w.Redraw(); return; }
            if (w.ruler) { w.AddPoint(LLAt(e.Location)); return; }
            // поза лінійкою клік закриває відкриту картку, а вже наступний - показує точку
            if (w.selPlace != null || w.selPoint || w.hits != null) { w.selPlace = null; w.selPoint = false; w.ClearSearch(); return; }
            w.SelectPoint(LLAt(e.Location));
            return;
        }
        if (e.Button == MouseButtons.Right && ch < 0)
        {
            if (w.ruler && w.pts.Count > 0) { w.RemoveLast(); return; }
            w.ContextAt(e.Location, LLAt(e.Location));
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        // у режимі лінійки подвійний клік - це дві точки, а не наближення
        if (e.Button != MouseButtons.Left || w.ruler || ChitAt(e.Location) >= 0) return;
        w.selPoint = false;
        skipUp = true;
        ZoomAt(1, e.Location);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomAt(e.Delta > 0 ? 1 : -1, e.Location);
    }

    protected override bool IsInputKey(Keys k)
    {
        Keys c = k & Keys.KeyCode;
        return c == Keys.Left || c == Keys.Right || c == Keys.Up || c == Keys.Down || base.IsInputKey(k);
    }
}
