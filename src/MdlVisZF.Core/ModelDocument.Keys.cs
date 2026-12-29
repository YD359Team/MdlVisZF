using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelDocument
{
    private readonly Dictionary<int,byte[]> _keys = [];
    private sealed record KeyChange(int Bone, byte[]? Before, byte[] After)
        : Entry(~Bone, 128L + (Before?.Length ?? 0) + After.Length);

    private void RestoreKeys(int bone, byte[]? data)
    {
        if (data == null) _keys.Remove(bone);
        else _keys[bone] = data;
        _motion = null;
    }

    public void SetKey(int bone, PoseChannel channel, int clip, long ms, Vector4 value) =>
        ChangeKeys(bone, Motion.EditKeys(bone, channel, clip, ms, value, null));

    public void RemoveKey(int bone, PoseChannel channel, int clip, long ms) =>
        ChangeKeys(bone, Motion.EditKeys(bone, channel, clip, ms, null, null));

    public void MoveKey(int bone, PoseChannel channel, int clip, long ms, long destination) =>
        ChangeKeys(bone, Motion.EditKeys(bone, channel, clip, ms, null, destination));

    private void ChangeKeys(int bone, byte[] data)
    {
        var before = _keys.GetValueOrDefault(bone);
        if (before != null && before.AsSpan().SequenceEqual(data)) return;
        var previous = Motion;
        RestoreKeys(bone, data);
        try
        {
            _ = Motion;
            Rebuild();
        }
        catch
        {
            RestoreKeys(bone, before);
            _motion = previous;
            throw;
        }
        Remember(new KeyChange(bone, before, data));
    }
}
