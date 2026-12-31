using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Controls.Tree;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private enum Kind { Mesh, Material, Texture, Clip, Joint, Particle, Ribbon }
    private sealed record Entry(Kind Kind, int Id, string Caption)
    {
        public override string ToString() => Caption;
    }

    private readonly TreeView _tree = new() { ItemText = node => node.Content?.ToString() ?? "" };
    private readonly List<TreeNode> _nodesById = [];
    private TreeNode? _textureRoot;
    private readonly StackPanel _properties = new()
    {
        OverflowY = Overflow.Auto, Padding = new(10), Spacing = 7, Orientation = Orientation.Vertical
    };

    private static string Clean(string value) =>
        new(value.Select(c => char.IsControl(c) ? '?' : c).ToArray());

    private Entry MeshEntry(int i)
    {
        var mesh = _meshes[i];
        string lod = mesh.LevelOfDetail < 0 ? "Shared" : $"LOD {mesh.LevelOfDetail}";
        return new Entry(Kind.Mesh, i, $"G{i}   {lod}   ·   M{mesh.MaterialId}");
    }

    private void PopulateTree()
    {
        if (_assets == null) return;
        _joints.Clear();
        _fxNodes.Clear();
        _ribbonNodes.Clear();
        _clipNodes.Clear();
        _tree.BeginUpdate();
        try
        {
            var geometry = new TreeNode($"Geosets ({_meshes.Count})") { IsExpanded = true };
            for (int i = 0; i < _meshes.Count; i++)
            {
                var node = new TreeNode(MeshEntry(i));
                geometry.Children.Add(node);
                _nodesById.Add(node);
            }
            _tree.Nodes.Add(geometry);
            if (_view.Motion is { } rig)
            {
                var clips = new TreeNode($"Animations ({rig.Clips.Count})");
                for (int i = 0; i < rig.Clips.Count; i++)
                {
                    var item = new TreeNode(new Entry(Kind.Clip, i, Clean(rig.Clips[i].Name)));
                    clips.Children.Add(item);
                    _clipNodes.Add(item);
                }
                if (rig.Clips.Count > 0) _tree.Nodes.Add(clips);
                var bones = new TreeNode($"Skeleton ({rig.Nodes.Count})");
                var parents = new Dictionary<int, TreeNode>();
                for (int i = 0; i < rig.Nodes.Count; i++)
                {
                    var joint = rig.Nodes[i];
                    var node = new TreeNode(new Entry(Kind.Joint, i, Clean(joint.Name)));
                    parents.GetValueOrDefault(joint.Parent, bones).Children.Add(node);
                    parents[joint.Id] = _joints[joint.Id] = node;
                }
                if (rig.Nodes.Count > 0) _tree.Nodes.Add(bones);
            }
            if (_document is { } model && model.Particles.Count+model.Ribbons.Count>0)
            {
                var group = new TreeNode($"Effects ({model.Particles.Count+model.Ribbons.Count})");
                foreach (var fx in model.Particles)
                {
                    var leaf = new TreeNode(new Entry(Kind.Particle,_fxNodes.Count,$"PRE2 · {Clean(fx.Name)}"));
                    group.Children.Add(leaf);
                    _fxNodes.Add(leaf);
                }
                foreach (var r in model.Ribbons)
                {
                    var leaf=new TreeNode(new Entry(Kind.Ribbon,_ribbonNodes.Count,$"RIBB · {Clean(r.Name)}"));
                    group.Children.Add(leaf);
                    _ribbonNodes.Add(leaf);
                }
                _tree.Nodes.Add(group);
            }
            if (_document?.RibbonWarning is string error) _tree.Nodes.Add(new TreeNode(error));
            if (_document?.ParticleWarning is string warning) _tree.Nodes.Add(new TreeNode(warning));
            var materials = new TreeNode($"Materials ({_assets.MaterialCount})");
            for (int i = 0; i < _assets.MaterialCount; i++)
                materials.Children.Add(new TreeNode(new Entry(Kind.Material, i, $"Material M{i}")));
            _tree.Nodes.Add(materials);
            var textures = _assets.Textures;
            var images = _textureRoot = new TreeNode($"Textures ({textures.Count})");
            for (int i = 0; i < textures.Count; i++)
            {
                string name = Clean(textures[i].Name).Replace('\\', '/').Split('/')[^1];
                images.Children.Add(new TreeNode(new Entry(Kind.Texture, i, $"T{i}   {name}")));
            }
            _tree.Nodes.Add(images);
        }
        finally { _tree.EndUpdate(); }
        Inspect(null);
    }

    private void ClearSelection()
    {
        if (_tree.SelectedNode == null) Inspect(null);
        else _tree.SelectedNode = null;
    }

    private void Inspect(Entry? entry)
    {
        void Row(string text) => _properties.Children.Add(new Label { Text = text, HorizontalContentAlign = HorizontalContentAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis });
        int active = entry?.Kind == Kind.Mesh ? entry.Id : -1;
        if (_activeMesh != active) _view.ClearElements();
        _activeMesh = active;
        UpdateEditBar();
        _view.FrameChanged = null;
        _view.SetPoseTarget(null);
        _insertPoseKey = null;
        _normalizeSkin = null;
        _properties.Children.Clear();
        _view.SetDiagnostics(null,null);
        _view.PreviewParticle(null);
        int target = TextureTarget(entry);
        _loadTexture.IsVisible = _loadTexture.IsEnabled = target >= 0;
        _saveTexture.IsVisible = target>=0 && _images.ContainsKey(target);
        _resource.IsVisible = entry?.Kind == Kind.Texture || _assets?.Warning != null;
        _view.Highlight(null);
        _view.ShowWeights(null);
        bool rebuild = _filter != null;
        _filter = null;
        _resource.Text = _assets?.Warning ?? "";
        if (entry == null || _assets == null)
        {
            if (_meshes.Count == 0)
            {
                Row(_document == null ? "Open a file or create a model." : "Add a mesh with Shift + A.");
                return;
            }
            Row("Select a mesh to edit.");
            Row("Middle drag    Orbit");
            Row("Shift + middle drag    Pan");
            Row("Wheel    Zoom to cursor");
            if (rebuild && _meshes.Count > 0) RefreshView();
            return;
        }

        Row(entry.Caption);
        if (entry.Kind==Kind.Ribbon) { RibbonProperties(entry.Id); return; }
        if (entry.Kind == Kind.Particle) { ParticleProperties(entry.Id); return; }
        if (entry.Kind is Kind.Clip or Kind.Joint && _view.Motion is { } motion)
        {
            if (entry.Kind == Kind.Clip)
            {
                var clip = motion.Clips[entry.Id];
                Row($"{clip.Start} – {clip.End} ms   ·   {(clip.Loop ? "Loop" : "Once")}");
                if (_view.ClipIndex != entry.Id || _view.FrameMs < 0) _view.SelectClip(entry.Id);
                ClipProperties(entry.Id);
            }
            else
            {
                var joint = motion.Nodes[entry.Id];
                _view.ShowWeights(joint.Id);
                if (!joint.Helper && _owner.ClipboardMesh!=null && _document!=null)
                {
                    var attach=new Button { Text="Paste at bone",ToolTip="Center the copied mesh on this pivot and import its static material" };
                    attach.Click += async (_,_)=>await PasteWithMaterial();
                    _properties.Children.Add(attach);
                }
                if (!joint.Helper && _document != null && motion.Clips.Count > 0)
                {
                    var toggle = new Button { Text = _poseMode ? "Edit bone" : "Pose" };
                    toggle.Click += (_, _) =>
                    {
                        _poseMode = !_poseMode;
                        if (_poseMode)
                        {
                            _view.SetVertexMode(false);
                            _view.JumpTo(Math.Max(0, _view.FrameMs));
                        }
                        Inspect(entry);
                        _view.Focus();
                    };
                    if (_poseMode) { PoseProperties(joint, toggle); return; }
                    _properties.Children.Add(toggle);
                }
                BoneProperties(joint, motion);
                InspectWeights(joint, Row);
                Row($"{(joint.Helper ? "Helper" : "Bone")} {joint.Id}   ·   Parent {joint.Parent}");
                Row($"Pivot   {joint.Pivot.X:G5}   {joint.Pivot.Y:G5}   {joint.Pivot.Z:G5}");
            }
            if (rebuild) RefreshView();
            return;
        }
        if (entry.Kind == Kind.Mesh && _meshes[entry.Id].UV.IsEmpty) Row("No UVs · solid preview");
        else if (target >= 0) Row(_images.TryGetValue(target, out var image)
            ? $"T{target}   {image.Width} × {image.Height}   ·   {ImageSource(target)}" : $"T{target} missing · Load texture…");
        int id = entry.Id;
        IEnumerable<TextureUse> links = _assets.Uses;
        if (entry.Kind == Kind.Mesh)
        {
            var mesh = _meshes[id];
            if (mesh.LevelOfDetail >= 0)
            {
                int level = Array.IndexOf(_levels, mesh.LevelOfDetail);
                rebuild |= _level != level;
                _level = level;
            }
            _view.Highlight(mesh);
            if (_document != null && !mesh.Positions.IsEmpty && _view.Motion?.Nodes.Any(n => !n.Helper) == true)
                AddBrushTools(id);
            if (_document == null && !mesh.Positions.IsEmpty)
            {
                var center = GeometryTransform.Center(mesh, null);
                Row($"Center   X {center.X:G6}   Y {center.Y:G6}   Z {center.Z:G6}");
            }
            Row($"{mesh.Positions.Length:N0} vertices    {mesh.Indices.Length / 3:N0} triangles");
            if (mesh.MaterialId >= _assets.MaterialCount) Row("Material reference unresolved");
            links = links.Where(u => u.Material == mesh.MaterialId);
        }
        else if (entry.Kind == Kind.Material)
        {
            links = links.Where(u => u.Material == id);
            _filter = [(uint)id];
        }
        else
        {
            var texture = _assets.Textures[id];
            _resource.Text = Clean(texture.Name);
            Row($"Replaceable ID {texture.ReplaceableId}    Wrap {texture.Flags & 3}");
            links = links.Where(u => u.Texture == id).ToArray();
            if (links.Any()) _filter = links.Select(u => (uint)u.Material).ToHashSet();
        }

        if (_filter != null)
            Row($"{_meshes.Count(m => _filter.Contains(m.MaterialId))} linked geosets across all LODs");
        var references = links.ToArray();
        if (references.Length == 0) Row("No static texture links");
        var textures = _assets.Textures;
        foreach (var use in references.Take(4))
        {
            string name = (uint)use.Texture < textures.Count
                ? Clean(textures[use.Texture].Name).Replace('\\', '/').Split('/')[^1] : "(invalid)";
            int slot = _assets.PreviewSlot(use);
            string role = slot switch { 0 => "Diffuse", 1 => "Normal", 2 => "ORM", 3 => "Emissive", _ => $"S{slot}" };
            Row($"M{use.Material}  L{use.Layer}  {role}  →  T{use.Texture}  {name}");
        }
        if (references.Length > 4) Row($"+{references.Length - 4} more links");
        if ((rebuild || _filter != null) && _meshes.Count > 0) RefreshView();
    }
}
