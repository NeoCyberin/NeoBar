using System;
using System.Drawing;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text;

// ======================================================================
//  Win32: P/Invoke та безпечні обгортки (жоден виклик не кидає виняток)
// ======================================================================
static class Win
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }


    [DllImport("shell32.dll")] public static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO fi, uint size, uint flags);
    [DllImport("shell32.dll")]
    public static extern IntPtr SHGetFileInfo(IntPtr pidl, uint attr, ref SHFILEINFO fi, uint size, uint flags);
    [DllImport("shell32.dll")]
    public static extern int SHGetSpecialFolderLocation(IntPtr owner, int csidl, out IntPtr pidl);
    [DllImport("shell32.dll")]
    public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLong")] public static extern int GetWindowLong32(IntPtr h, int idx);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] public static extern IntPtr GetWindowLongPtr64(IntPtr h, int idx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool SystemParametersInfo(uint action, uint param, StringBuilder buf, uint ini);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfo")]
    public static extern bool SystemParametersInfoSet(uint action, uint param, string buf, uint ini);
    [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    // ---------- спільні оголошення (раніше кожен модуль мав власну копію) ----------
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    // вікна й повідомлення
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint msg, uint action, IntPtr info);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool RedrawWindow(IntPtr h, IntPtr rc, IntPtr rgn, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pos, ref SIZE size, IntPtr src, ref POINT srcPos, int key, ref BLENDFUNCTION bl, int flags);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

    // GDI
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPels, biYPels, biClrUsed, biClrImportant;
    }
    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    // 32-бітна DIB «зверху вниз» (BGRA) - для вікон із попіксельною прозорістю
    public static IntPtr CreateDib32(int w, int h, out IntPtr bits)
    {
        BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
        bi.biSize = 40; bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32;
        return CreateDIBSection(IntPtr.Zero, ref bi, 0, out bits, IntPtr.Zero, 0);
    }
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateFontW(int h, int w, int esc, int ori, int weight, uint italic, uint underline, uint strike,
                                            uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);

    // процеси, бібліотеки, диски
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr LoadLibrary(string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] public static extern IntPtr GetProcAddress(IntPtr mod, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool GetVolumeInformation(string root, StringBuilder label, int lLen, out uint serial, out uint maxComp, out uint flags, StringBuilder fs, int fLen);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int ret, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr size, uint type, uint prot);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool VirtualFree(IntPtr a, UIntPtr size, uint type);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool WriteFile(SafeFileHandle h, IntPtr buf, int n, out int done, IntPtr ovl);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long np, int method);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool GetDiskFreeSpace(string root, out uint spc, out uint bps, out uint free, out uint total);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder sb, ref int size);
    [DllImport("ntdll.dll")] public static extern int NtQueryInformationProcess(IntPtr h, int cls, IntPtr buf, int len, out int ret);
    [DllImport("ntdll.dll")] public static extern int NtQueryInformationProcess(IntPtr h, int cls, out int val, int len, out int ret);
    [DllImport("advapi32.dll", SetLastError = true)] public static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr tok);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr OpenSCManager(string machine, string db, uint access);
    [DllImport("advapi32.dll")] public static extern bool CloseServiceHandle(IntPtr h);
    [DllImport("iphlpapi.dll", SetLastError = true)] public static extern int GetExtendedTcpTable(IntPtr tbl, ref int size, bool sort, int af, int cls, int reserved);
    [DllImport("iphlpapi.dll", SetLastError = true)] public static extern int GetExtendedUdpTable(IntPtr tbl, ref int size, bool sort, int af, int cls, int reserved);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] public static extern int SHLoadIndirectString(string src, StringBuilder buf, int size, IntPtr reserved);

    // вікна
    public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] public static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] public static extern int GetWindowLong(IntPtr h, int i);
}

static class Nat
{
    public static bool Is64 { get { return IntPtr.Size == 8; } }

