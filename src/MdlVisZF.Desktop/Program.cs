using MdlVisZF.Core;
using ZeppelinForms;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Windows;

namespace MdlVisZF.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        App app = new(new WindowsPlatform()) { MainForm = new InspectorForm(args.FirstOrDefault()) };
        app.Run();
    }
}

internal sealed class InspectorForm : Form
{
    private readonly Label _summary = new() { Text = "Select a binary Warcraft III model.", Docking = Dock.Top };
    private readonly StackPanel _rows = new() { Orientation = Orientation.Vertical, Spacing = 4 };
    private readonly Label _page = new() { Docking = Dock.Top };
    private MdxIndex? _index;
    private int _start;
    private const int PageSize = 10;

    private readonly WireView _view = new();
    private readonly Label _stats = new() { Docking = Dock.Top };
    private IReadOnlyList<Geoset> _meshes = [];
    private int[] _levels = [];
    private int _level;
    private ModelAssets? _assets;
    private readonly Label _resource = new() { Docking = Dock.Top };
    private bool _textures;
    private int _texture = -1;
    private HashSet<uint>? _filter;

    public InspectorForm(string? initialPath)
    {
        Title = "MdlVisZF  •  MDX inspector";
        Size = new Size(1140, 760);
        var open = new PrimaryButton { Text = "Open MDX…", Docking = Dock.Top };
        var previous = new Button { Text = "Previous" };
        var next = new Button { Text = "Next" };
        open.Click += (_, _) => OpenModel();
        var analyze = new Button { Text = "Run trusted analyzer DLL…" };
        analyze.Click += async (_, _) =>
        {
            if (_index is not { } model)
            {
                await MessageBox.ShowAsync(this, "Open an MDX file first.");
                return;
            }

            string? dll = FileDialog.OpenFile(this, new FileDialogOptions
            {
                Title = "Select only a trusted DLL. It will run with your permissions.",
                Filters = [new FileFilter("C# analyzer", "dll")]
            });
            if (string.IsNullOrEmpty(dll)) return;
            string report;
            try
            {
                report = AnalyzerHost.RunTrusted(dll, model);
            }
            catch (Exception ex)
            {
                report = $"Analyzer failed: {ex.GetBaseException().Message}";
            }
            await MessageBox.ShowAsync(this, report);
        };
        previous.Click += (_, _) => ShowPage(_start - PageSize);
        next.Click += (_, _) => ShowPage(_start + PageSize);
        var reset = new Button { Text = "Fit view" };
        reset.Click += (_, _) => _view.ResetCamera();
        var lod = new Button { Text = "Next LOD" };
        lod.Click += (_, _) =>
        {
            if (_levels.Length < 2) return;
            _level = (_level + 1) % _levels.Length;
            RefreshView();
        };
        var textures = new Button { Text = "Textures" };
        var chunks = new Button { Text = "Chunks" };
        var clear = new Button { Text = "Show all" };
        textures.Click += (_, _) => SwitchPanel(true);
        chunks.Click += (_, _) => SwitchPanel(false);
        clear.Click += (_, _) => ClearFilter();
        var tabs = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { chunks, textures, clear }
        };
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Docking = Dock.Top,
            Children = { previous, next, analyze, reset, lod }
        };
        var details = new StackPanel
        {
            Orientation = Orientation.Vertical, Docking = Dock.Right, Spacing = 8,
            Padding = new(12), Children = { tabs, _page, _rows }
        };
        Content = new DockPanel
        {
            Padding = new(20),
            Children = { open, _summary, navigation, _stats, _resource, details, _view }
        };
        if (!string.IsNullOrWhiteSpace(initialPath)) LoadModel(initialPath);
    }

    private void OpenModel()
    {
        string? path = FileDialog.OpenFile(this, new FileDialogOptions
        {
            Title = "Inspect MDX", Filters = [new FileFilter("Warcraft III model", "mdx")]
        });
        if (!string.IsNullOrEmpty(path)) LoadModel(path);
    }

    private void LoadModel(string path)
    {
        Title = "MdlVisZF  •  MDX inspector";
        _meshes = [];
        _levels = [];
        _level = 0;
        _view.SetMeshes([], [], true);
        _filter = null;
        _texture = -1;
        _assets = null;
        _resource.Text = "";
        _stats.Text = "";
        try
        {
            using var file = File.OpenRead(path);
            _index = MdxIndex.Read(file);
            _assets = ModelAssets.Read(file, _index);
            _resource.Text = _assets.Warning ?? "";
            _summary.Text = $"{Path.GetFileName(path)}    •    Version {_index.Version}    •    {_index.Chunks.Count} chunks";
            ShowPage(0);
            try
            {
                _meshes = MdxGeometry.Read(file, _index);
                _levels = _meshes.Select(m => m.LevelOfDetail).Where(l => l >= 0).Distinct().Order().ToArray();
                _level = 0;
                RefreshView(reset: true);
                if (_meshes.Any(m => m.Indices.Length > 0))
                    Title = $"MdlVisZF  •  MDX inspector  •  {Path.GetFileName(path)}";
            }
            catch (InvalidDataException ex)
            {
                _stats.Text = $"Index only  •  {ex.Message}";
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _index = null;
            _rows.Children.Clear();
            _page.Text = "";
            _summary.Text = ex.Message;
        }
    }

    private void RefreshView(bool reset = false)
    {
        int lod = _levels.Length == 0 ? -1 : _levels[_level];
        var visible = _meshes.Where(m => m.LevelOfDetail < 0 || m.LevelOfDetail == lod)
            .Where(m => m.Indices.Length > 0 && (_filter == null || _filter.Contains(m.MaterialId))).ToArray();
        _view.SetMeshes(visible, _meshes, reset);
        string level = lod < 0 ? "" : $"LOD {lod}   •   ";
        _stats.Text = visible.Length == 0 ? "No triangles at this level." :
            $"{level}{visible.Length} geosets   •   {visible.Sum(m => m.Positions.Length):N0} vertices   •   " +
            $"{visible.Sum(m => m.Indices.Length) / 3:N0} triangles     |     MMB orbit   ·   Shift + MMB pan   ·   Wheel zoom";
    }

    private void SwitchPanel(bool textures)
    {
        _textures = textures;
        if (!textures) ClearFilter();
        ShowPage(0);
    }

    private void ClearFilter()
    {
        _texture = -1;
        _filter = null;
        _resource.Text = _assets?.Warning ?? "";
        if (_meshes.Count > 0) RefreshView();
    }

    private void InspectTexture(int id)
    {
        if (_assets == null) return;
        if (_texture == id) { ClearFilter(); return; }
        _texture = id;
        var entry = _assets.Textures[id];
        var links = _assets.Uses.Where(u => u.Texture == id).ToArray();
        _filter = links.Length == 0 ? null : links.Select(u => (uint)u.Material).ToHashSet();
        string summary = links.Length == 0 ? "No static links, showing all" :
            string.Join(", ", links.Take(4).Select(u => $"M{u.Material}/L{u.Layer}/S{u.Slot}")) +
            (links.Length > 4 ? $" +{links.Length - 4}" : "");
        string name = new(entry.Name.Select(c => char.IsControl(c) ? '?' : c).ToArray());
        _resource.Text = $"T{id}   {name}   |   Wrap {entry.Flags & 3}   |   {summary}";
        if (_meshes.Count > 0) RefreshView();
    }

    private void ShowTextures(int start)
    {
        if (_assets == null || start < 0 || (start != 0 && start >= _assets.Textures.Count)) return;
        _start = start;
        _rows.Children.Clear();
        int count = _assets.Textures.Count;
        int end = Math.Min(start + PageSize, count);
        _page.Text = count == 0 ? "No texture entries" : $"{start + 1}–{end} / {count} textures   •   {_assets.MaterialCount} materials";
        if (_assets.Warning is { } warning) _rows.Children.Add(new Label { Text = warning });
        for (int i = start; i < end; i++)
        {
            int id = i;
            string name = _assets.Textures[i].Name.Replace('\\', '/').Split('/')[^1];
            name = new string(name.Select(c => char.IsControl(c) ? '?' : c).ToArray());
            if (name.Length > 30) name = name[..25] + "…" + name[^4..];
            var button = new Button { Text = $"T{i}   {name}" };
            button.Click += (_, _) => InspectTexture(id);
            _rows.Children.Add(button);
        }
    }

    private void ShowPage(int start)
    {
        if (_textures) { ShowTextures(start); return; }
        if (_index is null || start < 0 || start >= _index.Chunks.Count) return;
        _start = start;
        _rows.Children.Clear();
        int end = Math.Min(start + PageSize, _index.Chunks.Count);
        _page.Text = $"{start + 1}–{end}    /    Tag  ·  Data offset  ·  Bytes";
        foreach (var chunk in _index.Chunks.Skip(start).Take(PageSize))
        {
            string tag = string.Concat(chunk.Tag.Select(c => c is >= ' ' and <= '~' ? c : '?'));
            _rows.Children.Add(new Label { Text = $"{tag}     0x{chunk.DataOffset:X8}     {chunk.Size:N0}" });
        }
    }
}
