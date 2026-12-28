using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class InspectorForm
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
    private int _activeMesh = -1;

    private void SetupVertices()
    {
        _vertexMode.Click += (_, _) =>
        {
            _view.SetVertexMode(!_view.VertexMode);
            if (_view.VertexMode && _activeMesh < 0 && _meshes.Count == 1) RevealMove(0);
            UpdateEditBar();
            _view.Focus();
        };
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
            bool ctrl = e.Modifiers.HasFlag(KeyModifiers.Control);
            if (ctrl && e.Key is Key.Z or Key.Y)
            {
                e.Handled = true;
                History(e.Key == Key.Y || e.Modifiers.HasFlag(KeyModifiers.Shift));
            }
            else if (_view.VertexMode && (e.Key is Key.Delete or Key.Escape or Key.A ||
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
        _vertexBar.IsVisible = _view.VertexMode;
        if (!_view.VertexMode) return;
        int count = _view.Vertices.Count;
        _all.IsEnabled = _activeMesh >= 0;
        _copy.IsEnabled = _cut.IsEnabled = _delete.IsEnabled = _move.IsEnabled = count > 0;
        _paste.IsEnabled = _activeMesh >= 0 && _document?.CanPaste(_activeMesh) == true;
        _selectedCount.Text = _activeMesh < 0 ? "Pick a mesh" :
            $"G{_activeMesh}   ·   {count} / {_meshes[_activeMesh].Positions.Length} selected";
        _editStatus.Text = count == 0 ? "Click or drag a box · Shift adds · A selects all" :
            "Shift-click toggles · Esc clears · Move uses X/Y/Z";
    }

    private void History(bool redo)
    {
        int? id = redo ? _document?.Redo() : _document?.Undo();
        if (id == null) return;
        _view.Vertices.Clear();
        RevealMove(id);
    }

    private void VertexCommand(Key key)
    {
        if (_document == null || _activeMesh < 0) return;
        int id = _activeMesh;
        var selected = _view.Vertices;
        try
        {
            switch (key)
            {
                case Key.A:
                    selected.UnionWith(Enumerable.Range(0, _meshes[id].Positions.Length));
                    break;
                case Key.Escape:
                    selected.Clear();
                    break;
                case Key.C:
                    _document.CopyVertices(id, selected);
                    break;
                case Key.X:
                case Key.Delete:
                    _document.DeleteVertices(id, selected, cut: key == Key.X);
                    selected.Clear();
                    RevealMove(id);
                    break;
                case Key.V:
                    var pasted = _document.PasteVertices(id);
                    selected.Clear();
                    selected.UnionWith(pasted);
                    RevealMove(id);
                    break;
            }
            _view.RefreshVertices();
            UpdateEditBar();
            if (key == Key.C) _editStatus.Text = $"Copied {selected.Count} vertices from G{id}";
            if (key == Key.V) _editStatus.Text = "Pasted in place · use Move to separate";
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            _editStatus.Text = ex.Message;
        }
        _view.Focus();
    }
}