    // увімкнути привілей у токені власного процесу (SeShutdownPrivilege для вимкнення й сну, SeIncreaseQuotaPrivilege
    // для запуску від імені користувача): у токені він є, але вимкнений
    [StructLayout(LayoutKind.Sequential)] struct LUID_ATTR { public long Luid; public int Attr; }
    [StructLayout(LayoutKind.Sequential)] struct TOKEN_PRIV { public int Count; public LUID_ATTR P; }
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string sys, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr tok, bool all, ref TOKEN_PRIV np, int len, IntPtr prev, IntPtr ret);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

    public static bool EnablePrivilege(string name)
    {
        IntPtr tok;
        if (!Win.OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out tok)) return false;      // ADJUST_PRIVILEGES | QUERY
        try
        {
            long luid;
            if (!LookupPrivilegeValue(null, name, out luid)) return false;
            TOKEN_PRIV tp = new TOKEN_PRIV();
            tp.Count = 1; tp.P.Luid = luid; tp.P.Attr = 2;          // SE_PRIVILEGE_ENABLED
            // успіх, лише якщо привілей справді призначено (інакше ERROR_NOT_ALL_ASSIGNED = 1300)
            return AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
        }
        finally { Win.CloseHandle(tok); }
    }

    // Стан «користувач зайнятий»: 2 = повноекранна програма/презентація, 3 = повноекранна D3D-гра, 4 = режим презентації
    // на передньому плані - власне вікно NeoBar (піпетка на весь екран тощо)
    public static bool ForegroundIsOwn()
    {
        try
        {
            uint pid;
            IntPtr h = Win.GetForegroundWindow();
            return h != IntPtr.Zero && Win.GetWindowThreadProcessId(h, out pid) != 0 && pid == SelfPid;
        }
        catch { return false; }
    }

    public static bool FullscreenBusy()
    {
        try
        {
            int st;
            if (Win.SHQueryUserNotificationState(out st) != 0) return false;
            return st == 2 || st == 3 || st == 4;
        }
        catch { return false; }
    }

    // Системні накладки, що на мить займають весь екран (знімок екрана - Print Screen, пошук, меню «Пуск»): це не гра й не повноекранна програма
    static readonly string[] OverlayExe = { "screenclippinghost.exe", "snippingtool.exe", "screensketch.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe", "searchhost.exe", "searchapp.exe", "textinputhost.exe" };

    public static bool IsTransientOverlay(IntPtr h)
    {
        try
        {
            int pid;
            Win.GetWindowThreadProcessId(h, out pid);
            if (pid <= 0) return false;
            string exe = Games.ExeOf(pid);
            if (string.IsNullOrEmpty(exe)) return false;
            string n = System.IO.Path.GetFileName(exe).ToLowerInvariant();
            return Array.IndexOf(OverlayExe, n) >= 0;
        }
        catch { return false; }
    }

    // Чи на передньому плані вікно, що займає весь монітор (або розгорнуте)
    static readonly uint SelfPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

    public static bool ForegroundCovers(bool onlyFullscreen, IntPtr ignore)
    {
        try
        {
            IntPtr h = Win.GetForegroundWindow();
            if (h == IntPtr.Zero || h == ignore || !Win.IsWindowVisible(h)) return false;
            // власні вікна NeoBar (піпетка на весь екран тощо) - не гра й не повноекранна програма
            uint pid;
            if (Win.GetWindowThreadProcessId(h, out pid) != 0 && pid == SelfPid) return false;
            StringBuilder cls = new StringBuilder(64);
            Win.GetClassName(h, cls, 64);
            string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;
            Win.RECT r;
            if (!Win.GetWindowRect(h, out r)) return false;
            System.Windows.Forms.Screen sc = System.Windows.Forms.Screen.FromHandle(h);
            Rectangle b = sc.Bounds;
            bool full = r.left <= b.Left && r.top <= b.Top && r.right >= b.Right && r.bottom >= b.Bottom;
            bool covers = full || (!onlyFullscreen && Win.IsZoomed(h));
            return covers && !IsTransientOverlay(h);
        }
        catch { return false; }
    }

    // Чи робочий стіл повністю схований: на КОЖНОМУ з моніторів, де видно шпалери, є розгорнуте чи повноекранне вікно.
    // Не лише вікно з фокусом: розгорнуте вікно на одному моніторі не ховає шпалери на іншому. Прозорі накладки
    // (оверлеї відеокарти, Discord, Steam), службові й приховані (cloaked) вікна стіл не закривають.
    public static bool DesktopHidden(bool allMonitors)
    {
        try
        {
            System.Windows.Forms.Screen[] scr = allMonitors ? System.Windows.Forms.Screen.AllScreens : new[] { System.Windows.Forms.Screen.PrimaryScreen };
            bool[] hid = new bool[scr.Length];
            int left = scr.Length;
            Win.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                if (!Win.IsWindowVisible(h) || Win.IsIconic(h)) return true;
                int ex = GetStyle(h, -20);
                if ((ex & 0x20) != 0 || (ex & 0x80) != 0 || (ex & 0x08000000) != 0) return true;       // прозоре для миші, службове, без активації
                bool zoom = Win.IsZoomed(h);
                Win.RECT r;
                if (!Win.GetWindowRect(h, out r)) return true;
                for (int i = 0; i < scr.Length; i++)
                {
                    if (hid[i]) continue;
                    Rectangle b = scr[i].Bounds;
                    bool full = r.left <= b.Left && r.top <= b.Top && r.right >= b.Right && r.bottom >= b.Bottom;
                    // розгорнуте вікно лежить на цьому моніторі (його центр) і займає робочу область
                    bool max = zoom && b.Contains((r.left + r.right) / 2, (r.top + r.bottom) / 2);
                    if (!full && !max) continue;
                    uint pid;
                    if (Win.GetWindowThreadProcessId(h, out pid) != 0 && pid == SelfPid) break;
                    StringBuilder cls = new StringBuilder(64);
                    Win.GetClassName(h, cls, 64);
                    string c = cls.ToString();
                    if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") break;
                    int cloaked;
                    if (Win.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) break;       // DWMWA_CLOAKED: вікно є, але його не видно
                    if (IsTransientOverlay(h)) break;
                    hid[i] = true; left--;
                }
                return left > 0;
            }, IntPtr.Zero);
            return left == 0;
        }
        catch { return false; }
    }

    public static int GetStyle(IntPtr h, int idx)
    {
        try
        {
            return Is64 ? (int)Win.GetWindowLongPtr64(h, idx).ToInt64() : Win.GetWindowLong32(h, idx);
        }
        catch { return 0; }
    }

    // ---------- системний монітор ----------

    static long pIdle, pKern, pUser;
    static bool havePrev;

    // навантаження ЦП, % (0-100); -1, якщо невідомо
    public static int CpuLoad()
    {
        try
        {
            long i, k, u;
            if (!Win.GetSystemTimes(out i, out k, out u)) return -1;
            int res = -1;
            if (havePrev)
            {
                long di = i - pIdle, dk = k - pKern, du = u - pUser;
                long tot = dk + du; // kernel вже містить idle
                if (tot > 0) res = (int)Math.Max(0, Math.Min(100, (tot - di) * 100 / tot));
            }
            pIdle = i; pKern = k; pUser = u; havePrev = true;
            return res;
        }
        catch { return -1; }
    }

    public static int RamLoad(out long totalMb, out long freeMb)
    {
        totalMb = freeMb = 0;
        try
        {
            Win.MEMORYSTATUSEX m = new Win.MEMORYSTATUSEX();
            m.dwLength = (uint)Marshal.SizeOf(typeof(Win.MEMORYSTATUSEX));
            if (!Win.GlobalMemoryStatusEx(ref m)) return -1;
            totalMb = (long)(m.ullTotalPhys / (1024 * 1024));
            freeMb = (long)(m.ullAvailPhys / (1024 * 1024));
            return (int)m.dwMemoryLoad;
        }
        catch { return -1; }
    }
}
