using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _vertexMode = new() { Text = "Vertices" };
    private readonly Button _copy = new() { Text = "Copy" };
    private readonly Button _cut = new() { Text = "Cut" };
    private readonly Button _paste = new() { Text = "Paste" };
    private readonly Button _delete = new() { Text = "Delete" };
    private readonly Button _all = new() { Text = "All" };
    private readonly Label _selectedCount = new();
    private readonly StackPanel _vertexBar = new()
    {
        Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 4,
        CrossAxisAlignment = CrossAxisAlignment.Center, OverflowX = Overflow.Auto,
        Padding = new(6, 2), IsVisible = false
    };
    private readonly StackPanel _gizmoTools = new()
    {
        Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 4,
        Margin = new(8, 4), OverflowX = Overflow.Auto
    };
    private int _activeMesh = -1;

    private void SetupVertices()
    {
        foreach (var (op, title) in new[] { (WireView.Operation.Move, "Grab G"),
                     (WireView.Operation.Rotate, "Rotate R"), (WireView.Operation.Scale, "Scale S") })
        {
            var button = new Button { Text = title };
            button.Click += (_, _) => _view.ChooseOperation(op);
            _view.OperationChanged += current => button.Text = current == op ? "• " + title : title;
            if (op == WireView.Operation.Move) button.Text = "• " + title;
            _gizmoTools.Children.Add(button);
        }
        _view.TransformStatus += text => _editStatus.Text = text;
        _view.Transformed += edit =>
        {
            if (_document?.ApplyTransform(edit) == true) RevealMove(_activeMesh);
        };
        _vertexMode.Click += (_, _) =>
        {
            _view.SetVertexMode(!_view.VertexMode);
            if (_view.VertexMode && _activeMesh < 0 && _meshes.Count == 1) RevealMove(0);
            UpdateEditBar();
            _view.Focus();
        };
        SetupTopology();
        foreach (var (button, key) in new[] { (_all, Key.A), (_copy, Key.C), (_cut, Key.X),
                     (_paste, Key.V), (_delete, Key.Delete) })
        {
            button.Click += (_, _) => VertexCommand(key);
            _vertexBar.Children.Add(button);
        }
        _vertexBar.Children.Add(_selectedCount);
        _view.SelectionUpdated += UpdateEditBar;
        _view.KeyDown += (_, e) =>
        {
            if (_view.AddShortcut(e) || _view.TransformKey(e)) { e.Handled = true; return; }
            bool ctrl = e.Modifiers.HasFlag(KeyModifiers.Control);
            if (ctrl && e.Key == Key.V && (!_view.VertexMode || ForeignCopy))
            {
                e.Handled = true;
                PasteGeometry();
            }
            else if (ctrl && e.Key == Key.C && !_view.VertexMode)
            {
                e.Handled = true;
                CopyGeometry();
            }
            else if (e.Key is Key.NumPad1 or Key.NumPad3 or Key.NumPad7)
            {
                _view.AlignView(e.Key == Key.NumPad1 ? 1 : e.Key == Key.NumPad3 ? 2 : 3);
                e.Handled = true;
            }
            else if (_view.VertexMode && e.Key is Key.D1 or Key.D2 or Key.D3)
            {
                SwitchMode((WireView.Element)((int)e.Key - (int)Key.D1));
                e.Handled = true;
            }
            else if (ctrl && e.Key is Key.Z or Key.Y)
            {
                e.Handled = true;
                History(e.Key == Key.Y || e.Modifiers.HasFlag(KeyModifiers.Shift));
            }
            else if (_view.VertexMode && (e.Key is Key.Delete or Key.Escape or Key.A or Key.F or Key.M or Key.E ||
                (e.Key == Key.D && e.Modifiers.HasFlag(KeyModifiers.Shift)) ||
                (ctrl && e.Key is Key.C or Key.X or Key.V)))
            {
                e.Handled = true;
                VertexCommand(e.Key);
            }
        };
    }

    private void UpdateVertices()
    {
        _vertexMode.IsEnabled = _document != null && _meshes.Count > 0;
        _vertexMode.Text = _view.VertexMode ? "Object" : "Vertices";
        _gizmoTools.IsVisible = _document != null && _activeMesh >= 0;
        _gizmoTools.IsEnabled = !_view.VertexMode || _view.Vertices.Count > 0;
        _vertexBar.IsVisible = _view.VertexMode;
        if (!_view.VertexMode) { UpdateTopology(); return; }
        int count = _view.Vertices.Count;
        _all.IsEnabled = _activeMesh >= 0;
        _copy.IsEnabled = _cut.IsEnabled = _delete.IsEnabled = _move.IsEnabled = count > 0;
        _paste.IsEnabled = ForeignCopy || _activeMesh >= 0 && _document?.CanPaste(_activeMesh) == true;
        _selectedCount.Text = _activeMesh < 0 ? "Pick a mesh" :
            $"G{_activeMesh}   ·   {count} / {_meshes[_activeMesh].Positions.Length} selected";
        _editStatus.Text = count == 0 ? "Click or drag a box · Shift adds · A selects all" :
            "Shift-click toggles · Esc clears · Move uses X/Y/Z";
        UpdateTopology();
    }

    private void History(bool redo)
    {
        int? id = redo ? _document?.Redo() : _document?.Undo();
        if (id == null) return;
        _view.ClearElements();
        if (_nodesById.Count != _meshes.Count) RebuildScene(id.Value);
        else RevealMove(id);
    }

    private void VertexCommand(Key key)
    {
        if (key == Key.V && ForeignCopy) { PasteGeometry(); return; }
        if (_document == null || _activeMesh < 0) return;
        int id = _activeMesh;
        var selected = _view.Vertices;
        try
        {
            var transfer = key is Key.C or Key.X && _view.Mode3D != WireView.Element.Edge
                ? Snapshot() : null;
            if (!TopologyCommand(key, _document, id)) switch (key)
            {
                case Key.A:
                    _view.SelectEverything(_meshes[id]);
                    break;
                case Key.Escape:
                    _view.ClearElements();
                    break;
                case Key.C:
                    _document.CopyVertices(id, selected, _view.Mode3D == WireView.Element.Face ? _view.Faces : null);
                    break;
                case Key.X:
                case Key.Delete:
                    _document.DeleteVertices(id, selected, cut: key == Key.X);
                    _view.ClearElements();
                    RevealMove(id);
                    break;
                case Key.V:
                    SelectResult(_document.PasteVertices(id));
                    break;
            }
            if (transfer != null) _owner.Copy(_document, transfer, true);
            _view.RefreshVertices();
            UpdateEditBar();
            if (key == Key.C) _editStatus.Text = $"Copied {selected.Count} vertices from G{id}";
            if (key == Key.D) _editStatus.Text = "Duplicated in place · G to move";
            if (key == Key.V) _editStatus.Text = "Pasted in place · use Move to separate";
        }
        catch (FormatException) { _editStatus.Text = "Enter finite X/Y/Z values"; }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            _editStatus.Text = ex.Message;
        }
        _view.Focus();
    }
}
