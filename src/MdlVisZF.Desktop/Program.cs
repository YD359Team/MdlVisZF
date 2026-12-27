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
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Docking = Dock.Top,
            Children = { previous, next, analyze, reset, lod }
        };
        var details = new StackPanel
        {
            Orientation = Orientation.Vertical, Docking = Dock.Right, Spacing = 8,
            Padding = new(12), Children = { _page, _rows }
        };
        Content = new DockPanel
        {
            Padding = new(20),
            Children = { open, _summary, navigation, _stats, details, _view }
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
        try
        {
            using var file = File.OpenRead(path);
            _index = MdxIndex.Read(file);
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
            .Where(m => m.Indices.Length > 0).ToArray();
        _view.SetMeshes(visible, _meshes, reset);
        string level = lod < 0 ? "" : $"LOD {lod}   •   ";
        _stats.Text = visible.Length == 0 ? "No triangles at this level." :
            $"{level}{visible.Length} geosets   •   {visible.Sum(m => m.Positions.Length):N0} vertices   •   " +
            $"{visible.Sum(m => m.Indices.Length) / 3:N0} triangles     |     MMB orbit   ·   Shift + MMB pan   ·   Wheel zoom";
    }

    private void ShowPage(int start)
    {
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
