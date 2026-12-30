using System.Numerics;
using System.Globalization;
using ZeppelinForms.Forms.Controls.Text;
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
    private readonly Button _linked = new();
    private readonly Button _splitFaces = new();
    private readonly Button _projectFaces = new();
    private readonly Button _duplicate = new() { Text = "Duplicate" };
    private readonly Button _merge = new() { Text = "Merge M" };
    private readonly Button _fill = new() { Text = "Face F" };
    private readonly Button _extrude = new() { Text = "Extrude E" };
    private readonly Button _loopCut=new() { Text="Loop Cut", ToolTip="Ctrl+R · Cut perpendicular to one edge" };
    private float _cutFraction=.5f;
    private readonly Button _inset=new();
    private float _insetFraction=.2f;
    private readonly Button _weld=new() { Text="Weld",ToolTip="W · Merge matching rows within distance, preserving seams and weights" };
    private readonly Button _individual=new() { Text="Individual",ToolTip="Extrude each triangle along its own normal" };
    private readonly TextBox _weldDistance=new() { Width=76,Text="0",AccessibleName="Weld distance",ToolTip="Maximum distance · 0 matches identical positions" };
    private readonly TextBox _faceDistance=new() { Width=76,Text="0",AccessibleName="Individual extrusion distance",ToolTip="Signed normal distance · 0 uses ¼ of each shortest edge" };
    private readonly Dictionary<Element,Button> _modes = [];
    private Func<Vector3> _readDelta = () => default;

    private void SetupTopology()
    {
        EditorIcons.Set(_linked, "M9 15L15 9 M7 11L4 14C0 18 6 24 10 20L13 17 M11 7L14 4C18 0 24 6 20 10L17 13",
            "Select linked L", "Select connected rows up to seams · L");
        _linked.Click += (_,_) => VertexCommand(Key.L);
        EditorIcons.Set(_splitFaces, "M2 3H10L2 20Z M22 21H14L22 4Z M8 12H16 M10 10L8 12L10 14 M14 10L16 12L14 14",
            "Split faces Y", "Separate faces in place · Y");
        _splitFaces.Click += (_,_) => VertexCommand(Key.Y);
        EditorIcons.Set(_projectFaces, "M2 4L9 2L15 5L22 3V20L15 22L9 19L2 21Z M9 2V19 M15 5V22",
            "Planar unwrap U", "Project selected faces and split their boundary · U");
        _projectFaces.Click += (_,_) => VertexCommand(Key.U);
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
        // Keep the primary operations in reach on narrow inspectors.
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
        EditorIcons.Set(_inset,"M2 2H22V22H2Z M7 7H17V17H7Z M2 2L7 7 M22 2L17 7 M22 22L17 17 M2 22L7 17",
            "Inset I","Inset polygon · I repeats the last percentage");
        _inset.Click+=(_,_)=>{
            List<MenuItem> items=[];
            foreach (int percent in new[]{10,20,33,50,75})
            {
                var option=new MenuItem { Text=$"Inset {percent}%" };
                option.Click+=(_,_)=>{
                    _insetFraction=percent/100f;
                    VertexCommand(Key.I);
                };
                items.Add(option);
            }
            Popup(_inset,items);
        };
        _topology.Children.Add(_inset);
        _topology.Children.Add(_splitFaces);
        _topology.Children.Add(_projectFaces);
        SetupSelection();
        _loopCut.Click+=(_,_)=>{
            List<MenuItem> options=[];
            foreach (int percent in new[]{25,50,75})
            {
                var option=new MenuItem { Text=$"Cut {percent}%" };
                option.Click+=(_,_)=>{ _cutFraction=percent/100f; VertexCommand(Key.R); };
                options.Add(option);
            }
            Popup(_loopCut,options);
        };
        _topology.Children.Add(_loopCut);
        _weld.Click+=(_,_)=>VertexCommand(Key.W);
        _individual.Click+=(_,_)=>VertexCommand(Key.E,true);
        _topology.Children.Add(_weld);
        _topology.Children.Add(_weldDistance);
        _topology.Children.Add(_individual);
        _topology.Children.Add(_faceDistance);
        _topology.Children.Add(mirror);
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
        _grow.IsEnabled = _shrink.IsEnabled = _linked.IsEnabled = n > 0;
        _edgeLoop.IsVisible = _edgeRing.IsVisible = _edgeSlide.IsVisible = _cutSeam.IsVisible = mode == Element.Edge;
        _edgeLoop.IsEnabled = _edgeRing.IsEnabled = _view.Edges.Count == 1;
        _edgeSlide.IsEnabled = _cutSeam.IsEnabled = _view.Edges.Count > 0;
        _splitFaces.IsVisible = _projectFaces.IsVisible = mode == Element.Face;
        _splitFaces.IsEnabled = _view.Faces.Count > 0;
        _projectFaces.IsEnabled = _splitFaces.IsEnabled && _activeMesh >= 0 && !_meshes[_activeMesh].UV.IsEmpty;
        _merge.IsVisible = _fill.IsVisible = mode == Element.Vertex;
        _inset.IsVisible = _extrude.IsVisible = mode == Element.Face;
        _loopCut.IsVisible=mode==Element.Edge;
        _loopCut.IsEnabled=_view.Edges.Count==1;
        _duplicate.IsVisible = mode != Element.Edge;
        _duplicate.IsEnabled = _extrude.IsEnabled = n > 0;
        _merge.IsEnabled = _weld.IsEnabled = n >= 2;
        _weld.IsVisible=_weldDistance.IsVisible=mode==Element.Vertex;
        _individual.IsVisible=_faceDistance.IsVisible=mode==Element.Face;
        _inset.IsEnabled=_individual.IsEnabled=_view.Faces.Count>0;
        _fill.IsEnabled = n >= 3;
        if (mode == Element.Edge)
        {
            _copy.IsEnabled = _cut.IsEnabled = false;
            _selectedCount.Text = $"G{_activeMesh} · {_view.Edges.Count} edges";
            _editStatus.Text = "G G slides · G R S transforms endpoints · Delete removes adjacent triangles";
        }
        if (mode == Element.Face)
        {
            _selectedCount.Text = $"G{_activeMesh} · {_view.Faces.Count} faces";
            _editStatus.Text = "I insets · E extrudes along X/Y/Z or normal";
        }
        if (_activeMesh < 0) _selectedCount.Text = "Pick a mesh";
    }

    private void SelectResult(int[] rows)
    {
        _view.SelectMode(Element.Vertex);
        _view.Vertices.UnionWith(rows);
        RevealMove(_activeMesh);
    }

    private bool TopologyCommand(Key key, ModelDocument doc, int id,bool individual)
    {
        var mode = _view.Mode3D;
        var vertices = _view.Vertices;
        var faces = _view.Faces;
        static float Distance(TextBox field)
        {
            if (float.TryParse(field.Text?.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float value) &&
                float.IsFinite(value)) return value;
            throw new InvalidOperationException("Enter a finite distance.");
        }
        switch (key)
        {
            case Key.L:
                _view.SelectEverything(_meshes[id], linkedOnly: true);
                break;
            case Key.Y when mode == Element.Edge:
                var sides = doc.CutSeam(id, _view.Edges);
                _view.SelectEdges(doc.Meshes[id], sides);
                RevealMove(id);
                break;
            case Key.Y when mode == Element.Face:
                if (doc.SplitFaces(id, faces) > 0)
                {
                    _view.SelectFaces(doc.Meshes[id], faces.ToArray());
                    RevealMove(id);
                }
                break;
            case Key.D when mode != Element.Edge:
                SelectResult(doc.DuplicateVertices(id, vertices, mode == Element.Face ? faces : null));
                break;
            case Key.D:
                throw new InvalidOperationException("Choose vertices or faces to duplicate.");
            case Key.R when mode==Element.Edge:
                if (_view.Edges.Count!=1) throw new InvalidOperationException("Select a single edge.");
                SelectResult(doc.LoopCut(id,_view.Edges.Single(),_cutFraction));
                break;
            case Key.I when mode==Element.Face:
                var caps=doc.InsetFaces(id,faces,_insetFraction);
                _view.SelectMode(Element.Face);
                faces.UnionWith(caps);
                foreach (int face in caps)
                    for (int j=0;j<3;j++) vertices.Add(doc.Meshes[id].Indices.Span[3*face+j]);
                RevealMove(id);
                break;
            case Key.W when mode==Element.Vertex:
                var rows=doc.WeldVertices(id,vertices,Distance(_weldDistance));
                if (rows.Length!=vertices.Count) SelectResult(rows);
                break;
            case Key.E when mode==Element.Face && individual:
                SelectResult(doc.ExtrudeIndividual(id,faces,Distance(_faceDistance)));
                break;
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
