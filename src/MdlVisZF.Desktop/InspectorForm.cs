using MdlVisZF.Core;
using ZeppelinForms;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Forms.Controls.Tree;
using ZeppelinForms.Forms.Controls.Docking;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    internal static ZeppelinForms.Theming.Theme EditorTheme
    {
        get
        {
            var theme = ZeppelinForms.Theming.Themes.FluentDark.WithAccent(new Color(52, 207, 183));
            return theme.WithColors(theme.Colors with
            {
                Background = new(18,24,34), Surface = new(33,43,59),
                SurfaceHover = new(52,69,92), SurfacePressed = new(32,84,92),
                Border = new(64,78,99), Text = new(239,244,251), TextSecondary = new(180,198,219),
                TextDisabled = new(130,146,165), ControlFill = new(43,55,72),
                ControlStroke = new(72,88,109), ControlStrokeSecondary = new(51,66,85),
                Selection = new(32,94,100), ScrollThumb = new(124,147,172)
            });
        }
    }

    internal static void StyleToolbar(StackPanel strip)
    {
        foreach (var button in strip.Children.OfType<Button>())
        {
            if (button.Icon != null) continue;
            button.Padding = new(8, 4);
            if (button is PrimaryButton) continue;
            button.BackgroundColor = new(38, 44, 53);
            button.HoverBackgroundColor = new(55, 67, 79);
            button.PressedBackgroundColor = new(49, 80, 82);
            button.BorderColor = new(0, 0, 0, 0);
        }
    }

    private readonly Label _summary = new() { Text = "Open a Warcraft III model", TextTrimming = TextTrimming.CharacterEllipsis, HorizontalContentAlign = HorizontalContentAlignment.Left };
    private readonly StackPanel _rows = new() { Orientation = Orientation.Vertical, Spacing = 4 };
    private readonly Label _page = new() { Docking = Dock.Top };
    private MdxIndex? _index;
    private int _start;
    private const int PageSize = 10;

    partial void SetupFolders(DockHost host, DockItem outline, DockItem viewport, Func<string, string?>? nativePicker);
    partial void StartLookup();
    partial void CancelLookup();
    private readonly Dictionary<int, string> _gameSource = [];

    private readonly WireView _view = new();
    private readonly Button _lod = new() { Text = "Next LOD", IsVisible = false };
    private readonly Button _clear = new() { Text = "Show all", IsVisible = false };
    private readonly Label _stats = new() { HorizontalContentAlign = HorizontalContentAlignment.Left, TextColor = new(184, 203, 224) };
    private IReadOnlyList<Geoset> _meshes = [];
    private int[] _levels = [];
    private int _level;
    private ModelAssets? _assets;
    private readonly Label _resource = new() { Docking = Dock.Top };
    private HashSet<uint>? _filter;

    public SceneEditor(InspectorForm owner, bool second, string? initialPath, Func<string, string?>? nativePicker = null, Action<string, byte[]>? download = null)
    {
        _owner = owner;
        _second = second;
        _splitButton.IsVisible = !second;
        _splitButton.Click += (_, _) => owner.ToggleSplit();
        _copyMesh.Click += (_, _) => CopyGeometry();
        _pasteMesh.Click += (_, _) => PasteGeometry();
        _owner.ClipboardChanged += UpdateTransfer;
        var open = new PrimaryButton { Text = "Open MDX…" };
        var create = new Button { Text = "New model", Docking = Dock.Left };
        EditorIcons.Set(open, EditorIcons.Open, "Open MDX…");
        EditorIcons.Active(open, true);
        EditorIcons.Set(create, EditorIcons.New, "New model");
        EditorIcons.Set(_splitButton, EditorIcons.Split, "Split", "Split view · Show scene B");
        EditorIcons.Set(_undo, EditorIcons.Undo, "Undo", "Undo · Ctrl+Z");
        EditorIcons.Set(_redo, EditorIcons.Redo, "Redo", "Redo · Ctrl+Y");
        EditorIcons.Set(_export, EditorIcons.Export, "Export MDX copy");
        EditorIcons.Set(_copyMesh, EditorIcons.Copy, "Copy mesh", "Copy mesh to other scene · Ctrl+C");
        EditorIcons.Set(_pasteMesh, EditorIcons.Paste, "Paste mesh", "Paste mesh into this scene · Ctrl+V");
        EditorIcons.Set(_detach, EditorIcons.Close, "Detach", "Detach texture ZIP");
        create.Click += async (_,_) => await CreateAsync(false);
        SetupCreation();
        _owner.Closed += (_, _) => _view.Pause();
        var previous = new Button { Text = "Previous" };
        var next = new Button { Text = "Next" };
        open.Click += async (_, _) =>
        {
            try
            {
                if (!await MayReplaceAsync()) return;
                if (nativePicker != null)
                {
                    if (nativePicker("mdx") is { } path) LoadModel(path);
                    return;
                }
                var selected = await FileDialog.PickFileAsync(_owner, new FileDialogOptions
                {
                    Title = "Inspect MDX", Filters = [new FileFilter("Warcraft III model", "mdx")]
                });
                if (selected == null) return;
                await using var stream = await selected.OpenReadAsync();
                LoadModel(selected.Name, stream);
            }
            catch (Exception ex)
            {
                await MessageBox.ShowAsync(_owner, ex.Message);
            }
        };
        var analyze = new MenuItem { Text = "Analyzer DLL…" };
        analyze.Click += async (_, _) =>
        {
            if (_index is not { } model)
            {
                await MessageBox.ShowAsync(_owner, "Open an MDX file first.");
                return;
            }

            string? dll = nativePicker != null ? nativePicker("dll") : FileDialog.OpenFile(_owner, new FileDialogOptions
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
            await MessageBox.ShowAsync(_owner, report);
        };
        previous.Click += (_, _) => ShowPage(_start - PageSize);
        next.Click += (_, _) => ShowPage(_start + PageSize);
        var reset = new Button { Text = "Fit view" };
        reset.Click += (_, _) => _view.ResetCamera();
        _lod.Click += (_, _) =>
        {
            if (_levels.Length < 2) return;
            if (_tree.SelectedNode?.Content is Entry { Kind: Kind.Mesh }) ClearSelection();
            _level = (_level + 1) % _levels.Length;
            RefreshView();
        };
        _clear.Click += (_, _) => ClearSelection();
        var tool = new Button { Text = "Select", ToolTip = "Left mouse tool · Select, Orbit or Pan" };
        void PointerIcon()
        {
            var path = _view.Tool switch
            {
                WireView.PointerTool.Orbit => EditorIcons.Orbit,
                WireView.PointerTool.Pan => EditorIcons.Pan,
                _ => EditorIcons.Select
            };
            EditorIcons.Set(tool, path, _view.Tool.ToString(), $"{_view.Tool} · Cycle Select / Orbit / Pan");
            EditorIcons.Active(tool, _view.Tool != WireView.PointerTool.Select);
        }
        PointerIcon();
        EditorIcons.Set(reset, EditorIcons.Fit, "Fit view");
        EditorIcons.Set(_lod, EditorIcons.Lod, "Next LOD", "Next level of detail");
        EditorIcons.Set(_clear, EditorIcons.Eye, "Show all", "Show all meshes");
        EditorIcons.Set(_loadTexture, EditorIcons.Image, "Load texture…");
        EditorIcons.Set(_mode, EditorIcons.Texture, "View: Textured", "Textured · Cycle viewport shading");
        tool.Click += (_, _) =>
        {
            _view.CycleTool();
            PointerIcon();
        };
        _view.OperationChanged += _ => PointerIcon();
        var plus = new MenuItem { Text = "Zoom in" };
        var minus = new MenuItem { Text = "Zoom out" };
        plus.Click += (_, _) => _view.Zoom(1);
        minus.Click += (_, _) => _view.Zoom(-1);
        SetupTextures(nativePicker, download);
        SetupPacks(nativePicker);
        Button[] navigation = [tool, reset, _lod, _clear, _mode, _view.GridButton(), _view.ProjectionButton(), _view.ViewButton()];
        var viewTools = ToolGroup();
        foreach (var button in navigation) viewTools.Children.Add(button);
        var viewportTools = new WrapPanel
        {
            Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 14, LineSpacing = 5,
            LineAlignment = CrossAxisAlignment.Center, Background = new(26,35,49), Padding = new(8,5),
            Children = { _gizmoTools, _rigTools, viewTools }
        };
        var actions = _actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, Docking = Dock.Right,
            OverflowX = Overflow.Auto, Children = { _copyMesh, _pasteMesh, _retarget, _undo, _redo, _export, _packButton, _detach }
        };
        var more = new Button { Text = "More ›" };
        var example = new MenuItem { Text = "Animated cube sample" };
        example.Click += async (_,_) => await CreateAsync(true);
        var zip = new MenuItem { Text = "Textures ZIP…" };
        zip.Click += async (_,_) => await _choosePack();
        var studio = new MenuItem { Text = "Disable studio lighting" };
        studio.Click += (_,_) =>
        {
            _view.ToggleStudio();
            studio.Text = _view.StudioEnabled ? "Disable studio lighting" : "Enable studio lighting";
        };
        var fx = new MenuItem { Text = "Add particle emitter" };
        fx.Click += (_,_) => AddEmitter();
        var diagnostics = new MenuItem { Text = "Model diagnostics" };
        diagnostics.Click += (_,_) => ShowDiagnostics();
        var importFbx=new MenuItem { Text="Import FBX · static meshes…" };
        importFbx.Click += async (_,_) => await ImportFbxAsync(nativePicker);
        var exportFbx=new MenuItem { Text="Export FBX · static meshes…" };
        exportFbx.Click += async (_,_) =>
        {
            if (_document is not { } doc) return;
            try
            {
                if (await SaveCopy(_owner,"Geometry","fbx",doc.ExportFbx,nativePicker,download))
                    _editStatus.Text="FBX · rest meshes and UV only";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
        };
        var rigFbx=new MenuItem { Text="Export FBX · skeleton and weights…" };
        rigFbx.Click += async (_,_) =>
        {
            if (_document is not { } doc) return;
            try
            {
                if (await SaveCopy(_owner,"Rig","fbx",doc.ExportRiggedFbx,nativePicker,download))
                    _editStatus.Text="FBX · rest skeleton and weights · no clips";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
        };
        var importRig=new MenuItem { Text="Import FBX · skeleton and weights…" };
        importRig.Click += async (_,_) => await ImportFbxAsync(nativePicker,true);
        var importActions=new MenuItem { Text="Import FBX · rig and clips…" };
        importActions.Click += async (_,_) => await ImportFbxAsync(nativePicker,true,true);
        var exportActions=new MenuItem { Text="Export FBX · rig and clips…" };
        exportActions.Click += async (_,_) =>
        {
            if (_document is not { } doc) return;
            try
            {
                if (await SaveCopy(_owner,"Animated","fbx",doc.ExportAnimatedFbx,nativePicker,download))
                    _editStatus.Text=$"FBX · {doc.Motion.Clips.Count} clips · baked at 30 fps";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
        };
        var component=new MenuItem { Text="Paste mesh with material" };
        component.Click += async (_,_) => await PasteWithMaterial();
        List<MenuItem> options = [example, zip, studio, fx, diagnostics, importFbx, exportFbx, component, rigFbx, importRig, importActions, exportActions, MenuItem.Separator, plus, minus];
        if (!OperatingSystem.IsBrowser()) options.Add(analyze);
        else if (initialPath != null)
        {
            var demo = new MenuItem { Text = "Reload demo" };
            demo.Click += async (_, _) => { if (await MayReplaceAsync()) LoadModel(initialPath); };
            options.Add(demo);
        }
        more.Click += (_,_) =>
        {
            component.IsEnabled=_document!=null && _owner.ClipboardMesh!=null;
            component.Text=_tree.SelectedNode?.Content is Entry { Kind:Kind.Joint }
                ? "Paste at bone with material" : "Paste mesh with material";
            Popup(more,options);
        };
        EditorIcons.Set(more, EditorIcons.More, "More ›", "More commands");
        actions.Children.Add(more);
        _retarget.Click += (_,_) => _owner.BeginRetarget(this);
        var details = new StackPanel
        {
            Orientation = Orientation.Vertical, Spacing = 8, Padding = new(12),
            Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { previous, next } }, _page, _rows }
        };
        var host = new DockHost();
        var scene = new DockPanel { Children = { viewportTools, _vertexBar, _view.MotionWorkspace() } };
        var viewport = new DockItem("viewport", "3D View", scene) { CanClose = false };
        var outline = new DockItem("outline", "Outliner", _tree) { CanClose = false };
        SetupEditing(nativePicker, download);
        foreach (var strip in new[] { actions, _vertexBar, _gizmoTools, _rigTools, viewTools })
            StyleToolbar(strip);
        var surface = new StackPanel
        {
            Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 3,
            OverflowX = Overflow.Auto, Children = { _material, _openUV, _loadTexture, _saveTexture }
        };
        StyleToolbar(surface);
        _resource.Margin = new(8, 2);
        _resource.TextTrimming = TextTrimming.CharacterEllipsis;
        var inspector = new DockPanel { Children = { _coordinates, _transform, _topology, surface, _resource, _properties } };
        var properties = new DockItem("properties", "Properties", inspector) { CanClose = false };
        var chunks = new DockItem("chunks", "Chunks", details) { CanClose = false };
        host.DockTo(viewport);
        host.DockTo(outline, DockPosition.Right, size: 0.275f);
        host.DockTo(properties, DockPosition.Bottom, outline, 0.42f);
        SetupSurface(host, properties, nativePicker, download);
        host.DockTo(chunks, DockPosition.Tabbed, properties);
        host.Show(properties);
        _showProperties = () => host.Show(properties);
        SetupFolders(host, outline, viewport, nativePicker);
        host.Show(outline);
        _showOutline = () => host.Show(outline);
        _tree.SelectionChanged += (_, node) => Inspect(node?.Content as Entry);
        _tree.NodeInvoked += (_, e) =>
        {
            if (e.Node.Content is not Entry { Kind: Kind.Clip } clip) return;
            e.Handled = true;
            _view.SelectClip(clip.Id, play: true);
        };
        _view.Picked += mesh =>
        {
            if (mesh == null) { ClearSelection(); return; }
            host.Show(outline);
            int index = 0;
            while (index < _meshes.Count && !ReferenceEquals(_meshes[index], mesh)) index++;
            if (index >= _nodesById.Count) return;
            var node = _nodesById[index];
            node.ExpandAncestors();
            _tree.SelectedNode = node;
        };
        var brand = _brand = new Label
        {
            Text = "MdlVisZF", TextColor = new(103, 226, 206), Docking = Dock.Left,
            Margin = new(4, 0, 14, 0)
        };
        open.Docking = Dock.Left;
        _splitButton.Margin = new(0,0,8,0);
        create.Margin = new(0,0,4,0);
        _summary.TextColor = new(204,218,235);
        _summary.Margin = new(12, 0);
        var header = _header = new DockPanel
        {
            Docking = Dock.Top, Padding = new(8, 6), Background = new(13,19,29),
            Children = { brand, _splitButton, create, open, actions, _summary }
        };
        var footer = new DockPanel
        {
            Docking = Dock.Bottom, Padding = new(10, 5), Background = new(13,19,29),
            Children = { _editStatus, _stats }
        };
        Root = new DockPanel
        {
            Children = { header, footer, host }
        };
        if (second)
        {
            using var empty = new MemoryStream(StarterModel.Empty(), false);
            LoadModel("Untitled.mdx", empty);
            _newModel = true;
            UpdateEditBar();
        }
        else if (!string.IsNullOrWhiteSpace(initialPath)) LoadModel(initialPath);
    }

    partial void ReturnToEditor();
    private Action? _showOutline;
    private bool _newModel;
    private bool? _archiveHd;

    private void LoadModel(string path, Stream? input = null, bool? archiveHd = null)
    {
        ReturnToEditor();
        _activeMesh = -1;
        _view.SetVertexMode(false);
        _newModel = false;
        _view.BindMotion(null);
        _archiveHd = archiveHd;
        if (!_second) _owner.Title = "MdlVisZF  •  Model editor";
        CancelLookup();
        _document = null;
        _saveTexture.IsVisible = false;
        _view.SetDiagnostics(null,null);
        _view.PreviewParticle(null);
        _images.Clear();
        _fixedImages.Clear();
        _redoImages.Clear();
        ResetPaint();
        if (_pack != null) _packButton.Text = "ZIP active…";
        _view.Bind(null, _images);
        _meshes = [];
        _lod.IsVisible = _clear.IsVisible = false;
        _levels = [];
        _level = 0;
        _view.EmptyDocument = false;
        _view.SetMeshes([], [], true);
        _filter = null;
        _view.Highlight(null);
        _tree.SelectedNode = null;
        _tree.Nodes.Clear();
        _nodesById.Clear();
        _properties.Children.Clear();
        _assets = null;
        _loadTexture.IsVisible = false;
        _resource.IsVisible = false;
        _resource.Text = "";
        _stats.Text = "";
        try
        {
            using var owned = input == null ? File.OpenRead(path) : null;
            Stream file = input ?? owned!;
            _index = MdxIndex.Read(file);
            _assets = ModelAssets.Read(file, _index);
            ReadDemoTextures(file);
            try { _view.BindMotion(MdxMotion.Read(file, _index)); }
            catch (InvalidDataException ex) { _view.BindMotion(null, ex.Message); }
            _resource.Text = _assets.Warning ?? "";
            _summary.Text = $"{Path.GetFileName(path)}     /     MDX {_index.Version}";
            ShowPage(0);
            try
            {
                if (file.Length <= ModelDocument.MaxEditBytes)
                    _document = new ModelDocument(file);
                _meshes = _document?.Meshes ?? MdxGeometry.Read(file, _index);
                _levels = _meshes.Where(m => m.Positions.Length > 0).Select(m => m.LevelOfDetail).Where(l => l >= 0).Distinct().Order().ToArray();
                _level = 0;
                RefreshView(reset: true);
                if (_meshes.Any(m => m.Indices.Length > 0))
                {
                    if (!_second) _owner.Title = $"MdlVisZF  •  Model editor  •  {Path.GetFileName(path)}";
                    if (OperatingSystem.IsBrowser()) Console.WriteLine($"Loaded {_meshes.Count} geosets");
                }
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
        PopulateTree();
        UpdateEditBar();
    }

    private void RefreshView(bool reset = false)
    {
        _lod.IsVisible = _levels.Length > 1;
        _clear.IsVisible = _filter != null;
        int lod = _levels.Length == 0 ? -1 : _levels[_level];
        var visible = _meshes.Where(m => m.LevelOfDetail < 0 || m.LevelOfDetail == lod)
            .Where(m => m.Positions.Length > 0 && (_filter == null || _filter.Contains(m.MaterialId))).ToArray();
        _view.EmptyDocument = _document != null && _meshes.Count == 0;
        _view.SetMeshes(visible, _meshes, reset, _document);
        string level = lod < 0 ? "" : $"LOD {lod}   •   ";
        _stats.Text = _view.EmptyDocument ? "Empty model" : visible.Length == 0 ? "No triangles at this level." :
            $"{level}{visible.Length} geosets   •   {visible.Sum(m => m.Positions.Length):N0} vertices   •   " +
            $"{visible.Sum(m => m.Indices.Length) / 3:N0} triangles";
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
