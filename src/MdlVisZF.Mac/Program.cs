using AppKit;
using CoreGraphics;
using Foundation;
using MdlVisZF.Desktop;
using ZeppelinForms;
using ZeppelinForms.Apple;

NSApplication.Init();
var application = NSApplication.SharedApplication;
var controller = new EditorDelegate();
application.Delegate = controller;
application.Run();
GC.KeepAlive(controller);

[Register("EditorDelegate")]
public sealed class EditorDelegate : NSApplicationDelegate
{
    private ApplePlatform? _platform;
    private NSWindow? _window;
    private App? _app;

    private static string? Pick(string extension)
    {
        using var panel = NSOpenPanel.OpenPanel;
        panel.AllowsMultipleSelection = false;
        panel.CanChooseDirectories = false;
        panel.Title = extension == "dll" ? "Run a trusted analyzer DLL" : "Open MDX";
        return panel.RunModal() == 1 ? panel.Url?.Path : null;
    }

    public override void DidFinishLaunching(NSNotification notification)
    {
        _platform = new ApplePlatform();
        var path = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(p => p.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase));
        _app = new App(_platform) { MainForm = new InspectorForm(path, Pick) };
        _window = new NSWindow(new CGRect(100, 100, 1140, 760),
            NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Resizable | NSWindowStyle.Miniaturizable,
            NSBackingStore.Buffered, false) { Title = "MdlVisZF", ContentView = _platform.View };
        _window.DidBecomeKey += (_, _) => _platform.SetActive(true);
        _window.DidResignKey += (_, _) => _platform.SetActive(false);
        _window.DidMiniaturize += (_, _) => _platform.SetVisible(false);
        _window.DidDeminiaturize += (_, _) => _platform.SetVisible(true);
        _window.WillClose += (_, _) => _platform.Exit();
        _window.Center();
        _window.MakeKeyAndOrderFront(null);
        _window.MakeFirstResponder(_platform.View);
        _platform.SetActive(_window.IsKeyWindow);
        if (Environment.GetEnvironmentVariable("MDLVIS_SMOKE") == "1")
            _platform.View.PaintSurface += (_, frame) =>
            {
                if (frame.Info.Width > 0 && frame.Info.Height > 0 && _app.MainForm!.Title.Contains("GeometryDemo.mdx"))
                    Console.WriteLine("MDLVIS_PAINT_OK");
            };
        _app.Run();
    }

    public override bool ApplicationShouldTerminateAfterLastWindowClosed(NSApplication sender) => true;
}
