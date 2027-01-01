using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed partial class UVCanvas : InteractiveControl
{
    private Geoset? _mesh;
    private HashSet<int>? _selected;
    private HashSet<int>? _dragRows;
    private int _lastCorner = -1, _corner = -1;
    internal bool CornerMode { get; set; }
    internal event Action<int[]>? CornersPicked;
    private HashSet<MeshEdge>? _edges;
    private TextureSurface? _surface;
    internal TextureSurface SurfaceFor(PreviewTexture texture)
    {
        if (_surface?.Source!=texture) _surface=new(texture);
        return _surface;
    }
    private readonly TextureCamera _camera = new(1,1,9,uv:true);
    private Point? _pan;
    private Point[] _points = [];
    private Point[] _texcoords = [];
    internal bool Coverage { get; set; }
    internal void Fit()
    {
        if (_start != null || _pan != null) Cancel();
        _camera.Fit();
        InvalidateVisual();
    }
    private ushort[] _selectedIndices = [];
    private Point? _start;
    private Vector2 _delta;
    private bool _editable, _canPick, _extend;
    public event Action<Vector2,bool>? Picked;
    public event Action<Vector2>? Moved;

    public void Bind(Geoset? mesh, PreviewTexture? texture, HashSet<int>? selected, bool editable, bool canPick,
        HashSet<int> faces, HashSet<MeshEdge> edges)
    {
        if (_start != null || _pan != null) Cancel();
        if (!ReferenceEquals(_mesh,mesh)) _lastCorner = -1;
        if (!ShowStretch || !ReferenceEquals(_mesh,mesh) || _surface?.Source != texture) _bands = null;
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
    private float Side => _camera.Frame(LocalBounds).Zoom;

    protected override void DrawContent(Graphics g)
    {
        var bounds = LocalBounds;
        if (_mesh is not { } mesh || mesh.UV.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return;
        var camera = _camera.Frame(bounds);
        float side = camera.Zoom;
        var origin = camera.ToScreen(default,bounds);
        float x = origin.X, y = origin.Y;
        var tile = new Rectangle(x,y,side,side);
        if (_points.Length < mesh.UV.Length) _points = new Point[mesh.UV.Length];
        var points = _points.AsSpan(0,mesh.UV.Length);
        bool covered = Coverage && _surface != null;
        if (covered && _texcoords.Length < points.Length) _texcoords = new Point[points.Length];
        var selected = _dragRows ?? _selected;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 uv = mesh.UV.Span[i] + (selected == null || selected.Contains(i) ? _delta : default);
            var coordinate = new Point(Math.Clamp(uv.X,-4,5), Math.Clamp(uv.Y,-4,5));
            points[i] = camera.ToScreen(coordinate,bounds);
            if (covered) _texcoords[i] = coordinate;
        }

        g.Save();
        g.ClipRect(bounds);
        g.FillRectangle(tile,new Color(44,52,63));
        if (_surface != null)
        {
            if (covered)
            {
                // Coverage is the intersection of UV triangles with the base tile.
                // Keep overlays at screen scale and reuse the MDX index buffer.
                g.Save();
                g.ClipRect(tile);
                g.DrawTexturedTriangles16(points,_texcoords.AsSpan(0,points.Length),
                    _selectedIndices.Length > 0 ? _selectedIndices : mesh.Indices.Span,_surface.Image);
                g.Restore();
            }
            else g.DrawImage(tile,_surface.Image);
        }
        for (int i = 0; i <= 8; i++)
        {
            float t = i * side / 8;
            var grid = new Color(80, 174, 193, 214);
            g.DrawLine(new Point(x+t,y), new Point(x+t,y+side), grid, 1);
            g.DrawLine(new Point(x,y+t), new Point(x+side,y+t), grid, 1);
        }
        if (ShowStretch && _delta == default) DrawStretch(g,points,mesh);
        g.DrawWireframe(points,mesh.Indices.Span,new Color(228,237,247),1);
        if (_edges != null) WireView.DrawEdges(g, points, _edges, 2);
        if (_selectedIndices.Length > 0)
            g.DrawWireframe(points, _selectedIndices, new Color(255,182,68), 2);
        Span<Rectangle> markers = stackalloc Rectangle[128];
        int count=0;
        if (CornerMode)
        {
            var cyan = new Color(90,220,246);
            for (int i=0;i<points.Length;i++)
            {
                markers[count++]=new Rectangle(points[i].X-3,points[i].Y-3,6,6);
                if (count != markers.Length) continue;
                g.FillRectangles(markers,cyan);
                count=0;
            }
            if (count>0) g.FillRectangles(markers[..count],cyan);
            count=0;
            if (selected == null) { g.Restore(); return; }
        }
        var tint=new Color(255,182,68);
        for (int i=0;i<points.Length;i++)
        {
            if (selected!=null && !selected.Contains(i)) continue;
            markers[count++]=new Rectangle(points[i].X-2,points[i].Y-2,4,4);
            if (count!=markers.Length) continue;
            g.FillRectangles(markers,tint);
            count=0;
        }
        if (count>0) g.FillRectangles(markers[..count],tint);
        g.Restore();
    }

    private Point Local(Point p)
    {
        var origin = GetAbsolutePosition();
        return new(p.X-origin.X,p.Y-origin.Y);
    }

    private Vector2 UVAt(Point location)
    {
        var uv = _camera.Frame(LocalBounds).ToWorld(Local(location),LocalBounds);
        return new(uv.X,uv.Y);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (_mesh == null) return;
        e.Handled = true;
        if (_start != null || _pan != null) return;
        _camera.Wheel(LocalBounds,Local(e.Location),e.Delta,e.HorizontalDelta);
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (_start != null || _pan != null)
        {
            if (e.Button == MouseButton.Right) Cancel();
            return;
        }
        if (_mesh != null && e.Button == MouseButton.Middle)
        {
            _pan = e.Location;
            e.Handled = true;
            CaptureMouse();
            return;
        }
        if (!_canPick && !_editable) return;
        if (e.Button != MouseButton.Left) return;
        e.Handled = true;
        _extend = e.Modifiers.HasFlag(KeyModifiers.Shift);
        if (CornerMode && _mesh is { } mesh)
        {
            _corner = UVInspection.PickCorner(mesh,UVAt(e.Location),7/Side,_lastCorner);
            if (_corner < 0) return;
            // Clicking cycles stacked rows. Dragging a previously picked corner keeps its selection.
            bool keep = _lastCorner >= 0 && _selected?.Contains(_lastCorner) == true &&
                mesh.UV.Span[_lastCorner] == mesh.UV.Span[_corner];
            _dragRows = keep || _selected?.Contains(_corner) == true ? _selected :
                _extend && _selected != null ? new HashSet<int>(_selected) { _corner } : [_corner];
        }
        _start = e.Location;
        CaptureMouse();
    }

    private Vector2 Delta(Point p) => _start is Point start ?
        new Vector2(p.X-start.X,p.Y-start.Y) / Side : default;

    protected override void OnMouseMove(MouseMoveEventArgs e)
    {
        if (_pan is Point last)
        {
            _camera.Pan(LocalBounds,e.Location.X-last.X,e.Location.Y-last.Y);
            _pan = e.Location;
            InvalidateVisual();
            return;
        }
        if (_start == null || (!_editable && _dragRows == null)) return;
        _delta = Delta(e.Location);
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_pan != null && e.Button == MouseButton.Middle) { Cancel(); return; }
        if (_start == null || e.Button != MouseButton.Left) return;
        if (LocalBounds.Width <= 0 || LocalBounds.Height <= 0) { Cancel(); return; }
        var delta = Delta(e.Location);
        bool click = delta.LengthSquared() * Side * Side <= 9;
        if (_dragRows is { } rows)
        {
            if (click)
            {
                _lastCorner = _corner;
                rows = _extend && _selected != null ? [.._selected] : [];
                if (!rows.Add(_corner)) rows.Remove(_corner);
            }
            Cancel();
            CornersPicked?.Invoke(rows.ToArray());
            if (!click && delta != default) Moved?.Invoke(delta);
            return;
        }
        var point = UVAt(e.Location);
        Cancel();
        if (click && _canPick) Picked?.Invoke(point, _extend);
        else if (_editable && delta != default) Moved?.Invoke(delta);
    }

    private void Cancel()
    {
        _start = _pan = null;
        _dragRows = null;
        _delta = default;
        ReleaseMouseCapture();
        InvalidateVisual();
    }

    protected override void OnPointerCanceled(PointerCancelEventArgs e)
    {
        _start = _pan = null;
        _dragRows = null;
        _delta = default;
        InvalidateVisual();
    }
}
