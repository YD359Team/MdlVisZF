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
        CheckRibbonAnimation(first,offset);
        first[offset+8]=0;
        var broken=new ModelDocument(new MemoryStream(first));
        if (broken.RibbonWarning==null || !broken.ExportGeometry().SequenceEqual(first)) throw new Exception("Malformed RIBB");
        Console.WriteLine("Verified RIBB pivots, shared particle IDs, track preservation and undo.");
    }
    private static void CheckRibbonAnimation(byte[] first,int offset)
    {
        using var buffer=new MemoryStream();
        using var w=new BinaryWriter(buffer);
        w.Write(first);
        void Header(string tag,int mode)
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes(tag)); w.Write(2); w.Write(mode); w.Write(-1);
        }
        void Scalar(string tag,float a,float b,int mode=1)
        {
            Header(tag,mode); w.Write(0); w.Write(a); w.Write(800); w.Write(b);
        }
        Scalar("KRHA",2,6); Scalar("KRHB",5,15);
        Scalar("KRVS",1,0,0); Scalar("KRAL",0,1);
        Header("KRCO",1);
        w.Write(0); w.Write(1f); w.Write(0f); w.Write(0f);
        w.Write(800); w.Write(0f); w.Write(0f); w.Write(1f);
        Header("KRTX",0);
        w.Write(0); w.Write(1); w.Write(800); w.Write(2);
        int size=(int)buffer.Length-offset-8;
        buffer.Position=offset+4; w.Write(size); w.Write(size);
        buffer.Position=offset+8+100+40; w.Write(3);
        var doc=new ModelDocument(buffer);
        var trail=doc.Ribbons.Single();
        var mid=doc.Motion.SampleRibbon(trail,0,400);
        var end=doc.Motion.SampleRibbon(trail,0,800);
        var next=doc.Motion.SampleRibbon(trail,1,100);
        if (trail.ChannelCount!=6 || mid.Above!=4 || mid.Below!=10 || mid.Alpha!=.5f ||
            mid.Color!=new System.Numerics.Vector3(.5f,0,.5f) || mid.Tile!=1 || !mid.Visible ||
            end.Tile!=2 || end.Visible || !next.Visible || next.Alpha!=trail.Alpha ||
            next.Tile!=trail.Tile || doc.Motion.SampleRibbon(trail,0,400)!=mid)
            throw new Exception("Ribbon visibility, tint, atlas, height or clip isolation");
        doc.EditRibbon(0,trail with { Rate=24 });
        if (!doc.ExportGeometry().AsSpan(first.Length).SequenceEqual(buffer.ToArray().AsSpan(first.Length)))
            throw new Exception("Lost ribbon tracks");
        Console.WriteLine("Verified animated RIBB widths, visibility, color, alpha and texture slots.");
    }
}
