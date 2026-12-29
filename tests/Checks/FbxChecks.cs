using System.IO.Compression;
using System.Numerics;
using MdlVisZF.Core;

internal static class FbxChecks
{
    public static void Skin(byte[] model,int firstBone)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(model);
        writer.Write("BONE"u8);
        writer.Write(208);
        foreach (int id in new[]{firstBone,2})
        {
            writer.Write(96); writer.Write(new byte[80]); writer.Write(id); writer.Write(-1);
            writer.Write(256); writer.Write(-1); writer.Write(-1);
        }
        var doc=new ModelDocument(stream);
        var data=doc.ExportRiggedFbx();
        if (data.AsSpan().IndexOf(BitConverter.GetBytes(1d/3))<0 ||
            data.AsSpan().IndexOf(BitConverter.GetBytes(2d/3))<0 ||
            !doc.ExportGeometry().SequenceEqual(stream.ToArray()))
            throw new Exception("FBX skin normalization or source preservation failed.");
    }

    public static void Run()
    {
        // Blender 4.3.2 factory cube at (2,3,4), mesh only, default axes/units, no baking.
        using var reader=new StreamReader(typeof(FbxChecks).Assembly.GetManifestResourceStream("Checks.Fixtures.BlenderCube.base64")!);
        using var gzip=new GZipStream(new MemoryStream(Convert.FromBase64String(reader.ReadToEnd())),CompressionMode.Decompress);
        using var input=new MemoryStream();
        gzip.CopyTo(input);
        input.Position=0;
        var doc=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(input)));
        static void Check(ModelDocument doc)
        {
            var mesh=doc.Meshes.Single();
            if (mesh.Indices.Length!=36 || mesh.Positions.Length!=24 || mesh.UV.ToArray().Distinct().Count()<6)
                throw new Exception($"FBX seams {mesh.Positions.Length} / {mesh.Indices.Length}");
            foreach (var p in mesh.Positions.Span)
                if (Vector3.Distance(Vector3.Abs(p-new Vector3(2,3,4)),Vector3.One)>.001f)
                    throw new Exception($"FBX transform {p}");
        }
        Check(doc);
        var result=doc.ExportFbx();
        var reload=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(new MemoryStream(result))));
        Check(reload);
        if (!doc.Meshes[0].UV.Span.SequenceEqual(reload.Meshes[0].UV.Span)) throw new Exception("FBX UV mismatch.");
        var scene=new ModelDocument(new MemoryStream(StarterModel.Empty()));
        scene.AddPrimitive(Primitive.Cube);
        scene.AddPrimitive(Primitive.Plane);
        scene.Translate(1,new Vector3(37,-28,15));
        var exchange=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(new MemoryStream(scene.ExportFbx()))));
        if (exchange.Meshes.Count!=2 || exchange.Position(1)!=scene.Position(1) || exchange.Meshes[1].Indices.Length!=6)
            throw new Exception("FBX object separation or rest offset lost.");
        var rig=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        rig.BindVertices(0,[0],0,50);
        var rigBytes=rig.ExportRiggedFbx();
        if (Environment.GetEnvironmentVariable("MDLVIS_RIG_FIXTURE") is { Length:>0 } path)
        {
            using var fixture=new FileStream(path,FileMode.CreateNew);
            fixture.Write(rigBytes);
        }
        if (rigBytes.AsSpan().IndexOf("TransformLink"u8)<0 ||
            rigBytes.AsSpan().IndexOf("BindPose"u8)<0 || rig.ExportFbx().AsSpan().IndexOf("BindPose"u8)>=0)
            throw new Exception("FBX skeleton mode failed.");
        Array.Fill(result,(byte)255,27,4);
        try { ModelDocument.FromFbx(new MemoryStream(result)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid FBX offset accepted.");
    }
}
