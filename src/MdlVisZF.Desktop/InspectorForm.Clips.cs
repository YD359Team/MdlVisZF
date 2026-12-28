using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Controls.Tree;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class InspectorForm
{
    internal (MdxMotion Motion,int Clip)? AnimationCopy { get; set; }
    internal (MdxMotion Motion,int Clip,long Ms)? PoseCopy { get; set; }
}

internal sealed partial class SceneEditor
{
    private readonly Button _manageClip = new() { Text = "Clip…", ToolTip = "Create, edit or transfer animations" };
    private readonly List<TreeNode> _clipNodes = [];

    private void SetupClips()
    {
        _gizmoTools.Children.Add(_manageClip);
        _manageClip.Click += (_, _) => InspectClip(_view.ClipIndex);
        _view.ClipChanged += index =>
        {
            if (_tree.SelectedNode?.Content is Entry { Kind: Kind.Clip } selected && selected.Id != index)
                InspectClip(index);
        };
    }

    private void InspectClip(int index)
    {
        if (_document == null || _view.Motion == null) return;
        _showOutline?.Invoke();
        _showProperties?.Invoke();
        if (_clipNodes.Count == 0)
        {
            ClearSelection();
            _properties.Children.Clear();
            ClipProperties(-1);
            return;
        }
        var node = _clipNodes[Math.Clamp(index,0,_clipNodes.Count-1)];
        node.ExpandAncestors();
        if (_tree.SelectedNode == node) Inspect(node.Content as Entry);
        else _tree.SelectedNode = node;
    }

    private void RefreshClips(int index)
    {
        if (_document == null) return;
        _view.BindMotion(_document.Motion);
        RebuildScene(-1);
        InspectClip(index);
    }

    private void ClipProperties(int index)
    {
        if (_document is not { } doc || _view.Motion is not { } motion) return;
        var clip = index >= 0 ? motion.Clips[index] : null;
        var name = new TextBox { Text = clip?.Name ?? "Stand", ToolTip = "Clip name" };
        var duration = new TextBox { Width = 75, Text = clip == null ? "1000" : (clip.End-clip.Start).ToString(),
            ToolTip = "Duration in milliseconds" };
        bool loop = clip?.Loop ?? true;
        var repeat = new Button { Text = loop ? "Loop" : "Once" };
        repeat.Click += (_,_) => { loop = !loop; repeat.Text = loop ? "Loop" : "Once"; };
        string Unique(string basis)
        {
            var names = motion.Clips.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (System.Text.Encoding.UTF8.GetByteCount(basis) > 70) basis = "Animation";
            if (!names.Contains(basis)) return basis;
            int n = 2;
            while (names.Contains($"{basis} {n}")) n++;
            return $"{basis} {n}";
        }
        int Duration()
        {
            if (!int.TryParse(duration.Text,out int ms) || ms < 1)
                throw new InvalidOperationException("Enter a positive duration in ms.");
            return ms;
        }
        Button Command(string title, Action run, string tip)
        {
            var b = new Button { Text = title, ToolTip = tip };
            b.Click += (_,_) =>
            {
                if (_document != doc || _view.Motion != motion) return;
                try { run(); }
                catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
                {
                    _editStatus.Text = ex.Message;
                }
            };
            return b;
        }
        StackPanel Row() => new() { Orientation = Orientation.Horizontal, Spacing = 4,
            OverflowX = Overflow.Auto, CrossAxisAlignment = CrossAxisAlignment.Center };
        _properties.Children.Add(name);
        var timing = Row();
        timing.Children.Add(duration);
        timing.Children.Add(new Label { Text = "ms" });
        timing.Children.Add(repeat);
        if (clip != null) timing.Children.Add(Command("Apply",() =>
        {
            doc.EditClip(index,name.Text ?? "",Duration(),loop);
            RefreshClips(index);
        },"Rename or rescale this clip and its local keys"));
        _properties.Children.Add(timing);
        var actions = Row();
        actions.Children.Add(Command("New clip",() =>
            RefreshClips(doc.AddClip(Unique(name.Text?.Trim() ?? ""),Duration(),loop)),
            "Create an empty clip with the displayed settings"));
        if (clip != null)
        {
            actions.Children.Add(Command("Duplicate",() =>
                RefreshClips(doc.AddClip(Unique(name.Text?.Trim() ?? ""),Duration(),loop,index)),
                "Copy local bone and helper keys into a new interval"));
            actions.Children.Add(Command("Delete clip",() =>
            {
                doc.DeleteClip(index);
                RefreshClips(index);
            },"Remove the clip and its local keys · Undo restores them"));
        }
        _properties.Children.Add(actions);
        var transfer = Row();
        if (clip != null) transfer.Children.Add(Command("Copy clip",() =>
        {
            _owner.AnimationCopy = (motion,index);
            _editStatus.Text = $"Copied {Clean(clip.Name)} · Paste clip in either scene";
        },"Snapshot local bone animation for either scene"));
        transfer.Children.Add(Command("Paste clip",() =>
        {
            if (_owner.AnimationCopy is not { } copy) throw new InvalidOperationException("Copy a clip first.");
            var result = doc.ImportBoneClip(copy.Motion,copy.Clip,Unique(copy.Motion.Clips[copy.Clip].Name));
            RefreshClips(result.Clip);
            _editStatus.Text = $"Imported tracks on {result.Matched} matching bones · check playback";
        },"Create a clip using local tracks of uniquely named bones"));
        _properties.Children.Add(transfer);
    }
}
