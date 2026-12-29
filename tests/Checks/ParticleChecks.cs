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
        exported[^271]=0;
        var broken = new ModelDocument(new MemoryStream(exported));
        if (broken.ParticleWarning==null || !broken.ExportGeometry().SequenceEqual(exported))
            throw new Exception("Malformed PRE2");
    }
}
