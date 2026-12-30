using System.Diagnostics;
using System.Numerics;
using MdlVisZF.Core;
using MdlVisZF.Desktop;
using ZeppelinForms.Drawing.Imaging;

// Same decoded image, brush path and colours in both cases. This measures
// managed stroke, history and display preparation, excluding renderer uploads.
const int side=2048, count=12;
var tga=new byte[18+side*side*4];
tga[2]=2;
tga[13]=tga[15]=8;
tga[16]=32;
tga[17]=40;
tga.AsSpan(18).Fill(255);
var original=PreviewTexture.Read(new MemoryStream(tga));
Vector2[] path=[new(.5f,.5f)];

(double Ms,long Allocated,int Bytes,int Kept,long Subsequent) Measure(int mode)
{
    bool legacy=mode==0;
    var current=original;
    var snapshots=new Queue<PreviewTexture>();
    var history=new PreviewTexture.PaintHistory();
    using var session=history.OpenSession(0);
    var surface=new TextureSurface(original);
    long subsequent=0;
    Image? canvas=null,uv=null;
    GC.Collect();
    long start=GC.GetAllocatedBytesForCurrentThread();
    long time=Stopwatch.GetTimestamp();
    for (int i=0;i<count;i++)
    {
        if (i==1) subsequent=GC.GetAllocatedBytesForCurrentThread();
        uint color=i%2==0 ? 0xabcdefu : 0x123456u;
        if (legacy)
        {
            // 0.2.0 held the prior source and copied both display images.
            snapshots.Enqueue(current);
            if (snapshots.Count>2) snapshots.Dequeue();
            current=current.Paint(path,8,color);
            canvas=new Image(side,side,current.Pixels.ToArray());
            uv=new Image(side,side,current.Pixels.ToArray());
        }
        else
        {
            var change=mode==1 ? history.Paint(0,current,path,8,color,true,i!=0)!
                : session.Paint(current,path,8,color,true,i!=0)!;
            current=change.Image;
            surface.Update(current,change.Area);
            canvas=uv=surface.Image;
        }
    }
    double ms=Stopwatch.GetElapsedTime(time).TotalMilliseconds/count;
    subsequent=(GC.GetAllocatedBytesForCurrentThread()-subsequent)/(count-1);
    if (mode==2 && subsequent>=65536) throw new Exception("Repeated stamps allocated a large buffer.");
    long allocated=(GC.GetAllocatedBytesForCurrentThread()-start)/count;
    if (!canvas!.Pixels.AsSpan().SequenceEqual(current.Pixels.Span) ||
        !uv!.Pixels.AsSpan().SequenceEqual(current.Pixels.Span))
        throw new Exception("Stale paint display.");
    if (!legacy)
    {
        if (history.Count!=count || history.Bytes!=17*17*3*count) throw new Exception("Patch history regression.");
        for (int i=0;i<count;i++)
        {
            var change=mode==1 ? history.Restore(0,current)! : session.Restore(current)!;
            current=change.Image;
            surface.Update(current,change.Area);
        }
        if (!surface.Image.Pixels.AsSpan().SequenceEqual(original.Pixels.Span)) throw new Exception("Undo display mismatch.");
    }
    return (ms,allocated,legacy ? snapshots.Count*side*side*4 : history.Bytes,legacy ? snapshots.Count : history.Count,subsequent);
}

Measure(0);
Measure(1);
Measure(2);
List<(double Ms,long Allocated,int Bytes,int Kept,long Subsequent)> old=[],updated=[],sessions=[];
for (int i=0;i<3;i++)
{
    var cases=new[]{old,updated,sessions};
    for (int j=0;j<3;j++)
    {
        int mode=(i+j)%3;
        cases[mode].Add(Measure(mode));
    }
}
void Report(string label,List<(double Ms,long Allocated,int Bytes,int Kept,long Subsequent)> samples)
{
    var r=samples.OrderBy(s=>s.Ms).ElementAt(1);
    Console.WriteLine($"PaintBench {label} {side}x{side} | {r.Ms:F3} ms/stamp | {r.Allocated} B allocated/stamp | {r.Subsequent} B/stamp after first | {r.Bytes} B history | {r.Kept}/{count} retained");
}
Report("full copies",old);
Report("shared bitmap",updated);
Report("paint session",sessions);
