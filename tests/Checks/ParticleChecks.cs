using System.Buffers.Binary;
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
        CheckBursts(exported);
        CheckTrackSafety(exported);
        exported[^271]=0;
        var broken = new ModelDocument(new MemoryStream(exported));
        if (broken.ParticleWarning==null || !broken.ExportGeometry().SequenceEqual(exported))
            throw new Exception("Malformed PRE2");
    }

    private static void CheckBursts(byte[] exported)
    {
        var doc=new ModelDocument(new MemoryStream(exported));
        doc.EditParticle(0,doc.Particles[0] with { Display=ParticleDisplay.Both,TailLength=.25f,Squirt=true,
            Life=.5f,Speed=40,Variation=0,Gravity=8,Latitude=0,Width=0,Length=0 });
        var single=doc.Particles[0];
        try { doc.EditParticle(0,single with { Rate=2.5f }); throw new Exception("Partial burst count"); }
        catch (InvalidOperationException) { }
        var (head,tail)=single.Trajectory(.25f,1);
        if (head.Z-single.Pivot.Z!=9.75f || head.Z-tail.Z!=9.5f ||
            doc.Motion.SampleBursts(single,0,499).Single().Count!=20 || doc.Motion.SampleBursts(single,0,500).Any())
            throw new Exception("Static burst or gravity-aligned tail");
        doc.SetParticleKey(0,ParticleChannel.Rate,0,400,9);
        doc.SetParticleKey(0,ParticleChannel.Rate,0,200,4);
        doc.SetParticleKey(0,ParticleChannel.Rate,1,100,2);
        doc.SetParticleKey(0,ParticleChannel.Speed,0,200,50);
        doc.SetParticleKey(0,ParticleChannel.Speed,0,400,80);
        doc.SetParticleKey(0,ParticleChannel.Visibility,0,0,1);
        doc.SetParticleKey(0,ParticleChannel.Visibility,0,450,0);
        doc.SetParticleKey(0,ParticleChannel.Rate,0,480,12);
        var saved=doc.ExportGeometry();
        var copy=new ModelDocument(new MemoryStream(saved));
        var fx=copy.Particles.Single();
        if (fx!=doc.Particles[0] || !fx.Squirt || fx.Display!=ParticleDisplay.Both || fx.TailLength!=.25f)
            throw new Exception("Particle track round trip");
        ParticleBurst[] At(int ms,int clip=0)=>copy.Motion.SampleBursts(fx,clip,ms).ToArray();
        var both=At(500);
        if (At(199).Length!=0 || At(200).Single().Count!=4 || both.Length!=2 ||
            both[0].Count!=9 || both[0].Source.Speed!=80 || both[1].Source.Speed!=50 ||
            Math.Abs(both[0].Age-.1f)>.0001f || At(700).Single().Count!=9 || At(900).Length!=0 ||
            !At(500).SequenceEqual(both) || At(100,1).Single().Count!=2 || At(1700).Length!=0)
            throw new Exception("Burst timing, birth state, visibility or backwards scrub");
        copy.SetParticleKey(0,ParticleChannel.Rate,0,200,33);
        copy.SetParticleKey(0,ParticleChannel.Rate,0,400,null);
        var modified=copy.ExportGeometry();
        var changed=new ModelDocument(new MemoryStream(modified));
        if (modified.Length!=saved.Length-8 || changed.ParticleKeys(0,ParticleChannel.Rate,0)[0]!=new ParticleKey(200,33)
            || changed.ParticleKeys(0,ParticleChannel.Rate,1).Single().Value!=2)
            throw new Exception("Particle key replace/delete or adjacent clip");
        copy.Undo(); copy.Undo();
        if (copy.HasEdits || !copy.ExportGeometry().SequenceEqual(saved)) throw new Exception("Particle key undo");
        copy.Redo(); copy.Redo();
        if (!copy.ExportGeometry().SequenceEqual(modified)) throw new Exception("Particle key redo");
        var fresh=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        fresh.AddParticle(default,-1,0);
        fresh.SetParticleKey(0,ParticleChannel.Gravity,1,120,-25);
        try { fresh.EditClip(1,"Stand Spin",1200,true); throw new Exception("Retimed a live particle key"); }
        catch (InvalidOperationException) { }
        var reopened=new ModelDocument(new MemoryStream(fresh.ExportGeometry()));
        if (reopened.Particles.Single()!=fresh.Particles.Single()) throw new Exception("New particle with keys");
        reopened.SetParticleKey(0,ParticleChannel.Gravity,1,120,null);
        reopened.EditClip(1,"Stand Spin",1200,true);
        if (reopened.Motion.Clips[1].End!=3200) throw new Exception("Removed keys still lock clip timing");
        Console.WriteLine("Verified PRE2 tails, burst timing, visibility, keys, scrubbing and undo.");
    }

    private static void CheckTrackSafety(byte[] exported)
    {
        int start=exported.Length-271;
        byte[] raw=[..exported,.."KP2E"u8,1,0,0,0,0,0,0,0,0,0,0,0,40,0,0,0,0,0,128,64,
            .."GLBS"u8,4,0,0,0,100,0,0,0];
        void Put(int at,int n)=>BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(at),n);
        Put(start-4,295); Put(start,295);
        int fields=start+100;
        Put(fields+40,4); Put(fields+131,2); Put(fields+135,3); Put(fields+159,1);
        using var buffer=new MemoryStream(raw);
        var assets=ModelAssets.Read(buffer,MdxIndex.Read(buffer));
        var atlas=assets.Style(0);
        if (atlas.Frame(0).Tile!=0 || atlas.Frame(0,atlas.Ramp,true).Tile!=2 ||
            atlas.Frame(.25f,atlas.Ramp,true).Tile!=3) throw new Exception("Tail atlas");
        var doc=new ModelDocument(buffer);
        if (doc.Motion.SampleBursts(doc.Particles[0],0,245).Count()!=3)
            throw new Exception("Global burst reconstruction");
        void Reject()
        {
            var model=new ModelDocument(new MemoryStream(raw));
            try { model.SetParticleKey(0,ParticleChannel.Rate,0,120,2); throw new Exception("Unsafe key edit"); }
            catch (InvalidOperationException) { }
            if (model.CanUndo || !model.ExportGeometry().SequenceEqual(raw)) throw new Exception("Read-only track bytes");
        }
        Reject();
        Put(exported.Length+4,int.MaxValue);
        Reject();
        Put(exported.Length+4,1); raw[exported.Length]=(byte)'X';
        Reject();
        byte[] repeated=[..exported,.."TEST"u8,1,0,0,0,71,..exported.AsSpan(start-8),.."END!"u8,1,0,0,0,9];
        var multi=new ModelDocument(new MemoryStream(repeated));
        multi.SetParticleKey(1,ParticleChannel.Gravity,0,20,2);
        multi.SetParticleKey(0,ParticleChannel.Rate,0,20,4);
        var result=multi.ExportGeometry();
        var again=new ModelDocument(new MemoryStream(result));
        if (!again.Particles.SequenceEqual(multi.Particles) || result.Length!=repeated.Length+48 ||
            !result.AsSpan(result.Length-9).SequenceEqual(repeated.AsSpan(repeated.Length-9)))
            throw new Exception("Repeated PRE2 or trailing chunk");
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
