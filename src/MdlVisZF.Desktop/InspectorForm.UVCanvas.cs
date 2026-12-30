using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed class UVCanvas : InteractiveControl
{
    private Geoset? _mesh;
    private HashSet<int>? _selected;
    private HashSet<MeshEdge>? _edges;
    private TextureSurface? _surface;
    internal TextureSurface SurfaceFor(PreviewTexture texture)
    {
        if (_surface?.Source!=texture) _surface=new(texture);
        return _surface;
    }
    private Point[] _points = [];
    private ushort[] _selectedIndices = [];
    private Point? _start;
    private Vector2 _delta;
    private bool _editable, _canPick, _extend;
    public event Action<Vector2,bool>? Picked;
    public event Action<Vector2>? Moved;

    public void Bind(Geoset? mesh, PreviewTexture? texture, HashSet<int>? selected, bool editable, bool canPick,
        HashSet<int> faces, HashSet<MeshEdge> edges)
    {
        if (_start != null) Cancel();
        _mesh = mesh;
        _selected = selected;
        _edges = edges;
        _editable = editable;
        _canPick = canPick;
        if (mesh == null || mesh.UV.IsEmpty || faces.Count == 0) _selectedIndices = [];
        else
        {
            if (_selectedIndices.Length != faces.Count * 3)
                _selectedIndices = new ushort[faces.Count * 3];
            int i = 0;
            foreach (int face in faces)
            {
                mesh.Indices.Span.Slice(face * 3, 3).CopyTo(_selectedIndices.AsSpan(i));
                i += 3;
            }
        }
        if (texture==null) _surface=null;
        else SurfaceFor(texture);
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
        if (_surface != null) g.DrawImage(tile, _surface.Image);
        for (int i = 0; i <= 8; i++)
        {
            float t = i * side / 8;
            var grid = new Color(80, 174, 193, 214);
            g.DrawLine(new Point(x+t,y), new Point(x+t,y+side), grid, 1);
            g.DrawLine(new Point(x,y+t), new Point(x+side,y+t), grid, 1);
        }
        if (_points.Length < mesh.UV.Length) _points = new Point[mesh.UV.Length];
        var points = _points.AsSpan(0,mesh.UV.Length);
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 uv = mesh.UV.Span[i] + (_selected == null || _selected.Contains(i) ? _delta : default);
            points[i] = new Point(x + side*Math.Clamp(uv.X,-4,5), y + side*Math.Clamp(uv.Y,-4,5));
        }
        g.DrawWireframe(points,mesh.Indices.Span,new Color(228,237,247),1);
        if (_edges != null) WireView.DrawEdges(g, points, _edges, 2);
        if (_selectedIndices.Length > 0)
            g.DrawWireframe(points, _selectedIndices, new Color(255,182,68), 2);
        Span<Rectangle> markers = stackalloc Rectangle[128];
        int count=0;
        var tint=new Color(255,182,68);
        for (int i=0;i<points.Length;i++)
        {
            if (_selected!=null && !_selected.Contains(i)) continue;
            markers[count++]=new Rectangle(points[i].X-2,points[i].Y-2,4,4);
            if (count!=markers.Length) continue;
            g.FillRectangles(markers,tint);
            count=0;
        }
        if (count>0) g.FillRectangles(markers[..count],tint);
        g.Restore();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (!_canPick && !_editable) return;
        if (e.Button == MouseButton.Right && _start != null) { Cancel(); return; }
        if (e.Button != MouseButton.Left) return;
        e.Handled = true;
        _extend = e.Modifiers.HasFlag(KeyModifiers.Shift);
        _start = e.Location;
        CaptureMouse();
    }

    private Vector2 Delta(Point p) => _start is Point start ?
        new Vector2(p.X-start.X,p.Y-start.Y) / Side : default;

    protected override void OnMouseMove(MouseMoveEventArgs e)
    {
        if (_start == null || !_editable) return;
        _delta = Delta(e.Location);
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_start == null || e.Button != MouseButton.Left) return;
        var delta = Delta(e.Location);
        bool click = delta.LengthSquared() * Side * Side <= 9;
        var origin = GetAbsolutePosition();
        var point = new Vector2(e.Location.X - origin.X - (LocalBounds.Width - Side) / 2,
                                e.Location.Y - origin.Y - (LocalBounds.Height - Side) / 2) / Side;
        Cancel();
        if (click && _canPick) Picked?.Invoke(point, _extend);
        else if (_editable && delta != default) Moved?.Invoke(delta);
    }

    private void Cancel()
    {
        _start = null;
        _delta = default;
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    protected override void OnPointerCanceled(PointerCancelEventArgs e)
    {
        _start = null;
        _delta = default;
        InvalidateVisual();
    }
}
