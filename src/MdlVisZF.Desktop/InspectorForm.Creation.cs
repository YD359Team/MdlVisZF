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

    private List<MenuItem> ObjectCommands()
    {
        List<MenuItem> items = [];
        void Command(string text, Action action, bool enabled=true)
        {
            var item = new MenuItem { Text=text, IsEnabled=enabled };
            item.Click += (_,_) => { _view.Focus(); action(); };
            items.Add(item);
        }
        Command("Move",()=>_view.ChooseOperation(WireView.Operation.Move));
        Command("Rotate",()=>_view.ChooseOperation(WireView.Operation.Rotate));
        Command("Scale",()=>_view.ChooseOperation(WireView.Operation.Scale));
        items.Add(MenuItem.Separator);
        Command(_view.VertexMode ? "Object mode" : "Edit vertices",()=>
        {
            _view.SetVertexMode(!_view.VertexMode);
            UpdateEditBar();
        });
        if (_view.VertexMode)
        {
            Command("Select all",()=>VertexCommand(Key.A));
            Command("Select linked · L",()=>VertexCommand(Key.L),_linked.IsEnabled);
            Command("Grow selection · ]",()=>StepSelection(true),_grow.IsEnabled);
            Command("Shrink selection · [",()=>StepSelection(false),_shrink.IsEnabled);
            if (_view.Mode3D == WireView.Element.Edge)
            {
                Command("Edge loop · Shift+L",()=>TraceEdges(false),_edgeLoop.IsEnabled);
                Command("Edge ring · Shift+R",()=>TraceEdges(true),_edgeRing.IsEnabled);
                Command("Edge slide · G G",()=>_view.StartEdgeSlide(),_edgeSlide.IsEnabled);
                Command("Cut seam · Y",()=>VertexCommand(Key.Y),_cutSeam.IsEnabled);
            }
            if (_view.Mode3D == WireView.Element.Face)
            {
                Command("Split faces · Y",()=>VertexCommand(Key.Y),_splitFaces.IsEnabled);
                Command("Planar unwrap · U",()=>VertexCommand(Key.U),_projectFaces.IsEnabled);
            }
            Command("Copy selection",()=>VertexCommand(Key.C),_copy.IsEnabled);
            Command("Cut selection",()=>VertexCommand(Key.X),_cut.IsEnabled);
        }
        else Command("Copy mesh",CopyGeometry,_copyMesh.IsEnabled);
        Command("Paste mesh",PasteGeometry,_pasteMesh.IsEnabled);
        items.Add(MenuItem.Separator);
        Command(_view.VertexMode ? "Delete selection" : "Delete mesh",DeleteSelection,_delete.IsEnabled);
        return items;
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
        _view.ObjectMenu = ObjectCommands;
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
