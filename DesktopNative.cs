using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Win10DesktopMcp;

internal static class DesktopNative
{
    internal const int SmXVirtualScreen = 76;
    internal const int SmYVirtualScreen = 77;
    internal const int SmCxVirtualScreen = 78;
    internal const int SmCyVirtualScreen = 79;
    private const int CursorShowing = 0x00000001;
    private const int DiNormal = 0x0003;
    private const uint SrcCopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint KeyeventfExtendedKey = 0x0001;
    private const uint KeyeventfKeyup = 0x0002;
    private const uint KeyeventfUnicode = 0x0004;
    private const uint MouseeventfLeftdown = 0x0002;
    private const uint MouseeventfLeftup = 0x0004;
    private const uint MouseeventfRightdown = 0x0008;
    private const uint MouseeventfRightup = 0x0010;
    private const uint MouseeventfMiddledown = 0x0020;
    private const uint MouseeventfMiddleup = 0x0040;
    private const uint MouseeventfXdown = 0x0080;
    private const uint MouseeventfXup = 0x0100;
    private const uint MouseeventfWheel = 0x0800;
    private const uint MouseeventfHwheel = 0x1000;
    private const uint XButton1 = 0x0001;
    private const uint XButton2 = 0x0002;
    private const int SwRestore = 9;
    private const byte VkMenu = 0x12;
    private const uint KeyeventfLegacyKeyup = 0x0002;

    internal static void EnableBestDpiAwareness()
    {
        try
        {
            if (SetProcessDpiAwarenessContext(new nint(-4))) // PER_MONITOR_AWARE_V2
            {
                return;
            }
        }
        catch (EntryPointNotFoundException)
        {
        }

        _ = SetProcessDPIAware();
    }

    internal static Rectangle VirtualScreen => new(
        GetSystemMetrics(SmXVirtualScreen),
        GetSystemMetrics(SmYVirtualScreen),
        GetSystemMetrics(SmCxVirtualScreen),
        GetSystemMetrics(SmCyVirtualScreen));

