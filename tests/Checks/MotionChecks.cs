using MdlVisZF.Core;
using System.Numerics;
using System.Buffers.Binary;

internal static class MotionChecks
{
    public static void Run()
    {
        byte[] bytes = StarterModel.Cube();
        using var file = new MemoryStream(bytes);
        var index = MdxIndex.Read(file);
        var rig = MdxMotion.Read(file, index);
        var doc = new ModelDocument(file);
        var mesh = doc.Meshes.Single();
        if (mesh.Indices.Length != 36 || mesh.UV.Length != 24 || rig.Nodes.Count != 2 ||
            rig.Clips.Count != 2 || rig.Nodes[1].Parent != 0 || rig.Nodes[0].Pivot.Z != -16)
            throw new Exception("Invalid starter model.");
        if (!rig.KeyTimes(0).SequenceEqual(new[] { 0, 800, 1600 }) ||
            !rig.KeyTimes(1).SequenceEqual(new[] { 0, 400, 800, 1200, 1600 }))
            throw new Exception("Timeline keys leaked between clips.");
        Vector3 p = mesh.Positions.Span[0];
        if (mesh.Deform(0, p, rig.Pose(0, 400)) != p + Vector3.UnitZ * 4 ||
            mesh.Deform(0, p, rig.Pose(0, 1600)) != p ||
            Vector3.Distance(mesh.Deform(0, p, rig.Pose(1, 400)), new(-p.Y, p.X, p.Z)) > 0.0001f ||
            !bytes.SequenceEqual(doc.ExportGeometry()))
            throw new Exception("Pose interpolation or bind pose preservation failed.");
        doc.Translate(0, Vector3.One);
        using var copy = new MemoryStream(doc.ExportGeometry());
        if (MdxMotion.Read(copy, MdxIndex.Read(copy)).Clips[1].Name != "Stand Spin")
            throw new Exception("Export damaged animation.");
        int bone = (int)index.Chunks.Single(c => c.Tag == "BONE").DataOffset;
        void Reject(int offset, int value)
        {
            var bad = bytes.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(offset), value);
            try { MdxMotion.Read(new MemoryStream(bad), index); }
            catch (InvalidDataException) { return; }
            throw new Exception("Accepted malformed motion.");
        }
        Reject(bone, 95);
        Reject(bone + 88, 1);
        Reject(bone + 100, int.MaxValue);
        Console.WriteLine("Starter cube, pose inheritance, looping, rotation, export and malformed rig checks passed.");
    }
}
