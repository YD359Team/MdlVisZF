using System.Numerics;
using System.Text;

namespace MdlVisZF.Core;

public readonly record struct PoseOverride(int Bone, PoseChannel Channel, Vector4 Value);
public sealed record MotionClip(string Name, uint Start, uint End, bool Loop);
public sealed record RigNode(string Name, int Id, int Parent, Vector3 Pivot, bool Helper);

/// <summary>Read-only BONE/HELP hierarchy. Times are milliseconds in the original sequence range.</summary>
public sealed partial class MdxMotion
{
    internal readonly record struct Key(int Time, Vector4 Value, Vector4 In, Vector4 Out);
    internal sealed record Track(string Tag, uint Mode, int Global, Key[] Keys)
    {
        // Keep the source order for encoding other channels on this node.
        internal Key[]? SortedPreview { get; init; }
        internal Key[] PlaybackKeys => SortedPreview ?? Keys;

        internal void RequireOrderedKeys()
        {
            if (SortedPreview != null)
                throw new InvalidOperationException($"Sort out-of-order {Tag} keys before editing this channel.");
        }

        public Vector4 Sample(MotionClip clip, long elapsed, List<uint> durations, Vector4 fallback)
        {
            var keys = PlaybackKeys;
            long start = clip.Start, end = clip.End;
            if (Global >= 0)
            {
                if (Global >= durations.Count || durations[Global] == 0) return fallback;
                start = 0;
                end = durations[Global];
                elapsed %= end;
            }
            long time = start + elapsed;
            int lo = 0, hi = keys.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (keys[mid].Time <= time) lo = mid + 1;
                else hi = mid;
            }
            bool before = lo > 0 && keys[lo - 1].Time >= start;
            bool after = lo < keys.Length && keys[lo].Time <= end;
            if (!before) return after ? keys[lo].Value : fallback;
            var a = keys[lo - 1];
            if (!after || Mode == 0) return a.Value;
            var b = keys[lo];
            float t = (time - a.Time) / (float)(b.Time - a.Time);
            float u = 1 - t;
            if (Tag == "KGRT")
            {
                Quaternion q = Quaternion.Slerp(Rotation(a.Value), Rotation(b.Value), t);
                if (Mode > 1)
                    q = Quaternion.Slerp(q, Quaternion.Slerp(Rotation(a.Out), Rotation(b.In), t), 2 * t * u);
                return new(q.X, q.Y, q.Z, q.W);
            }
            return Mode switch
            {
                2 => a.Value * ((1 + 2*t)*u*u) + a.Out * (t*u*u) - b.In * (t*t*u) + b.Value * ((3 - 2*t)*t*t),
                3 => a.Value * (u*u*u) + a.Out * (3*u*u*t) + b.In * (3*u*t*t) + b.Value * (t*t*t),
                _ => Vector4.Lerp(a.Value, b.Value, t)
            };
        }
    }

    private readonly List<uint> _durations = [];
    private readonly List<MotionClip> _clips = [];
    private readonly HashSet<int> _boneIds = [];
    private readonly List<RigNode> _nodes = [];
    private readonly Dictionary<int, List<Track>> _tracks = [];
    public IReadOnlyList<MotionClip> Clips => _clips;
    public IReadOnlyList<RigNode> Nodes => _nodes;

    private static Quaternion Rotation(Vector4 v) => v.LengthSquared() > 1e-12f
        ? Quaternion.Normalize(new(v.X, v.Y, v.Z, v.W)) : Quaternion.Identity;

    // Distinct local keys only. Global sequences have their own time origin.
    public int[] KeyTimes(int clipIndex)
    {
        var clip = Clips[clipIndex];
        return _tracks.Values.SelectMany(tracks => tracks).Where(track => track.Global < 0)
            .SelectMany(track => track.Keys).Select(k => k.Time)
            .Where(t => t >= clip.Start && t <= clip.End)
            .Select(t => t - (int)clip.Start).Distinct().Order().ToArray();
    }

    public Dictionary<int, Matrix4x4> Pose(int clipIndex, long milliseconds, bool wrap = true, PoseOverride? preview = null)
    {
        var clip = Clips[clipIndex];
        long local = LocalTime(clip, milliseconds, wrap);
        var pose = new Dictionary<int, Matrix4x4>(Nodes.Count);
        foreach (var node in _nodes)
        {
            var matrix = LocalMatrix(node, clip, milliseconds, local, preview);
            if (pose.TryGetValue(node.Parent, out var parent)) matrix *= parent;
            pose.Add(node.Id, matrix);
        }
        return pose;
    }

    private static long LocalTime(MotionClip clip, long milliseconds, bool wrap)
    {
        long length = clip.End - clip.Start;
        long local = Math.Max(0, milliseconds);
        return wrap && clip.Loop && length > 0 ? local % length : Math.Min(local, length);
    }

    private Matrix4x4 LocalMatrix(RigNode node, MotionClip clip, long milliseconds, long local, PoseOverride? preview)
    {
        var translation = Vector3.Zero;
        var scale = Vector3.One;
        var rotation = Quaternion.Identity;
        foreach (var track in _tracks[node.Id])
        {
            var value = track.Sample(clip, track.Global >= 0 ? Math.Max(0, milliseconds) : local,
                _durations, track.Tag == "KGSC" ? Vector4.One : Vector4.Zero);
            if (track.Tag == "KGRT") rotation = Rotation(value);
            if (track.Tag == "KGSC") scale = new(value.X, value.Y, value.Z);
            if (track.Tag == "KGTR") translation = new(value.X, value.Y, value.Z);
        }
        // Replace one local component before inheriting the parent transform.
        if (preview is { } edit && edit.Bone == node.Id)
        {
            var v = edit.Value;
            switch (edit.Channel)
            {
                case PoseChannel.Move: translation = new(v.X, v.Y, v.Z); break;
                case PoseChannel.Rotate: rotation = Rotation(v); break;
                case PoseChannel.Scale: scale = new(v.X, v.Y, v.Z); break;
            }
        }
        return Matrix4x4.CreateTranslation(-node.Pivot) * Matrix4x4.CreateScale(scale) *
            Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(node.Pivot + translation);
    }

    public static MdxMotion Read(Stream stream, MdxIndex index)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, true);
        var motion = new MdxMotion();
        var nodes = new Dictionary<int, RigNode>();
        var pivots = new List<Vector3>();
        int budget = 500_000;
        string Name() => Encoding.UTF8.GetString(r.ReadBytes(80)).Split('\0')[0];
        float Number()
        {
            float n = r.ReadSingle();
            return float.IsFinite(n) ? n : throw new InvalidDataException("Invalid motion value.");
        }
        foreach (var c in index.Chunks.Where(c => c.Tag is "PIVT" or "SEQS" or "GLBS" or "BONE" or "HELP"))
        {
            long end = c.DataOffset + c.Size;
            if (end > stream.Length) throw new InvalidDataException("Truncated animation.");
            stream.Position = c.DataOffset;
            while (stream.Position < end)
            {
                void Check(bool ok)
                {
                    if (!ok) throw new InvalidDataException($"Invalid {c.Tag} at {stream.Position:X}.");
                }
                long left = end - stream.Position;
                if (c.Tag == "PIVT")
                {
                    Check(left >= 12 && pivots.Count < 65536);
                    pivots.Add(new(Number(), Number(), Number()));
                    continue;
                }
                if (c.Tag == "GLBS")
                {
                    Check(left >= 4 && motion._durations.Count < 16384);
                    motion._durations.Add(r.ReadUInt32());
                    continue;
                }
                if (c.Tag == "SEQS")
                {
                    Check(left >= 132 && motion._clips.Count < 4096);
                    string name = Name();
                    uint first = r.ReadUInt32(), last = r.ReadUInt32();
                    Check(last >= first);
                    stream.Position += 4;
                    motion._clips.Add(new(name, first, last, (r.ReadUInt32() & 1) == 0));
                    stream.Position += 36;
                    continue;
                }
                int tail = c.Tag == "BONE" ? 8 : 0;
                Check(left >= 96 + tail && nodes.Count < 8192);
                long limit = stream.Position + r.ReadUInt32();
                Check(limit <= end - tail && limit - stream.Position >= 92);
                var node = new RigNode(Name(), r.ReadInt32(), r.ReadInt32(), default, tail == 0);
                Check(node.Id >= 0 && nodes.TryAdd(node.Id, node));
                stream.Position += 4;
                var tracks = motion._tracks[node.Id] = [];
                while (stream.Position < limit)
                {
                    Check(limit - stream.Position >= 16 && tracks.Count < 3);
                    string tag = Encoding.ASCII.GetString(r.ReadBytes(4));
                    int count = r.ReadInt32();
                    uint mode = r.ReadUInt32();
                    int global = r.ReadInt32();
                    int stride = 4 + (tag == "KGRT" ? 16 : 12) * (mode > 1 ? 3 : 1);
                    Check(tag is "KGTR" or "KGRT" or "KGSC" && mode <= 3 &&
                        count >= 0 && count <= budget && (long)count * stride <= limit - stream.Position);
                    budget -= count;
                    var keys = new Key[count];
                    bool unordered = false;
                    Vector4 Value() => new(Number(), Number(), Number(), tag == "KGRT" ? Number() : 0);
                    for (int i = 0; i < count; i++)
                    {
                        int time = r.ReadInt32();
                        if (i > 0 && time < keys[i-1].Time) unordered = true;
                        keys[i] = new(time, Value(), mode > 1 ? Value() : default, mode > 1 ? Value() : default);
                    }
                    tracks.Add(new(tag, mode, global, keys)
                    {
                        // Stable order keeps the last source key at an exact tie.
                        SortedPreview = unordered ? keys.OrderBy(k => k.Time).ToArray() : null
                    });
                }
                stream.Position += tail;
            }
        }
        var done = new HashSet<int>();
        var depth = new Dictionary<int, int>();
        foreach (var node in nodes.Values)
        {
            if (done.Contains(node.Id)) continue;
            var chain = new Stack<RigNode>();
            var current = node;
            while (!done.Contains(current.Id))
            {
                if (chain.Count >= nodes.Count) throw new InvalidDataException("Cyclic skeleton.");
                chain.Push(current);
                if (!nodes.TryGetValue(current.Parent, out current!)) break;
            }
            while (chain.TryPop(out var part))
            {
                int level = depth.GetValueOrDefault(part.Parent) + 1;
                if (level > 256) throw new InvalidDataException("Skeleton hierarchy exceeds 256 levels.");
                depth.Add(part.Id, level);
                if (!part.Helper) motion._boneIds.Add(part.Id);
                motion._nodes.Add(part with { Pivot = part.Id < pivots.Count ? pivots[part.Id] : default });
                done.Add(part.Id);
            }
        }
        return motion;
    }
}
