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
        if (extension.StartsWith("plugin-save:",StringComparison.Ordinal) ||
            extension.StartsWith("screenshot:",StringComparison.Ordinal))
        {
            using var target=NSSavePanel.SavePanel;
            target.NameFieldStringValue=extension[(extension.IndexOf(':')+1)..];
            return target.RunModal()==1 ? target.Url?.Path : null;
        }
        if (extension is "export" or "png" or "tga" or "blp" or "fbx")
        {
            using var save = NSSavePanel.SavePanel;
            save.NameFieldStringValue = extension == "export" ? "Edited.mdx" : extension == "fbx" ? "Geometry.fbx" : $"Texture.{extension}";
            save.Title = "Export to a new file";
            return save.RunModal() == 1 ? save.Url?.Path : null;
        }
        using var panel = NSOpenPanel.OpenPanel;
        panel.AllowsMultipleSelection = false;
        panel.CanChooseDirectories = extension is "Classic" or "Reforged";
        panel.CanChooseFiles = !panel.CanChooseDirectories;
        panel.Title = panel.CanChooseDirectories ? $"Choose {extension} folder" : extension == "dll" ? "Load a trusted DLL" : extension == "zip" ? "Choose texture ZIP" : extension == "texture" ? "Preview BLP, DDS, PNG or TGA" : extension=="open-actions" ? "Import FBX rig and clips" : extension=="open-rig" ? "Import FBX skeleton and weights" : extension=="open-fbx" ? "Import binary FBX · static meshes" : "Open MDX";
        return panel.RunModal() == 1 ? panel.Url?.Path : null;
    }

    public override void DidFinishLaunching(NSNotification notification)
    {
        _platform = new ApplePlatform();
        var path = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(p => p.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase));
        bool smoke = Environment.GetEnvironmentVariable("MDLVIS_SMOKE") == "1";
        if (smoke) path = Environment.GetEnvironmentVariable("MDLVIS_DEMO");
        _app = new App(_platform) { Icon = InspectorForm.EditorIcon, StartupTheme = InspectorForm.EditorTheme, MainForm = new InspectorForm(path, Pick) };
        var inspector = _app.MainForm;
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
        bool painted = false;
        if (smoke)
            _platform.View.PaintSurface += (_, frame) =>
            {
                if (painted || frame.Info.Width <= 0 || frame.Info.Height <= 0 ||
                    inspector.Title?.Contains("GeometryDemo.mdx") != true) return;
                painted = true;
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "mdlvis-frame"), "ok");
            };
        _app.Run();
    }

    public override bool ApplicationShouldTerminateAfterLastWindowClosed(NSApplication sender) => true;
}
