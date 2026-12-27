using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView : InteractiveControl
{
    private static readonly Color[] Palette = [new(96, 219, 207), new(248, 182, 98), new(155, 172, 255)];
    private readonly List<(Geoset Mesh, Vector3[] Points, Point[] Screen, ReadOnlyMemory<ushort> Indices)> _meshes = [];
    public event Action<Geoset?>? Picked;
    private Geoset? _selection;
    public void Highlight(Geoset? mesh)
    {
        _selection = mesh;
        InvalidateVisual();
    }

    private Point _last;
    private MouseButton? _drag;
    private bool _pan;
    public enum PointerTool { Select, Orbit, Pan }
    public PointerTool Tool { get; private set; }

    public void CycleTool() => Tool = Tool switch
    {
        PointerTool.Select => PointerTool.Orbit,
        PointerTool.Orbit => PointerTool.Pan,
        _ => PointerTool.Select
    };

    public void Zoom(int steps)
    {
        _camera.ZoomAt(Vector2.Zero, steps);
        InvalidateVisual();
    }

    private readonly OrbitCamera _camera = new();

    public void SetMeshes(Geoset[] meshes, IReadOnlyList<Geoset> document, bool reset, ModelDocument? edits = null)
    {
        _meshes.Clear();
        _surface = null;
        if (reset) ResetCamera();
        else InvalidateVisual();
        if (meshes.Length == 0) return;
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var mesh in document.Where(m => m.Indices.Length > 0))
            foreach (var vertex in mesh.Positions.Span)
            {
                min = Vector3.Min(min, vertex);
                max = Vector3.Max(max, vertex);
            }

        // Double precision keeps even opposite float extremes within range.
        double x = ((double)min.X + max.X) / 2;
        double y = ((double)min.Y + max.Y) / 2;
        double z = ((double)min.Z + max.Z) / 2;
        double radius = Math.Sqrt(Math.Pow(max.X - x, 2) + Math.Pow(max.Y - y, 2) + Math.Pow(max.Z - z, 2));
        if (radius == 0) radius = 1;
        foreach (var mesh in meshes)
        {
            var points = mesh.Positions.ToArray();
            var offset = edits?.Offset(mesh) ?? Vector3.Zero;
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i] + offset;
                points[i] = new((float)((p.X - x) / radius), (float)((p.Y - y) / radius), (float)((p.Z - z) / radius));
            }
            _meshes.Add((mesh, points, new Point[points.Length], mesh.Indices));
        }
    }

    public void ResetCamera()
    {
        _camera.Reset();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => ResolveSize(new Size(560, 400), availableSize);

    protected override void DrawContent(Graphics g)
    {
        var rect = LocalBounds;
        if (rect.Width <= 0 || rect.Height <= 0) return;
        g.Save();
        g.ClipRect(rect);
        g.FillRectangle(rect, new Color(23, 27, 34));
        float cx = rect.Width / 2f, cy = rect.Height / 2f;
        float scale = Math.Min(cx, cy) * 0.93f * _camera.Zoom;
        cx += _camera.Offset.X;
        cy += _camera.Offset.Y;
        var rotation = Matrix4x4.CreateRotationZ(_camera.Yaw) * Matrix4x4.CreateRotationX(-_camera.Pitch);
        Point Project(Vector3 p)
        {
            var v = Vector3.Transform(p, rotation);
            return new(cx + v.X * scale, cy - v.Z * scale);
        }
        var grid = new Color(40, 46, 56);
        for (int i = -10; i <= 10; i++)
        {
            float t = i / 10f;
            g.DrawLine(Project(new(t, -1, 0)), Project(new(t, 1, 0)), grid, 1);
            g.DrawLine(Project(new(-1, t, 0)), Project(new(1, t, 0)), grid, 1);
        }
        if (Mode != Shading.Wire) PaintTextures(g, rect, rotation, scale, cx, cy);
        int group = 0;
        foreach (var (mesh, points, screen, indices) in _meshes)
        {
            bool selected = ReferenceEquals(mesh, _selection);
            Color color = _selection == null ? Palette[group++ % Palette.Length] :
                selected ? new Color(255, 194, 75) : new Color(100, 127, 156);
            if (Mode != Shading.Wire && !selected && _drawn.Contains(mesh)) continue;
            float width = selected ? 2 : 1;
            for (int i = 0; i < points.Length; i++) screen[i] = Project(points[i]);
            var faces = indices.Span;
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = screen[faces[i]];
                var b = screen[faces[i + 1]];
                var c = screen[faces[i + 2]];
                g.DrawLine(a, b, color, width);
                g.DrawLine(b, c, color, width);
                g.DrawLine(c, a, color, width);
            }
        }
        g.Restore();
    }

    private Geoset? Pick(Point location)
    {
        var origin = GetAbsolutePosition();
        float x = LocalBounds.Width / 2f, y = LocalBounds.Height / 2f;
        float scale = Math.Min(x, y) * 0.93f * _camera.Zoom;
        if (scale <= 0) return null;
        var inverse = Matrix4x4.CreateRotationX(_camera.Pitch) * Matrix4x4.CreateRotationZ(-_camera.Yaw);
        var start = Vector3.Transform(new Vector3(
            (location.X - origin.X - x - _camera.Offset.X) / scale, -2,
            (y + _camera.Offset.Y - location.Y + origin.Y) / scale), inverse);
        var direction = Vector3.TransformNormal(Vector3.UnitY, inverse);
        Geoset? hit = null;
        float best = float.PositiveInfinity;
        foreach (var (mesh, points, _, indices) in _meshes)
        {
            float depth = MeshPicker.Nearest(points, indices.Span, start, direction);
            if (depth >= best) continue;
            hit = mesh;
            best = depth;
        }
        return hit;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (_drag.HasValue) return;
        if (e.Button == MouseButton.Left && Tool == PointerTool.Select)
        {
            e.Handled = true;
            Picked?.Invoke(Pick(e.Location));
            return;
        }
        if (e.Button is not (MouseButton.Middle or MouseButton.Left)) return;
        _pan = e.Button == MouseButton.Left ? Tool == PointerTool.Pan : (e.Modifiers & KeyModifiers.Shift) != 0;
        _last = e.Location;
        _drag = e.Button;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseMoveEventArgs e)
    {
        if (!_drag.HasValue) return;
        Vector2 delta = new(e.Location.X - _last.X, e.Location.Y - _last.Y);
        if (_pan) _camera.Pan(delta);
        else _camera.Orbit(delta);
        _last = e.Location;
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_drag != e.Button) return;
        _drag = null;
        ReleaseMouseCapture();
    }

    protected override void OnPointerCanceled(PointerCancelEventArgs e) => _drag = null;

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var origin = GetAbsolutePosition();
        Point local = new(e.Location.X - origin.X, e.Location.Y - origin.Y);
        _camera.ZoomAt(new(local.X - LocalBounds.Width / 2f, local.Y - LocalBounds.Height / 2f), Math.Sign(e.Delta));
        InvalidateVisual();
        e.Handled = true;
    }
}