    internal static ScreenshotResult CaptureScreen(
        int? requestedX,
        int? requestedY,
        int? requestedWidth,
        int? requestedHeight,
        bool includeCursor,
        int maxWidth,
        int maxHeight)
    {
        Rectangle virtualScreen = VirtualScreen;
        int x = requestedX ?? virtualScreen.X;
        int y = requestedY ?? virtualScreen.Y;
        int width = requestedWidth ?? virtualScreen.Width;
        int height = requestedHeight ?? virtualScreen.Height;

        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requestedWidth), "Screenshot width and height must be positive.");
        }

        Rectangle requested = new(x, y, width, height);
        Rectangle capture = Rectangle.Intersect(requested, virtualScreen);
        if (capture.Width <= 0 || capture.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requestedX), $"Requested region {requested} is outside virtual screen {virtualScreen}.");
        }

        nint screenDc = GetDC(nint.Zero);
        if (screenDc == nint.Zero)
        {
            throw LastWin32("GetDC failed.");
        }

        nint memoryDc = nint.Zero;
        nint bitmapHandle = nint.Zero;
        nint previousObject = nint.Zero;
        try
        {
            memoryDc = CreateCompatibleDC(screenDc);
            if (memoryDc == nint.Zero)
            {
                throw LastWin32("CreateCompatibleDC failed.");
            }

            bitmapHandle = CreateCompatibleBitmap(screenDc, capture.Width, capture.Height);
            if (bitmapHandle == nint.Zero)
            {
                throw LastWin32("CreateCompatibleBitmap failed.");
            }

            previousObject = SelectObject(memoryDc, bitmapHandle);
            if (previousObject == nint.Zero || previousObject == new nint(-1))
            {
                throw LastWin32("SelectObject failed.");
            }

            if (!BitBlt(memoryDc, 0, 0, capture.Width, capture.Height, screenDc, capture.X, capture.Y, SrcCopy | CaptureBlt))
            {
                throw LastWin32("BitBlt failed.");
            }

            if (includeCursor)
            {
                DrawCursor(memoryDc, capture);
            }

            using Bitmap raw = Image.FromHbitmap(bitmapHandle);
            int outputWidth = raw.Width;
            int outputHeight = raw.Height;
            double scale = 1.0;

            if (maxWidth > 0 && outputWidth > maxWidth)
            {
                scale = Math.Min(scale, (double)maxWidth / outputWidth);
            }

            if (maxHeight > 0 && outputHeight > maxHeight)
            {
                scale = Math.Min(scale, (double)maxHeight / outputHeight);
            }

            using Bitmap? resized = scale < 1.0
                ? Resize(raw, Math.Max(1, (int)Math.Round(raw.Width * scale)), Math.Max(1, (int)Math.Round(raw.Height * scale)))
                : null;
            Image image = resized ?? raw;
            using MemoryStream stream = new();
            image.Save(stream, ImageFormat.Png);

            return new ScreenshotResult(
                stream.ToArray(),
                capture.X,
                capture.Y,
                capture.Width,
                capture.Height,
                image.Width,
                image.Height,
                (double)image.Width / capture.Width,
                (double)image.Height / capture.Height);
        }
        finally
        {
            if (previousObject != nint.Zero && memoryDc != nint.Zero)
            {
                _ = SelectObject(memoryDc, previousObject);
            }

            if (bitmapHandle != nint.Zero)
            {
                _ = DeleteObject(bitmapHandle);
            }

            if (memoryDc != nint.Zero)
            {
                _ = DeleteDC(memoryDc);
            }

            _ = ReleaseDC(nint.Zero, screenDc);
        }
    }

    private static Bitmap Resize(Bitmap source, int width, int height)
    {
        Bitmap target = new(width, height, PixelFormat.Format24bppRgb);
        target.SetResolution(source.HorizontalResolution, source.VerticalResolution);
        using Graphics graphics = Graphics.FromImage(target);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.CompositingQuality = CompositingQuality.HighQuality;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.SmoothingMode = SmoothingMode.HighQuality;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
        return target;
    }

    private static void DrawCursor(nint destinationDc, Rectangle capture)
    {
        CursorInfo info = new() { CbSize = Marshal.SizeOf<CursorInfo>() };
        if (!GetCursorInfo(ref info) || (info.Flags & CursorShowing) == 0 || info.HCursor == nint.Zero)
        {
            return;
        }

        int x = info.ScreenPosition.X - capture.X;
        int y = info.ScreenPosition.Y - capture.Y;
        if (GetIconInfo(info.HCursor, out IconInfo iconInfo))
        {
            x -= (int)iconInfo.XHotspot;
            y -= (int)iconInfo.YHotspot;
            if (iconInfo.HbmMask != nint.Zero) _ = DeleteObject(iconInfo.HbmMask);
            if (iconInfo.HbmColor != nint.Zero) _ = DeleteObject(iconInfo.HbmColor);
        }

        _ = DrawIconEx(destinationDc, x, y, info.HCursor, 0, 0, 0, nint.Zero, DiNormal);
    }

    internal static Point CursorPosition()
    {
        if (!GetCursorPos(out NativePoint point))
        {
            throw LastWin32("GetCursorPos failed.");
        }

        return new Point(point.X, point.Y);
    }

    internal static void MoveCursor(int x, int y, int durationMs)
    {
        ValidateScreenPoint(x, y);
        durationMs = Math.Clamp(durationMs, 0, 10_000);
        if (durationMs == 0)
        {
            if (!SetCursorPos(x, y)) throw LastWin32("SetCursorPos failed.");
            return;
        }

        Point start = CursorPosition();
        int steps = Math.Clamp(durationMs / 10, 2, 240);
        int sleep = Math.Max(1, durationMs / steps);
        for (int step = 1; step <= steps; step++)
        {
            double t = (double)step / steps;
            double eased = t * t * (3 - 2 * t);
            int currentX = (int)Math.Round(start.X + (x - start.X) * eased);
            int currentY = (int)Math.Round(start.Y + (y - start.Y) * eased);
            if (!SetCursorPos(currentX, currentY)) throw LastWin32("SetCursorPos failed.");
            Thread.Sleep(sleep);
        }
    }

    internal static void MouseButton(string button, bool down)
    {
        (uint flags, uint data) = button.Trim().ToLowerInvariant() switch
        {
            "left" => (down ? MouseeventfLeftdown : MouseeventfLeftup, 0u),
            "right" => (down ? MouseeventfRightdown : MouseeventfRightup, 0u),
            "middle" => (down ? MouseeventfMiddledown : MouseeventfMiddleup, 0u),
            "x1" => (down ? MouseeventfXdown : MouseeventfXup, XButton1),
            "x2" => (down ? MouseeventfXdown : MouseeventfXup, XButton2),
            _ => throw new ArgumentException("button must be left, right, middle, x1, or x2.", nameof(button))
        };

        SendMouse(flags, data);
    }

    internal static void MouseClick(string button, int clicks, int intervalMs)
    {
        clicks = Math.Clamp(clicks, 1, 10);
        intervalMs = Math.Clamp(intervalMs, 0, 2_000);
        for (int i = 0; i < clicks; i++)
        {
            MouseButton(button, true);
            MouseButton(button, false);
            if (i + 1 < clicks && intervalMs > 0) Thread.Sleep(intervalMs);
        }
    }

    internal static void Scroll(int verticalDelta, int horizontalDelta)
    {
        if (verticalDelta != 0) SendMouse(MouseeventfWheel, unchecked((uint)verticalDelta));
        if (horizontalDelta != 0) SendMouse(MouseeventfHwheel, unchecked((uint)horizontalDelta));
    }

    private static void SendMouse(uint flags, uint mouseData)
    {
        Input input = new()
        {
            Type = InputMouse,
            Union = new InputUnion
            {
                Mouse = new MouseInput { Flags = flags, MouseData = mouseData }
            }
        };
        Send([input]);
    }

    internal static void TypeText(string text, int intervalMs)
    {
        ArgumentNullException.ThrowIfNull(text);
        intervalMs = Math.Clamp(intervalMs, 0, 2_000);
        foreach (char codeUnit in text)
        {
            Input down = UnicodeKeyboardInput(codeUnit, KeyeventfUnicode);
            Input up = UnicodeKeyboardInput(codeUnit, KeyeventfUnicode | KeyeventfKeyup);
            Send([down, up]);
            if (intervalMs > 0) Thread.Sleep(intervalMs);
        }
    }

    internal static void KeyChord(string keys, int repeat, int intervalMs)
    {
        ushort[] virtualKeys = ParseChord(keys);
        repeat = Math.Clamp(repeat, 1, 100);
        intervalMs = Math.Clamp(intervalMs, 0, 2_000);
        for (int iteration = 0; iteration < repeat; iteration++)
        {
            foreach (ushort key in virtualKeys) Send([VirtualKeyInput(key, false)]);
            for (int i = virtualKeys.Length - 1; i >= 0; i--) Send([VirtualKeyInput(virtualKeys[i], true)]);
            if (iteration + 1 < repeat && intervalMs > 0) Thread.Sleep(intervalMs);
        }
    }

    internal static void KeyState(string key, bool down)
    {
        ushort[] keys = ParseChord(key);
        if (keys.Length != 1)
        {
            throw new ArgumentException("key must name exactly one key; use desktop_key_press for chords.", nameof(key));
        }
        Send([VirtualKeyInput(keys[0], !down)]);
    }

    private static Input UnicodeKeyboardInput(ushort scanCode, uint flags) => new()
    {
        Type = InputKeyboard,
        Union = new InputUnion
        {
            Keyboard = new KeyboardInput { ScanCode = scanCode, Flags = flags }
        }
    };

    private static Input VirtualKeyInput(ushort virtualKey, bool keyUp)
    {
        uint flags = keyUp ? KeyeventfKeyup : 0;
        if (IsExtendedKey(virtualKey)) flags |= KeyeventfExtendedKey;
        return new Input
        {
            Type = InputKeyboard,
            Union = new InputUnion
            {
                Keyboard = new KeyboardInput { VirtualKey = virtualKey, Flags = flags }
            }
        };
    }

    private static bool IsExtendedKey(ushort key) => key is
        0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or
        0x2D or 0x2E or 0x5B or 0x5C or 0x6F or 0x90 or 0x91;

    private static ushort[] ParseChord(string chord)
    {
        if (string.IsNullOrWhiteSpace(chord)) throw new ArgumentException("keys cannot be empty.", nameof(chord));
        string[] parts = chord.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) throw new ArgumentException("keys cannot be empty.", nameof(chord));
        return parts.Select(ParseKey).ToArray();
    }

    private static ushort ParseKey(string raw)
    {
        string key = raw.Trim().Replace("_", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
        if (key.Length == 1)
        {
            char c = key[0];
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c;
        }

        if (key.StartsWith('F') && int.TryParse(key[1..], out int function) && function is >= 1 and <= 24)
        {
            return (ushort)(0x70 + function - 1);
        }

        return key switch
        {
            "BACKSPACE" or "BACK" => 0x08,
            "TAB" => 0x09,
            "ENTER" or "RETURN" => 0x0D,
            "SHIFT" => 0x10,
            "CTRL" or "CONTROL" => 0x11,
            "ALT" or "MENU" => 0x12,
            "PAUSE" => 0x13,
            "CAPSLOCK" => 0x14,
            "ESC" or "ESCAPE" => 0x1B,
            "SPACE" => 0x20,
            "PAGEUP" or "PGUP" => 0x21,
            "PAGEDOWN" or "PGDN" => 0x22,
            "END" => 0x23,
            "HOME" => 0x24,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "PRINTSCREEN" or "PRTSC" => 0x2C,
            "INSERT" or "INS" => 0x2D,
            "DELETE" or "DEL" => 0x2E,
            "WIN" or "WINDOWS" or "LWIN" => 0x5B,
            "RWIN" => 0x5C,
            "APPS" or "CONTEXTMENU" => 0x5D,
            "NUM0" => 0x60,
            "NUM1" => 0x61,
            "NUM2" => 0x62,
            "NUM3" => 0x63,
            "NUM4" => 0x64,
            "NUM5" => 0x65,
            "NUM6" => 0x66,
            "NUM7" => 0x67,
            "NUM8" => 0x68,
            "NUM9" => 0x69,
            "MULTIPLY" => 0x6A,
            "ADD" or "PLUS" => 0x6B,
            "SUBTRACT" or "MINUS" => 0x6D,
            "DECIMAL" => 0x6E,
            "DIVIDE" => 0x6F,
            "NUMLOCK" => 0x90,
            "SCROLLLOCK" => 0x91,
            "SEMICOLON" => 0xBA,
            "EQUALS" => 0xBB,
            "COMMA" => 0xBC,
            "PERIOD" or "DOT" => 0xBE,
            "SLASH" => 0xBF,
            "BACKTICK" or "GRAVE" => 0xC0,
            "LBRACKET" => 0xDB,
            "BACKSLASH" => 0xDC,
            "RBRACKET" => 0xDD,
            "QUOTE" or "APOSTROPHE" => 0xDE,
            _ => throw new ArgumentException($"Unknown key '{raw}'.")
        };
    }

    private static void Send(Input[] inputs)
    {
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (sent != inputs.Length)
        {
            throw LastWin32($"SendInput sent {sent} of {inputs.Length} input events.");
        }
    }

    internal static IReadOnlyList<WindowInfo> ListWindows(bool includeUntitled)
    {
        List<WindowInfo> windows = [];
        _ = EnumWindows((handle, unused) =>
        {
            if (!IsWindowVisible(handle)) return true;
            int titleLength = GetWindowTextLengthW(handle);
            if (titleLength == 0 && !includeUntitled) return true;

            StringBuilder title = new(Math.Max(titleLength + 1, 2));
            _ = GetWindowTextW(handle, title, title.Capacity);
            StringBuilder className = new(256);
            _ = GetClassNameW(handle, className, className.Capacity);
            _ = GetWindowThreadProcessId(handle, out uint processId);
            _ = GetWindowRect(handle, out NativeRect rect);
            windows.Add(new WindowInfo(
                handle.ToInt64(),
                $"0x{handle.ToInt64():X}",
                title.ToString(),
                className.ToString(),
                processId,
                rect.Left,
                rect.Top,
                rect.Right - rect.Left,
                rect.Bottom - rect.Top,
                IsIconic(handle),
                handle == GetForegroundWindow()));
            return true;
        }, nint.Zero);
        return windows.OrderByDescending(window => window.Foreground).ThenBy(window => window.Title).ToArray();
    }

    internal static WindowInfo? ForegroundWindow()
    {
        nint handle = GetForegroundWindow();
        return handle == nint.Zero ? null : DescribeWindow(handle);
    }

    internal static WindowInfo FocusWindow(long handleValue, string? titleSubstring)
    {
        nint handle = handleValue != 0 ? new nint(handleValue) : FindWindowByTitle(titleSubstring);
        if (handle == nint.Zero || !IsWindow(handle))
        {
            throw new ArgumentException("No matching top-level window was found.");
        }

        if (IsIconic(handle)) _ = ShowWindow(handle, SwRestore);
        _ = BringWindowToTop(handle);

        // A short ALT transition satisfies Windows foreground-lock rules without relying on WinRT.
        keybd_event(VkMenu, 0, 0, nint.Zero);
        bool focused = SetForegroundWindow(handle);
        keybd_event(VkMenu, 0, KeyeventfLegacyKeyup, nint.Zero);
        if (!focused && GetForegroundWindow() != handle)
        {
            throw LastWin32("SetForegroundWindow was rejected by Windows foreground-lock policy.");
        }

        return DescribeWindow(handle);
    }

    private static nint FindWindowByTitle(string? titleSubstring)
    {
        if (string.IsNullOrWhiteSpace(titleSubstring))
        {
            throw new ArgumentException("Provide either hwnd or a non-empty title substring.");
        }

        WindowInfo? match = ListWindows(false).FirstOrDefault(window =>
            window.Title.Contains(titleSubstring, StringComparison.OrdinalIgnoreCase));
        return match is null ? nint.Zero : new nint(match.Hwnd);
    }

    private static WindowInfo DescribeWindow(nint handle)
    {
        int titleLength = GetWindowTextLengthW(handle);
        StringBuilder title = new(Math.Max(titleLength + 1, 2));
        _ = GetWindowTextW(handle, title, title.Capacity);
        StringBuilder className = new(256);
        _ = GetClassNameW(handle, className, className.Capacity);
        _ = GetWindowThreadProcessId(handle, out uint processId);
        _ = GetWindowRect(handle, out NativeRect rect);
        return new WindowInfo(
            handle.ToInt64(),
            $"0x{handle.ToInt64():X}",
            title.ToString(),
            className.ToString(),
            processId,
            rect.Left,
            rect.Top,
            rect.Right - rect.Left,
            rect.Bottom - rect.Top,
            IsIconic(handle),
            handle == GetForegroundWindow());
    }

    internal static IReadOnlyList<MonitorInfoResult> ListMonitors()
    {
        List<MonitorInfoResult> monitors = [];
        _ = EnumDisplayMonitors(nint.Zero, nint.Zero, (monitor, _, _, _) =>
        {
            MonitorInfo info = new() { CbSize = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfoW(monitor, ref info))
            {
                monitors.Add(new MonitorInfoResult(
                    info.Monitor.Left,
                    info.Monitor.Top,
                    info.Monitor.Right - info.Monitor.Left,
                    info.Monitor.Bottom - info.Monitor.Top,
                    info.Work.Left,
                    info.Work.Top,
                    info.Work.Right - info.Work.Left,
                    info.Work.Bottom - info.Work.Top,
                    (info.Flags & 1) != 0));
            }
            return true;
        }, nint.Zero);
        return monitors;
    }

    private static void ValidateScreenPoint(int x, int y)
    {
        Rectangle bounds = VirtualScreen;
        if (!bounds.Contains(x, y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"Point ({x},{y}) is outside virtual screen {bounds}.");
        }
    }

    private static Win32Exception LastWin32(string message) => new(Marshal.GetLastWin32Error(), message);

    internal sealed record ScreenshotResult(
        byte[] Png,
        int OriginX,
        int OriginY,
        int CaptureWidth,
        int CaptureHeight,
        int ImageWidth,
        int ImageHeight,
        double ScaleX,
        double ScaleY);

    internal sealed record WindowInfo(
        long Hwnd,
        string HwndHex,
        string Title,
        string ClassName,
        uint ProcessId,
        int X,
        int Y,
        int Width,
        int Height,
        bool Minimized,
        bool Foreground);

    internal sealed record MonitorInfoResult(
        int X,
        int Y,
        int Width,
        int Height,
        int WorkX,
        int WorkY,
        int WorkWidth,
        int WorkHeight,
        bool Primary);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo
    {
        public int CbSize;
        public int Flags;
        public nint HCursor;
        public NativePoint ScreenPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)] public bool IsIcon;
        public uint XHotspot;
        public uint YHotspot;
        public nint HbmMask;
        public nint HbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int CbSize;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);
    private delegate bool MonitorEnumProc(nint monitor, nint hdc, nint rect, nint data);

    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetProcessDpiAwarenessContext(nint value);
    [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint hdc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateCompatibleDC(nint hdc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateCompatibleBitmap(nint hdc, int width, int height);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint SelectObject(nint hdc, nint obj);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(nint dest, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint hdc);
    [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")] private static extern bool GetIconInfo(nint icon, out IconInfo info);
    [DllImport("user32.dll")] private static extern bool DrawIconEx(nint hdc, int x, int y, nint icon, int width, int height, int step, nint brush, int flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLengthW(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint hwnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, StringBuilder className, int count);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, nint extraInfo);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
}
