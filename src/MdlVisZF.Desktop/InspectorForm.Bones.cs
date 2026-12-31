using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Tree;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Dictionary<int, TreeNode> _joints = [];
    private readonly Button _bindBone = new()
    {
        Text = "Bind bone ›", ToolTip = "Replace all weights on this mesh with one bone · Undo restores them"
    };

    private readonly Button _weight = new() { Text = "100% ›", ToolTip = "Target weight for selected vertices" };
    private int _percent = 100;
    private Button? _normalizeSkin;
    private readonly Button _brushMask = new();
    private readonly StackPanel _brushTools = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 3, OverflowX = Overflow.Auto
    };

    private void RefreshBrushMask()
    {
        bool on = _view.MaskBrush;
        _brushMask.IsVisible = _view.VertexMode;
        _brushMask.IsEnabled = on || _view.Vertices.Count > 0;
        EditorIcons.Active(_brushMask, on);
        _brushMask.ToolTip = on ? "Painting selected vertices only · Click to disable" :
            "Limit weight painting to the current selection";
        _paintButton.IsEnabled = !on || _view.Vertices.Count > 0;
    }

    private void UpdateBindingTools()
    {
        bool available = _view.Motion?.Nodes.Any(n => !n.Helper) == true;
        bool selected = _document != null && (uint)_activeMesh < _meshes.Count && !_meshes[_activeMesh].Positions.IsEmpty;
        _bindBone.IsVisible = available;
        _bindBone.IsEnabled = selected && (!_view.VertexMode || _view.Vertices.Count > 0);
        _bindBone.Text = _view.VertexMode ? "Bind vertices ›" : "Bind bone ›";
        _bindBone.ToolTip = _view.VertexMode ? "Assign the displayed weight to the selected vertices" :
            "Replace all weights on this mesh with one bone · Undo restores them";
        _weight.IsVisible = available && _view.VertexMode && selected;
        if (!_weight.IsVisible || (!_meshes[_activeMesh].HasSkin && _percent is not (50 or 100))) _percent = 100;
        _weight.Text = $"{_percent}% ›";
        RefreshBrushMask();
    }

    private void SetupBones()
    {
        _view.RigToolEnded += () =>
        {
            _paintButton.Text = "Weight Paint ›";
            _editStatus.Text = "";
        };
        _rigTools.Children.Add(_newBone);
        SetupClips();
        _newBone.Click += (_, _) => AddBone();
        _rigTools.Children.Add(_weight);
        _rigTools.Children.Add(_bindBone);
        _weight.Click += (_, _) =>
        {
            if (_activeMesh < 0) return;
            int[] amounts = _meshes[_activeMesh].HasSkin ? [100,75,50,25,0] : [100,50];
            var options = new List<MenuItem>();
            foreach (int value in amounts)
            {
                var item = new MenuItem { Text = value == 0 ? "0% · Remove" : $"{value}%" };
                item.Click += (_, _) => { _percent = value; UpdateBindingTools(); };
                options.Add(item);
            }
            Popup(_weight, options);
        };
        _view.JointPicked += id =>
        {
            if (!_joints.TryGetValue(id, out var node)) return;
            _showOutline?.Invoke();
            node.ExpandAncestors();
            _tree.SelectedNode = node;
        };
        _bindBone.Click += (_, _) => ChooseBinding(false);
        EditorIcons.Set(_brushMask, EditorIcons.Face, "Selection mask");
        _brushMask.Click += (_,_) =>
        {
            _view.MaskBrush = !_view.MaskBrush;
            RefreshBrushMask();
            _view.RefreshVertices();
            _editStatus.Text = _view.MaskBrush ? $"Brush mask · {_view.Vertices.Count} vertices" : "Brush mask off";
            _view.Focus();
        };
        _paintButton.Click += (_, _) =>
        {
            if (_view.RigTool) _view.EndRigTool();
            else ChooseBinding(true);
        };
    }

    private readonly Button _paintButton = new()
    {
        Text = "Weight Paint ›", ToolTip = "Choose target bone · Wheel changes radius · Esc to finish"
    };

    private void AddBrushTools(int id)
    {
        var depth = new Button { ToolTip = "Visible uses the depth buffer in Solid or Textured mode. X-ray paints through." };
        var edge = new Button { ToolTip = "Soft blends toward the target weight at the brush edge", IsVisible = _meshes[id].HasSkin };
        var nearest = new Button { Text = "Bind nearest", ToolTip = "100% to the closest rest pivot · Vertex mode limits this to selected rows" };
        void Update()
        {
            depth.Text = _view.VisibleBrush ? "Visible" : "X-ray";
            edge.Text = _view.SoftBrush ? "Soft" : "Hard";
            _view.RefreshVertices();
        }
        depth.Click += (_,_) =>
        {
            _view.VisibleBrush = !_view.VisibleBrush;
            if (_view.VisibleBrush && _view.Mode == WireView.Shading.Wire)
                _editStatus.Text = "Switch to Solid or Textured to paint visible vertices.";
            else _editStatus.Text = _view.VisibleBrush ? "Visible vertices only" : "Paint through mesh";
            Update();
        };
        edge.Click += (_,_) => { _view.SoftBrush = !_view.SoftBrush; Update(); };
        nearest.Click += (_,_) =>
        {
            if (_document is not { } doc || _activeMesh != id) return;
            try
            {
                int count = doc.BindNearest(id,_view.VertexMode ? _view.Vertices : null);
                if (count > 0) RevealMove(id);
                _editStatus.Text = $"Nearest rest pivot · {count} vertices changed";
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                _editStatus.Text = ex.Message;
            }
        };
        Update();
        _brushTools.Children.Clear();
        foreach (var control in new[] { depth, edge, _brushMask, nearest }) _brushTools.Children.Add(control);
        StyleToolbar(_brushTools);
        RefreshBrushMask();
        _properties.Children.Add(_paintButton);
        _properties.Children.Add(_brushTools);
        if (!_meshes[id].HasSkin) return;
        var smooth = new Button
        {
            Text = "Smooth",
            ToolTip = "Average all bone weights along mesh edges · Hold Shift for one stroke"
        };
        var normalize = _normalizeSkin = new Button
        {
            Text = "Normalize",
            ToolTip = "Normalize weights to 255 · Whole object or selected vertices"
        };
        smooth.Click += (_,_) =>
        {
            _view.SmoothBrush = !_view.SmoothBrush;
            EditorIcons.Active(smooth, _view.SmoothBrush);
            _view.RefreshVertices();
            _editStatus.Text = _view.SmoothBrush ? "Smooth all influences · Weight Paint chooses the display bone" :
                "Draw weights · Shift-drag to smooth";
            _view.Focus();
        };
        normalize.Click += (_,_) =>
        {
            if (_activeMesh != id || _document == null) return;
            _view.EndRigTool();
            try
            {
                int count = _document.NormalizeSkin(id, _view.VertexMode ? _view.Vertices : null);
                if (count != 0) RevealMove(id);
                _editStatus.Text = count == 0 ? "Weights already normalized" : $"Normalized {count} vertices";
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                _editStatus.Text = ex.Message;
            }
        };
        var filter = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3,
            OverflowX = Overflow.Auto, Children = { smooth, normalize } };
        StyleToolbar(filter);
        EditorIcons.Active(smooth, _view.SmoothBrush);
        _properties.Children.Add(filter);
    }

    private void BeginPainting(ModelDocument doc, int id, RigNode joint)
    {
        _view.PaintWeights(joint.Id,(vertices, smooth) =>
        {
            if (_document != doc || _activeMesh != id) return;
            try
            {
                int count = vertices.Count;
                if (smooth) count = doc.SmoothSkin(id, vertices);
                else if (_view.SoftBrush && _meshes[id].HasSkin) doc.PaintSkin(id,vertices,joint.Id,_percent);
                else doc.BindVertices(id,vertices.Keys,joint.Id,_percent);
                if (count > 0)
                {
                    RevealMove(id);
                    BeginPainting(doc,id,joint);
                }
                _editStatus.Text = smooth ? $"Smoothed {count} vertices · Esc to finish" :
                    $"{count} vertices · {_percent}% {Clean(joint.Name)} · Esc to finish";
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                _editStatus.Text = ex.Message;
            }
        });
        _paintButton.Text = "Stop painting";
        string mask = _view.MaskBrush ? $"Mask {_view.Vertices.Count} · " : "";
        string mode = _view.SmoothBrush && _meshes[id].HasSkin ? "Smooth" : $"{_percent}%";
        _editStatus.Text = $"{mask}{(_view.VisibleBrush ? "Visible" : "X-ray")} · {mode} · {Clean(joint.Name)} · Wheel for radius · Esc to finish";
    }

    private void ChooseBinding(bool paint)
    {
        if (_document is not { } doc || _activeMesh < 0 || _view.Motion == null) return;
        int id = _activeMesh;
        var bones = _view.Motion.Nodes.Where(n => !n.Helper).ToArray();
        List<MenuItem> options = [];
        for (int i = 0; i < bones.Length; i++)
        {
            var joint = bones[i];
            var item = new MenuItem { Text = $"#{joint.Id}   {Clean(joint.Name)}" };
            item.Click += (_, _) =>
            {
                if (_document != doc || _activeMesh != id) return;
                try
                {
                    if (paint)
                    {
                        BeginPainting(doc,id,joint);
                        return;
                    }
                    if (_view.VertexMode)
                    {
                        doc.BindVertices(id, _view.Vertices, joint.Id, _percent);
                        RevealMove(id);
                        _editStatus.Text = $"{_view.Vertices.Count} vertices · {_percent}% {Clean(joint.Name)}";
                    }
                    else if (doc.BindMesh(id, joint.Id))
                    {
                        RevealMove(id);
                        _editStatus.Text = $"G{id} · 100% {Clean(joint.Name)} · Ctrl+Z to undo";
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
                {
                    _editStatus.Text = ex.Message;
                }
                _view.Focus();
            };
            if (bones.Length <= 18) options.Add(item);
            else
            {
                if (i % 18 == 0) options.Add(new MenuItem { Text = $"{Clean(joint.Name)} … {Clean(bones[Math.Min(i+17,bones.Length-1)].Name)}" });
                options[^1].Items.Add(item);
            }
        }
        Popup(paint ? _paintButton : _bindBone, options);
    }

    private void InspectWeights(RigNode joint, Action<string> row)
    {
        int count = 0, parts = 0;
        float max = 0;
        foreach (var mesh in _meshes)
        {
            int before = count;
            for (int i = 0; i < mesh.Positions.Length; i++)
            {
                float weight = mesh.Weight(i, joint.Id);
                if (weight <= 0) continue;
                count++;
                max = Math.Max(max, weight);
            }
            if (count != before) parts++;
        }
        row($"{count:N0} vertices · {parts} geosets · all LODs");
        if (count > 0) row($"Max {max:P0} · blue to orange");
    }
}
