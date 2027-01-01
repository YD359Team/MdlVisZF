using MdlVisZF.Core;
using MdlVisZF.Desktop;
using System.Runtime.CompilerServices;
using ZeppelinForms;
using ZeppelinForms.Linux;

IPlatform platform = args.Contains("--headless") ? new ZeppelinForms.Headless.HeadlessPlatform() : LinuxPlatform.Create();
var form = new InspectorForm(null);
var app = new App(platform) { MainForm = form, StartupTheme = InspectorForm.EditorTheme };
var demo = File.ReadAllBytes(args[0]);
form.Shown += async (_, _) =>
{
    try
    {
        WireView.CheckParticleRendering();
        WireView.CheckScreenshots();
        if (platform is ZeppelinForms.Headless.HeadlessPlatform) form.CheckEditorControls(demo);
        await form.CheckReplacements(demo);
        Environment.Exit(0);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        Environment.Exit(1);
    }
};
app.Run();
return 1;

namespace MdlVisZF.Desktop
{
    internal sealed partial class InspectorForm
    {
        internal void CheckEditorControls(byte[] demo)
        {
            _left.CheckNewControls();
            _left.CheckParticleControls();
            _left.CheckExportTools(demo);
        }

        internal async Task CheckReplacements(byte[] demo)
        {
            var watched = new List<(string Kind, WeakReference Reference)>();
            var cube = StarterModel.Cube();
            for (int i = 0; i < 12; i++)
            {
                _left.WatchModel(demo, false, watched);
                await Task.Delay(60);
                _left.WatchModel(cube, true, watched);
                await Task.Delay(60);
            }
            _left.OpenEmpty();
            await Task.Delay(250);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var alive = watched.Where(w => w.Reference.IsAlive).ToArray();
            Console.WriteLine($"Scene replacements: {alive.Length}/{watched.Count} old objects retained after 24 loads.");
            GC.KeepAlive(this);
            if (alive.Length > 0) throw new Exception(string.Join(", ", alive.GroupBy(w => w.Kind)
                .Select(g => $"{g.Key} x {g.Count()}")));
        }
    }

    internal sealed partial class SceneEditor
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void WatchModel(byte[] bytes, bool animate, List<(string, WeakReference)> watched)
        {
            using var stream = new MemoryStream(bytes, false);
            LoadModel("fixture.mdx", stream);
            var doc = _document ?? throw new Exception("Missing fixture document");
            if (animate) _view.JumpTo(350);
            else if (_images.Count != 2) throw new Exception("Expected two demo textures");
            if (!ReferenceEquals(doc.Motion, _view.Motion)) throw new Exception("Duplicate skeleton");
            void Watch(object target) => watched.Add((target.GetType().Name, new WeakReference(target)));
            Watch(doc);
            Watch(doc.Motion);
            Watch(_assets!);
            Watch(_meshes.First());
            foreach (var image in _images.Values) Watch(image);
        }

        internal void OpenEmpty()
        {
            using var empty = new MemoryStream(StarterModel.Empty(), false);
            LoadModel("empty.mdx", empty);
            if (_document == null || _meshes.Count != 0) throw new Exception("Expected an empty document");
        }
    }
}
