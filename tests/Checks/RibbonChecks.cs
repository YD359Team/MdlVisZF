using System.Buffers.Binary;
using MdlVisZF.Core;

internal static class RibbonChecks
{
    internal static void Run()
    {
        byte[] original=[..StarterModel.Cube(),.."TEST"u8,2,0,0,0,2,3];
        var doc=new ModelDocument(new MemoryStream(original));
        doc.AddRibbon(1,new(3,4,5));
        var first=doc.ExportGeometry();
        doc.Undo();
        if (doc.HasEdits || !doc.ExportGeometry().SequenceEqual(original)) throw new Exception("Ribbon creation undo");
        doc.Redo();
        doc.AddParticle(default,1,0);
        if (doc.Particles.Single().Id==doc.Ribbons.Single().Id) throw new Exception("Ribbon pivot collision");
        var mixed=new ModelDocument(new MemoryStream(doc.ExportGeometry()));
        if (mixed.Ribbons.Single()!=doc.Ribbons.Single() || mixed.Particles.Single()!=doc.Particles.Single())
            throw new Exception("Combined FX export");
        int offset=first.AsSpan().IndexOf("RIBB"u8);
        byte[] animated=[..first,.."KRVS"u8,1,0,0,0,0,0,0,0,255,255,255,255,0,0,0,0,0,0,128,63];
        BinaryPrimitives.WriteInt32LittleEndian(animated.AsSpan(offset+4),176);
        BinaryPrimitives.WriteInt32LittleEndian(animated.AsSpan(offset+8),176);
        var edit=new ModelDocument(new MemoryStream(animated));
        var trail=edit.Ribbons.Single() with { Above=9,Below=2,Life=.75f,Alpha=.4f,Color=new(.2f,.4f,.8f),Rate=20,Rows=2,Tile=1 };
        if (!trail.Animated) throw new Exception("Missing ribbon tracks");
        edit.EditRibbon(0,trail);
        var saved=edit.ExportGeometry();
        if (new ModelDocument(new MemoryStream(saved)).Ribbons.Single()!=trail ||
            !saved.AsSpan(first.Length).SequenceEqual(animated.AsSpan(first.Length))) throw new Exception("Ribbon animation damaged");
        edit.Undo();
        if (!edit.ExportGeometry().SequenceEqual(animated)) throw new Exception("Ribbon edit undo");
        try { edit.EditRibbon(0,trail with { Tile=2 }); throw new Exception("Invalid tile accepted"); }
        catch (InvalidOperationException) { }
        first[offset+8]=0;
        var broken=new ModelDocument(new MemoryStream(first));
        if (broken.RibbonWarning==null || !broken.ExportGeometry().SequenceEqual(first)) throw new Exception("Malformed RIBB");
        Console.WriteLine("Verified RIBB pivots, shared particle IDs, track preservation and undo.");
    }
}
