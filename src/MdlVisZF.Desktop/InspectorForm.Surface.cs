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
    private readonly Label _uvScope = new() { Docking = Dock.Top };
    private bool _canEditUV;
    private readonly UVCanvas _uv = new();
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
        var tab = new DockItem("uv", "UV", new DockPanel { Children = { _uvTools, _uvScope, _uv } }) { CanClose = false };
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
        _layoutUV.IsEnabled = _document != null && _openUV.IsVisible;
        _uvScope.Text = mesh == null ? "Select a geoset in 3D View" :
            mesh.UV.IsEmpty ? "No UV coordinates" : _document == null ? "Read only" :
            selection?.Count == 0 ? "Click an island or select in 3D" :
            $"G{_activeMesh} · {(selection == null ? "Whole mesh" : $"{selection.Count} vertices")} · Click island / drag";
        int texture = mesh == null ? -1 : _assets?.PreviewTextureId(mesh.MaterialId) ?? -1;
        RefreshBrush(texture);
        _uv.Bind(mesh, _images.GetValueOrDefault(texture), selection, _canEditUV, _layoutUV.IsEnabled, _view.Faces, _view.Edges);
    }
}
