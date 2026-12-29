using System.Globalization;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _newBone = new()
    {
        Text = "+ Bone", ToolTip = "Add at selection center, or create a child of the selected joint"
    };
    private Action? _showProperties;

    private void AddBone()
    {
        if (_document is not { } doc || _view.Motion is not { } motion) return;
        try
        {
            Vector3 pivot = default;
            int parent = -1;
            if (_tree.SelectedNode?.Content is Entry { Kind: Kind.Joint } entry)
            {
                var joint = motion.Nodes[entry.Id];
                parent = joint.Id;
                pivot = joint.Pivot;
            }
            else if (_activeMesh >= 0 && !_meshes[_activeMesh].Positions.IsEmpty)
                pivot = doc.Position(_activeMesh, _view.VertexMode && _view.Vertices.Count > 0 ? _view.Vertices : null);
            _poseMode = false;
            int id = doc.AddBone(NextBoneName(motion),pivot,parent);
            RefreshRig(id);
            _editStatus.Text = $"Bone #{id} created · edit name and pivot in Properties";
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            _editStatus.Text = ex.Message;
        }
    }

    private static string NextBoneName(MdxMotion motion)
    {
        var names = motion.Nodes.Select(n => n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int i = 1;
        while (names.Contains($"Bone.{i:000}")) i++;
        return $"Bone.{i:000}";
    }

    private void StartPlacement(RigNode joint, bool chain)
    {
        if (_document is not { } doc) return;
        _view.PlaceJoint(joint,pivot =>
        {
            if (_document != doc) return;
            try
            {
                if (chain)
                {
                    int id = doc.AddBone(NextBoneName(doc.Motion),pivot,joint.Id);
                    RefreshRig(id);
                    StartPlacement(doc.Motion.Nodes.Single(n => n.Id == id),true);
                }
                else
                {
                    doc.EditBone(joint.Id,joint.Name,joint.Parent,pivot);
                    RefreshRig(joint.Id);
                    _editStatus.Text = $"Moved pivot #{joint.Id} · child pivots unchanged";
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
            {
                _editStatus.Text = ex.Message;
            }
        });
        _editStatus.Text = (chain ? $"Chain from #{joint.Id} · Click to add child" : "Click to place pivot") +
            " · Middle drag to orbit · Esc to finish";
    }

    private void RefreshRig(int id)
    {
        if (_document == null) return;
        _view.BindMotion(_document.Motion);
        RebuildScene(-1);
        _showOutline?.Invoke();
        _showProperties?.Invoke();
        if (_joints.TryGetValue(id, out var node))
        {
            node.ExpandAncestors();
            _tree.SelectedNode = node;
        }
        _view.Focus();
    }

    private void BoneProperties(RigNode joint, MdxMotion motion)
    {
        if (joint.Helper || _document == null) return;
        var name = new TextBox { Text = joint.Name, Watermark = "Bone name", ToolTip = "Name · up to 79 UTF-8 bytes" };
        int parent = joint.Parent;
        string ParentLabel() => parent < 0 ? "Parent · None ›" :
            $"Parent · {Clean(motion.Nodes.FirstOrDefault(n => n.Id == parent)?.Name ?? $"#{parent}")} ›";
        var choose = new Button { Text = ParentLabel() };
        choose.Click += (_, _) =>
        {
            var excluded = new HashSet<int> { joint.Id };
            List<MenuItem> items = [];
            MenuItem Option(int id, string label)
            {
                var option = new MenuItem { Text = label };
                option.Click += (_, _) => { parent = id; choose.Text = ParentLabel(); };
                return option;
            }
            items.Add(Option(-1, "None · root"));
            int count = 0;
            foreach (var candidate in motion.Nodes)
            {
                if (excluded.Contains(candidate.Parent)) excluded.Add(candidate.Id);
                if (excluded.Contains(candidate.Id)) continue;
                string label = $"#{candidate.Id}   {Clean(candidate.Name)}";
                var item = Option(candidate.Id, label);
                if (motion.Nodes.Count <= 18) items.Add(item);
                else
                {
                    if (count++ % 18 == 0) items.Add(new MenuItem { Text = label + " …" });
                    items[^1].Items.Add(item);
                }
            }
            Popup(choose, items);
        };
        var coords = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3,
            CrossAxisAlignment = CrossAxisAlignment.Center, OverflowX = Overflow.Auto };
        var fields = new TextBox[3];
        for (int i = 0; i < fields.Length; i++)
        {
            string axis = "XYZ"[i].ToString();
            coords.Children.Add(new Label { Text = axis });
            fields[i] = new TextBox { Width = 60, Text = joint.Pivot[i].ToString("R", CultureInfo.InvariantCulture),
                ToolTip = "Pivot " + axis };
            coords.Children.Add(fields[i]);
        }
        var apply = new Button { Text = "Apply bone" };
        apply.Click += (_, _) =>
        {
            if (_document == null || _view.Motion != motion) return;
            Vector3 pivot = default;
            for (int i = 0; i < 3; i++)
            {
                if (!float.TryParse(fields[i].Text?.Replace(',', '.'), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                {
                    _editStatus.Text = "Enter finite X, Y and Z coordinates";
                    fields[i].Focus();
                    return;
                }
                pivot[i] = value;
            }
            try
            {
                if (_document.EditBone(joint.Id, name.Text?.Trim() ?? "", parent, pivot))
                    RefreshRig(joint.Id);
                _editStatus.Text = $"Bone #{joint.Id} · local tracks preserved";
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
            {
                _editStatus.Text = ex.Message;
            }
        };
        _properties.Children.Add(name);
        _properties.Children.Add(choose);
        _properties.Children.Add(coords);
        var chain = new Button { Text = "Chain", ToolTip = "Click to add successive children at parent depth · Esc to finish" };
        var move = new Button { Text = "Set pivot", ToolTip = "Place this pivot in the view plane · Leaves child pivots in place" };
        chain.Click += (_,_) => StartPlacement(joint,true);
        move.Click += (_,_) => StartPlacement(joint,false);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4,
            OverflowX = Overflow.Auto, Children = { apply,chain,move } };
        StyleToolbar(tools);
        _properties.Children.Add(tools);
        if (_document.BindPoseCount < 0) _properties.Children.Add(new Label { Text = "BPOS · ambiguous or invalid table" });
        else if (_document.BindPoseCount > 0)
        {
            var edit = new Button { Text = "Bind matrix…", ToolTip = "BPOS coefficients in file order · export only" };
            edit.Click += (_,_) => BindProperties(joint);
            _properties.Children.Add(edit);
        }
    }

    private void BindProperties(RigNode joint)
    {
        if (_document is not { } doc) return;
        _properties.Children.Clear();
        var index = new TextBox { Width = 70, Watermark = "Index" };
        var read = new Button { Text = "Load" };
        var apply = new Button { Text = "Apply BPOS", IsEnabled = false };
        var back = new Button { Text = "Back to bone" };
        _properties.Children.Add(new Label { Text = $"BPOS · 0 … {doc.BindPoseCount-1} · export only" });
        _properties.Children.Add(new Label { Text = "Choose matrix index · file order" });
        _properties.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4,
            Children = { index,read } });
        TextBox[] fields = new TextBox[12];
        for (int row = 0; row < 4; row++)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, OverflowX = Overflow.Auto };
            for (int col = 0; col < 3; col++)
            {
                int i = row*3+col;
                fields[i] = new TextBox { Width = 73, ToolTip = $"BPOS coefficient {i}" };
                line.Children.Add(fields[i]);
            }
            _properties.Children.Add(line);
        }
        int loaded = -1;
        index.TextChanged += (_,_) => { loaded = -1; apply.IsEnabled = false; };
        read.Click += (_,_) =>
        {
            if (!int.TryParse(index.Text,out int id) || (uint)id >= doc.BindPoseCount)
            {
                _editStatus.Text = "Choose a matrix index in range";
                return;
            }
            var matrix = doc.BindMatrix(id);
            for (int i = 0; i < fields.Length; i++) fields[i].Text = matrix[i].ToString("R",CultureInfo.InvariantCulture);
            loaded = id;
            apply.IsEnabled = true;
            _editStatus.Text = $"Loaded BPOS #{id}";
        };
        apply.Click += (_,_) =>
        {
            if (loaded < 0 || _document != doc) return;
            var values = new float[12];
            for (int i = 0; i < fields.Length; i++)
                if (!float.TryParse(fields[i].Text?.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out values[i]) ||
                    !float.IsFinite(values[i]))
                {
                    fields[i].Focus();
                    _editStatus.Text = "Use finite coefficients";
                    return;
                }
            doc.SetBindMatrix(joint.Id,loaded,values);
            UpdateEditBar();
            _editStatus.Text = $"BPOS #{loaded} · export only";
        };
        back.Click += (_,_) => Inspect(_tree.SelectedNode?.Content as Entry);
        _properties.Children.Add(apply);
        _properties.Children.Add(back);
        index.Focus();
    }
}
