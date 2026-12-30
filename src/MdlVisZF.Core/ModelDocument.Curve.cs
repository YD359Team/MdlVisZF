using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class MdxMotion
{
    /// <summary>A detached preview of one local translation or scale track within one clip.</summary>
    public sealed class CurveEdit
    {
        private readonly MdxMotion _motion;
        private readonly MotionClip _clip;
        private readonly Track? _original;
        private readonly Vector4 _fallback;
        private Track _draft;
        internal int Bone { get; }
        public int Count => _draft.Keys.Length;
        public int Duration => (int)(_clip.End - _clip.Start);

        internal CurveEdit(MdxMotion motion, int bone, PoseChannel channel, int clip)
        {
            if (channel is not (PoseChannel.Move or PoseChannel.Scale))
                throw new InvalidOperationException("Choose Move or Scale.");
            int start = motion.KeyTime(clip, 0);
            _motion = motion;
            _clip = motion.Clips[clip];
            Bone = bone;
            if (motion.Clips.Where((_, i) => i != clip).Any(c => c.Start <= _clip.End && c.End >= _clip.Start))
                throw new InvalidOperationException("Overlapping clip ranges are read-only.");
            _original = motion.LocalTrack(bone, channel);
            _fallback = channel == PoseChannel.Move ? Vector4.Zero : new Vector4(1,1,1,0);
            var keys = _original?.Keys.Where(k => k.Time >= start && k.Time <= _clip.End).ToArray() ?? [];
            for (int i = 1; i < keys.Length; i++)
                if (keys[i-1].Time >= keys[i].Time)
                    throw new InvalidOperationException("Multiple keys at the same time.");
            _draft = new Track(TagOf(channel), _original?.Mode ?? 1, -1, keys);
        }

        public int TimeAt(int index) => _draft.Keys[index].Time - (int)_clip.Start;
        public Vector4 ValueAt(int index) => _draft.Keys[index].Value;
        public Vector4 Sample(int ms)
        {
            if ((uint)ms > Duration) throw new InvalidOperationException("Choose a frame within the clip.");
            return _draft.Sample(_clip, ms, _motion._durations, _fallback);
        }

        /// <summary>Find the first key at or after a clip-relative time, or Count.</summary>
        public int LowerBound(int ms)
        {
            int lo = 0, hi = Count;
            while (lo < hi)
            {
                int mid = lo + (hi-lo)/2;
                if (TimeAt(mid) < ms) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        public int Insert(int ms)
        {
            int i = LowerBound(ms);
            if (i < Count && TimeAt(i) == ms) return i;
            var value = Sample(ms);
            var keys = new Key[Count + 1];
            Array.Copy(_draft.Keys, keys, i);
            keys[i] = new Key((int)_clip.Start + ms, value, default, default);
            Array.Copy(_draft.Keys, i, keys, i + 1, Count - i);
            _draft = _draft with { Keys = keys };
            return i;
        }

        public void SetValue(int index, int axis, float value)
        {
            if ((uint)axis > 2 || !float.IsFinite(value)) throw new InvalidOperationException("Invalid curve value.");
            ref var key = ref _draft.Keys[index];
            var v = key.Value;
            v[axis] = value;
            key = key with { Value = v };
        }

        internal byte[]? EncodeFor(MdxMotion current)
        {
            if (_motion != current) throw new InvalidOperationException("The animation changed. Reopen the graph.");
            if (_draft.Keys.Any(k => !float.IsFinite(k.Value.LengthSquared())))
                throw new InvalidOperationException("Invalid transform.");
            var tracks = _motion._tracks[Bone].ToList();
            if (_original == null)
            {
                if (Count == 0) return null;
                tracks.Add(_draft);
            }
            else
            {
                Key[] keys = [.. _original.Keys.TakeWhile(k => k.Time < _clip.Start),
                    .. _draft.Keys, .. _original.Keys.SkipWhile(k => k.Time <= _clip.End)];
                if (_original.Keys.AsSpan().SequenceEqual(keys)) return null;
                tracks[tracks.IndexOf(_original)] = _original with { Keys = keys };
            }
            return Encode(tracks);
        }
    }

    public CurveEdit BeginCurveEdit(int bone, PoseChannel channel, int clip) => new(this, bone, channel, clip);
}

public sealed partial class ModelDocument
{
    public bool ApplyCurve(MdxMotion.CurveEdit edit)
    {
        if (edit.EncodeFor(Motion) is not { } data) return false;
        ChangeKeys(edit.Bone, data);
        return true;
    }
}
