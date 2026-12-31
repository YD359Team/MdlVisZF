using MdlVisZF.Core;
using System.Buffers.Binary;
using System.Numerics;

internal static class SlideChecks
{
    internal static void Run()
    {
        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Invalid slide accepted.");
        }
        byte[] source = [..StarterModel.Cube(), .."TAIL"u8, 1,0,0,0,99];
        var doc = new ModelDocument(new MemoryStream(source));
        Reject(() => doc.BeginEdgeSlide(0,[]));
        Reject(() => doc.BeginEdgeSlide(0,[new(0,2)]));
        Reject(() => doc.BeginEdgeSlide(0,[new(0,1),new(2,3)]));
        Reject(() => doc.BeginEdgeSlide(0,[new(0,1),new(0,2),new(0,3)]));
        Reject(() => doc.BeginEdgeSlide(0,[new(0,5)]));
        var slide = doc.BeginEdgeSlide(0,[new(1,0)]);
        if (!slide.IsEdgeSlide || slide.CanSlideBack || slide.PreviewSlide(-.1f) ||
            slide.PreviewSlide(1) || slide.PreviewSlide(float.NaN))
            throw new Exception("Slide did not enforce limits or border direction.");
        Reject(() => doc.ApplyTransform(slide));
        if (!slide.PreviewSlide(.7f) || !slide.PreviewSlide(.25f) || doc.CanUndo ||
            !source.SequenceEqual(doc.ExportGeometry())) throw new Exception("Slide leaked from the preview.");
        var points = doc.Meshes[0].Positions;
        if (slide.Positions.Span[0] != Vector3.Lerp(points.Span[0],points.Span[3],.25f) ||
            slide.Positions.Span[1] != Vector3.Lerp(points.Span[1],points.Span[2],.25f) ||
            !slide.Positions.Span[2..].SequenceEqual(points.Span[2..])) throw new Exception("Incorrect slide rails.");
        if (!doc.ApplyTransform(slide)) throw new Exception("No slide was applied.");
        var moved = doc.ExportGeometry();
        int after = source.AsSpan().IndexOf("VRTX"u8)+8+24*12;
        if (!moved.AsSpan(after).SequenceEqual(source.AsSpan(after)) ||
            !new ModelDocument(new MemoryStream(moved)).Meshes[0].Positions.Span.SequenceEqual(slide.Positions.Span))
            throw new Exception("Slide changed attributes, indexing or unknown chunks.");
        Reject(() => doc.ApplyTransform(slide));
        doc.Undo();
        if (doc.CanUndo || !doc.ExportGeometry().SequenceEqual(source)) throw new Exception("Slide undo was not atomic.");
        doc.Redo();
        if (!doc.ExportGeometry().SequenceEqual(moved)) throw new Exception("Slide redo failed.");

        var shell = new ModelDocument(new MemoryStream(StarterModel.Empty()));
        shell.AddPrimitive(Primitive.Cylinder);
        var side = shell.BeginEdgeSlide(0,[new(2,3)]);
        if (!side.CanSlideBack || !side.PreviewSlide(.5f)) throw new Exception("Expected two slide directions.");
        var first = side.Positions.Span[2];
        if (!side.PreviewSlide(-.5f) || first == side.Positions.Span[2])
            throw new Exception("Slide direction did not change.");
        var row = Enumerable.Range(0,24).Select(i => new MeshEdge(2*i,2*i+2)).ToArray();
        var rim = shell.BeginEdgeSlide(0,row.Reverse());
        if (!rim.PreviewSlide(.5f) || rim.CanSlideBack || rim.Positions.Span[48].Z != 0)
            throw new Exception("Open slide missed the last row.");
        // Close only the indexed wall of the synthetic cylinder. Its caps are separate.
        var bytes = shell.ExportGeometry();
        int at = bytes.AsSpan().IndexOf("PVTX"u8)+8;
        for (int i=0;i<24*6;i++)
        {
            var word = bytes.AsSpan(at+2*i,2);
            ushort v = BinaryPrimitives.ReadUInt16LittleEndian(word);
            if (v >= 48) BinaryPrimitives.WriteUInt16LittleEndian(word,(ushort)(v-48));
        }
        var closed = new ModelDocument(new MemoryStream(bytes));
        row[^1] = new(46,0);
        var loop = closed.BeginEdgeSlide(0,row);
        if (!loop.PreviewSlide(.5f) || !closed.ApplyTransform(loop)) throw new Exception("Closed slide failed.");
        for (int i=0;i<48;i+=2)
            if (closed.Meshes[0].Positions.Span[i].Z != 0 || closed.Meshes[0].Positions.Span[i+1].Z != 16)
                throw new Exception("Loop direction changed mid-slide.");
        Console.WriteLine("Verified edge slide, both directions, open and closed paths, export and undo.");
    }
}
