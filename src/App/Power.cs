using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// ----------------------------------------------------------------------
//  Живлення комп'ютера: сон, гібернація, блокування, вихід із сеансу, перезавантаження, вимкнення -
//  одразу або за таймером; вимкнення екрана, зміна користувача, перезавантаження в UEFI чи в розширений запуск.
//  Нічого не робиться примусово: програми з незбереженими даними Windows спершу попросить закрити.
// ----------------------------------------------------------------------
static class Power
{
    public enum Act { Sleep, Hibernate, Lock, SignOut, Restart, Shutdown, ScreenOff, SwitchUser, Firmware, Recovery }

    [DllImport("user32.dll", SetLastError = true)] static extern bool ExitWindowsEx(uint flags, uint reason);
    [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
    [DllImport("powrprof.dll", SetLastError = true)] static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);
    [DllImport("powrprof.dll")] static extern bool IsPwrHibernateAllowed();
    [DllImport("powrprof.dll")] static extern bool IsPwrSuspendAllowed();
    [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSDisconnectSession(IntPtr server, int session, bool wait);
    [DllImport("kernel32.dll")] static extern bool GetFirmwareType(out int type);

    const uint EWX_LOGOFF = 0, EWX_SHUTDOWN = 0x1, EWX_REBOOT = 0x2, EWX_POWEROFF = 0x8, EWX_HYBRID_SHUTDOWN = 0x400000;
    const uint Reason = 0x80000000;         // SHTDN_REASON_FLAG_PLANNED | MAJOR_OTHER | MINOR_OTHER

    public static string Name(Act a)
    {
        switch (a)
        {
            case Act.Sleep: return L.T("Сон");
            case Act.Hibernate: return L.T("Гібернація");
            case Act.Lock: return L.T("Заблокувати ПК");
            case Act.SignOut: return L.T("Вийти з сеансу");
            case Act.Restart: return L.T("Перезавантажити");
            case Act.Shutdown: return L.T("Завершити роботу");
            case Act.ScreenOff: return L.T("Вимкнути екран");
            case Act.SwitchUser: return L.T("Змінити користувача");
            case Act.Firmware: return L.T("Перезавантажити в UEFI (BIOS)");
            default: return L.T("Розширені параметри запуску");
        }
    }

    // для таймера: «Вимкнення о 23:40»
    public static string Noun(Act a)
    {
        switch (a)
        {
            case Act.Sleep: return L.T("Сон");
            case Act.Hibernate: return L.T("Гібернація");
            case Act.SignOut: return L.T("Вихід із сеансу");
            case Act.Restart: return L.T("Перезавантаження");
            default: return L.T("Вимкнення");
        }
    }

    // піктограма дії: з «#» - ProfileArt.Glyph, інакше Ico
    public static string Icon(Act a)
    {
        switch (a)
        {
            case Act.Sleep: return "#moon";
            case Act.Hibernate: return "#snow";
            case Act.Lock: return "lock";
            case Act.SignOut: return "#signout";
            case Act.Restart: return "reset";
            case Act.Shutdown: return "#power";
            case Act.ScreenOff: return "#screen";
            case Act.SwitchUser: return "#switch";
            case Act.Firmware: return "chip";
            default: return "wrench";
        }
    }

    public static void DrawIcon(Graphics g, Act a, RectangleF r, Color c)
    {
        string k = Icon(a);
        if (k.StartsWith("#")) ProfileArt.Glyph(g, k.Substring(1), r, c);
        else Ico.Draw(g, k, r, c);
    }

    // дії, після яких усе закривається: варто перепитати
    public static bool Drastic(Act a) { return a == Act.SignOut || a == Act.Restart || a == Act.Shutdown || a == Act.Firmware || a == Act.Recovery; }

    // ---------- що доступне (кешується на хвилину: гібернацію можуть увімкнути й вимкнути через powercfg) ----------
    static DateTime capsAt = DateTime.MinValue;
    static bool canHib, canSleep = true, uefi;

    static void Caps()
    {
        if ((DateTime.UtcNow - capsAt).TotalSeconds < 60) return;
        capsAt = DateTime.UtcNow;
        try { canHib = IsPwrHibernateAllowed(); } catch (Exception skipEx) { SbLog.Skip(skipEx); canHib = false; }
        try { canSleep = IsPwrSuspendAllowed(); } catch (Exception skipEx) { SbLog.Skip(skipEx); canSleep = true; }
        try { int t; uefi = GetFirmwareType(out t) && t == 2; } catch (Exception skipEx) { SbLog.Skip(skipEx); uefi = false; }
    }

    public static bool Can(Act a)
    {
        Caps();
        if (a == Act.Hibernate) return canHib;
        if (a == Act.Firmware) return uefi;
        return true;
    }

    // чому недоступно (підказка на вимкненій кнопці)
    public static string Why(Act a)
    {
        if (a == Act.Hibernate) return L.T("Гібернацію вимкнено в Windows. Увімкнути: powercfg /hibernate on (від імені адміністратора).");
        if (a == Act.Firmware) return L.T("Комп'ютер запущено не в режимі UEFI - вхід у налаштування прошивки звідси недоступний.");
        return "";
    }

    // ---------- виконання ----------

    // "" - гаразд, інакше текст помилки
    public static string Run(Act a)
    {
        SbLog.W(SbLog.Panel, "живлення: " + a);
        try
        {
            switch (a)
            {
                case Act.Lock: return LockWorkStation() ? "" : Err();
                case Act.ScreenOff: ScreenOff(); return "";
                case Act.SwitchUser:
                    // від'єднати сеанс: екран входу з вибором іншого користувача, програми лишаються відкритими
                    if (WTSDisconnectSession(IntPtr.Zero, -1, false)) return "";
                    return LockWorkStation() ? "" : Err();
                case Act.Sleep:
                case Act.Hibernate:
                {
                    bool hib = a == Act.Hibernate;
                    Caps();
                    // сучасний режим очікування (S0): класичного сну немає - Windows засинає, коли гасне екран
                    if (!hib && !canSleep) { ScreenOff(); return ""; }
                    Nat.EnablePrivilege("SeShutdownPrivilege");
                    // виклик повертається лише після пробудження - не тримаємо потік інтерфейсу
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try { if (!SetSuspendState(hib, false, false)) SbLog.W(SbLog.Panel, "живлення: SetSuspendState - помилка " + Marshal.GetLastWin32Error()); }
                        catch (Exception ex) { Util.ErrorLog(ex); }
                    });
                    return "";
                }
                case Act.SignOut:
                    SaveFirst();
                    return ExitWindowsEx(EWX_LOGOFF, Reason) ? "" : Err();
                case Act.Restart:
                    SaveFirst();
                    Nat.EnablePrivilege("SeShutdownPrivilege");
                    return ExitWindowsEx(EWX_REBOOT, Reason) ? "" : Err();
                case Act.Shutdown:
                {
                    SaveFirst();
                    Nat.EnablePrivilege("SeShutdownPrivilege");
                    // як «Завершити роботу» в меню «Пуск»: зі швидким запуском - гібридне вимкнення, якщо його ввімкнено
                    if (FastStartup() && ExitWindowsEx(EWX_SHUTDOWN | EWX_POWEROFF | EWX_HYBRID_SHUTDOWN, Reason)) return "";
                    return ExitWindowsEx(EWX_SHUTDOWN | EWX_POWEROFF, Reason) ? "" : Err();
                }
                case Act.Firmware:
                    SaveFirst();
                    return ShutdownExe("/r /fw /t 0");
                default:
                    SaveFirst();
                    return ShutdownExe("/r /o /t 0");
            }
        }
        catch (Exception ex) { Util.ErrorLog(ex); return ex.Message; }
    }

    // виконати й показати помилку, якщо щось не так
    public static void Do(Act a)
    {
        string err = Run(a);
        if (err.Length == 0) return;
        NeoBar b = ClockData.Bar;
        if (b != null && !b.IsDisposed) ToastForm.Show(b, Name(a), L.T("Не вдалося: ") + err, "power", false, null);
    }

    static string Err() { return new Win32Exception(Marshal.GetLastWin32Error()).Message; }

    static void SaveFirst()
    {
        NeoBar b = ClockData.Bar;
        if (b != null && !b.IsDisposed) b.SaveState();
    }

    static bool FastStartup()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power"))
            {
                object v = k != null ? k.GetValue("HiberbootEnabled") : null;
                return v is int && (int)v == 1;
            }
        }
        catch (Exception skipEx) { SbLog.Skip(skipEx); return false; }
    }

    // перезавантаження в прошивку чи розширений запуск - лише через shutdown.exe; потрібні права адміністратора
    static string ShutdownExe(string args)
    {
        try
        {
            ProcessStartInfo si = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), args);
            si.UseShellExecute = true;
            si.WindowStyle = ProcessWindowStyle.Hidden;
            if (!Elevated.IsAdmin) si.Verb = "runas";
            using (Process p = Process.Start(si))
            {
                if (p != null && p.WaitForExit(5000) && p.ExitCode != 0) return "shutdown.exe: " + new Win32Exception(p.ExitCode).Message;
            }
            return "";
        }
        catch (Win32Exception ex) { return ex.NativeErrorCode == 1223 ? L.T("скасовано") : ex.Message; }
    }

    // погасити монітори; з невеликою паузою, щоб рух миші після кліку одразу їх не розбудив
    static void ScreenOff()
    {
        NeoBar b = ClockData.Bar;
        if (b == null || b.IsDisposed) return;
        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
        t.Interval = 600;
        t.Tick += delegate
        {
            t.Stop(); t.Dispose();
            try { if (!b.IsDisposed) Win.PostMessage(b.Handle, 0x0112, new IntPtr(0xF170), new IntPtr(2)); }   // WM_SYSCOMMAND, SC_MONITORPOWER, вимкнено
            catch (Exception skipEx) { SbLog.Skip(skipEx); }
        };
        t.Start();
    }

    // ---------- таймер (працює, поки відкрито NeoBar) ----------
    public static Act TimerAct = Act.Shutdown;      // що зробить таймер (і що вибрано у вікні, поки таймера немає)
    public static DateTime Due = DateTime.MinValue;  // UTC; MinValue - таймера немає
    public static bool Pending { get { return Due != DateTime.MinValue; } }
    public static TimeSpan Left { get { return Pending ? Due - DateTime.UtcNow : TimeSpan.Zero; } }
    public static event Action Changed;
    static System.Windows.Forms.Timer tm;
    static bool warned;

    public static void Schedule(Act a, TimeSpan after)
    {
        if (after.TotalSeconds < 1) after = TimeSpan.FromSeconds(1);
        TimerAct = a;
        Due = DateTime.UtcNow + after;
        warned = after.TotalSeconds <= 90;          // короткий таймер - без окремого попередження
        SbLog.W(SbLog.Panel, "таймер живлення: " + a + " о " + Due.ToLocalTime().ToString("HH:mm:ss"));
        Arm();
        Notify();
    }

    public static void Extend(TimeSpan add)
    {
        if (!Pending) return;
        Due += add;
        if (Left.TotalSeconds > 90) warned = false;
        Arm();
        Notify();
    }

    public static void Cancel()
    {
        if (!Pending) return;
        Due = DateTime.MinValue;
        if (tm != null) tm.Stop();
        SbLog.W(SbLog.Panel, "таймер живлення скасовано");
        Notify();
    }

    static void Notify() { Action a = Changed; if (a != null) try { a(); } catch (Exception skipEx) { SbLog.Skip(skipEx); } }

    // один таймер, що прокидається до наступної події (попередження чи сама дія), але не рідше ніж раз на 30 с -
    // так годинник не «відстає» після сну комп'ютера
    static void Arm()
    {
        if (tm == null) { tm = new System.Windows.Forms.Timer(); tm.Tick += OnTick; }
        tm.Stop();
        if (!Pending) return;
        double left = Left.TotalMilliseconds, next = left;
        if (!warned && left > 60000) next = left - 60000;
        tm.Interval = (int)Math.Max(200, Math.Min(30000, next));
        tm.Start();
    }

    static void OnTick(object s, EventArgs e)
    {
        tm.Stop();
        if (!Pending) return;
        double left = Left.TotalSeconds;
        NeoBar b = ClockData.Bar;
        if (left < -120)
        {
            // час минув, поки комп'ютер спав: не вимикати його раптово одразу після пробудження
            Act was = TimerAct;
            Cancel();
            if (b != null && !b.IsDisposed) ToastForm.Show(b, L.T("Таймер живлення скасовано"), L.F("Час «{0}» минув, поки комп'ютер спав.", Noun(was)), "power", false, null);
            return;
        }
        if (left <= 0.5)
        {
            Act a = TimerAct;
            Due = DateTime.MinValue;
            Notify();
            Do(a);
            return;
        }
        if (!warned && left <= 61)
        {
            warned = true;
            if (b != null && !b.IsDisposed)
                ToastForm.ShowClick(b, L.F("{0} за хвилину", Noun(TimerAct)), L.T("Клацніть тут, щоб скасувати"), "power", delegate { Cancel(); });
        }
        Arm();
    }

    // «29:41» або «1:05:12»
    public static string Fmt(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        int h = (int)t.TotalHours;
        return h > 0 ? h + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : t.Minutes + ":" + t.Seconds.ToString("00");
    }

    // «Вимкнення о 23:40 · ще 29:41»
    public static string Status()
    {
        if (!Pending) return "";
        return L.F("{0} о {1} · ще {2}", Noun(TimerAct), Due.ToLocalTime().ToString("HH:mm"), Fmt(Left));
    }
}

