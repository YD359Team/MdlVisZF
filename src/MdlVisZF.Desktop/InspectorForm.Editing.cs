using System.Globalization;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private ModelDocument? _document;
    private readonly Button _undo = new() { Text = "Undo" };
    private readonly Button _redo = new() { Text = "Redo" };
    private readonly Button _move = new() { Text = "Move" };
    private readonly Button _export = new() { Text = "Export MDX copy" };
    private readonly Label _editStatus = new() { Docking = Dock.Right, TextColor = new(149, 164, 184) };
    private readonly StackPanel _transform = new()
    {
        Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 4,
        CrossAxisAlignment = CrossAxisAlignment.Center, OverflowX = Overflow.Auto,
        Margin = new(8, 6, 8, 4)
    };

    private async Task<bool> MayReplaceAsync() => _document?.HasEdits != true ||
        await MessageBox.ConfirmAsync(_owner, "Discard the current changes and open another model?");

    private void UpdateEditBar()
    {
        _add.IsEnabled = _document != null;
        _view.AddMenu = _add.IsEnabled ? _primitives : null;
        _undo.IsEnabled = _document?.CanUndo == true;
        _redo.IsEnabled = _document?.CanRedo == true;
        _export.IsEnabled = _newModel || _document?.HasEdits == true;
        _move.IsEnabled = _document != null && _tree.SelectedNode?.Content is Entry { Kind: Kind.Mesh };
        _transform.IsVisible = _move.IsEnabled;
        _editStatus.Text = _document == null
            ? (_meshes.Count > 0 ? "Read only above 64 MiB" : "")
            : _newModel && !_document.HasEdits ? (_meshes.Count == 0 ? "Shift + A · Add mesh" : "Ready to export") : _document.HasEdits ? "Edited · bounds unchanged" :
              _move.IsEnabled ? "Enter a delta in model units" : "Select a geoset to move";
        UpdateTransfer();
        UpdateVertices();
        RefreshSurface();
    }

    private void RevealMove(int? id)
    {
        if (id is not int index) return;
        var node = _nodesById[index];
        node.Content = MeshEntry(index);
        node.ExpandAncestors();
        if (ReferenceEquals(_tree.SelectedNode, node)) Inspect(node.Content as Entry);
        else _tree.SelectedNode = node;
        RefreshView();
        UpdateEditBar();
    }

    private void SetupEditing(Func<string, string?>? nativePicker, Action<string, byte[]>? download)
    {
        SetupVertices();
        static TextBox Axis() => new() { Text = "0", Width = 54 };
        var x = Axis();
        var y = Axis();
        var z = Axis();
        static float Number(TextBox box)
        {
            string text = (box.Text ?? "").Trim().Replace(',', '.');
            if (text.Length == 0) return 0;
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
                !float.IsFinite(value)) throw new FormatException();
            return value;
        }

        _readDelta = () => new Vector3(Number(x), Number(y), Number(z));
        _move.Click += (_, _) =>
        {
            if (_document == null || _tree.SelectedNode?.Content is not Entry { Kind: Kind.Mesh } entry) return;
            try
            {
                var delta = _readDelta();
                if (_view.VertexMode && _view.Vertices.Count > 0)
                {
                    _document.MoveVertices(entry.Id, _view.Vertices, delta);
                    RevealMove(entry.Id);
                }
                else if (!_view.VertexMode && _document.Translate(entry.Id, delta))
                    RevealMove(entry.Id);
                else _editStatus.Text = "No movement";
            }
            catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
            {
                _editStatus.Text = "Enter finite X, Y and Z values";
            }
        };
        _undo.Click += (_, _) => History(false);
        _redo.Click += (_, _) => History(true);
        _export.Click += async (_, _) =>
        {
            if (_document is not { } document || (!_newModel && !document.HasEdits)) return;
            try
            {
                if (download != null)
                {
                    download("Edited.mdx", document.ExportGeometry());
                    _editStatus.Text = "Download requested";
                    return;
                }
                string? path = nativePicker != null ? nativePicker("export") :
                    await FileDialog.SaveFileAsync(_owner, new FileDialogOptions
                    {
                        Title = "Export geometry to a new MDX file",
                        FileName = "Edited.mdx", Filters = [new FileFilter("Warcraft III model", "mdx")]
                    });
                if (string.IsNullOrWhiteSpace(path)) return;
                if (!path.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase)) path += ".mdx";
                document.WriteNewFile(path);
                _editStatus.Text = "Copy exported";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner, ex.Message); }
        };
        UpdateEditBar();
        void AddAxis(string axis, TextBox input)
        {
            _transform.Children.Add(new Label { Text = axis });
            _transform.Children.Add(input);
        }
        AddAxis("X", x);
        AddAxis("Y", y);
        AddAxis("Z", z);
        _transform.Children.Add(_move);
    }
}
