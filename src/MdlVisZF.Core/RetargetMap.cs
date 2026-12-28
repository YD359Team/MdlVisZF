using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>One-to-one links between two immutable rig snapshots. IDs are local to each file.</summary>
public sealed class RetargetMap
{
    public MdxMotion Source { get; }
    public MdxMotion Target { get; }
    public bool ScaleTranslations { get; set; }
    private readonly Dictionary<int,RigNode> _from, _to;
    private readonly Dictionary<int,(RigNode Bone,string Reason)> _links = [];
    private readonly HashSet<int> _used = [];
    public int Count => _links.Count;
    public RigNode? Destination(int id) => _links.TryGetValue(id,out var pair) ? pair.Bone : null;
    public string Reason(int id) => _links.TryGetValue(id,out var pair) ? pair.Reason : "Skipped";
    public bool IsUsed(int id) => _used.Contains(id);

    public RetargetMap(MdxMotion source, MdxMotion target)
    {
        Source = source;
        Target = target;
        _from = source.Nodes.Where(n => !n.Helper).ToDictionary(n => n.Id);
        _to = target.Nodes.Where(n => !n.Helper).ToDictionary(n => n.Id);
        AutoMap();
    }

    private static string Canonical(string name)
    {
        string key = new string(name.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return key.StartsWith("BONE",StringComparison.Ordinal) ? key[4..] : key;
    }

    public void AutoMap()
    {
        _links.Clear();
        _used.Clear();
        void Match(Func<RigNode,string> key, string reason)
        {
            Dictionary<string,RigNode> Unique(IEnumerable<RigNode> nodes) =>
                nodes.GroupBy(key,StringComparer.OrdinalIgnoreCase)
                    .Where(g => !string.IsNullOrWhiteSpace(g.Key) && g.Count() == 1)
                    .ToDictionary(g => g.Key,g => g.Single(),StringComparer.OrdinalIgnoreCase);
            var targets = Unique(_to.Values);
            foreach (var (name,node) in Unique(_from.Values))
                if (!_links.ContainsKey(node.Id) && targets.TryGetValue(name,out var target) && _used.Add(target.Id))
                    _links.Add(node.Id,(target,reason));
        }
        Match(n => n.Name,"Name");
        Match(n => Canonical(n.Name),"Normalized");
        // Resolve repeated joint names only within corresponding sibling sets.
        static Dictionary<(int,string),RigNode> Siblings(IEnumerable<RigNode> nodes) =>
            nodes.GroupBy(n => (n.Parent,Canonical(n.Name))).Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key,g => g.Single());
        var left = Siblings(_from.Values);
        var right = Siblings(_to.Values);
        foreach (var node in Source.Nodes)
        {
            if (node.Helper || _links.ContainsKey(node.Id) || Destination(node.Parent) is not { } parent) continue;
            var name = Canonical(node.Name);
            if (name.Length > 0 && left.ContainsKey((node.Parent,name)) &&
                right.TryGetValue((parent.Id,name),out var child) && _used.Add(child.Id))
                _links.Add(node.Id,(child,"Parent + name"));
        }
    }

    public void Assign(int sourceId, int? targetId)
    {
        if (!_from.ContainsKey(sourceId) || targetId is int id && !_to.ContainsKey(id))
            throw new ArgumentException("Only bones in the selected rigs can be linked.");
        if (Destination(sourceId)?.Id == targetId) return;
        if (targetId.HasValue && IsUsed(targetId.Value))
            throw new InvalidOperationException("Skip the existing link first.");
        if (_links.Remove(sourceId,out var previous)) _used.Remove(previous.Bone.Id);
        if (targetId is int next)
        {
            _links.Add(sourceId,(_to[next],"Manual"));
            _used.Add(next);
        }
    }

    public bool ParentsMatch(int id) => Destination(id) is { } target &&
        (_from[id].Parent < 0 ? target.Parent < 0 : Destination(_from[id].Parent)?.Id == target.Parent);

    public float Factor(int id)
    {
        if (!ScaleTranslations || !ParentsMatch(id)) return 1;
        var node = _from[id];
        var target = Destination(id)!;
        if (!_from.TryGetValue(node.Parent,out var parent)) return 1;
        float a = Vector3.Distance(node.Pivot,parent.Pivot);
        float b = Vector3.Distance(target.Pivot,_to[target.Parent].Pivot);
        return a > 1e-5f && b > 1e-5f && float.IsFinite(b/a) && b/a > 0 ? b/a : 1;
    }
}