// ----------------------------------------------------------------------
//  Вікно «Живлення»: таймер (що зробити й коли) та рідші дії
// ----------------------------------------------------------------------
sealed class PowerWindow : SbWindow
{
    static PowerWindow open;
    readonly TextBox tbAt;
    string err = "";
    readonly Action onChange;

    static readonly Power.Act[] TimerActs = { Power.Act.Shutdown, Power.Act.Restart, Power.Act.Sleep, Power.Act.Hibernate, Power.Act.SignOut };
    static readonly int[] Mins = { 5, 15, 30, 45, 60, 90, 120, 180 };
    static readonly Power.Act[] More = { Power.Act.ScreenOff, Power.Act.SwitchUser, Power.Act.Firmware, Power.Act.Recovery };

    // одне вікно: повторне відкриття лише показує його
    public static void Open(NeoBar bar, Point at)
    {
        if (open != null && !open.IsDisposed) { open.Activate(); return; }
        open = new PowerWindow(bar);
        open.FormClosed += delegate { open = null; };
        Rectangle wa = Screen.FromPoint(at).WorkingArea;
        open.Location = new Point(Math.Max(wa.Left + 6, Math.Min(wa.Right - open.Width - 6, at.X)), Math.Max(wa.Top + 6, Math.Min(wa.Bottom - open.Height - 6, at.Y)));
        open.Show();
        open.Activate();
    }

