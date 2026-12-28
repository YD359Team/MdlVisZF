using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _add = new() { Text = "+ Add", ToolTip = "Add mesh · Shift + A" };
    private readonly List<MenuItem> _primitives = [];

    private void Popup(Button button, List<MenuItem> items)
    {
        var p = button.GetAbsolutePosition();
        _owner.ShowContextMenu(items,new Point(p.X,p.Y + button.ActualSize.Height));
    }

    private async Task CreateAsync(bool sample)
    {
        if (!await MayReplaceAsync()) return;
        using var data = new MemoryStream(sample ? StarterModel.Cube() : StarterModel.Empty(), false);
        LoadModel(sample ? "Animated cube.mdx" : "Untitled.mdx", data);
        _newModel = _document != null;
        UpdateEditBar();
        _showOutline?.Invoke();
        _view.Focus();
    }

    private void SetupCreation()
    {
        foreach (var kind in Enum.GetValues<Primitive>())
        {
            var item = new MenuItem { Text = kind.ToString() };
            item.Click += async (_,_) =>
            {
                if (_document == null) return;
                try
                {
                    uint material = _activeMesh >= 0 ? _meshes[_activeMesh].MaterialId : 0;
                    int id = _document.AddBeside(kind, material, _levels.Length == 0 ? -1 : _levels[_level]);
                    RebuildScene(id);
                    _showOutline?.Invoke();
                    _view.Focus();
                    _editStatus.Text = $"{kind} added · G to move";
                }
                catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
                {
                    await MessageBox.ShowAsync(_owner,ex.Message);
                }
            };
            _primitives.Add(item);
        }
        _add.Click += (_,_) => Popup(_add,_primitives);
        _view.AddRequested += position => { if (_add.IsEnabled) _owner.ShowContextMenu(_primitives,position); };
    }

    private void RebuildScene(int id)
    {
        _view.SetVertexMode(false);
        _view.Pause();
        _activeMesh = -1;
        _tree.SelectedNode = null;
        _tree.Nodes.Clear();
        _nodesById.Clear();
        _filter = null;
        _view.Highlight(null);
        int lod = _levels.Length == 0 ? -1 : _levels[_level];
        _levels = _meshes.Where(m => m.LevelOfDetail >= 0 && !m.Positions.IsEmpty)
            .Select(m => m.LevelOfDetail).Distinct().Order().ToArray();
        _level = Math.Max(0, Array.IndexOf(_levels, lod));
        PopulateTree();
        RefreshView();
        if ((uint)id < _meshes.Count) RevealMove(id);
        UpdateEditBar();
    }
}
