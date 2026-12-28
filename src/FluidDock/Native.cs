using System.Runtime.InteropServices;
using System.Text;

// Windows functions come from Windows itself, never from a file someone placed beside the exe.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace FluidDock;

[StructLayout(LayoutKind.Sequential)]
public struct Box
{
    public int Left, Top, Right, Bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public readonly bool Touches(Box o) => Left < o.Right && o.Left < Right && Top < o.Bottom && o.Top < Bottom;
}

[StructLayout(LayoutKind.Sequential)]
public struct Spot { public int X, Y; }

internal static unsafe partial class Native
{
    // ---- Our own windows ----

    private const int ExStyle = -20, ToolWindow = 0x80, NoActivate = 0x08000000, AppWindow = 0x40000;
    public const int WmMouseActivate = 0x21, MaNoActivate = 3;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int how);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindowAsync(nint hwnd, int how);

    /// <summary>Out of Alt+Tab. A window that never takes the focus leaves the app in front as it is.</summary>
    public static void MakeTool(nint hwnd, bool neverActive) =>
        SetWindowLongPtr(hwnd, ExStyle, GetWindowLongPtr(hwnd, ExStyle) | ToolWindow | (neverActive ? NoActivate : 0));

    public static void Place(nint hwnd, int x, int y, int width, int height) => SetWindowPos(hwnd, -1, x, y, width, height, 0x10);
    /// <summary>Above the taskbar, which also asks to be on top.</summary>
    public static void Raise(nint hwnd) => SetWindowPos(hwnd, -1, 0, 0, 0, 0, 0x10 | 1 | 2);
    public static void LetMouseThrough(nint hwnd) => SetWindowLongPtr(hwnd, ExStyle, GetWindowLongPtr(hwnd, ExStyle) | 0x20);

    /// <summary>Right behind another window; without a place it stays where it is.</summary>
    public static void PlaceBehind(nint hwnd, nint front, Box? at)
    {
        var b = at ?? default;
        SetWindowPos(hwnd, front, b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top, 0x10u | (at is null ? 3u : 0));
    }

    public static void SetVisible(nint hwnd, bool visible) => ShowWindow(hwnd, visible ? 8 : 0);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    public static void DarkTitleBar(nint hwnd)
    {
        var on = 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterMessage(string name);

    // ---- Mouse and screens ----

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out Spot spot);

    /// <summary>Looks through the parts of a window where nothing is drawn.</summary>
    [LibraryImport("user32.dll")]
    public static partial nint WindowFromPoint(Spot spot);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);
    public static bool MouseButtonDown => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0;

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(Spot spot, uint flags);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    public static double ScaleAt(int x, int y) =>
        GetDpiForMonitor(MonitorFromPoint(new Spot { X = x, Y = y }, 2), 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;

    // ---- Windows of other apps ----

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(delegate* unmanaged<nint, nint, int> each, nint extra);

    [ThreadStatic] private static List<nint>? _found;

    [UnmanagedCallersOnly]
    private static int Found(nint hwnd, nint _) { _found!.Add(hwnd); return 1; }

    /// <summary>All windows, the one in front first.</summary>
    public static List<nint> TopWindows()
    {
        _found = [];
        EnumWindows(&Found, 0);
        return _found;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsZoomed(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint hwnd, uint which);

    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(nint hwnd, out uint process);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    private static partial int GetWindowText(nint hwnd, char* text, int size);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static partial int GetClassName(nint hwnd, char* text, int size);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint hwnd, uint message, nint w, nint l);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, int attribute, void* value, int size);

    public static string Title(nint hwnd) { var t = stackalloc char[256]; return new string(t, 0, GetWindowText(hwnd, t, 256)); }
    public static string Class(nint hwnd) { var t = stackalloc char[128]; return new string(t, 0, GetClassName(hwnd, t, 128)); }
    public static Box Frame(nint hwnd) { Box b; return DwmGetWindowAttribute(hwnd, 9, &b, sizeof(Box)) == 0 ? b : default; }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmRegisterThumbnail(nint on, nint of, out nint thumbnail);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUnregisterThumbnail(nint thumbnail);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmQueryThumbnailSourceSize(nint thumbnail, out Spot size);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct ThumbnailPlace { public uint What; public Box To, From; public byte Opacity; public int Visible, ClientOnly; }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUpdateThumbnailProperties(nint thumbnail, in ThumbnailPlace place);

    /// <summary>A live picture of another window, which Windows draws on one of ours.</summary>
    public static (nint Thumbnail, int Width, int Height)? Thumbnail(nint on, nint of) =>
        DwmRegisterThumbnail(on, of, out var thumbnail) != 0 ? null : DwmQueryThumbnailSourceSize(thumbnail, out var size) == 0 ? (thumbnail, size.X, size.Y) : (thumbnail, 0, 0);

    public static void PlaceThumbnail(nint thumbnail, Box to, byte opacity) =>
        DwmUpdateThumbnailProperties(thumbnail, new ThumbnailPlace { What = 1 | 4 | 8, To = to, Opacity = opacity, Visible = 1 });

    public static void ForgetThumbnail(nint thumbnail) => DwmUnregisterThumbnail(thumbnail);

    /// <summary>The windows that the Windows taskbar would show too.</summary>
    public static bool BelongsInDock(nint hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;
        var style = GetWindowLongPtr(hwnd, ExStyle);
        if ((style & AppWindow) == 0 && ((style & (ToolWindow | NoActivate)) != 0 || GetWindow(hwnd, 4) != 0)) return false;
        int cloaked = 0; // Windows keeps some windows alive without showing them
        return !(DwmGetWindowAttribute(hwnd, 14, &cloaked, sizeof(int)) == 0 && cloaked != 0)
            && Class(hwnd) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow");
    }

    public static void BringForward(nint hwnd)
    {
        if (IsIconic(hwnd)) ShowWindowAsync(hwnd, 9);
        SetForegroundWindow(hwnd);
    }

    public static void Minimise(nint hwnd) => ShowWindowAsync(hwnd, 6);
    /// <summary>Asks the window to close, as its own X does: the app can still ask about unsaved work.</summary>
    public static void AskToClose(nint hwnd) => PostMessage(hwnd, 0x0010, 0, 0);

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);

    [LibraryImport("kernel32.dll")]
    private static partial int GetApplicationUserModelId(nint process, ref uint length, char* id);

    /// <summary>Where the exe of a process is, and its app id if it came from an app package.</summary>
    public static (string? Exe, string? AppId) ProcessOf(uint id)
    {
        var process = OpenProcess(0x1000, false, id);
        if (process == 0) return default;
        try
        {
            var text = stackalloc char[1024];
            uint size = 1024;
            var exe = QueryFullProcessImageName(process, 0, text, ref size) ? new string(text, 0, (int)size) : null;
            size = 1024;
            return (exe, GetApplicationUserModelId(process, ref size, text) == 0 ? new string(text) : null);
        }
        finally { CloseHandle(process); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Set; public uint Id; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Pointer; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(nint hwnd, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    /// <summary>The app id a window gave itself, as web apps and Store apps do.</summary>
    public static string? AppIdOf(nint hwnd)
    {
        if (SHGetPropertyStoreForWindow(hwnd, typeof(IPropertyStore).GUID, out var store) != 0 || store is null) return null;
        try
        {
            var key = new PropertyKey { Set = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
            if (store.GetValue(key, out var value) != 0) return null;
            var text = value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null;
            PropVariantClear(ref value);
            return string.IsNullOrEmpty(text) ? null : text;
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    // ---- Pictures ----

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelSize { public int Width, Height; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(PixelSize size, int flags, out nint bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string name, nint context, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, XPerMetre, YPerMetre, Used, Important;
    }

    [LibraryImport("gdi32.dll")]
    private static partial int GetDIBits(nint dc, nint bitmap, uint start, uint lines, void* bits, BitmapHeader* info, uint usage);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint hwnd, nint dc);

    /// <summary>The picture Windows shows for a file or an app: pixels with transparency, from the top down.</summary>
    public static (byte[] Pixels, int Width, int Height)? ShellPicture(string name, int size, bool iconOnly)
    {
        if (SHCreateItemFromParsingName(name, 0, typeof(IShellItemImageFactory).GUID, out var item) != 0 || item is null) return null;
        nint bitmap = 0, dc = 0;
        try
        {
            if (item.GetImage(new PixelSize { Width = size, Height = size }, iconOnly ? 4 : 0, out bitmap) != 0) return null;
            dc = GetDC(0);
            // The first 40 bytes are the header; asking without pixels fills in the size. Room is left for the colour masks.
            var room = stackalloc byte[64];
            new Span<byte>(room, 64).Clear();
            var info = (BitmapHeader*)room;
            info->Size = sizeof(BitmapHeader);
            if (GetDIBits(dc, bitmap, 0, 0, null, info, 0) == 0) return null;
            int width = info->Width, height = Math.Abs(info->Height);
            *info = new BitmapHeader { Size = sizeof(BitmapHeader), Width = width, Height = -height, Planes = 1, Bits = 32 };
            var pixels = new byte[width * height * 4];
            fixed (byte* p = pixels)
                if (GetDIBits(dc, bitmap, 0, (uint)height, p, info, 0) == 0) return null;
            return (pixels, width, height);
        }
        finally
        {
            if (dc != 0) ReleaseDC(0, dc);
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.ReleaseComObject(item);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StockIcon
    {
        public int Size;
        public nint Icon;
        public int SystemIndex, Index;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Path;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetStockIconInfo(int id, uint flags, ref StockIcon info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIconsW(string file, int index, int width, int height, out nint icon, out uint id, uint count, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyIcon(nint icon);

    /// <summary>The Recycle Bin, empty or full. The caller destroys the icon.</summary>
    public static nint BinIcon(bool full, int size)
    {
        var info = new StockIcon { Size = Marshal.SizeOf<StockIcon>(), Path = "" };
        if (SHGetStockIconInfo(full ? 32 : 31, 0, ref info) != 0) return 0;
        return PrivateExtractIconsW(info.Path, info.Index, size, size, out var icon, out _, 1, 0) is 1 ? icon : 0;
    }

    // ---- Recycle Bin ----

    [StructLayout(LayoutKind.Sequential)]
    private struct BinInfo { public int Size; public long Bytes, Items; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string? root, ref BinInfo info);

    public static bool BinHasItems()
    {
        var info = new BinInfo { Size = Marshal.SizeOf<BinInfo>() };
        return SHQueryRecycleBinW(null, ref info) == 0 && info.Items > 0;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(nint hwnd, string? root, uint flags);

    /// <summary>Windows asks the user first.</summary>
    public static void EmptyBin() => _ = SHEmptyRecycleBinW(0, null, 0);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public nint Hwnd;
        public uint Function;
        public nint From, To;
        public ushort Flags;
        public int Aborted;
        public nint Mappings, Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref FileOperation operation);

    /// <summary>Moves files to the Recycle Bin. Windows warns first about any file that it would have to delete for good.</summary>
    public static void Recycle(IEnumerable<string> files)
    {
        var list = new StringBuilder();
        foreach (var file in files) list.Append(file).Append('\0');
        if (list.Length == 0) return;
        var from = Marshal.StringToHGlobalUni(list.Append('\0').ToString());
        try
        {
            var operation = new FileOperation { Function = 3, From = from, Flags = 0x40 | 0x4000 };
            _ = SHFileOperationW(ref operation);
        }
        finally { Marshal.FreeHGlobal(from); }
    }

    // ---- Taskbar, and room for the dock ----

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBar
    {
        public int Size;
        public nint Hwnd;
        public uint Message, Edge;
        public Box Box;
        public nint Extra;
    }

    [LibraryImport("shell32.dll")]
    private static partial nuint SHAppBarMessage(uint message, ref AppBar data);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);

    /// <summary>Keeps other windows off one edge of a screen. Returns where that edge is for us, beside a taskbar that is there.</summary>
    public static int Reserve(nint hwnd, Box screen, Side side, int depth, bool first)
    {
        var bar = new AppBar { Size = sizeof(AppBar), Hwnd = hwnd, Message = 0x8000 + 40, Edge = side switch { Side.Left => 0u, Side.Top => 1, Side.Right => 2, _ => 3 } };
        if (first) SHAppBarMessage(0, ref bar);
        void Cut()
        {
            switch (side)
            {
                case Side.Left: bar.Box.Right = bar.Box.Left + depth; break;
                case Side.Top: bar.Box.Bottom = bar.Box.Top + depth; break;
                case Side.Right: bar.Box.Left = bar.Box.Right - depth; break;
                default: bar.Box.Top = bar.Box.Bottom - depth; break;
            }
        }
        bar.Box = screen;
        Cut();
        SHAppBarMessage(2, ref bar); // moves it beside a taskbar
        Cut();
        SHAppBarMessage(3, ref bar);
        return side switch { Side.Left => bar.Box.Left, Side.Top => bar.Box.Top, Side.Right => bar.Box.Right, _ => bar.Box.Bottom };
    }

    public static void Unreserve(nint hwnd)
    {
        var bar = new AppBar { Size = sizeof(AppBar), Hwnd = hwnd };
        SHAppBarMessage(1, ref bar);
    }

    private static IEnumerable<nint> Taskbars()
    {
        var main = FindWindowEx(0, 0, "Shell_TrayWnd", null);
        if (main != 0) yield return main;
        for (nint other = 0; (other = FindWindowEx(0, other, "Shell_SecondaryTrayWnd", null)) != 0;) yield return other;
    }

    public static bool TaskbarAutoHides
    {
        get { var bar = new AppBar { Size = sizeof(AppBar) }; return (SHAppBarMessage(4, ref bar) & 1) != 0; }
        set
        {
            var bar = new AppBar { Size = sizeof(AppBar), Hwnd = FindWindowEx(0, 0, "Shell_TrayWnd", null), Extra = value ? 1 : 0 };
            SHAppBarMessage(10, ref bar);
        }
    }

    public static void ShowTaskbars(bool show)
    {
        foreach (var bar in Taskbars())
            if (IsWindowVisible(bar) != show) ShowWindowAsync(bar, show ? 8 : 0);
    }
}