    PowerWindow(NeoBar bar) : base(bar, L.T("Живлення"), 430, 600)
    {
        Glyph = "";
        tbAt = MakeInput();
        tbAt.MaxLength = 5;
        tbAt.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; StartAt(); } };
        tbAt.TextChanged += delegate { if (err.Length > 0) { err = ""; Invalidate(); } };
        onChange = delegate { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(Invalidate)); } catch (Exception skipEx) { SbLog.Skip(skipEx); } };
        Power.Changed += onChange;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Power.Changed -= onChange;
        base.OnFormClosed(e);
    }

    protected override void OnTick() { if (Power.Pending) Invalidate(); }

    // «23:40» - найближчий такий час (сьогодні або завтра)
    void StartAt()
    {
        string s = tbAt.Text.Trim().Replace('.', ':');
        int c = s.IndexOf(':'), hh = -1, mm = -1;
        if (c <= 0 || !int.TryParse(s.Substring(0, c), out hh) || !int.TryParse(s.Substring(c + 1), out mm) || hh < 0 || hh > 23 || mm < 0 || mm > 59)
        {
            err = L.T("Вкажіть час як год:хв, наприклад 23:30");
            Invalidate();
            return;
        }
        DateTime now = DateTime.Now, at = now.Date.AddHours(hh).AddMinutes(mm);
        if (at <= now.AddSeconds(30)) at = at.AddDays(1);
        Power.Schedule(Power.TimerAct, at - now);
        tbAt.Text = "";
        Invalidate();
    }

    // рядок «таблеток», що переносяться на новий рядок; повертає низ останнього рядка
    int Flow(Graphics g, int x0, int y, int right, string[] texts, int sel, bool[] off, Action<int> click)
    {
        int x = x0, h = Px(30), gap = Px(6);
        for (int i = 0; i < texts.Length; i++)
        {
            int w = TextRenderer.MeasureText(texts[i], FB).Width + Px(22);
            if (x > x0 && x + w > right) { x = x0; y += h + gap; }
            Rectangle cr = new Rectangle(x, y, w, h);
            int k = i;
            if (off != null && off[i])
            {
                using (SolidBrush b = new SolidBrush(Util.Blend(P.Bg, P.Card, 0.5f))) Util.FillRound(g, b, cr, Math.Min(P.Rad, h / 2));
                TxtC(g, texts[i], F, cr, Util.Blend(P.Bg, P.Sub, 0.55f));
            }
            else Chip(g, cr, texts[i], i == sel, delegate { click(k); });
            x += w + gap;
        }
        return y + h;
    }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        int y = r.Y;
        TxtL(g, L.T("Таймер"), FB, new Rectangle(r.X, y, r.Width, Px(24)), P.Fg);
        y += Px(28);
        if (Power.Pending)
        {
            Rectangle cd = new Rectangle(r.X, y, r.Width, Px(150));
            Card(g, cd);
            Power.DrawIcon(g, Power.TimerAct, new RectangleF(cd.X + Px(16), cd.Y + Px(16), Px(24), Px(24)), P.Acc);
            TxtL(g, L.F("{0} о {1}", Power.Noun(Power.TimerAct), Power.Due.ToLocalTime().ToString("HH:mm")), FB, new Rectangle(cd.X + Px(48), cd.Y + Px(14), cd.Width - Px(60), Px(28)), P.Fg);
            TxtC(g, Power.Fmt(Power.Left), FHuge, new Rectangle(cd.X, cd.Y + Px(40), cd.Width, Px(56)), P.Fg);
            int bw = (cd.Width - Px(24) - Px(8) * 2) / 3, by = cd.Bottom - Px(44);
            Btn(g, new Rectangle(cd.X + Px(12), by, bw, Px(32)), L.T("+15 хв"), delegate { Power.Extend(TimeSpan.FromMinutes(15)); }, 0, true);
            Btn(g, new Rectangle(cd.X + Px(12) + bw + Px(8), by, bw, Px(32)), L.T("Зараз"), delegate
            {
                Power.Act a = Power.TimerAct;
                if (Power.Drastic(a) && Ask(Power.Name(a), L.T("Виконати зараз, не чекаючи таймера?"), Power.Name(a), L.T("Скасувати")) != 0) return;
                Power.Cancel();
                Power.Do(a);
            }, 0, true);
            Rectangle cancel = new Rectangle(cd.X + Px(12) + (bw + Px(8)) * 2, by, bw, Px(32));
            Btn(g, cancel, L.T("Скасувати таймер"), delegate { Power.Cancel(); }, 1, true);
            y = cd.Bottom + Px(16);
        }
        else
        {
            TxtL(g, L.T("Що зробити"), FS, new Rectangle(r.X, y, r.Width, Px(18)), P.Sub);
            y += Px(20);
            string[] an = new string[TimerActs.Length];
            bool[] off = new bool[TimerActs.Length];
            int sel = -1;
            for (int i = 0; i < TimerActs.Length; i++)
            {
                an[i] = Power.Name(TimerActs[i]);
                off[i] = !Power.Can(TimerActs[i]);
                if (TimerActs[i] == Power.TimerAct) sel = i;
            }
            y = Flow(g, r.X, y, r.Right, an, sel, off, delegate (int i) { Power.TimerAct = TimerActs[i]; Invalidate(); }) + Px(12);
            TxtL(g, L.T("Через"), FS, new Rectangle(r.X, y, r.Width, Px(18)), P.Sub);
            y += Px(20);
            string[] mn = new string[Mins.Length];
            for (int i = 0; i < Mins.Length; i++)
                mn[i] = Mins[i] < 60 ? L.F("{0} хв", Mins[i]) : (Mins[i] % 60 == 0 ? L.F("{0} год", Mins[i] / 60) : L.F("{0} год {1} хв", Mins[i] / 60, Mins[i] % 60));
            y = Flow(g, r.X, y, r.Right, mn, -1, null, delegate (int i) { Power.Schedule(Power.TimerAct, TimeSpan.FromMinutes(Mins[i])); }) + Px(12);
            TxtL(g, L.T("Або о котрій (год:хв)"), FS, new Rectangle(r.X, y, r.Width, Px(18)), P.Sub);
            y += Px(20);
            int bw = Px(120);
            PlaceInput(g, tbAt, new Rectangle(r.X, y, r.Width - bw - Px(8), Px(32)));
            Btn(g, new Rectangle(r.Right - bw, y, bw, Px(32)), L.T("Запустити"), StartAt, 1, true);
            y += Px(36);
            if (err.Length > 0) { TxtL(g, err, FS, new Rectangle(r.X, y, r.Width, Px(18)), P.Bad); y += Px(20); }
            y += Px(10);
        }
        tbAt.Visible = !Power.Pending;

        using (Pen lp = new Pen(P.Line, 1f)) g.DrawLine(lp, r.X, y, r.Right, y);
        y += Px(10);
        TxtL(g, L.T("Інше"), FB, new Rectangle(r.X, y, r.Width, Px(24)), P.Fg);
        y += Px(28);
        int rh = Px(40);
        foreach (Power.Act a0 in More)
        {
            Power.Act a = a0;
            Rectangle rr = new Rectangle(r.X, y, r.Width, rh);
            bool can = Power.Can(a), h = can && Over(rr);
            if (h) using (SolidBrush b = new SolidBrush(P.Card)) Util.FillRound(g, b, rr, Math.Min(P.Rad, rh / 2));
            Color c = !can ? Util.Blend(P.Bg, P.Sub, 0.5f) : (h ? P.Fg : Util.Blend(P.Sub, P.Fg, 0.4f));
            Power.DrawIcon(g, a, new RectangleF(rr.X + Px(12), rr.Y + (rh - Px(18)) / 2f, Px(18), Px(18)), c);
            TxtL(g, Power.Name(a), F, new Rectangle(rr.X + Px(42), rr.Y, rr.Width - Px(48), rh), can ? P.Fg : c);
            if (can)
                Hot(rr, delegate
                {
                    if (Power.Drastic(a) && Ask(Power.Name(a), a == Power.Act.Firmware
                            ? L.T("Комп'ютер перезавантажиться одразу в налаштування прошивки (UEFI). Незбережені дані в програмах Windows спершу попросить зберегти.")
                            : L.T("Комп'ютер перезавантажиться в меню розширеного запуску Windows (відновлення, безпечний режим). Незбережені дані в програмах Windows спершу попросить зберегти."),
                            L.T("Перезавантажити"), L.T("Скасувати")) != 0) return;
                    Power.Do(a);
                });
            else Tip(rr, Power.Why(a));
            y += rh + Px(2);
        }
        y += Px(8);
        string note = L.T("Таймер працює, поки відкрито NeoBar. Нічого не закривається примусово: програми з незбереженими даними Windows спершу попросить закрити.");
        int nh = TextRenderer.MeasureText(note, FS, new Size(r.Width, 0), TextFormatFlags.WordBreak).Height;
        TxtW(g, note, FS, new Rectangle(r.X, y, r.Width, nh + Px(4)), P.Sub);
        y += nh + Px(4);
        FitTo(r, y, Px(300));
    }
}
