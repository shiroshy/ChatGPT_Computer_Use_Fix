using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Win10DesktopMcp;

[McpServerToolType]
public sealed class DesktopTools
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [McpServerTool(Name = "desktop_screenshot", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Capture the Windows desktop with Windows 10-compatible GDI BitBlt (never Windows.Graphics.Capture). Returns PNG plus exact physical-coordinate mapping. Negative origins are possible with monitors left/above the primary display.")]
    public static CallToolResult Screenshot(
        [Description("Physical screen X of region origin. Omit for the virtual desktop origin.")] int? x = null,
        [Description("Physical screen Y of region origin. Omit for the virtual desktop origin.")] int? y = null,
        [Description("Region width in physical pixels. Omit for the full virtual desktop.")] int? width = null,
        [Description("Region height in physical pixels. Omit for the full virtual desktop.")] int? height = null,
        [Description("Draw the current mouse cursor into the screenshot.")] bool includeCursor = true,
        [Description("Downscale to at most this width; 0 keeps original width. Input coordinates always remain physical capture coordinates.")] int maxWidth = 1920,
        [Description("Downscale to at most this height; 0 keeps original height. Input coordinates always remain physical capture coordinates.")] int maxHeight = 1200)
    {
        DesktopNative.ScreenshotResult screenshot = DesktopNative.CaptureScreen(
            x, y, width, height, includeCursor, Math.Clamp(maxWidth, 0, 8192), Math.Clamp(maxHeight, 0, 8192));

        string mapping = JsonSerializer.Serialize(new
        {
            coordinateSpace = "physical virtual-screen pixels (DPI-aware)",
            capture = new
            {
                x = screenshot.OriginX,
                y = screenshot.OriginY,
                width = screenshot.CaptureWidth,
                height = screenshot.CaptureHeight
            },
            image = new
            {
                width = screenshot.ImageWidth,
                height = screenshot.ImageHeight,
                scaleX = screenshot.ScaleX,
                scaleY = screenshot.ScaleY
            },
            imagePixelToInputCoordinate = "inputX = capture.x + imageX / image.scaleX; inputY = capture.y + imageY / image.scaleY",
            captureApi = "GDI BitBlt + CAPTUREBLT",
            cursorIncluded = includeCursor
        }, JsonOptions);

        return new CallToolResult
        {
            Content =
            [
                new TextContentBlock { Text = mapping },
                ImageContentBlock.FromBytes(screenshot.Png, "image/png")
            ]
        };
    }

    [McpServerTool(Name = "desktop_info", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Get Windows version, process session, virtual-screen bounds, monitor work areas, cursor position, and foreground window. Use this before coordinate-based interaction.")]
    public static string DesktopInfo()
    {
        Rectangle bounds = DesktopNative.VirtualScreen;
        Point cursor = DesktopNative.CursorPosition();
        return JsonSerializer.Serialize(new
        {
            os = Environment.OSVersion.VersionString,
            osBuild = Environment.OSVersion.Version.Build,
            processArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            processSessionId = Process.GetCurrentProcess().SessionId,
            userInteractive = Environment.UserInteractive,
            dpiAwareness = "Per-Monitor V2 requested; coordinates are physical pixels",
            captureApi = "GDI BitBlt (no Windows.Graphics.Capture)",
            virtualScreen = new { x = bounds.X, y = bounds.Y, width = bounds.Width, height = bounds.Height },
            monitors = DesktopNative.ListMonitors(),
            cursor = new { x = cursor.X, y = cursor.Y },
            foregroundWindow = DesktopNative.ForegroundWindow()
        }, JsonOptions);
    }

    [McpServerTool(Name = "desktop_cursor_position", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Get the current cursor location in physical virtual-screen coordinates.")]
    public static string CursorPosition()
    {
        Point point = DesktopNative.CursorPosition();
        return JsonSerializer.Serialize(new { x = point.X, y = point.Y });
    }

    [McpServerTool(Name = "desktop_mouse_move", Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Move the mouse pointer to a physical virtual-screen coordinate. Coordinates may be negative on secondary monitors.")]
    public static string MouseMove(
        [Description("Destination X in physical virtual-screen pixels.")] int x,
        [Description("Destination Y in physical virtual-screen pixels.")] int y,
        [Description("Smooth move duration in milliseconds, 0-10000.")] int durationMs = 0)
    {
        EnsureInputEnabled();
        DesktopNative.MoveCursor(x, y, durationMs);
        return JsonSerializer.Serialize(new { moved = true, x, y, durationMs = Math.Clamp(durationMs, 0, 10_000) });
    }

    [McpServerTool(Name = "desktop_mouse_click", Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Optionally move, then click a mouse button. Use clicks=2 for double-click.")]
    public static string MouseClick(
        [Description("left, right, middle, x1, or x2.")] string button = "left",
        [Description("Optional physical screen X. If omitted, preserve current pointer position.")] int? x = null,
        [Description("Optional physical screen Y. If omitted, preserve current pointer position.")] int? y = null,
        [Description("Click count, 1-10.")] int clicks = 1,
        [Description("Milliseconds between repeated clicks.")] int intervalMs = 100)
    {
        EnsureInputEnabled();
        if (x.HasValue != y.HasValue) throw new ArgumentException("x and y must either both be supplied or both be omitted.");
        if (x.HasValue) DesktopNative.MoveCursor(x.Value, y!.Value, 0);
        DesktopNative.MouseClick(button, clicks, intervalMs);
        Point point = DesktopNative.CursorPosition();
        return JsonSerializer.Serialize(new { clicked = true, button, clicks = Math.Clamp(clicks, 1, 10), x = point.X, y = point.Y });
    }

    [McpServerTool(Name = "desktop_mouse_button", Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Press or release one mouse button without moving it. Pair down/up calls carefully; desktop_mouse_drag is safer for normal drags.")]
    public static string MouseButton(
        [Description("left, right, middle, x1, or x2.")] string button,
        [Description("down or up.")] string action)
    {
        EnsureInputEnabled();
        bool down = action.Equals("down", StringComparison.OrdinalIgnoreCase)
            ? true
            : action.Equals("up", StringComparison.OrdinalIgnoreCase)
                ? false
                : throw new ArgumentException("action must be down or up.", nameof(action));
        DesktopNative.MouseButton(button, down);
        return JsonSerializer.Serialize(new { button, action = down ? "down" : "up" });
    }

    [McpServerTool(Name = "desktop_mouse_drag", Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Drag from one physical screen coordinate to another while holding a mouse button. The button is released in a finally block if movement fails.")]
    public static string MouseDrag(
        [Description("Start X in physical virtual-screen pixels.")] int fromX,
        [Description("Start Y in physical virtual-screen pixels.")] int fromY,
        [Description("End X in physical virtual-screen pixels.")] int toX,
        [Description("End Y in physical virtual-screen pixels.")] int toY,
        [Description("left, right, or middle.")] string button = "left",
        [Description("Drag duration in milliseconds, 0-10000.")] int durationMs = 500)
    {
        EnsureInputEnabled();
        DesktopNative.MoveCursor(fromX, fromY, 0);
        DesktopNative.MouseButton(button, true);
        try
        {
            DesktopNative.MoveCursor(toX, toY, durationMs);
        }
        finally
        {
            DesktopNative.MouseButton(button, false);
        }
        return JsonSerializer.Serialize(new { dragged = true, button, fromX, fromY, toX, toY, durationMs = Math.Clamp(durationMs, 0, 10_000) });
    }

    [McpServerTool(Name = "desktop_mouse_scroll", Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Scroll vertically and/or horizontally at the current pointer. Deltas use Windows wheel units: +120 is one notch up/right, -120 is down/left.")]
    public static string MouseScroll(
        [Description("Vertical wheel delta; positive scrolls up, negative down.")] int verticalDelta = 0,
        [Description("Horizontal wheel delta; positive scrolls right, negative left.")] int horizontalDelta = 0,
        [Description("Optional pointer X before scrolling.")] int? x = null,
        [Description("Optional pointer Y before scrolling.")] int? y = null)
    {
        EnsureInputEnabled();
        if (x.HasValue != y.HasValue) throw new ArgumentException("x and y must either both be supplied or both be omitted.");
        if (x.HasValue) DesktopNative.MoveCursor(x.Value, y!.Value, 0);
        DesktopNative.Scroll(verticalDelta, horizontalDelta);
        return JsonSerializer.Serialize(new { scrolled = true, verticalDelta, horizontalDelta });
    }

    [McpServerTool(Name = "desktop_type_text", Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Type arbitrary Unicode text into the focused control using SendInput KEYEVENTF_UNICODE. This does not use the clipboard.")]
    public static string TypeText(
        [Description("Text to type, including non-ASCII characters and newlines.")] string text,
        [Description("Delay between UTF-16 code units in milliseconds, 0-2000.")] int intervalMs = 0)
    {
        EnsureInputEnabled();
        DesktopNative.TypeText(text, intervalMs);
        return JsonSerializer.Serialize(new { typed = true, utf16CodeUnits = text.Length, intervalMs = Math.Clamp(intervalMs, 0, 2_000) });
    }

    [McpServerTool(Name = "desktop_key_press", Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Press and release a key or chord, such as CTRL+L, ALT+F4, WIN+R, ENTER, ESC, PAGEUP, or SHIFT+TAB. Modifier keys are released in reverse order.")]
    public static string KeyPress(
        [Description("Single key or plus-separated chord. Use PLUS for numpad +.")] string keys,
        [Description("How many times to press the chord, 1-100.")] int repeat = 1,
        [Description("Delay between repeats in milliseconds, 0-2000.")] int intervalMs = 80)
    {
        EnsureInputEnabled();
        DesktopNative.KeyChord(keys, repeat, intervalMs);
        return JsonSerializer.Serialize(new { pressed = true, keys, repeat = Math.Clamp(repeat, 1, 100) });
    }

    [McpServerTool(Name = "desktop_key_state", Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Hold down or release one key. Use only when a normal desktop_key_press chord is insufficient, and always release held keys.")]
    public static string KeyState(
        [Description("Exactly one key name, for example SHIFT, CTRL, ALT, A, LEFT, or F5.")] string key,
        [Description("down or up.")] string action)
    {
        EnsureInputEnabled();
        bool down = action.Equals("down", StringComparison.OrdinalIgnoreCase)
            ? true
            : action.Equals("up", StringComparison.OrdinalIgnoreCase)
                ? false
                : throw new ArgumentException("action must be down or up.", nameof(action));
        DesktopNative.KeyState(key, down);
        return JsonSerializer.Serialize(new { key, action = down ? "down" : "up" });
    }

    [McpServerTool(Name = "desktop_window_list", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List visible top-level windows with decimal/hex HWND, title, class, process ID, physical bounds, minimized state, and foreground state.")]
    public static string WindowList(
        [Description("Include visible windows with empty titles.")] bool includeUntitled = false)
        => JsonSerializer.Serialize(DesktopNative.ListWindows(includeUntitled), JsonOptions);

    [McpServerTool(Name = "desktop_window_foreground", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Describe the current foreground window.")]
    public static string ForegroundWindow()
        => JsonSerializer.Serialize(DesktopNative.ForegroundWindow(), JsonOptions);

    [McpServerTool(Name = "desktop_window_focus", Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Restore and focus a top-level window by decimal HWND or case-insensitive title substring. HWND takes precedence.")]
    public static string FocusWindow(
        [Description("Decimal HWND from desktop_window_list; use 0 to search by title.")] long hwnd = 0,
        [Description("Case-insensitive title substring used when hwnd is 0.")] string? title = null)
    {
        EnsureInputEnabled();
        return JsonSerializer.Serialize(DesktopNative.FocusWindow(hwnd, title), JsonOptions);
    }

    [McpServerTool(Name = "desktop_wait", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Wait briefly for an application or animation. Capped at 30 seconds.")]
    public static async Task<string> Wait(
        [Description("Milliseconds to wait, 0-30000.")] int milliseconds = 1000,
        CancellationToken cancellationToken = default)
    {
        int delay = Math.Clamp(milliseconds, 0, 30_000);
        await Task.Delay(delay, cancellationToken);
        return JsonSerializer.Serialize(new { waited = true, milliseconds = delay });
    }

    private static void EnsureInputEnabled()
    {
        if (Environment.GetEnvironmentVariable("WIN10_DESKTOP_MCP_DISABLE_INPUT") is string value &&
            (value.Equals("1", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Desktop input is disabled by WIN10_DESKTOP_MCP_DISABLE_INPUT.");
        }
    }
}
