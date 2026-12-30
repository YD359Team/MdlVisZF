using System.Numerics;
using MdlVisZF.Core;

internal static class PaintHistoryChecks
{
    internal static void Run(PreviewTexture original)
    {
        var history=new PreviewTexture.PaintHistory();
        Vector2[] path=[new(0,0),new(.25f,.25f)];
        var a=history.Paint(1,original,path,2,0x030405,false,false)!;
        var b=history.Paint(1,a.Image,path,2,0xcc55aa,true,true)!;
        var other=history.Paint(2,original,path,2,0x112233,true,false)!;
        var reverted=history.Restore(1,b.Image)!;
        if (!reverted.Dirty || !reverted.Fixed || !reverted.Image.Pixels.Span.SequenceEqual(a.Image.Pixels.Span))
            throw new Exception("Overlapping paint undo.");
        if (history.Paint(1,reverted.Image,path,2,0x030405,true,true)!=null)
            throw new Exception("An unchanged stroke should keep redo.");
        var redone=history.Restore(1,reverted.Image,true)!;
        if (!redone.Image.Pixels.Span.SequenceEqual(b.Image.Pixels.Span)) throw new Exception("Paint redo.");
        var undo=history.Restore(1,redone.Image)!;
        var first=history.Restore(1,undo.Image)!;
        if (first.Fixed || first.Dirty || !first.Image.Pixels.Span.SequenceEqual(original.Pixels.Span))
            throw new Exception("Original RGBA or source flags were lost.");
        var undoneOther=history.Restore(2,other.Image)!;
        var fork=history.Paint(1,first.Image,path,2,0x321321,false,false)!;
        if (history.CanRestore(1,fork.Image,true) || !history.CanRestore(2,undoneOther.Image,true))
            throw new Exception("Redo branch crossed textures.");
        if (history.Restore(2,original,true)!=null) throw new Exception("Stale patch applied to a replacement.");
        history.ForgetFrom(1);
        if (history.Count!=0 || history.Bytes!=0) throw new Exception("Paint data retained after removal.");
        var current=original;
        for (uint i=0;i<70;i++) current=history.Paint(0,current,path,2,0x220000+i,true,true)!.Image;
        if (history.Count!=64) throw new Exception("History cap failed.");
        for (int i=0;i<64;i++) current=history.Restore(0,current)!.Image;
        if (history.CanRestore(0,current) || current.Pixels.Span[2]!=5 || current.Pixels.Span[3]!=73)
            throw new Exception("History eviction corrupted the oldest reachable image.");
        history.Clear();
        var copy=original.Pixels.ToArray();
        using var session=history.OpenSession(0);
        var editable=session.Paint(original,path,2,0xabcdef,false,false)!.Image;
        if (editable==original || editable.Revision!=1 ||
            !editable.Pixels.Span.SequenceEqual(original.Paint(path,2,0xabcdef).Pixels.Span))
            throw new Exception("Session first edit did not isolate the source.");
        var snapshot=editable.Pixels.ToArray();
        try
        {
            session.Paint(editable,[new(.1f,.2f),new(float.NaN,0)],1,0,true,true);
            throw new Exception("Invalid stroke accepted.");
        }
        catch (ArgumentOutOfRangeException) { }
        if (!editable.Pixels.Span.SequenceEqual(snapshot) || editable.Revision!=1)
            throw new Exception("Failed stroke modified the live image.");
        var second=session.Paint(editable,[new(.25f,.25f),new(.25f,.25f),new(1,1)],3,0x5050ff,true,true)!;
        if (second.Image!=editable || editable.Revision!=2 || editable.LastChange!=second.Area ||
            session.Restore(editable)!.Image!=editable || !editable.Pixels.Span.SequenceEqual(snapshot) ||
            session.Restore(editable,true)!.Image!=editable || editable.Revision!=4 ||
            !original.Pixels.Span.SequenceEqual(copy)) throw new Exception("Paint session buffer or history mismatch.");
        session.Dispose();
        using var reopened=history.OpenSession(0);
        var prior=reopened.Restore(editable)!.Image;
        if (prior==editable || !prior.Pixels.Span.SequenceEqual(snapshot)) throw new Exception("Reopened session reused shared image.");
        Console.WriteLine("Verified independent paint sessions, in-place undo, redo and rejected paths.");
        Console.WriteLine("Verified paint patch undo, redo, replacement, alpha and eviction.");
    }
}
