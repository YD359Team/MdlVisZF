using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class MdxMotion
{
    /// <summary>A mutable pose for one playback cursor. Use Pose for independent snapshots.</summary>
    public sealed class Playback
    {
        private readonly MdxMotion _motion;
        private readonly int[] _slots;
        private readonly Dictionary<int, int> _sparse;
        private readonly int[] _parents;
        private readonly Matrix4x4[] _world;

        public Playback(MdxMotion motion)
        {
            _motion = motion;
            int count = motion.Nodes.Count;
            _world = new Matrix4x4[count];
            _parents = new int[count];
            // Object IDs are not necessarily consecutive. Never size a buffer from a file ID.
            _slots = new int[count * 2];
            _sparse = [];
            for (int i = 0; i < count; i++)
            {
                var node = motion._nodes[i];
                _parents[i] = Slot(node.Parent);
                if (node.Id < _slots.Length) _slots[node.Id] = i + 1;
                else _sparse.Add(node.Id, i);
            }
        }

        private Playback(Playback source)
        {
            _motion = source._motion;
            _slots = source._slots;
            _sparse = source._sparse;
            _parents = source._parents;
            _world = new Matrix4x4[_parents.Length];
        }

        /// <summary>Share the immutable rig lookup, keeping separate sample storage for trails.</summary>
        public Playback CreateCursor() => new(this);

        private int Slot(int id) => (uint)id < _slots.Length ? _slots[id] - 1 : _sparse.GetValueOrDefault(id, -1);

        public Playback Sample(int clipIndex, long milliseconds, bool wrap = true, PoseOverride? preview = null)
        {
            var clip = _motion.Clips[clipIndex];
            long local = LocalTime(clip, milliseconds, wrap);
            for (int i = 0; i < _world.Length; i++)
            {
                var matrix = _motion.LocalMatrix(_motion._nodes[i], clip, milliseconds, local, preview);
                int parent = _parents[i];
                _world[i] = parent < 0 ? matrix : matrix * _world[parent];
            }
            return this;
        }

        public Matrix4x4 this[int id] => _world[Slot(id)];

        public bool TryGetValue(int id, out Matrix4x4 matrix)
        {
            int slot = Slot(id);
            matrix = slot < 0 ? default : _world[slot];
            return slot >= 0;
        }

        internal Vector3 Transform(int id, Vector3 point)
        {
            int slot = Slot(id);
            return slot < 0 ? point : Vector3.Transform(point, _world[slot]);
        }
    }
}
