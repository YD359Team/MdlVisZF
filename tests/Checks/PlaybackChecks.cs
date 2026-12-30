using System.Diagnostics;
using System.Numerics;
using MdlVisZF.Core;

internal static class PlaybackChecks
{
    private static MdxMotion Rig()
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("MDLXVERS"u8);
        w.Write(4);
        w.Write(1800);
        w.Write("SEQS"u8);
        w.Write(132);
        w.Write(new byte[80]);
        w.Write(0);
        w.Write(1000);
        w.Write(new byte[44]);
        w.Write("BONE"u8);
        w.Write(128 * 152);
        // Children precede their parent. Include holes and a large, sparse ID.
        for (int i = 127; i >= 0; i--)
        {
            w.Write(144);
            w.Write(new byte[80]);
            w.Write(i switch { 127 => int.MaxValue, 126 => 301, _ => i });
            w.Write(i == 0 ? -1 : 0);
            w.Write(0);
            w.Write("KGTR"u8);
            w.Write(2);
            w.Write(1);
            w.Write(-1);
            w.Write(new byte[16]);
            w.Write(1000);
            w.Write((float)i);
            w.Write(1f);
            w.Write(0f);
            w.Write(0L);
        }
        stream.Position = 0;
        return MdxMotion.Read(stream, MdxIndex.Read(stream));
    }

    public static void Run(params Geoset[] meshes)
    {
        var rig = Rig();
        var cursor = new MdxMotion.Playback(rig);
        var trail = cursor.CreateCursor().Sample(0, 500);
        foreach (int time in new[] { -1, 0, 735, 1000, 1900, 25 })
        foreach (bool wrap in new[] { true, false })
        {
            PoseOverride? edit = wrap ? null : new PoseOverride(0, PoseChannel.Scale, new(2,3,4,0));
            var snapshot = rig.Pose(0, time, wrap, edit);
            cursor.Sample(0, time, wrap, edit);
            foreach (var (id, matrix) in snapshot)
                if (cursor[id] != matrix) throw new Exception("Playback matrix mismatch.");
            foreach (var mesh in meshes)
                for (int i = 0; i < mesh.Positions.Length; i++)
                {
                    var p = mesh.Positions.Span[i];
                    if (mesh.Deform(i, p, snapshot) != mesh.DeformSample(i, p, cursor))
                        throw new Exception("Playback deformation mismatch.");
                }
        }
        if (cursor.TryGetValue(126, out _) || cursor.TryGetValue(-1, out _) ||
            trail[301].Translation != new Vector3(63, 1, 0))
            throw new Exception("Sparse lookup or independent ribbon sampling failed.");
        Measure(rig, cursor, meshes[1]);
    }

    private static void Measure(MdxMotion rig, MdxMotion.Playback cursor, Geoset mesh)
    {
        // Repeat the six-vertex two-weight HD fixture. No rendering, I/O or texture uploads.
        const int frames = 32;
        (double Ms, long Bytes, Vector3 Sum) Batch(bool reuse)
        {
            long start = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            Vector3 sum = default;
            for (int f = 0; f < frames; f++)
            {
                var snapshot = reuse ? null : rig.Pose(0, f * 40);
                if (reuse) cursor.Sample(0, f * 40);
                var points = mesh.Positions.Span;
                for (int n = 0; n < 4000; n++)
                    for (int i = 0; i < points.Length; i++)
                        sum += snapshot == null ? mesh.DeformSample(i, points[i], cursor) :
                            mesh.Deform(i, points[i], snapshot);
            }
            return (Stopwatch.GetElapsedTime(start).TotalMilliseconds / frames,
                GC.GetAllocatedBytesForCurrentThread() - bytes, sum);
        }

        Batch(false);
        Batch(true);
        double[] before = new double[5], after = new double[5];
        long oldBytes = 0, newBytes = 0;
        for (int i = 0; i < before.Length; i++)
        {
            var a = Batch(false);
            var b = Batch(true);
            if (a.Sum != b.Sum) throw new Exception("Playback checksum mismatch.");
            before[i] = a.Ms;
            after[i] = b.Ms;
            oldBytes += a.Bytes;
            newBytes += b.Bytes;
        }
        Array.Sort(before);
        Array.Sort(after);
        Console.WriteLine($"Playback bench 128 bones / 24000 HD samples: {before[2]:F3} -> {after[2]:F3} ms/frame, " +
            $"{oldBytes / (frames * 5)} -> {newBytes / (frames * 5)} B/frame");
        if (newBytes > oldBytes / 10) throw new Exception("Playback still allocates per-frame pose storage.");
    }
}
