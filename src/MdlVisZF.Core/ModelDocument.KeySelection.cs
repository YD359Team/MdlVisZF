namespace MdlVisZF.Core;

public readonly record struct SelectedKey(PoseChannel Channel, int Ms);

public sealed partial class ModelDocument
{
    public void ShiftKeys(int bone, int clip, IEnumerable<SelectedKey> selection, int deltaMs) =>
        ChangeKeys(bone,Motion.ChangeSelection(bone,clip,selection,deltaMs));

    public void DuplicateKeys(int bone,int clip,IEnumerable<SelectedKey> selection,int deltaMs) =>
        ChangeKeys(bone,Motion.ChangeSelection(bone,clip,selection,deltaMs,true));

    public void DeleteKeys(int bone, int clip, IEnumerable<SelectedKey> selection) =>
        ChangeKeys(bone,Motion.ChangeSelection(bone,clip,selection,null));
}

public sealed partial class MdxMotion
{
    internal byte[] ChangeSelection(int bone, int clip, IEnumerable<SelectedKey> selection, int? delta,bool duplicate=false)
    {
        int start = KeyTime(clip,0);
        if (Clips.Where((_,i) => i != clip).Any(c => c.Start <= Clips[clip].End && c.End >= Clips[clip].Start))
            throw new InvalidOperationException("Overlapping clip ranges are read-only.");
        var selected = selection.ToHashSet();
        if (selected.Count == 0) throw new InvalidOperationException("Choose keys first.");
        var result = _tracks.TryGetValue(bone,out var tracks) ? tracks.ToList() :
            throw new InvalidOperationException("Select a bone.");
        foreach (var group in selected.GroupBy(k => k.Channel))
        {
            var track = LocalTrack(bone,group.Key) ?? throw new InvalidOperationException("Missing channel.");
            var times = group.Select(k => KeyTime(clip,k.Ms)).ToHashSet();
            var keys = new List<Key>();
            int found = 0;
            foreach (var key in track.Keys)
            {
                if (!times.Contains(key.Time)) { keys.Add(key); continue; }
                found++;
                if (duplicate) keys.Add(key);
                if (delta.HasValue)
                    keys.Add(key with { Time = KeyTime(clip,key.Time-(long)start+delta.Value) });
            }
            if (found != times.Count || keys.Select(k => k.Time).Distinct().Count() != keys.Count)
                throw new InvalidOperationException("Missing or colliding keys. Selection unchanged.");
            if (keys.Count == 0) result.Remove(track);
            else result[result.IndexOf(track)] = track with { Keys = keys.OrderBy(k => k.Time).ToArray() };
        }
        return Encode(result);
    }
}
