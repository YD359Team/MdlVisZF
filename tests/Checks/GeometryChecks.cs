using System.Buffers.Binary;
using System.Text;
using MdlVisZF.Core;

internal static class GeometryChecks
{
    private static byte[] Fixture(uint version)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.UTF8, true);
        void Header(string tag, int count)
        {
            w.Write(Encoding.ASCII.GetBytes(tag));
            w.Write(count);
        }
        void Finish(long position, int subtract = 0)
        {
            long end = stream.Position;
            stream.Position = position;
            w.Write((int)(end - position) - subtract);
            stream.Position = end;
        }
        void Mesh(int lod, float shift)
        {
            long start = stream.Position;
            w.Write(0);
            float[] xyz = [1,0,0, 0,1,0, -1,0,0, 0,-1,0, 0,0,1.6f, 0,0,-1.6f];
            ushort[] faces = lod == 0
                ? [0,1,4, 1,2,4, 2,3,4, 3,0,4, 1,0,5, 2,1,5, 3,2,5, 0,3,5]
                : [0,1,4, 0,5,1, 0,4,5, 1,5,4];
            Header("VRTX", 6);
            for (int i = 0; i < xyz.Length; i++) w.Write(xyz[i] + (i % 3 == 0 ? shift : 0));
            Header("NRMS", 6);
            foreach (float n in xyz) w.Write(Math.Sign(n) * 1f);
            Header("PTYP", 1);
            w.Write(4);
            Header("PCNT", 1);
            w.Write(faces.Length);
            Header("PVTX", faces.Length);
            foreach (ushort value in faces) w.Write(value);
            Header("GNDX", 6);
            w.Write(new byte[6]);
            Header("MTGC", 1);
            w.Write(1);
            Header("MATS", 1);
            w.Write(0);
            w.Write(7);
            w.Write(0);
            w.Write(0);
            if (version > 800)
            {
                w.Write(lod);
                w.Write(new byte[80]);
            }
            w.Write(new byte[32]);
            Header("UVAS", 1);
            Header("UVBS", 6);
            w.Write(new byte[48]);
            Finish(start);
        }

        w.Write("MDLX"u8);
        Header("VERS", 4);
        w.Write(version);
        Header("GEOS", 0);
        Mesh(0, -1.3f);
        Mesh(0, 1.3f);
        if (version > 800) Mesh(1, 0);
        Finish(20, 4);
        return stream.ToArray();
    }

    private static IReadOnlyList<Geoset> Parse(byte[] bytes)
    {
        using var file = new MemoryStream(bytes);
        return MdxGeometry.Read(file, MdxIndex.Read(file));
    }

    public static void Run(string? output)
    {
        foreach (uint version in new uint[] { 800, 900, 1000, 1100 })
        {
            var meshes = Parse(Fixture(version));
            if (meshes.Count != (version == 800 ? 2 : 3) || meshes[0].Indices.Length != 24 ||
                meshes[1].Positions.Length != 6 || meshes[1].Positions.Span[0].X != 2.3f ||
                meshes[1].MaterialId != 7 || meshes[^1].LevelOfDetail != (version == 800 ? -1 : 1))
                throw new Exception($"Incorrect mesh for {version}.");
        }

        byte[] data = Fixture(1100);
        void Reject(int position, uint value)
        {
            byte[] copy = (byte[])data.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(position), value);
            try { Parse(copy); }
            catch (InvalidDataException) { return; }
            throw new Exception($"Bad geometry accepted at {position}.");
        }
        Reject(24, 0);
        Reject(24, uint.MaxValue);
        Reject(24, 40);
        Reject(28, 0);
        Reject(32, uint.MaxValue);
        Reject(36, 0x7fc00000);
        Reject(data.AsSpan().IndexOf("PTYP"u8) + 8, 5);
        Reject(data.AsSpan().IndexOf("PCNT"u8) + 8, 21);
        Reject(data.AsSpan().IndexOf("PVTX"u8) + 8, 6);
        if (output != null) File.WriteAllBytes(output, data);
        Console.WriteLine("GEOS checks passed.");
    }
}
