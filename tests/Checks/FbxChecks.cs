using System.IO.Compression;
using System.Numerics;
using MdlVisZF.Core;

internal static class FbxChecks
{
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
        Console.WriteLine("FBX_CUBE_TEST "+Convert.ToBase64String(result));
        var reload=new ModelDocument(new MemoryStream(ModelDocument.FromFbx(new MemoryStream(result))));
        Check(reload);
        if (!doc.Meshes[0].UV.Span.SequenceEqual(reload.Meshes[0].UV.Span)) throw new Exception("FBX UV mismatch.");
        Array.Fill(result,(byte)255,27,4);
        try { ModelDocument.FromFbx(new MemoryStream(result)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid FBX offset accepted.");
    }
}
