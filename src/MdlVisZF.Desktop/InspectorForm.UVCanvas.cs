using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Imaging;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed class UVCanvas : InteractiveControl
{
    private Geoset? _mesh;
    private HashSet<int>? _selected;
    private PreviewTexture? _texture;
    private Image? _image;
    private Point? _start;
    private Vector2 _delta;
    private bool _editable;
    public event Action<Vector2>? Moved;
    public event Action<Vector2[]>? Painted;
    public Func<(uint Color,int Radius)?>? Brush;
    private readonly List<Vector2> _stroke = [];
    private (uint Color,int Radius) _ink;

    private Vector2 TilePoint(Point point)
    {
        var origin = GetAbsolutePosition();
        return new Vector2(point.X-origin.X-(LocalBounds.Width-Side)/2,
            point.Y-origin.Y-(LocalBounds.Height-Side)/2)/Side;
    }

    public void Bind(Geoset? mesh, PreviewTexture? texture, HashSet<int>? selected, bool editable)
    {
        if (_start != null) Cancel();
        _mesh = mesh;
        _selected = selected;
        _editable = editable;
        if (_texture != texture)
        {
            _texture = texture;
            _image = texture == null ? null : new Image(texture.Width, texture.Height, texture.Pixels.ToArray());
        }
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => ResolveSize(new Size(220, 180), availableSize);
    private float Side => Math.Max(1f, Math.Min(LocalBounds.Width, LocalBounds.Height) - 18);

    protected override void DrawContent(Graphics g)
    {
        if (_mesh is not { } mesh || mesh.UV.IsEmpty) return;
        g.Save();
        g.ClipRect(LocalBounds);
        float side = Side, x = (LocalBounds.Width-side)/2, y = (LocalBounds.Height-side)/2;
        var tile = new Rectangle(x, y, side, side);
        g.FillRectangle(tile, new Color(44, 52, 63));
        if (_image != null) g.DrawImage(tile, _image);
        if (Brush != null && _texture != null)
        {
            g.ClipRect(tile);
            var rgb = _ink.Color;
            var color = new Color((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
            float r = Math.Max(1,_ink.Radius*side/_texture.Width);
            Point? last = null;
            foreach (var uv in _stroke)
            {
                var point = new Point(x+uv.X*side,y+uv.Y*side);
                if (last is Point from) g.DrawLine(from,point,color,2*r);
                g.FillEllipse(new Rectangle(point.X-r,point.Y-r,2*r,2*r),color);
                last = point;
            }
            g.Restore();
            return;
        }
        for (int i = 0; i <= 8; i++)
        {
            float t = i * side / 8;
            var grid = new Color(80, 174, 193, 214);
            g.DrawLine(new Point(x+t,y), new Point(x+t,y+side), grid, 1);
            g.DrawLine(new Point(x,y+t), new Point(x+side,y+t), grid, 1);
        }
        var points = new Point[mesh.UV.Length];
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 uv = mesh.UV.Span[i] + (_selected == null || _selected.Contains(i) ? _delta : default);
            points[i] = new Point(x + side*Math.Clamp(uv.X,-4,5), y + side*Math.Clamp(uv.Y,-4,5));
        }
        var faces = mesh.Indices.Span;
        var line = new Color(228, 237, 247);
        for (int i = 0; i + 2 < faces.Length; i += 3)
        {
            var a = points[faces[i]];
            var b = points[faces[i+1]];
            var c = points[faces[i+2]];
            g.DrawLine(a,b,line,1);
            g.DrawLine(b,c,line,1);
            g.DrawLine(c,a,line,1);
        }
        for (int i = 0; i < points.Length; i++)
            if (_selected == null || _selected.Contains(i))
                g.FillRectangle(new Rectangle(points[i].X-2,points[i].Y-2,4,4), new Color(255,182,68));
        g.Restore();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (!_editable && Brush == null) return;
        if (e.Button == MouseButton.Right && _start != null) { Cancel(); return; }
        if (e.Button != MouseButton.Left) return;
        if (Brush != null)
        {
            var uv = TilePoint(e.Location);
            if (_texture == null || uv.X is <0 or >1 || uv.Y is <0 or >1 || Brush() is not { } ink) return;
            _ink = ink;
            _stroke.Add(uv);
        }
        e.Handled = true;
        _start = e.Location;
        CaptureMouse();
    }

    private Vector2 Delta(Point p) => _start is Point start ?
        new Vector2(p.X-start.X,p.Y-start.Y) / Side : default;

    protected override void OnMouseMove(MouseMoveEventArgs e)
    {
        if (_start == null) return;
        if (_stroke.Count>0)
        {
            if (_stroke.Count<8191) _stroke.Add(Vector2.Clamp(TilePoint(e.Location),Vector2.Zero,Vector2.One));
        }
        else _delta = Delta(e.Location);
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_start == null || e.Button != MouseButton.Left) return;
        if (_stroke.Count>0)
        {
            _stroke.Add(Vector2.Clamp(TilePoint(e.Location),Vector2.Zero,Vector2.One));
            var points = _stroke.ToArray();
            Cancel();
            Painted?.Invoke(points);
            return;
        }
        var delta = Delta(e.Location);
        Cancel();
        if (delta != default) Moved?.Invoke(delta);
    }

    private void Cancel()
    {
        _stroke.Clear();
        _start = null;
        _delta = default;
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    protected override void OnPointerCanceled(PointerCancelEventArgs e)
    {
        _stroke.Clear();
        _start = null;
        _delta = default;
        InvalidateVisual();
    }
}
