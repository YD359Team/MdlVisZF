using MdlVisZF.Core;

internal static class ParticleChecks
{
    internal static void Run()
    {
        byte[] source = [.. StarterModel.Cube(), .. "TEST"u8, 1,0,0,0,77];
        var doc = new ModelDocument(new MemoryStream(source));
        doc.AddParticle(new(1,2,3),1,0);
        var exported = doc.ExportGeometry();
        doc.Undo();
        if (doc.HasEdits || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Particle undo");
        doc.Redo();
        var copy = new ModelDocument(new MemoryStream(exported));
        if (copy.Particles.Single()!=doc.Particles.Single()) throw new Exception("Particle round trip");
        copy.EditParticle(0,copy.Particles[0] with { Rate=43 });
        copy.AddParticle(default,-1,0);
        var read = new ModelDocument(new MemoryStream(copy.ExportGeometry()));
        if (read.Particles.Count!=2 || read.Particles[0].Rate!=43) throw new Exception("Particle edit");
        copy.Undo();
        copy.Undo();
        if (!copy.ExportGeometry().SequenceEqual(exported)) throw new Exception("Particle bytes");
        CheckAnimation(exported);
        exported[^271]=0;
        var broken = new ModelDocument(new MemoryStream(exported));
        if (broken.ParticleWarning==null || !broken.ExportGeometry().SequenceEqual(exported))
            throw new Exception("Malformed PRE2");
    }

    private static void CheckAnimation(byte[] exported)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        w.Write(exported);
        int start = exported.Length-271;
        buffer.Position=start-4;
        w.Write(271+64);
        w.Write(271+64);
        buffer.Position=start+100+155;
        w.Write(1);
        buffer.Position=exported.Length;
        w.Write("KP2V"u8); w.Write(2); w.Write(0); w.Write(-1);
        w.Write(0); w.Write(0f); w.Write(400); w.Write(1f);
        w.Write("KP2E"u8); w.Write(2); w.Write(1); w.Write(-1);
        w.Write(0); w.Write(10f); w.Write(800); w.Write(30f);
        w.Write("TEXS"u8); w.Write(268); w.Write(new byte[268]);
        buffer.Position=0;
        var index = MdxIndex.Read(buffer);
        var assets = ModelAssets.Read(buffer,index);
        var fx = assets.Emitters.Single();
        var style = assets.Style(0);
        var motion = MdxMotion.Read(buffer,index);
        if (!assets.PreviewIds.Contains(1) || style.Filter!=1 || style.Frame(0).Size!=3 ||
            style.Frame(1).Tint.W!=0 || motion.SampleEmitter(fx,style,0,399).Rate!=0 ||
            motion.SampleEmitter(fx,style,0,400).Rate!=20 || motion.SampleEmitter(fx,style,1,100).Rate!=fx.Rate)
            throw new Exception("Particle track, colour ramp or texture lookup");
        var doc = new ModelDocument(buffer);
        doc.EditParticle(0,doc.Particles[0] with { Speed=15 });
        if (!doc.ExportGeometry().AsSpan(exported.Length).SequenceEqual(buffer.ToArray().AsSpan(exported.Length)))
            throw new Exception("Lost emitter animation");
        var baseline=doc.ExportGeometry();
        var ramp=new ParticleRamp(3,.25f,new(0,1,0,1),new(1,0,0,128/255f),new(0,0,1,0),new(2,5,1));
        doc.EditParticle(0,doc.Particles[0] with { Ramp=ramp });
        var changed=doc.ExportGeometry();
        using var stream=new MemoryStream(changed);
        var updated=ModelAssets.Read(stream,MdxIndex.Read(stream));
        var frame=updated.Style(0).Frame(.25f);
        if (updated.Emitters.Single().Ramp!=ramp || frame.Size!=5 || frame.Tint!=ramp.Peak ||
            !changed.AsSpan(start+207).SequenceEqual(baseline.AsSpan(start+207)))
            throw new Exception("Particle style, atlas or animation damaged");
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(baseline)) throw new Exception("Particle style undo");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(changed)) throw new Exception("Particle style redo");
    }
}
