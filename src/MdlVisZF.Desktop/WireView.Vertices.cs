using System.Numerics;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    public HashSet<int> Vertices { get; } = [];
    public bool VertexMode { get; private set; }
    public event Action? SelectionUpdated;
    public void RefreshVertices() => InvalidateVisual();
    private Point? _anchor;
    private bool _extend;

    public void SetVertexMode(bool enabled)
    {
        EndRigTool();
        if (VertexMode != enabled) _frameDirty = true;
        VertexMode = enabled;
        if (!enabled) MaskBrush = false;
        ClearElements();
        Mode3D = Element.Vertex;
        if (enabled)
        {
            Pause();
            Seek(-1);
        }
        InvalidateVisual();
    }

    private Point Local(Point p)
    {
        var origin = GetAbsolutePosition();
        return new(p.X - origin.X, p.Y - origin.Y);
    }

    private void StartBox(MouseButtonEventArgs e)
    {
        Focus();
        Pause();
        _anchor = _last = Local(e.Location);
        _extend = (e.Modifiers & KeyModifiers.Shift) != 0;
        _drag = e.Button;
        CaptureMouse();
    }

    private void FinishBox(Point location)
    {
        if (_anchor is not Point a) return;
        _anchor = null;
        var b = Local(location);
        var (mesh, points, screen, _) = _meshes.Find(m => ReferenceEquals(m.Mesh, _selection));
        if (mesh == null) return;
        // Undo and mesh edits replace the screen buffer. Input can arrive before the next paint.
        var origin = ScreenOrigin;
        var rotation = CameraRotation;
        ProjectVertices(points, screen, rotation, Lens, Pixels, origin.X, origin.Y);
        if (!_extend) ClearElements();
        bool box = Math.Abs(a.X-b.X) > 3 || Math.Abs(a.Y-b.Y) > 3;
        if (Mode3D != Element.Vertex)
        {
            PickElements(mesh, points, screen, a, b, box);
            InvalidateVisual();
            SelectionUpdated?.Invoke();
            return;
        }
        float best = 81, depth = float.PositiveInfinity;
        int hit = -1;
        for (int i = 0; i < screen.Length; i++)
        {
            var p = screen[i];
            if (box)
            {
                if (p.X >= Math.Min(a.X,b.X) && p.X <= Math.Max(a.X,b.X) &&
                    p.Y >= Math.Min(a.Y,b.Y) && p.Y <= Math.Max(a.Y,b.Y)) Vertices.Add(i);
                continue;
            }
            float distance = (p.X-b.X)*(p.X-b.X) + (p.Y-b.Y)*(p.Y-b.Y);
            if (distance > best) continue;
            float y = Vector3.Transform(points[i], rotation).Y;
            if (distance == best && y >= depth) continue;
            (hit, best, depth) = (i, distance, y);
        }
        if (hit >= 0)
        {
            // Flat normals and UV seams often split one corner into several MDX rows.
            var source = mesh.Positions.Span;
            bool remove = _extend && Vertices.Contains(hit);
            for (int i = 0; i < source.Length; i++)
                if (source[i] == source[hit])
                {
                    if (remove) Vertices.Remove(i);
                    else Vertices.Add(i);
                }
        }
        InvalidateVisual();
        SelectionUpdated?.Invoke();
    }

    private void DrawVertices(Graphics g, Point[] screen)
    {
        if (Mode3D != Element.Vertex) DrawElements(g, screen);
        else
        {
            Span<Rectangle> markers = stackalloc Rectangle[128];
            // Selected seams are drawn last, even if an unselected duplicate follows.
            for (int layer = 0; layer < 4; layer++)
            {
                bool active = layer >= 2, border = layer % 2 == 0;
                if (active && Vertices.Count == 0) break;
                Color color = border ? new(15,23,32) : active ? new(255,186,55) : new(187,237,241);
                float r = (active ? 4 : 2.5f) + (border ? .5f : -.5f);
                int count = 0;
                for (int i = 0; i < screen.Length; i++)
                {
                    var p = screen[i];
                    if (p.X < -5 || p.Y < -5 || p.X > LocalBounds.Width + 5 || p.Y > LocalBounds.Height + 5 ||
                        Vertices.Contains(i) != active) continue;
                    markers[count++] = new Rectangle(p.X-r,p.Y-r,2*r,2*r);
                    if (count == markers.Length)
                    {
                        g.FillRectangles(markers,color);
                        count = 0;
                    }
                }
                if (count > 0) g.FillRectangles(markers[..count],color);
            }
        }
        if (_anchor is Point a)
        {
            var box = new Rectangle(Math.Min(a.X,_last.X), Math.Min(a.Y,_last.Y),
                Math.Abs(a.X-_last.X), Math.Abs(a.Y-_last.Y));
            g.FillRectangle(box, new Color(32, 104, 221, 204));
            g.DrawRectangle(box, new Color(104, 221, 204), 1);
        }
    }
}
