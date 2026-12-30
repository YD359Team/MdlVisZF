using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class PreviewTexture
{
    public readonly record struct PaintArea(int X,int Y,int Width,int Height);

    public int Revision { get; private set; }
    public PaintArea LastChange { get; private set; }

    private PreviewTexture CopyPixels()
    {
        var copy=new PreviewTexture(Width,Height);
        _pixels.CopyTo(copy._pixels,0);
        return copy;
    }

    // Public one-shot operations always produce an independent image.
    public PreviewTexture Paint(IReadOnlyList<Vector2> path,int radius,uint rgb) =>
        Paint(path,radius,rgb,out _);

    public PreviewTexture Paint(IReadOnlyList<Vector2> path,int radius,uint rgb,out PaintArea area)
    {
        var copy=CopyPixels();
        area=VisitStroke(path,radius,rgb,(x,y,width)=>{
            int k=(y*Width+x)*4;
            for (int i=0;i<width;i++,k+=4)
            {
                copy._pixels[k]=(byte)(rgb>>16);
                copy._pixels[k+1]=(byte)(rgb>>8);
                copy._pixels[k+2]=(byte)rgb;
            }
        });
        return copy;
    }

    // A bounds-only pass validates the complete path before any live edits.
    private PaintArea VisitStroke(IReadOnlyList<Vector2> path,int radius,uint rgb,Action<int,int,int>? row)
    {
        if (radius is <1 or >64 || path.Count is <1 or >8192 || rgb>0xffffff)
            throw new ArgumentOutOfRangeException();
        int left=Width,top=Height,right=0,bottom=0;
        void Stamp(Vector2 point)
        {
            int x = Math.Min(Width-1,(int)point.X), y = Math.Min(Height-1,(int)point.Y);
            left=Math.Min(left,x-radius);
            top=Math.Min(top,y-radius);
            right=Math.Max(right,x+radius+1);
            bottom=Math.Max(bottom,y+radius+1);
            if (row==null) return;
            for (int j=Math.Max(0,y-radius);j<=Math.Min(y+radius,Height-1);j++)
            {
                int dx=(int)Math.Sqrt(radius*radius-(y-j)*(y-j));
                int start=Math.Max(0,x-dx);
                row(start,j,Math.Min(Width,x+dx+1)-start);
            }
        }
        Vector2 previous = default;
        long work = 0;
        for (int i=0;i<path.Count;i++)
        {
            var uv = path[i];
            if (!float.IsFinite(uv.X+uv.Y) || uv.X is <0 or >1 || uv.Y is <0 or >1)
                throw new ArgumentOutOfRangeException(nameof(path));
            var p = uv*new Vector2(Width,Height);
            if (i==0) previous = p;
            int steps = Math.Max(1,(int)Math.Ceiling(Vector2.Distance(previous,p)*2/radius));
            work += (long)steps*radius*radius;
            if (work>32000000) throw new InvalidOperationException("Try a shorter stroke");
            for (int j=1;j<=steps;j++) Stamp(Vector2.Lerp(previous,p,(float)j/steps));
            previous = p;
        }
        left=Math.Max(0,left);
        top=Math.Max(0,top);
        return new(left,top,Math.Min(Width,right)-left,Math.Min(Height,bottom)-top);
    }

    public byte[] ToPng()
    {
        using var output = new MemoryStream();
        output.Write(new byte[] {137,80,78,71,13,10,26,10});
        void Number(uint n)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes,n);
            output.Write(bytes);
        }
        var table = new uint[256];
        for (uint i=0;i<256;i++)
        {
            uint v = i;
            for (int j=0;j<8;j++) v = (v>>1)^((v&1)==0 ? 0u : 0xedb88320u);
            table[i]=v;
        }
        void Chunk(ReadOnlySpan<byte> tag,ReadOnlySpan<byte> payload)
        {
            Number((uint)payload.Length);
            uint crc = uint.MaxValue;
            foreach (byte b in tag) crc = table[(crc^b)&255]^(crc>>8);
            foreach (byte b in payload) crc = table[(crc^b)&255]^(crc>>8);
            output.Write(tag);
            output.Write(payload);
            Number(~crc);
        }
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header,Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),Height);
        header[8]=8;
        header[9]=6;
        Chunk("IHDR"u8,header);
        using var data = new MemoryStream();
        using (var z = new ZLibStream(data,CompressionLevel.Fastest,true))
        {
            for (int y=0;y<Height;y++)
            {
                z.WriteByte(0);
                z.Write(_pixels,y*Width*4,Width*4);
            }
        }
        Chunk("IDAT"u8,data.GetBuffer().AsSpan(0,(int)data.Length));
        Chunk("IEND"u8,[]);
        return output.ToArray();
    }
}
