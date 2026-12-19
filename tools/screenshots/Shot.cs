// Win32 helpers for capture.ps1 (compiled by Add-Type in Windows PowerShell 5.1, so C# 5 only).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class Shot
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DRIVER_INFO_3
    {
        public uint cVersion;
        public string pName, pEnvironment, pDriverPath, pDataFile, pConfigFile, pHelpFile, pDependentFiles, pMonitorName, pDefaultDataType;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMenuString(IntPtr menu, uint item, StringBuilder text, int max, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMenuItemRect(IntPtr hwnd, IntPtr menu, uint item, out RECT rect);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool AddPrinterDriverEx(string server, uint level, ref DRIVER_INFO_3 info, uint flags);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetPrinterDriverDirectory(string server, string environment, uint level, StringBuilder directory, int size, out int needed);

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT rect, int size);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr hwnd, int x, int y, int width, int height, bool repaint);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool doAttach);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, StringBuilder lParam);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE devMode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettings(ref DEVMODE devMode, int flags);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

    public static void Init()
    {
        try { SetProcessDPIAware(); } catch (Exception) { }
    }

    // ------------------------------------------------------------------ screen

    public static Size ScreenSize()
    {
        return new Size(GetSystemMetrics(0), GetSystemMetrics(1));
    }

    public static string DisplayModes()
    {
        var seen = new List<string>();
        var mode = NewDevMode();
        for (int i = 0; EnumDisplaySettings(null, i, ref mode) && i < 2000; i++)
        {
            string text = mode.dmPelsWidth + "x" + mode.dmPelsHeight;
            if (!seen.Contains(text))
                seen.Add(text);
        }

        return string.Join(", ", seen.ToArray());
    }

    /// <summary>Returns the DISP_CHANGE_* code (0 = changed).</summary>
    public static int SetResolution(int width, int height)
    {
        var mode = NewDevMode();
        if (!EnumDisplaySettings(null, -1, ref mode))
            return -100;
        mode.dmPelsWidth = width;
        mode.dmPelsHeight = height;
        mode.dmFields = 0x80000 | 0x100000; // DM_PELSWIDTH | DM_PELSHEIGHT
        return ChangeDisplaySettings(ref mode, 0);
    }

    private static DEVMODE NewDevMode()
    {
        var mode = new DEVMODE();
        mode.dmDeviceName = string.Empty;
        mode.dmFormName = string.Empty;
        mode.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        return mode;
    }

    // ------------------------------------------------------------------ windows

    public static Rectangle Bounds(IntPtr hwnd)
    {
        RECT r;
        // DWMWA_EXTENDED_FRAME_BOUNDS: the visible frame, without the invisible resize borders.
        if (DwmGetWindowAttribute(hwnd, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0)
            GetWindowRect(hwnd, out r);
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    public static string Text(IntPtr hwnd)
    {
        var sb = new StringBuilder(1024);
        SendMessage(hwnd, 0x000D, new IntPtr(sb.Capacity), sb); // WM_GETTEXT works across processes
        return sb.ToString();
    }

    public static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static bool Visible(IntPtr hwnd) { return IsWindowVisible(hwnd); }

    public static bool Enabled(IntPtr hwnd) { return IsWindowEnabled(hwnd); }

    public static IntPtr[] Children(IntPtr parent)
    {
        var list = new List<IntPtr>();
        EnumChildWindows(parent, delegate(IntPtr h, IntPtr l) { list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }

    public static IntPtr[] TopWindows(string className)
    {
        var list = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (IsWindowVisible(h) && (className == null || ClassOf(h) == className))
                list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }

    public static IntPtr[] WindowsOfProcess(int processId)
    {
        var list = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == (uint)processId && IsWindowVisible(h))
                list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }

    public static IntPtr FindChild(IntPtr parent, string text)
    {
        foreach (IntPtr h in Children(parent))
        {
            if (Text(h) == text)
                return h;
        }

        return IntPtr.Zero;
    }

    public static IntPtr FindChildByClass(IntPtr parent, string classPart)
    {
        foreach (IntPtr h in Children(parent))
        {
            if (ClassOf(h).IndexOf(classPart, StringComparison.OrdinalIgnoreCase) >= 0)
                return h;
        }

        return IntPtr.Zero;
    }

    public static string Describe(IntPtr parent)
    {
        var sb = new StringBuilder();
        foreach (IntPtr h in Children(parent))
        {
            Rectangle b = Bounds(h);
            sb.AppendLine(string.Format("  {0} [{1}] visible={2} {3}", ClassOf(h), Text(h).Replace("\r", " ").Replace("\n", " "), IsWindowVisible(h), b));
        }

        return sb.ToString();
    }

    public static void Activate(IntPtr hwnd)
    {
        ShowWindow(hwnd, 9); // SW_RESTORE
        IntPtr foreground = GetForegroundWindow();
        uint ignored;
        uint foregroundThread = foreground != IntPtr.Zero ? GetWindowThreadProcessId(foreground, out ignored) : 0;
        uint current = GetCurrentThreadId();
        bool attached = foregroundThread != 0 && foregroundThread != current && AttachThreadInput(current, foregroundThread, true);
        try
        {
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached)
                AttachThreadInput(current, foregroundThread, false);
        }

        if (GetForegroundWindow() != hwnd)
        {
            // Last resort: a synthetic Alt press unlocks SetForegroundWindow.
            keybd_event(0x12, 0, 0, UIntPtr.Zero);
            keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(hwnd);
        }
    }

    public static bool IsForeground(IntPtr hwnd) { return GetForegroundWindow() == hwnd; }

    public static IntPtr Foreground() { return GetForegroundWindow(); }

    public static void Move(IntPtr hwnd, int x, int y, int width, int height) { MoveWindow(hwnd, x, y, width, height, true); }

    public static void Click(IntPtr button)
    {
        PostMessage(button, 0x00F5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK
    }

    public static void Close(IntPtr hwnd)
    {
        PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
    }

    public static int ProgressPosition(IntPtr bar)
    {
        return SendMessage(bar, 0x0408, IntPtr.Zero, IntPtr.Zero).ToInt32(); // PBM_GETPOS
    }

    // ------------------------------------------------------------------ popup menus

    private static IntPtr MenuOf(IntPtr menuWindow)
    {
        return SendMessage(menuWindow, 0x01E1, IntPtr.Zero, IntPtr.Zero); // MN_GETHMENU
    }

    public static string MenuItems(IntPtr menuWindow)
    {
        IntPtr menu = MenuOf(menuWindow);
        var items = new List<string>();
        int count = menu != IntPtr.Zero ? GetMenuItemCount(menu) : 0;
        for (int i = 0; i < count; i++)
        {
            var sb = new StringBuilder(256);
            GetMenuString(menu, (uint)i, sb, sb.Capacity, 0x400); // MF_BYPOSITION
            items.Add(sb.ToString());
        }

        return string.Join(" | ", items.ToArray());
    }

    /// <summary>Screen rectangle of the item of an open popup menu (#32768 window) whose text contains <paramref name="text"/>.</summary>
    public static Rectangle MenuItemBounds(IntPtr menuWindow, string text)
    {
        IntPtr menu = MenuOf(menuWindow);
        int count = menu != IntPtr.Zero ? GetMenuItemCount(menu) : 0;
        for (int i = 0; i < count; i++)
        {
            var sb = new StringBuilder(256);
            GetMenuString(menu, (uint)i, sb, sb.Capacity, 0x400);
            RECT r;
            if (sb.ToString().Replace("&", string.Empty).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 &&
                GetMenuItemRect(IntPtr.Zero, menu, (uint)i, out r))
                return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }

        return Rectangle.Empty;
    }

    // ------------------------------------------------------------------ printer driver

    /// <summary>Where AddPrinterDriverEx takes the driver files from (spool\drivers\x64).</summary>
    public static string DriverDirectory()
    {
        var sb = new StringBuilder(520);
        int needed;
        GetPrinterDriverDirectory(null, null, 1, sb, sb.Capacity * 2, out needed);
        return sb.ToString();
    }

    /// <summary>Installs a (non-package) version 3 driver whose files are already in DriverDirectory(). Returns 0 or the Win32 error.</summary>
    public static int AddDriver(string name, string driver, string data, string config, string help, string[] dependent)
    {
        var info = new DRIVER_INFO_3();
        info.cVersion = 3;
        info.pName = name;
        info.pDriverPath = driver;
        info.pDataFile = data;
        info.pConfigFile = config;
        info.pHelpFile = string.IsNullOrEmpty(help) ? null : help;
        info.pDependentFiles = dependent != null && dependent.Length > 0 ? string.Join("\0", dependent) + "\0" : null;
        info.pDefaultDataType = "RAW";
        return AddPrinterDriverEx(null, 3, ref info, 0x8) ? 0 : Marshal.GetLastWin32Error(); // APD_COPY_NEW_FILES
    }

    // ------------------------------------------------------------------ input

    public static void Keys(byte modifier, byte key)
    {
        if (modifier != 0) keybd_event(modifier, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        Thread.Sleep(30);
        keybd_event(key, 0, 2, UIntPtr.Zero);
        if (modifier != 0) keybd_event(modifier, 0, 2, UIntPtr.Zero);
    }

    public static void MouseTo(int x, int y) { SetCursorPos(x, y); }

    /// <summary>Moves the mouse with real input events, so menus and buttons show their hover state.</summary>
    public static void Hover(int x, int y)
    {
        SetCursorPos(x - 2, y);
        Thread.Sleep(50);
        mouse_event(0x0001, 1, 0, 0, UIntPtr.Zero); // MOUSEEVENTF_MOVE
        Thread.Sleep(50);
        mouse_event(0x0001, 1, 0, 0, UIntPtr.Zero);
    }

    /// <summary>Shift + right click: Windows 11 opens the classic context menu directly.</summary>
    public static void ShiftRightClick(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(100);
        keybd_event(0x10, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(40);
        mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        keybd_event(0x10, 0, 2, UIntPtr.Zero);
    }

    /// <summary>Right click: on Windows 11 it opens the new context menu, the one before "Mostrar mais opções".</summary>
    public static void RightClick(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(100);
        mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(40);
        mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero);
    }

    public static void LeftClick(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(50);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(30);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }

    // ------------------------------------------------------------------ capture

    public static void CaptureScreen(Rectangle area, string path)
    {
        using (var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bitmap))
                g.CopyFromScreen(area.Location, Point.Empty, area.Size, CopyPixelOperation.SourceCopy);
            bitmap.Save(path, ImageFormat.Png);
        }
    }

    /// <summary>Asks the window to draw itself (works even when it is covered).</summary>
    public static bool CaptureWindow(IntPtr hwnd, string path)
    {
        RECT r;
        GetWindowRect(hwnd, out r);
        using (var bitmap = new Bitmap(Math.Max(1, r.Right - r.Left), Math.Max(1, r.Bottom - r.Top), PixelFormat.Format32bppArgb))
        {
            bool ok;
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                IntPtr hdc = g.GetHdc();
                try { ok = PrintWindow(hwnd, hdc, 2); } // PW_RENDERFULLCONTENT
                finally { g.ReleaseHdc(hdc); }
            }

            bitmap.Save(path, ImageFormat.Png);
            return ok;
        }
    }
}
