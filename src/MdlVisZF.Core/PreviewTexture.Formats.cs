using System.Buffers.Binary;

namespace MdlVisZF.Core;

public sealed partial class PreviewTexture
{
    private static PreviewTexture ReadTga(byte[] bytes,long budget)
    {
        int w=BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(12));
        int h=BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(14));
        int stride=bytes[16]/8;
        if (w is <1 or >4096 || h is <1 or >4096 || 4L*w*h>Math.Min(budget,16777216) ||
            bytes[16] is not (24 or 32) || (bytes[17]&192)!=0)
            throw new InvalidDataException("Use 24/32-bit true-color TGA within the preview budget.");
        int pos=18+bytes[0],i=0;
        var result=new PreviewTexture(w,h);
        while (i<w*h)
        {
            if (pos>=bytes.Length) throw new InvalidDataException("Short TGA.");
            int packet=bytes[2]==10 ? bytes[pos++] : 0;
            bool repeat=packet>=128;
            int count=(packet&127)+1;
            if (i+count>w*h || pos+(repeat?1:count)*stride>bytes.Length) throw new InvalidDataException("Bad TGA packet.");
            for (int j=0;j<count;j++,i++)
            {
                int x=i%w,y=i/w;
                if ((bytes[17]&16)!=0) x=w-1-x;
                if ((bytes[17]&32)==0) y=h-1-y;
                result.Put(y*w+x,bytes[pos+2],bytes[pos+1],bytes[pos],stride==4?bytes[pos+3]:255);
                if (!repeat) pos+=stride;
            }
            if (repeat) pos+=stride;
        }
        return result;
    }

    public byte[] ToTga()
    {
        var data=new byte[18+_pixels.Length];
        data[2]=2;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(12),(ushort)Width);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(14),(ushort)Height);
        data[16]=32;
        data[17]=40;
        for (int p=0;p<_pixels.Length;p+=4)
        {
            data[18+p]=_pixels[p+2]; data[19+p]=_pixels[p+1];
            data[20+p]=_pixels[p]; data[21+p]=_pixels[p+3];
        }
        return data;
    }

    // Preserve exact RGB for small palettes. Otherwise split a bounded RGB histogram
    // along its widest channel, with buckets weighted by pixel frequency.
    private int[] Palette()
    {
        var exact=new HashSet<int>();
        for (int i=0;i<_pixels.Length && exact.Count<=256;i+=4)
            exact.Add((_pixels[i]<<16)|(_pixels[i+1]<<8)|_pixels[i+2]);
        if (exact.Count<=256) return exact.ToArray();
        var counts=new int[32768];
        for (int i=0;i<_pixels.Length;i+=4)
            counts[(_pixels[i]>>3)*1024+(_pixels[i+1]>>3)*32+(_pixels[i+2]>>3)]++;
        List<int> palette=[];
        void Split(int[] bins,int depth)
        {
            int total=bins.Sum(n=>counts[n]);
            int Channel(int n,int shift) => (n>>shift)&31;
            if (depth==8 || bins.Length==1)
            {
                int Mean(int shift) => bins.Sum(n=>Channel(n,shift)*counts[n])*8/total+4;
                palette.Add((Mean(10)<<16)|(Mean(5)<<8)|Mean(0));
                return;
            }
            int axis=new[]{0,5,10}.MaxBy(s=>bins.Max(n=>Channel(n,s))-bins.Min(n=>Channel(n,s)));
            Array.Sort(bins,(a,b)=>Channel(a,axis)-Channel(b,axis));
            int mid=0,sum=0;
            while (mid<bins.Length-1 && sum*2<total) sum+=counts[bins[mid++]];
            Split(bins[..mid],depth+1);
            Split(bins[mid..],depth+1);
        }
        Split(Enumerable.Range(0,counts.Length).Where(i=>counts[i]>0).ToArray(),0);
        return palette.ToArray();
    }

    public byte[] ToBlp()
    {
        int[] palette=Palette();
        var exact=new Dictionary<int,byte>();
        var lookup=new int[32768];
        using var output=new MemoryStream();
        using var writer=new BinaryWriter(output);
        writer.Write("BLP1"u8);
        writer.Write(1); writer.Write(8); writer.Write(Width); writer.Write(Height);
        writer.Write(4); writer.Write(1);
        writer.Write(new byte[128+1024]);
        void Patch(int pos,int value) => BinaryPrimitives.WriteInt32LittleEndian(output.GetBuffer().AsSpan(pos),value);
        for (int i=0;i<palette.Length;i++)
        {
            Patch(156+i*4,palette[i]);
            exact[palette[i]]=(byte)i;
        }
        byte Find(int r,int g,int b)
        {
            if (exact.TryGetValue((r<<16)|(g<<8)|b,out byte hit)) return hit;
            int bin=(r>>3)*1024+(g>>3)*32+(b>>3);
            if (lookup[bin]!=0) return (byte)(lookup[bin]-1);
            int best=int.MaxValue,idx=0;
            for (int i=0;i<palette.Length;i++)
            {
                int dr=(palette[i]>>16)-r,dg=((palette[i]>>8)&255)-g,db=(palette[i]&255)-b;
                int d=dr*dr+dg*dg+db*db;
                if (d<best) { best=d; idx=i; }
            }
            lookup[bin]=idx+1;
            return (byte)idx;
        }
        var pixels=_pixels;
        int w=Width,h=Height;
        for (int level=0;level<16;level++)
        {
            Patch(28+level*4,(int)output.Position);
            Patch(92+level*4,w*h*2);
            for (int i=0;i<pixels.Length;i+=4) writer.Write(Find(pixels[i],pixels[i+1],pixels[i+2]));
            for (int i=3;i<pixels.Length;i+=4) writer.Write(pixels[i]);
            if (w==1 && h==1) break;
            int nw=Math.Max(1,w/2),nh=Math.Max(1,h/2);
            var next=new byte[nw*nh*4];
            for (int y=0;y<nh;y++)
            for (int x=0;x<nw;x++)
            for (int c=0;c<4;c++)
            {
                int sum=0,n=0;
                for (int j=y*h/nh;j<(y+1)*h/nh;j++)
                for (int i=x*w/nw;i<(x+1)*w/nw;i++) { sum+=pixels[(j*w+i)*4+c]; n++; }
                next[(y*nw+x)*4+c]=(byte)((sum+n/2)/n);
            }
            pixels=next; w=nw; h=nh;
        }
        return output.ToArray();
    }
}
