using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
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
    Console.WriteLine("Win10DesktopMcp 2.0.0");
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

bool httpMode = args.Contains("--http", StringComparer.OrdinalIgnoreCase);
string[] hostArgs = args.Where(arg => !arg.Equals("--http", StringComparison.OrdinalIgnoreCase)).ToArray();

if (httpMode)
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(hostArgs);
    builder.Logging.ClearProviders();
    builder.Logging.AddConsole();
    builder.WebHost.UseUrls("http://127.0.0.1:2091");

    builder.Services
        .AddMcpServer(options => ConfigureServer(options))
        .WithHttpTransport(options => options.Stateless = true)
        .WithTools<DesktopTools>();

    WebApplication app = builder.Build();
    app.MapGet("/", () => Results.Json(new
    {
        name = "Win10DesktopMcp",
        version = "2.0.0",
        transport = "Streamable HTTP",
        mcpEndpoint = "/mcp"
    }));
    app.MapGet("/healthz", () => Results.Json(new { status = "ok" }));
    app.MapMcp("/mcp");

    await app.RunAsync();
    return 0;
}

HostApplicationBuilder stdioBuilder = Host.CreateApplicationBuilder(hostArgs);
stdioBuilder.Logging.ClearProviders();
stdioBuilder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

stdioBuilder.Services
    .AddMcpServer(options => ConfigureServer(options))
    .WithStdioServerTransport()
    .WithTools<DesktopTools>();

await stdioBuilder.Build().RunAsync();
return 0;

static void ConfigureServer(McpServerOptions options)
{
    options.ServerInfo = new()
    {
        Name = "Win10DesktopMcp",
        Version = "2.0.0"
    };
    options.ServerInstructions = "Use desktop_info or desktop_screenshot before coordinate actions. Screenshot metadata maps returned image pixels to physical virtual-screen input coordinates; apply that mapping when an image is downscaled. Refresh the screenshot after interactions. Mutating tools control the user's live Windows desktop and can have real side effects. Capture uses Windows 10-compatible GDI BitBlt and never Windows.Graphics.Capture.";
}
