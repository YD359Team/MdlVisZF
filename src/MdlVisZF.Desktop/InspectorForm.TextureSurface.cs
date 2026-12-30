using MdlVisZF.Core;
using ZeppelinForms.Drawing.Imaging;

namespace MdlVisZF.Desktop;

// Shared by the UV inspector and its modal paint window. Keep straight-alpha
// texels in the model and premultiply only the display rectangle.
internal sealed class TextureSurface
{
    private readonly WritableBitmap _bitmap;
    public PreviewTexture Source { get; private set; }
    public Image Image => _bitmap.Image;

    public TextureSurface(PreviewTexture texture)
    {
        Source=texture;
        _bitmap=new(texture.Width,texture.Height);
        Update(texture,new(0,0,texture.Width,texture.Height));
    }

    public void Update(PreviewTexture texture,PreviewTexture.PaintArea area)
    {
        var (x,y,w,h)=area;
        int stride=w*4;
        byte[] buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(stride*h);
        try
        {
            for (int row=0;row<h;row++)
            {
                var src=texture.Pixels.Span.Slice(((row+y)*texture.Width+x)*4,stride);
                var dst=buffer.AsSpan(row*stride,stride);
                src.CopyTo(dst);
                for (int i=0;i<stride;i+=4)
                {
                    int alpha=src[i+3];
                    if (alpha==255) continue;
                    for (int c=i;c<i+3;c++) dst[c]=(byte)((src[c]*alpha+127)/255);
                }
            }
            _bitmap.UpdatePixels(x,y,w,h,buffer.AsSpan(0,stride*h));
            Source=texture;
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }
}
