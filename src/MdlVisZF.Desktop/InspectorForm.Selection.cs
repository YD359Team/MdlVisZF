using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _grow = new(), _shrink = new(), _edgeLoop = new(), _edgeRing = new(), _cutSeam = new();

    private readonly Button _edgeSlide = new();

    private void SetupSelection()
    {
        EditorIcons.Set(_grow, "M3 9V3H9 M15 3H21V9 M3 15V21H9 M15 21H21V15 M7 12H17 M12 7V17",
            "Grow selection", "Grow one step · ]");
        EditorIcons.Set(_shrink, "M3 7H7V3 M17 3V7H21 M3 17H7V21 M17 21V17H21 M7 12H17",
            "Shrink selection", "Shrink one step · [");
        _grow.Click += (_,_) => StepSelection(true);
        _shrink.Click += (_,_) => StepSelection(false);

        EditorIcons.Set(_edgeLoop, "M3 4H21V20H3Z M7 8H17V16H7Z M3 4L7 8 M17 8L21 4 M3 20L7 16 M17 16L21 20",
            "Edge loop", "Follow a loop or open border · Shift+L");
        EditorIcons.Set(_edgeRing, "M3 5H21 M3 19H21 M5 2V22 M12 2V22 M19 2V22",
            "Edge ring", "Opposite edges across inferred quads · Shift+R");
        EditorIcons.Set(_cutSeam, "M3 4H8V20H3Z M16 4H21V20H16Z M12 2V6 M12 10V14 M12 18V22",
            "Cut seam", "Split shared rows along selected edges · Y");
        _edgeLoop.Click += (_,_) => TraceEdges(false);
        _edgeRing.Click += (_,_) => TraceEdges(true);
        _cutSeam.Click += (_,_) => VertexCommand(Key.Y);
        EditorIcons.Set(_edgeSlide, "M3 4H21 M3 20H21 M12 2V22 M2 12H22 M6 8L2 12L6 16 M18 8L22 12L18 16",
            "Edge slide", "Slide along adjacent edges · G G · Enter a percentage");
        _edgeSlide.Click += (_,_) => _view.StartEdgeSlide();
        _topology.Children.Add(_edgeLoop);
        _topology.Children.Add(_edgeRing);
        _topology.Children.Add(_cutSeam);
        _topology.Children.Add(_edgeSlide);
    }

    private bool SelectionKey(KeyEventArgs e)
    {
        if (!_view.VertexMode) return false;
        if (e.Modifiers == KeyModifiers.None && e.Key is Key.OemOpenBrackets or Key.OemCloseBrackets)
            StepSelection(e.Key == Key.OemCloseBrackets);
        else if (e.Modifiers == KeyModifiers.Control && e.Key is Key.Add or Key.Subtract)
            StepSelection(e.Key == Key.Add);
        else if (_view.Mode3D == WireView.Element.Edge && e.Modifiers == KeyModifiers.Shift && e.Key is Key.L or Key.R)
            TraceEdges(e.Key == Key.R);
        else if (_view.Mode3D == WireView.Element.Edge && e.Modifiers == KeyModifiers.None && e.Key == Key.Y)
            VertexCommand(Key.Y);
        else return false;
        return true;
    }

    private void StepSelection(bool grow)
    {
        if (!_view.VertexMode || _activeMesh < 0 || _view.Vertices.Count == 0) return;
        _view.StepSelection(_meshes[_activeMesh], grow);
        UpdateEditBar();
        _view.Focus();
    }

    private void TraceEdges(bool ring)
    {
        if (_activeMesh < 0 || _view.Mode3D != WireView.Element.Edge) return;
        _view.Focus();
        if (_view.Edges.Count != 1) { _editStatus.Text = "Choose one edge first"; return; }
        try
        {
            var mesh = _meshes[_activeMesh];
            var result = MeshSelection.Trace(mesh, _view.Edges.Single(), ring);
            if (result.Count <= 1)
            {
                _editStatus.Text = "No clear continuation · Select another edge";
                return;
            }
            _view.SelectEdges(mesh, result);
            UpdateEditBar();
            _editStatus.Text = $"{(ring ? "Ring" : "Loop")} · {result.Count} edges";
        }
        catch (InvalidOperationException ex) { _editStatus.Text = ex.Message; }
    }
}
