using MdlVisZF.Core;
using System.Numerics;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _layoutUV = new();
    private Action? _showUV;

    private void SetupIslands()
    {
        EditorIcons.Set(_layoutUV, "M2 2H22V22H2Z M5 5H11V12H5Z M14 5H19V12H14Z M5 15H19V19H5Z",
            "UV layout", "Inspect UVs, unwrap faces or pack islands");
        _uvTools.Children.Add(_layoutUV);
        _layoutUV.Click += (_,_) =>
        {
            bool whole = !_view.VertexMode;
            bool faces = _view.Mode3D == WireView.Element.Face && _view.Faces.Count > 0;
            List<MenuItem> options = [];
            void Item(string text, bool enabled, Action action)
            {
                var item = new MenuItem { Text = text, IsEnabled = enabled };
                item.Click += (_,_) => action();
                options.Add(item);
            }
            Item("Pack islands · whole mesh", whole, () => ApplyUVLayout(null));
            Item(whole ? "Box unwrap · whole mesh" : "Box unwrap · selected faces",
                whole || faces, () => ApplyUVLayout(UVProjection.Box));
            Item("Planar unwrap · selected faces", faces, () => ApplyUVLayout(UVProjection.Planar));
            if (_view.Mode3D == WireView.Element.Edge)
                Item("Cut seam · Y", _cutSeam.IsEnabled, () => VertexCommand(Key.Y));
            else Item("Split faces · Y", faces, () => VertexCommand(Key.Y));
            Item("Select linked · L", _view.VertexMode && _linked.IsEnabled, () => VertexCommand(Key.L));
            if (!whole) Item("Return to object mode", true, () =>
            {
                _view.SetVertexMode(false);
                UpdateEditBar();
            });
            Item("Select collapsed faces", true, () => InspectUV(false));
            Item("Select overlapping faces", true, () => InspectUV(true));
            Popup(_layoutUV, options);
        };
        _uv.Picked += PickIsland;
    }

    private void InspectUV(bool overlap)
    {
        if (_document == null || _activeMesh < 0) return;
        try
        {
            var mesh = _meshes[_activeMesh];
            var faces = overlap ? UVInspection.OverlappingFaces(mesh) : UVInspection.CollapsedFaces(mesh);
            if (faces.Length > 0)
            {
                _view.SelectFaces(mesh, faces);
                UpdateEditBar();
            }
            string issue = overlap ? "overlapping" : "collapsed";
            _uvScope.Text = $"G{_activeMesh} · {faces.Length} {issue} UV faces";
            _editStatus.Text = faces.Length == 0 ? "Selection unchanged" :
                overlap ? "Stacked UVs may be intentional" : "Unwrap the selection to restore UV area";
        }
        catch (InvalidOperationException ex) { _editStatus.Text = ex.Message; }
        _view.Focus();
    }

    private void PickIsland(Vector2 point, bool extend)
    {
        if (_document == null || _activeMesh < 0) return;
        var mesh = _meshes[_activeMesh];
        var faces = MeshIslands.PickUV(mesh, point, extend ? null : _view.Faces);
        if (faces.Length == 0) return;
        _view.SelectFaces(mesh, faces, extend);
        UpdateEditBar();
        _editStatus.Text = $"{_view.Faces.Count} faces · Click again to cycle overlapping islands";
    }

    private void ApplyUVLayout(UVProjection? projection)
    {
        if (_document == null || _activeMesh < 0) return;
        int id = _activeMesh;
        bool whole = !_view.VertexMode;
        if (!whole && (projection == null || _view.Mode3D != WireView.Element.Face || _view.Faces.Count == 0))
        {
            _editStatus.Text = "Select faces to unwrap or return to object mode";
            return;
        }
        try
        {
            var mesh = _meshes[id];
            int count;
            if (projection == null) count = _document.PackIslands(id);
            else
            {
                IEnumerable<int> faces = whole ? Enumerable.Range(0, mesh.Indices.Length / 3) : _view.Faces;
                count = _document.UnwrapFaces(id, faces, projection.Value);
                if (!whole) _view.SelectFaces(_meshes[id], _view.Faces.ToArray());
            }
            if (!ReferenceEquals(mesh, _meshes[id])) RevealMove(id);
            _showUV?.Invoke();
            _editStatus.Text = $"UV0 · {count} island(s) · 1% padding";
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            _editStatus.Text = ex.Message;
        }
        _view.Focus();
    }
}
