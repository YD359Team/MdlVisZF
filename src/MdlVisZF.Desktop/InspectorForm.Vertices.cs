using MdlVisZF.Core;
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
    private readonly Button _delete = new() { Text = "Delete", ToolTip = "Delete selection · Del" };
    private readonly Button _all = new() { Text = "All" };
    private readonly Label _selectedCount = new();
    private readonly StackPanel _vertexBar = new()
    {
        Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 4,
        CrossAxisAlignment = CrossAxisAlignment.Center, OverflowX = Overflow.Auto,
        Padding = new(6, 2), IsVisible = false
    };
    private static StackPanel ToolGroup() => new()
    {
        Orientation = Orientation.Horizontal, Spacing = 4, CrossAxisAlignment = CrossAxisAlignment.Center,
        OverflowX = Overflow.Auto
    };
    private readonly StackPanel _gizmoTools = ToolGroup();
    private readonly StackPanel _rigTools = ToolGroup();
    private int _activeMesh = -1;

    private void SetupVertices()
    {
        EditorIcons.Set(_add, EditorIcons.Add, "+ Add", "Add mesh · Shift+A");
        EditorIcons.Set(_delete, EditorIcons.Delete, "Delete", "Delete selection · Del");
        _delete.TextColor = new(255,144,139);
        _delete.HoverBackgroundColor = new(121,46,57);
        _delete.Margin = new(6,0,0,0);
        EditorIcons.Set(_all, EditorIcons.All, "All", "Select all · A");
        EditorIcons.Set(_copy, EditorIcons.Copy, "Copy", "Copy selection · Ctrl+C");
        EditorIcons.Set(_cut, EditorIcons.Cut, "Cut", "Cut selection · Ctrl+X");
        EditorIcons.Set(_paste, EditorIcons.Paste, "Paste", "Paste · Ctrl+V");
        _gizmoTools.Children.Add(_add);
        _gizmoTools.Children.Add(_vertexMode);
        foreach (var (op, title) in new[] { (WireView.Operation.Move, "Move G"),
                     (WireView.Operation.Rotate, "Rotate R"), (WireView.Operation.Scale, "Scale S") })
        {
            var button = new Button { Text = title };
            button.Click += (_, _) => _view.ChooseOperation(op);
            EditorIcons.Set(button, op switch
            {
                WireView.Operation.Move => EditorIcons.Move,
                WireView.Operation.Rotate => EditorIcons.Rotate,
                _ => EditorIcons.Scale
            }, title, $"{op} · {title[^1]} · Drag an axis");
            if (op == WireView.Operation.Move) button.Margin = new(8,0,0,0);
            void Activate(WireView.Operation current) => EditorIcons.Active(button, op == current);
            _view.OperationChanged += Activate;
            Activate(WireView.Operation.Move);
            _gizmoTools.Children.Add(button);
        }
        _delete.Click += (_, _) => DeleteSelection();
        _gizmoTools.Children.Add(_delete);
        SetupBones();
        _tree.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete && e.Modifiers == KeyModifiers.None && _delete.IsEnabled)
            {
                e.Handled = true;
                DeleteSelection();
            }
        };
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
                     (_paste, Key.V) })
        {
            button.Click += (_, _) => VertexCommand(key);
            _vertexBar.Children.Add(button);
        }
        _vertexBar.Children.Add(_linked);
        _vertexBar.Children.Add(_grow);
        _vertexBar.Children.Add(_shrink);
        _vertexBar.Children.Add(_selectedCount);
        _view.SelectionUpdated += UpdateEditBar;
        _view.KeyDown += (_, e) =>
        {
            if (_view.RigTool)
            {
                if (e.Key is Key.Shift or Key.LeftShift or Key.RightShift) return;
                _view.EndRigTool();
                if (e.Key == Key.Escape) { e.Handled = true; return; }
            }
            if (_view.AddShortcut(e) || _view.TransformKey(e) || SelectionKey(e)) { e.Handled = true; return; }
            if (_view.VertexMode && _view.Mode3D==WireView.Element.Edge && e.Key==Key.R && e.Modifiers==KeyModifiers.Control)
            {
                VertexCommand(Key.R);
                e.Handled=true;
                return;
            }
            if (_view.VertexMode && e.Modifiers == KeyModifiers.None &&
                (e.Key == Key.L || (_view.Mode3D == WireView.Element.Face && e.Key is Key.I or Key.Y or Key.U)))
            {
                VertexCommand(e.Key);
                e.Handled=true;
                return;
            }
            if (e.Key == Key.I && e.Modifiers == KeyModifiers.None && _insertPoseKey != null)
            {
                _insertPoseKey();
                e.Handled = true;
                return;
            }
            bool ctrl = e.Modifiers.HasFlag(KeyModifiers.Control);
            if (e.Key == Key.Delete && e.Modifiers == KeyModifiers.None)
            {
                e.Handled = true;
                DeleteSelection();
            }
            else if (ctrl && e.Key == Key.V && (!_view.VertexMode || ForeignCopy))
            {
                e.Handled = true;
                PasteGeometry();
            }
            else if (ctrl && e.Key == Key.C && !_view.VertexMode)
            {
                e.Handled = true;
                CopyGeometry();
            }
            else if (e.Key == Key.NumPad5) { _view.ToggleProjection(); e.Handled = true; }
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
            else if (_view.VertexMode && ((e.Key==Key.W && _view.Mode3D==WireView.Element.Vertex && e.Modifiers==KeyModifiers.None) || e.Key is Key.Escape or Key.A or Key.F or Key.M or Key.E ||
                (e.Key == Key.D && e.Modifiers.HasFlag(KeyModifiers.Shift)) ||
                (ctrl && e.Key is Key.C or Key.X or Key.V)))
            {
                e.Handled = true;
                VertexCommand(e.Key);
            }
        };
    }

    private void DeleteSelection()
    {
        if (_document == null || _activeMesh < 0 || !_delete.IsEnabled) return;
        if (_view.VertexMode) { VertexCommand(Key.Delete); return; }
        try
        {
            int id = _activeMesh;
            _document.DeleteMesh(id);
            RebuildScene(-1);
            _editStatus.Text = $"Deleted G{id} · Ctrl+Z to restore";
        }
        catch (InvalidDataException ex) { _editStatus.Text = ex.Message; }
        _view.Focus();
    }

    private void UpdateVertices()
    {
        _vertexMode.IsEnabled = _document != null && _meshes.Count > 0;
        EditorIcons.Set(_vertexMode, _view.VertexMode ? EditorIcons.Object : EditorIcons.Vertices,
            _view.VertexMode ? "Object" : "Vertices", _view.VertexMode ? "Return to object mode" : "Edit vertices, edges and faces");
        EditorIcons.Active(_vertexMode, _view.VertexMode);
        _delete.IsEnabled = _document != null && _activeMesh >= 0;
        _manageClip.IsEnabled = _newBone.IsEnabled = _document != null && _view.Motion != null;
        UpdateBindingTools();
        _vertexBar.IsVisible = _view.VertexMode;
        if (!_view.VertexMode) { UpdateTopology(); return; }
        int count = _view.Vertices.Count;
        _all.IsEnabled = _activeMesh >= 0;
        _copy.IsEnabled = _cut.IsEnabled = _delete.IsEnabled = _move.IsEnabled = count > 0 && _document != null && _activeMesh >= 0;
        _paste.IsEnabled = ForeignCopy || _activeMesh >= 0 && _document?.CanPaste(_activeMesh) == true;
        _selectedCount.Text = _activeMesh < 0 ? "Pick a mesh" :
            $"G{_activeMesh}   ·   {count} / {_meshes[_activeMesh].Positions.Length} selected";
        _editStatus.Text = count == 0 ? "Click or drag a box · Shift adds · A selects all" :
            "Shift-click toggles · Esc clears · Move uses X/Y/Z";
        UpdateTopology();
    }

    private void History(bool redo)
    {
        int? materials=_document?.ImportedMaterials;
        int? id = redo ? _document?.Redo() : _document?.Undo();
        if (id == null) return;
        if (_document!=null && _document.ImportedMaterials!=materials)
        {
            if (redo && _redoImages.TryGetValue(_document.ImportedMaterials,out var images) &&
                _fixedImages.Values.Concat(images.Select(t=>t.Image)).Distinct().Sum(t=>(long)t.Pixels.Length)>64*1024*1024)
            {
                _document.Undo();
                _editStatus.Text="Cannot restore images · 64 MiB texture limit";
                return;
            }
            RefreshMaterials(redo);
        }
        if (id==ModelDocument.RibbonHistory) { RefreshRibbon(_document!.LastRibbon); return; }
        if (id == ModelDocument.DiagnosticsHistory) { ShowDiagnostics(); return; }
        if (id == int.MinValue) { RefreshEmitter(_document!.LastParticle); return; }
        if (id.Value < 0)
        {
            if (_document!.LastClipChange is int index) RefreshClips(index);
            else if (_document.LastHistoryWasKey && _view.Motion != null)
            {
                _view.UpdateKeys(_document.Motion, _view.FrameMs);
                UpdateEditBar();
                if (_properties.Children.Contains(_timingSummary)) ShowExportChecks(CheckPage.Keys);
            }
            else RefreshRig(~id.Value);
            return;
        }
        _view.ClearElements();
        if (_nodesById.Count != _meshes.Count || _document?.ImportedMaterials!=materials) RebuildScene(_nodesById.Count > _meshes.Count ? -1 : id.Value);
        else RevealMove(id);
    }

    private void VertexCommand(Key key,bool individual=false)
    {
        if (key == Key.U) { ApplyUVLayout(UVProjection.Planar); return; }
        if (key == Key.V && ForeignCopy) { PasteGeometry(); return; }
        if (_document == null || _activeMesh < 0) return;
        int id = _activeMesh;
        var selected = _view.Vertices;
        int before=_meshes[id].Positions.Length;
        try
        {
            var transfer = key is Key.C or Key.X && _view.Mode3D != WireView.Element.Edge
                ? Snapshot() : null;
            if (!TopologyCommand(key, _document, id,individual)) switch (key)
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
            if (transfer != null) _owner.Copy(_document, transfer, true,_images);
            _view.RefreshVertices();
            UpdateEditBar();
            if (key == Key.C) _editStatus.Text = $"Copied {selected.Count} vertices from G{id}";
            if (key==Key.W) _editStatus.Text=before==_meshes[id].Positions.Length ?
                "No compatible vertices · Check distance, UVs, normals and weights" :
                $"Welded {before-_meshes[id].Positions.Length} vertices · {selected.Count} selected";
            if (key == Key.Y)
            {
                int added = _meshes[id].Positions.Length - before;
                _editStatus.Text = _view.Mode3D == WireView.Element.Edge ? $"Seam cut · {added} new rows · Both sides selected" :
                    added == 0 ? "Already separate" : $"Split {added} shared vertices · G to move";
            }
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
