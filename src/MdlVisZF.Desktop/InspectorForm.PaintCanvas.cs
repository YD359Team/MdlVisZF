using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed class PaintCanvas : InteractiveControl
{
    private readonly TextureSurface _surface;
    private PreviewTexture Texture => _surface.Source;
    private readonly List<Vector2> _stroke = [];
    private readonly TextureCamera _camera;
    private Point? _drag;
    private Point? _hover;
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
        _camera=new(Texture.Width,Texture.Height,16);
    }

    internal void UpdateImage(PreviewTexture texture,PreviewTexture.PaintArea area)
    {
        _surface.Update(texture,area);
        InvalidateVisual();
    }

    internal void Fit()
    {
        CancelGesture();
        _camera.Fit();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => ResolveSize(new Size(460,380),availableSize);

    private Point Local(Point point)
    {
        var offset = GetAbsolutePosition();
        return new(point.X-offset.X,point.Y-offset.Y);
    }

    private Vector2 UV(Point point)
    {
        if (LocalBounds.Width <= 0 || LocalBounds.Height <= 0) return new(-1,-1);
        var pixel = _camera.Frame(LocalBounds).ToWorld(Local(point),LocalBounds);
        return new(pixel.X/Texture.Width,pixel.Y/Texture.Height);
    }

    private static bool Inside(Vector2 uv) => uv.X is >=0 and <1 && uv.Y is >=0 and <1;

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
        var bounds = LocalBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var camera = _camera.Frame(bounds);
        var origin = camera.ToScreen(default,bounds);
        var tile = new Rectangle(origin.X,origin.Y,Texture.Width*camera.Zoom,Texture.Height*camera.Zoom);
        g.Save();
        g.ClipRect(bounds);
        g.FillRectangle(bounds,new Color(17,23,33));
        g.ClipRect(tile);
        g.FillRectangle(tile,new Color(56,65,78));
        Span<Rectangle> squares = stackalloc Rectangle[128];
        var light = new Color(72,81,94);
        int n = 0;
        for (int y=0;y<bounds.Height;y+=16)
        for (int x=y%32==0?0:16;x<bounds.Width;x+=32)
        {
            squares[n++] = new Rectangle(x,y,16,16);
            if (n != squares.Length) continue;
            g.FillRectangles(squares,light);
            n = 0;
        }
        if (n > 0) g.FillRectangles(squares[..n],light);
        using (g.PushViewport(bounds,camera))
        {
            g.DrawImage(_camera.World,_surface.Image);
            if (_stroke.Count!=0)
            {
                float radius = Math.Max(1/camera.Zoom,_ink.Radius);
                var rgb = _ink.Color;
                var color = new Color((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
                Point? previous = null;
                foreach (var uv in _stroke)
                {
                    var point = new Point(uv.X*Texture.Width,uv.Y*Texture.Height);
                    if (previous is Point last) g.DrawLine(last,point,color,2*radius);
                    g.FillEllipse(new Rectangle(point.X-radius,point.Y-radius,2*radius,2*radius),color);
                    previous = point;
                }
            }
        }
        if (_hover is Point hover && _drag==null && Inside(UV(hover)))
        {
            var p = Local(hover);
            float r = Picking ? 8 : Math.Max(3,Radius*camera.Zoom);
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
        _camera.Wheel(LocalBounds,Local(e.Location),e.Delta,e.HorizontalDelta);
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
            _camera.Pan(LocalBounds,e.Location.X-last.X,e.Location.Y-last.Y);
            _drag=e.Location;
        }
        var uv=UV(e.Location);
        if (_stroke.Count is >0 and <8191)
            _stroke.Add(Vector2.Clamp(uv,Vector2.Zero,Vector2.One));
        if (Inside(uv))
        {
            uint rgb=Pixel(uv,out int x,out int y);
            Status?.Invoke($"{x}, {y}   ·   #{rgb:X6}   ·   {_camera.Magnification:0.##}×");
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
