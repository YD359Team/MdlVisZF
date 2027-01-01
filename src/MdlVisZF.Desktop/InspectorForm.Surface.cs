using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Docking;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _material = new();
    private readonly Button _openUV = new() { Text = "UV" };
    private readonly Label _uvScope = new() { Docking = Dock.Fill, TextTrimming = TextTrimming.CharacterEllipsis };
    private bool _canEditUV;
    private readonly UVCanvas _uv = new();
    private readonly Button _uvCorners = new(), _uvStretch = new();
    private readonly Button _uvCoverage = new(), _uvFit = new();
    private readonly StackPanel _uvTools = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 3, Docking = Dock.Top,
        Padding = new(4), OverflowX = Overflow.Auto
    };

    private void SetupSurface(DockHost host, DockItem properties, Func<string,string?>? picker, Action<string,byte[]>? download)
    {
        _material.Click += (_, _) =>
        {
            if (_assets == null || _document == null || _activeMesh < 0) return;
            var document = _document;
            int id = _activeMesh;
            var textures = _assets.Textures;
            var edit=new MenuItem { Text="Material layers…" };
            edit.Click+=async (_,_)=>{
                if (document==_document && id==_activeMesh) await EditLayers(id);
            };
            List<MenuItem> items = [edit];
            for (uint i = 0; i < _assets.MaterialCount; i++)
            {
                uint material = i;
                int texture = _assets.PreviewTextureId(i);
                string name = texture < 0 ? "No preview" :
                    Path.GetFileName(Clean(textures[texture].Name).Replace('\\','/'));
                var item = new MenuItem { Text = $"M{i}   {name}", IsEnabled = i != _meshes[id].MaterialId };
                item.Click += (_, _) =>
                {
                    if (document == _document && id == _activeMesh && document.AssignMaterial(id, material))
                        RevealMove(id);
                };
                if (_assets.MaterialCount <= 20) items.Add(item);
                else
                {
                    if (i % 20 == 0) items.Add(new MenuItem { Text = $"M{i} – M{Math.Min((int)i+19, _assets.MaterialCount-1)}" });
                    items[^1].Items.Add(item);
                }
            }
            Popup(_material, items);
        };
        _uvFit.Docking = _uvCoverage.Docking = Dock.Right;
        var view = new DockPanel { Docking = Dock.Top, Height = 34, Children = { _uvFit, _uvCoverage, _uvScope } };
        var tab = new DockItem("uv", "UV", new DockPanel { Children = { _uvTools, view, _uv } }) { CanClose = false };
        host.DockTo(tab, DockPosition.Tabbed, properties);
        _showUV = () => host.Show(tab);
        _openUV.Click += (_, _) => host.Show(tab);
        void Apply(Matrix3x2 transform)
        {
            if (_document == null || _activeMesh < 0 || !_canEditUV) return;
            try
            {
                if (_document.TransformUV(_activeMesh, _view.VertexMode ? _view.Vertices : null, transform))
                    RevealMove(_activeMesh);
            }
            catch (ArgumentOutOfRangeException) { _editStatus.Text = "UV coordinates out of range"; }
        }
        void Tool(string text, Matrix3x2 transform)
        {
            var button = new Button { Text = text };
            if (text == "Flip U") EditorIcons.Set(button, EditorIcons.FlipU, text);
            if (text == "Flip V") EditorIcons.Set(button, EditorIcons.FlipV, text);
            if (text == "90°") EditorIcons.Set(button, EditorIcons.Rotate, text, "Rotate UV · 90°");
            button.Click += (_, _) => Apply(transform);
            _uvTools.Children.Add(button);
        }
        var done = new Button { Text = "Done" };
        done.Click += (_, _) => host.Show(properties);
        _uvTools.Children.Add(done);
        SetupPaint(picker,download);
        SetupIslands();
        var center = new Vector2(.5f);
        Tool("Flip U", Matrix3x2.CreateScale(-1, 1, center));
        Tool("Flip V", Matrix3x2.CreateScale(1, -1, center));
        EditorIcons.Set(_uvCorners,EditorIcons.Vertex,"UV corners","Pick and drag individual UV corners · Shift to toggle");
        EditorIcons.Set(_uvStretch,"M2 19L10 3L22 19Z M5 13H17 M8 8H14 M10 3L9 19 M10 3L16 19",
            "UV stretch","Show UV distortion · Green below 1.25× · Red from 2×");
        _uvTools.Children.Add(_uvCorners);
        _uvTools.Children.Add(_uvStretch);
        EditorIcons.Set(_uvCoverage,EditorIcons.Texture,"UV coverage","Show texture only under selected faces or the whole mesh · Base tile");
        EditorIcons.Set(_uvFit,EditorIcons.Fit,"Fit UV","Reset UV view · Wheel zooms · Middle drag pans");
        _uvFit.Click += (_,_) => _uv.Fit();
        _uvCoverage.Click += (_,_) => { _uv.Coverage = !_uv.Coverage; RefreshSurface(); };
        _uvCorners.Click += (_,_) => { _uv.CornerMode = !_uv.CornerMode; RefreshSurface(); };
        _uvStretch.Click += (_,_) => { _uv.ShowStretch = !_uv.ShowStretch; RefreshSurface(); };
        _uv.CornersPicked += rows =>
        {
            if (_document == null || _activeMesh < 0) return;
            if (!_view.VertexMode) _view.SetVertexMode(true);
            _view.SelectMode(WireView.Element.Vertex);
            _view.Vertices.UnionWith(rows);
            UpdateEditBar();
            _view.RefreshVertices();
            _view.Focus();
        };
        Tool("90°", new Matrix3x2(0, 1, -1, 0, 1, 0));
        Tool("½", Matrix3x2.CreateScale(.5f, center));
        Tool("2×", Matrix3x2.CreateScale(2, center));
        StyleToolbar(_uvTools);
        _uv.Moved += delta => Apply(Matrix3x2.CreateTranslation(delta));
    }

    private void RefreshSurface()
    {
        var mesh = (uint)_activeMesh < _meshes.Count ? _meshes[_activeMesh] : null;
        _material.IsVisible = mesh != null;
        _material.IsEnabled = _document != null && mesh != null && _assets is { Warning: null };
        _material.Text = $"M{mesh?.MaterialId} ›";
        _material.ToolTip = "Edit layers or assign a material to this geoset";
        _openUV.IsVisible = mesh != null && !mesh.UV.IsEmpty;
        var selection = _view.VertexMode ? _view.Vertices : null;
        _canEditUV = _document != null && _openUV.IsVisible && selection?.Count != 0;
        foreach (var tool in _uvTools.Children.OfType<Button>().Skip(1)) tool.IsEnabled = _canEditUV;
        _uvCorners.IsEnabled = _layoutUV.IsEnabled = _document != null && _openUV.IsVisible;
        _uvFit.IsEnabled = _uvStretch.IsEnabled = _openUV.IsVisible;
        EditorIcons.Active(_uvCorners,_uv.CornerMode);
        EditorIcons.Active(_uvStretch,_uv.ShowStretch);
        _uvScope.Text = mesh == null ? "Select a geoset in 3D View" :
            mesh.UV.IsEmpty ? "No UV coordinates" : _document == null ? "Read only" :
            selection?.Count == 0 ? "Click an island or select in 3D" :
            $"G{_activeMesh} · {(selection == null ? "Whole mesh" : $"{selection.Count} vertices")} · Click island / drag";
        if (_openUV.IsVisible && _uv.CornerMode && _document != null)
            _uvScope.Text = $"{selection?.Count ?? 0} rows · Click cycles · Shift adds · Drag";
        if (_openUV.IsVisible && _uv.ShowStretch)
            _uvScope.Text = "Stretch · Green <1.25× · Red ≥2×";
        int texture = mesh == null ? -1 : _assets?.PreviewTextureId(mesh.MaterialId) ?? -1;
        _uvCoverage.IsEnabled = _openUV.IsVisible && _images.ContainsKey(texture);
        EditorIcons.Active(_uvCoverage,_uv.Coverage && _uvCoverage.IsEnabled);
        RefreshBrush(texture);
        _uv.Bind(mesh, _images.GetValueOrDefault(texture), selection, _canEditUV, _layoutUV.IsEnabled, _view.Faces, _view.Edges);
    }
}
