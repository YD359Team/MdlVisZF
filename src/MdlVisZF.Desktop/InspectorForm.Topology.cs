using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;
using Element = MdlVisZF.Desktop.WireView.Element;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly StackPanel _topology = new()
    {
        Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 4,
        Margin = new(8, 2), OverflowX = Overflow.Auto, IsVisible = false
    };
    private readonly Button _duplicate = new() { Text = "Duplicate" };
    private readonly Button _merge = new() { Text = "Merge M" };
    private readonly Button _fill = new() { Text = "Face F" };
    private readonly Button _extrude = new() { Text = "Extrude E" };
    private readonly Dictionary<Element,Button> _modes = [];
    private Func<Vector3> _readDelta = () => default;

    private void SetupTopology()
    {
        EditorIcons.Set(_duplicate, EditorIcons.Copy, "Duplicate", "Duplicate · Shift+D");
        EditorIcons.Set(_merge, EditorIcons.Merge, "Merge M", "Merge · M");
        EditorIcons.Set(_fill, EditorIcons.Fill, "Face F", "Create face · F");
        EditorIcons.Set(_extrude, EditorIcons.Extrude, "Extrude E", "Extrude · E");
        var mirror = new Button { Text = "Mirror ›", ToolTip = "Mirror G/R/S to matching vertices across a model axis" };
        mirror.Click += (_,_) =>
        {
            List<MenuItem> options = [];
            foreach (int axis in new[] { -1,0,1,2 })
            {
                string label = axis < 0 ? "Off" : $"{"XYZ"[axis]} = 0";
                var item = new MenuItem { Text = label };
                item.Click += (_,_) =>
                {
                    _view.MirrorAxis = axis;
                    mirror.Text = axis < 0 ? "Mirror ›" : $"Mirror {"XYZ"[axis]} ›";
                    EditorIcons.Active(mirror,axis >= 0);
                    _view.Focus();
                };
                options.Add(item);
            }
            Popup(mirror,options);
        };
        _topology.Children.Add(mirror);
        foreach (var mode in Enum.GetValues<Element>())
        {
            var button = new Button();
            _modes.Add(mode, button);
            button.Click += (_,_) => SwitchMode(mode);
            _vertexBar.Children.Add(button);
        }
        foreach (var (button,key) in new[] { (_duplicate,Key.D),(_merge,Key.M),(_fill,Key.F),(_extrude,Key.E) })
        {
            button.Click += (_,_) => VertexCommand(key);
            _topology.Children.Add(button);
        }
    }

    private void SwitchMode(Element mode)
    {
        if (_view.Mode3D != mode) _view.SelectMode(mode);
        UpdateEditBar();
        _view.Focus();
    }

    private void UpdateTopology()
    {
        _topology.IsVisible = _view.VertexMode && _activeMesh >= 0;
        if (!_view.VertexMode) return;
        var mode = _view.Mode3D;
        foreach (var (item,button) in _modes)
        {
            EditorIcons.Set(button, item switch
            {
                Element.Vertex => EditorIcons.Vertex,
                Element.Edge => EditorIcons.Edge,
                _ => EditorIcons.Face
            }, (item == mode ? "• " : "") + $"{(int)item+1} {item}", $"{item} selection · {(int)item+1}");
            EditorIcons.Active(button, item == mode);
        }
        int n = _view.Vertices.Count;
        _merge.IsVisible = _fill.IsVisible = mode == Element.Vertex;
        _extrude.IsVisible = mode == Element.Face;
        _duplicate.IsVisible = mode != Element.Edge;
        _duplicate.IsEnabled = _extrude.IsEnabled = n > 0;
        _merge.IsEnabled = n >= 2;
        _fill.IsEnabled = n >= 3;
        if (mode == Element.Edge)
        {
            _copy.IsEnabled = _cut.IsEnabled = false;
            _selectedCount.Text = $"G{_activeMesh} · {_view.Edges.Count} edges";
            _editStatus.Text = "Delete removes adjacent triangles · G R S transforms endpoints";
        }
        if (mode == Element.Face)
        {
            _selectedCount.Text = $"G{_activeMesh} · {_view.Faces.Count} faces";
            _editStatus.Text = "E extrudes along X/Y/Z · zero uses the region normal";
        }
        if (_activeMesh < 0) _selectedCount.Text = "Pick a mesh";
    }

    private void SelectResult(int[] rows)
    {
        _view.SelectMode(Element.Vertex);
        _view.Vertices.UnionWith(rows);
        RevealMove(_activeMesh);
    }

    private bool TopologyCommand(Key key, ModelDocument doc, int id)
    {
        var mode = _view.Mode3D;
        var vertices = _view.Vertices;
        var faces = _view.Faces;
        switch (key)
        {
            case Key.D when mode != Element.Edge:
                SelectResult(doc.DuplicateVertices(id, vertices, mode == Element.Face ? faces : null));
                break;
            case Key.D:
                throw new InvalidOperationException("Choose vertices or faces to duplicate.");
            case Key.M when mode == Element.Vertex:
                SelectResult([doc.MergeVertices(id,vertices)]);
                break;
            case Key.E when mode == Element.Face:
                SelectResult(doc.ExtrudeFaces(id,faces,_readDelta()));
                break;
            case Key.F when mode == Element.Vertex:
                doc.CreateFace(id,vertices);
                RevealMove(id);
                break;
            case Key.C or Key.X when mode == Element.Edge:
                throw new InvalidOperationException("MDX stores triangles. Select faces to copy or cut.");
            case Key.X or Key.Delete when mode != Element.Vertex:
                doc.DeleteFaces(id,mode == Element.Face ? faces : _view.AdjacentFaces(_meshes[id]), cut: key == Key.X);
                _view.ClearElements();
                RevealMove(id);
                break;
            default: return false;
        }
        return true;
    }
}
