using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Win10DesktopMcp;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("Win10DesktopMcp can only run on Windows.");
    return 2;
}

DesktopNative.EnableBestDpiAwareness();

if (args.Contains("--version", StringComparer.OrdinalIgnoreCase))
{
    Console.WriteLine("Win10DesktopMcp 1.0.0");
    return 0;
}

if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
{
    DesktopNative.ScreenshotResult shot = DesktopNative.CaptureScreen(null, null, null, null, true, 640, 480);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        ok = shot.Png.Length > 1000,
        captureApi = "GDI BitBlt + CAPTUREBLT",
        pngBytes = shot.Png.Length,
        capture = new { x = shot.OriginX, y = shot.OriginY, width = shot.CaptureWidth, height = shot.CaptureHeight },
        image = new { width = shot.ImageWidth, height = shot.ImageHeight },
        cursor = DesktopNative.CursorPosition(),
        windows = DesktopNative.ListWindows(false).Count
    }));
    return shot.Png.Length > 1000 ? 0 : 1;
}

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new()
        {
            Name = "Win10DesktopMcp",
            Version = "1.0.0"
        };
        options.ServerInstructions = "Use desktop_info or desktop_screenshot before coordinate actions. Screenshot metadata maps returned image pixels to physical virtual-screen input coordinates; apply that mapping when an image is downscaled. Refresh the screenshot after interactions. Mutating tools control the user's live Windows desktop and can have real side effects. Capture uses Windows 10-compatible GDI BitBlt and never Windows.Graphics.Capture.";
    })
    .WithStdioServerTransport()
    .WithTools<DesktopTools>();

await builder.Build().RunAsync();
return 0;
