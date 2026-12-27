using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed class WireView : InteractiveControl
{
    private static readonly Color[] Palette = [new(96, 219, 207), new(248, 182, 98), new(155, 172, 255)];
    private readonly List<(Vector3[] Points, Point[] Screen, ReadOnlyMemory<ushort> Indices)> _meshes = [];
    private Point _last;
    private MouseButton? _drag;
    private bool _pan;
    private readonly OrbitCamera _camera = new();

    public void SetMeshes(Geoset[] meshes, IReadOnlyList<Geoset> document, bool reset)
    {
        _meshes.Clear();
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
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                points[i] = new((float)((p.X - x) / radius), (float)((p.Y - y) / radius), (float)((p.Z - z) / radius));
            }
            _meshes.Add((points, new Point[points.Length], mesh.Indices));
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
        g.FillRectangle(rect, new Color(20, 27, 40));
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
        var grid = new Color(43, 55, 72);
        for (int i = -10; i <= 10; i++)
        {
            float t = i / 10f;
            g.DrawLine(Project(new(t, -1, 0)), Project(new(t, 1, 0)), grid, 1);
            g.DrawLine(Project(new(-1, t, 0)), Project(new(1, t, 0)), grid, 1);
        }
        int group = 0;
        foreach (var (points, screen, indices) in _meshes)
        {
            var color = Palette[group++ % Palette.Length];
            for (int i = 0; i < points.Length; i++) screen[i] = Project(points[i]);
            var faces = indices.Span;
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = screen[faces[i]];
                var b = screen[faces[i + 1]];
                var c = screen[faces[i + 2]];
                g.DrawLine(a, b, color, 1);
                g.DrawLine(b, c, color, 1);
                g.DrawLine(c, a, color, 1);
            }
        }
        g.Restore();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (_drag.HasValue || e.Button is not (MouseButton.Middle or MouseButton.Left)) return;
        _pan = (e.Modifiers & KeyModifiers.Shift) != 0;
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
