using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Imaging;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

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

internal sealed class PaintCanvas : InteractiveControl
{
    private readonly TextureSurface _surface;
    private PreviewTexture Texture => _surface.Source;
    private readonly List<Vector2> _stroke = [];
    private Vector2 _pan;
    private Point? _drag;
    private Point? _hover;
    private float _zoom = 1;
    private (uint Color,int Radius) _ink;
    internal bool Picking { get; set { field=value; InvalidateVisual(); } }
    internal int Radius { get; set { field=value; InvalidateVisual(); } } = 4;
    internal Func<(uint Color,int Radius)?>? Brush;
    internal event Action<uint>? Picked;
    internal event Action<Vector2[],int,uint>? Painted;
    internal event Action<string>? Status;

    internal PaintCanvas(TextureSurface surface)
    {
        Cursor = CursorKind.Cross;
        _surface=surface;
    }

    internal void UpdateImage(PreviewTexture texture,PreviewTexture.PaintArea area)
    {
        _surface.Update(texture,area);
        InvalidateVisual();
    }

    internal void Fit()
    {
        CancelGesture();
        _zoom = 1;
        _pan = default;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => ResolveSize(new Size(460,380),availableSize);

    private float Scale => _zoom*Math.Min(Math.Max(1,LocalBounds.Width-32)/Texture.Width,
        Math.Max(1,LocalBounds.Height-32)/Texture.Height);
    private Vector2 Dimensions => new(Texture.Width,Texture.Height);
    private Vector2 Center => new(LocalBounds.Width/2,LocalBounds.Height/2);
    private Vector2 Origin => Center+_pan-Dimensions*(Scale/2);
    private Vector2 Local(Point point)
    {
        var offset = GetAbsolutePosition();
        return new(point.X-offset.X,point.Y-offset.Y);
    }
    private Vector2 UV(Point point) => (Local(point)-Origin)/Scale/Dimensions;
    private static bool Inside(Vector2 uv) => uv.X is >=0 and <1 && uv.Y is >=0 and <1;
    private void LimitPan()
    {
        var limit = Dimensions*(Scale/2);
        _pan = Vector2.Clamp(_pan,-limit,limit);
    }

    private uint Pixel(Vector2 uv,out int x,out int y)
    {
        x = Math.Min((int)(uv.X*Texture.Width),Texture.Width-1);
        y = Math.Min((int)(uv.Y*Texture.Height),Texture.Height-1);
        var data = Texture.Pixels.Span;
        int offset = 4*(y*Texture.Width+x);
        return (uint)(data[offset]<<16 | data[offset+1]<<8 | data[offset+2]);
    }

    protected override void DrawContent(Graphics g)
    {
        var origin = Origin;
        var size = Dimensions*Scale;
        var tile = new Rectangle(origin.X,origin.Y,size.X,size.Y);
        g.Save();
        g.ClipRect(LocalBounds);
        g.FillRectangle(LocalBounds,new Color(17,23,33));
        g.ClipRect(tile);
        g.FillRectangle(tile,new Color(56,65,78));
        for (int y=0;y<LocalBounds.Height;y+=16)
        for (int x=y%32==0?0:16;x<LocalBounds.Width;x+=32)
            g.FillRectangle(new Rectangle(x,y,16,16),new Color(72,81,94));
        g.DrawImage(tile,_surface.Image);
        if (_stroke.Count!=0)
        {
            float radius = Math.Max(1,_ink.Radius*Scale);
            var rgb = _ink.Color;
            var color = new Color((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
            Point? previous = null;
            foreach (var uv in _stroke)
            {
                var p = origin+uv*size;
                var point = new Point(p.X,p.Y);
                if (previous is Point last) g.DrawLine(last,point,color,2*radius);
                g.FillEllipse(new Rectangle(p.X-radius,p.Y-radius,2*radius,2*radius),color);
                previous = point;
            }
        }
        if (_hover is Point hover && _drag==null && Inside(UV(hover)))
        {
            var p = Local(hover);
            float r = Picking ? 8 : Math.Max(3,Radius*Scale);
            var ring = new Rectangle(p.X-r,p.Y-r,2*r,2*r);
            g.DrawEllipse(ring,new Color(15,20,26),3);
            g.DrawEllipse(ring,new Color(245,248,255),1);
        }
        g.Restore();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (_drag!=null || _stroke.Count!=0) return;
        var offset = Local(e.Location)-Center;
        float old = _zoom;
        _zoom = Math.Clamp(_zoom*MathF.Pow(1.25f,Math.Sign(e.Delta)),1,32);
        _pan = offset-(offset-_pan)*(_zoom/old);
        LimitPan();
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_stroke.Count>0 || _drag!=null)
        {
            if (e.Button==MouseButton.Right) CancelGesture();
            return;
        }
        if (e.Button==MouseButton.Middle)
        {
            _drag=e.Location;
            CaptureMouse();
            return;
        }
        var uv=UV(e.Location);
        if (!Inside(uv)) return;
        if (e.Button==MouseButton.Right || e.Button==MouseButton.Left &&
            (Picking || e.Modifiers.HasFlag(KeyModifiers.Alt)))
        {
            Picked?.Invoke(Pixel(uv,out _,out _));
            InvalidateVisual();
            return;
        }
        if (e.Button!=MouseButton.Left || Brush?.Invoke() is not { } ink) return;
        _ink=ink;
        _stroke.Add(uv);
        CaptureMouse();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseMoveEventArgs e)
    {
        _hover=e.Location;
        if (_drag is Point last)
        {
            _pan+=Local(e.Location)-Local(last);
            _drag=e.Location;
            LimitPan();
        }
        var uv=UV(e.Location);
        if (_stroke.Count is >0 and <8191)
            _stroke.Add(Vector2.Clamp(uv,Vector2.Zero,Vector2.One));
        if (Inside(uv))
        {
            uint rgb=Pixel(uv,out int x,out int y);
            Status?.Invoke($"{x}, {y}   ·   #{rgb:X6}   ·   {_zoom:0.##}×");
        }
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_drag!=null && e.Button==MouseButton.Middle) { CancelGesture(); return; }
        if (_stroke.Count==0 || e.Button!=MouseButton.Left) return;
        _stroke.Add(Vector2.Clamp(UV(e.Location),Vector2.Zero,Vector2.One));
        var points = _stroke.ToArray();
        CancelGesture();
        Painted?.Invoke(points,_ink.Radius,_ink.Color);
    }

    internal bool CancelGesture()
    {
        if (_stroke.Count==0 && _drag==null) return false;
        _stroke.Clear();
        _drag=null;
        ReleaseMouseCapture();
        InvalidateVisual();
        return true;
    }

    protected override void OnPointerCanceled(PointerCancelEventArgs e)
    {
        _stroke.Clear();
        _drag=null;
        _hover=null;
        InvalidateVisual();
    }
}
