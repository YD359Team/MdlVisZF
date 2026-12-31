using SkiaSharp;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    internal readonly record struct Screenshot(int Width,int Height,byte[] Bytes);

    internal Screenshot CaptureModel(bool webp,bool trim)=>CaptureModel(LocalBounds,webp,trim);

    private Screenshot CaptureModel(Rectangle rect,bool webp,bool trim)
    {
        if (!(rect.Width>0 && rect.Height>0) || !float.IsFinite(rect.Width+rect.Height))
            throw new InvalidOperationException("Show the viewport before taking a screenshot.");
        if (_meshes.Count==0 && !HasParticles && !HasRibbons)
            throw new InvalidOperationException("Open a model or add geometry first.");

        // Use the live posed vertices with the same framing, including pan,
        // and an independent transparent color and depth target.
        float ratio=Math.Min(1,2048f/Math.Max(rect.Width,rect.Height));
        int width=Math.Clamp((int)MathF.Round(rect.Width*ratio),1,2048);
        int height=Math.Clamp((int)MathF.Round(rect.Height*ratio),1,2048);
        bool smooth=width*height<=1024*1024;
        int w=smooth ? width*2 : width,h=smooth ? height*2 : height;
        var pixels=new byte[w*h*4];
        var (rotation,scale,cx,cy)=CameraFrame(rect);
        RenderModel(rotation,scale,cx,cy,rect,new(w,h,pixels,new float[w*h],Mode!=Shading.Solid,true),null);
        if (smooth) ResolveEdges(pixels,width,height);

        int left=width,top=height,right=-1,bottom=-1;
        for (int y=0;y<height;y++)
        for (int x=0;x<width;x++)
        {
            if (pixels[(y*width+x)*4+3]==0) continue;
            left=Math.Min(x,left); right=Math.Max(x,right);
            top=Math.Min(y,top); bottom=Math.Max(y,bottom);
        }
        if (right<left) throw new InvalidOperationException("No visible pixels. Try Fit view or choose another frame.");
        if (trim)
        {
            left=Math.Max(left-2,0);
            top=Math.Max(top-2,0);
            int cropped=Math.Min(width,right+3)-left;
            height=Math.Min(height,bottom+3)-top;
            for (int y=0;y<height;y++)
                pixels.AsSpan(((top+y)*width+left)*4,cropped*4).CopyTo(pixels.AsSpan(y*cropped*4));
            width=cropped;
        }
        var info=new SKImageInfo(width,height,SKColorType.Rgba8888,SKAlphaType.Unpremul);
        using var image=SKImage.FromPixelCopy(info,pixels.AsSpan(0,width*height*4));
        using var map=image.PeekPixels();
        using var data=webp ? map.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless,75)) :
            map.Encode(SKEncodedImageFormat.Png,100);
        if (data==null || data.Size==0)
            throw new InvalidOperationException(webp ? "WebP encoding unavailable. Try PNG." : "PNG encoding failed.");
        return new(width,height,data.ToArray());
    }

    // Weight RGB by coverage, then return to straight alpha so translucent
    // edges keep their color over light backgrounds.
    private static void ResolveEdges(byte[] pixels,int width,int height)
    {
        int stride=width*8;
        for (int y=0;y<height;y++)
        for (int x=0;x<width;x++)
        {
            int p=y*2*stride+x*8,d=(y*width+x)*4;
            int a=pixels[p+3],b=pixels[p+7],c=pixels[p+stride+3],e=pixels[p+stride+7];
            int sum=a+b+c+e;
            if (sum<2) { pixels.AsSpan(d,4).Clear(); continue; }
            for (int k=0;k<3;k++)
            {
                int i=p+k;
                pixels[d+k]=(byte)((a*pixels[i]+b*pixels[i+4]+c*pixels[i+stride]+e*pixels[i+stride+4]+sum/2)/sum);
            }
            pixels[d+3]=(byte)((sum+2)/4);
        }
    }
}
