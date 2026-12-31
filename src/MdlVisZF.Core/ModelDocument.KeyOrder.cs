namespace MdlVisZF.Core;

/// <summary>Repeated times count groups, including exact copies. Conflicts also compare tangents.</summary>
public sealed record KeyOrderFinding(int Node, string Channel, int Global, bool Unordered,
    int RepeatedTimes, int Conflicts, int? FirstRepeat);

public sealed partial class MdxMotion
{
    public IReadOnlyList<KeyOrderFinding> DiagnoseKeyOrder()
    {
        List<KeyOrderFinding> issues = [];
        foreach (var (node,tracks) in _tracks)
        foreach (var track in tracks)
        {
            var keys = track.PlaybackKeys;
            int repeats = 0, conflicts = 0;
            int? first = null;
            for (int i = 1; i < keys.Length; i++)
            {
                var key = keys[i-1];
                if (key.Time != keys[i].Time) continue;
                first ??= key.Time;
                repeats++;
                bool conflict = false;
                do
                {
                    if (keys[i] != key) conflict = true;
                    i++;
                } while (i < keys.Length && keys[i].Time == key.Time);
                if (conflict) conflicts++;
            }
            if (track.SortedPreview != null || repeats > 0)
                issues.Add(new(node,track.Tag,track.Global,track.SortedPreview != null,repeats,conflicts,first));
        }
        return issues;
    }

    internal Dictionary<int,byte[]> SortedTracks()
    {
        var changes = new Dictionary<int,byte[]>();
        foreach (var (node,tracks) in _tracks)
            if (tracks.Any(t => t.SortedPreview != null))
                changes.Add(node,Encode(tracks.Select(t => t.SortedPreview == null ? t :
                    t with { Keys = t.SortedPreview, SortedPreview = null })));
        return changes;
    }
}

public sealed partial class ModelDocument
{
    /// <summary>Stable sort of BONE/HELP tracks only. Keep all equal-time keys in source order.</summary>
    public void SortAnimationKeys()
    {
        var changes = Motion.SortedTracks();
        if (changes.Count != 0) CommitBatch(_sequences,changes,-1,-1);
    }
}
