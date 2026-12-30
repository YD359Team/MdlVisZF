using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class MdxMotion
{
    /// <summary>A detached preview of a local track. Rotation values are unwrapped XYZ degrees.</summary>
    public sealed class CurveEdit
    {
        private readonly MdxMotion _motion;
        private readonly MotionClip _clip;
        private readonly Track? _original;
        private readonly Vector4 _fallback;
        private Track _draft;
        private readonly record struct AngleKey(Vector3 Initial, Vector4 Source, Vector3 Current);
        private AngleKey[]? _angles;
        public bool IsRotation => _angles != null;
        internal int Bone { get; }
        public int Count => _draft.Keys.Length;
        public int Duration => (int)(_clip.End - _clip.Start);

        internal CurveEdit(MdxMotion motion, int bone, PoseChannel channel, int clip)
        {
            int start = motion.KeyTime(clip, 0);
            _motion = motion;
            _clip = motion.Clips[clip];
            Bone = bone;
            if (motion.Clips.Where((_, i) => i != clip).Any(c => c.Start <= _clip.End && c.End >= _clip.Start))
                throw new InvalidOperationException("Overlapping clip ranges are read-only.");
            _original = motion.LocalTrack(bone, channel);
            _fallback = channel switch
            {
                PoseChannel.Rotate => Vector4.UnitW,
                PoseChannel.Scale => new Vector4(1,1,1,0),
                _ => Vector4.Zero
            };
            var keys = _original?.Keys.Where(k => k.Time >= start && k.Time <= _clip.End).ToArray() ?? [];
            for (int i = 1; i < keys.Length; i++)
                if (keys[i-1].Time >= keys[i].Time)
                    throw new InvalidOperationException("Multiple keys at the same time.");
            _draft = new Track(TagOf(channel), _original?.Mode ?? 1, -1, keys);
            if (channel != PoseChannel.Rotate) return;
            _angles = new AngleKey[keys.Length];
            Vector3 last = default;
            for (int i = 0; i < keys.Length; i++)
            {
                var value = keys[i].Value;
                if (!float.IsFinite(value.LengthSquared()) || value.LengthSquared() < 1e-12f)
                    throw new InvalidOperationException("Invalid rotation key.");
                last = RotationAngles.Near(Rotation(value),last);
                _angles[i] = new(last,value,last);
            }
        }

        public int TimeAt(int index) => _draft.Keys[index].Time - (int)_clip.Start;
        public Vector4 ValueAt(int index) => _angles == null ? _draft.Keys[index].Value : new(_angles[index].Current,0);
        public Vector4 Sample(int ms)
        {
            if ((uint)ms > Duration) throw new InvalidOperationException("Choose a frame within the clip.");
            var value = _draft.Sample(_clip, ms, _motion._durations, _fallback);
            if (_angles == null) return value;
            if (Count == 0) return default;
            int i = LowerBound(ms);
            if (i == Count) return ValueAt(i-1);
            if (i == 0 || TimeAt(i) == ms) return ValueAt(i);
            if (_draft.Mode == 0) return ValueAt(i-1);
            // The straight line only resolves angle wrapping. The actual pose comes
            // from the same quaternion interpolation as the viewport.
            float t = (ms-TimeAt(i-1))/(float)(TimeAt(i)-TimeAt(i-1));
            var near = Vector3.Lerp(_angles[i-1].Current,_angles[i].Current,t);
            return new(RotationAngles.Near(Rotation(value),near),0);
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
            var display = Sample(ms);
            var value = display;
            if (_angles != null)
            {
                value = _draft.Sample(_clip,ms,_motion._durations,_fallback);
                var xyz = new Vector3(display.X,display.Y,display.Z);
                var angles = new AngleKey[Count+1];
                Array.Copy(_angles,angles,i);
                angles[i] = new(xyz,value,xyz);
                Array.Copy(_angles,i,angles,i+1,Count-i);
                _angles = angles;
            }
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
            if (_angles == null)
            {
                var v = key.Value;
                v[axis] = value;
                key = key with { Value = v };
                return;
            }
            var entry = _angles[index];
            var angles = entry.Current;
            angles[axis] = value;
            _angles[index] = entry with { Current = angles };
            // Restore the exact input quaternion (including sign) on a cancelled drag.
            var encoded = angles == entry.Initial ? entry.Source : RotationAngles.QuaternionValue(angles);
            if (Vector4.Dot(encoded,entry.Source) < 0) encoded = -encoded;
            key = key with { Value = encoded };
        }

        public void AdjustValues(IEnumerable<int> selection, int axis, float amount, bool relative)
        {
            if ((uint)axis > 2 || !float.IsFinite(amount)) throw new InvalidOperationException("Invalid curve value.");
            var indices = selection.Distinct().ToArray();
            if (indices.Length == 0) throw new InvalidOperationException("Select keys first.");
            float Target(int i) => relative ? ValueAt(i)[axis] + amount : amount;
            foreach (int i in indices)
            {
                if ((uint)i >= Count) throw new InvalidOperationException("Invalid key index.");
                var v = ValueAt(i);
                v[axis] = Target(i);
                if (!float.IsFinite(v.LengthSquared())) throw new InvalidOperationException("Invalid curve value.");
            }
            foreach (int i in indices) SetValue(i,axis,Target(i));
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
