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
    private static readonly GradientStop[] Studio =
    [
        new(new Color(53,70,91), 0), new(new Color(31,43,61), .58f), new(new Color(14,21,32), 1)
    ];
    private static readonly Color[] Palette = [new(96, 219, 207), new(248, 182, 98), new(155, 172, 255)];
    private readonly List<(Geoset Mesh, Vector3[] Points, Point[] Screen, ReadOnlyMemory<ushort> Indices)> _meshes = [];
    public event Action<Geoset?>? Picked;
    internal bool AssetPreview { get; init; }
    private Geoset? _selection;
    public void Highlight(Geoset? mesh)
    {
        EndRigTool();
        FinishTransform(false);
        if (!ReferenceEquals(_selection, mesh)) _frameDirty = true;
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
        EndRigTool();
        FinishTransform(false);
        _meshes.Clear();
        _extent = 1;
        if (reset || meshes.Length == 0)
        {
            _projection = [];
            _animatedUv = [];
            _footprint = [];
            _shadow = [];
            _blur = [];
            _bitmap = null;
            _rgba = [];
            _depth = [];
            _mask = [];
        }
        _edits = edits;
        (_x, _y, _z, _radius, _baseZ) = (0, 0, 0, 1, 0);
        _frameDirty = true;
        if (reset) ResetCamera();
        else InvalidateVisual();
        if (meshes.Length == 0) { BindParticles(_fxAssets,_fxImages); return; }
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var mesh in edits?.Original ?? document)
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
        _baseZ = min.Z;
        (_x, _y, _z, _radius, _edits) = (x, y, z, radius, edits);
        BindParticles(_fxAssets,_fxImages);
        foreach (var mesh in meshes)
            _meshes.Add((mesh, new Vector3[mesh.Positions.Length], new Point[mesh.Positions.Length], mesh.Indices));
        ApplyPose();
    }

    public void ResetCamera()
    {
        _camera.Reset();
        FreeView();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => ResolveSize(new Size(560, 400), availableSize);

    private static void ProjectVertices(Vector3[] points, Point[] screen, Matrix4x4 rotation,
        ViewProjection lens, float scale, float cx, float cy)
    {
        for (int i = 0; i < points.Length; i++)
        {
            var v = lens.Project(Vector3.Transform(points[i], rotation));
            screen[i] = new(cx + v.X * scale, cy - v.Z * scale);
        }
    }

    private (Matrix4x4 Rotation,float Scale,float X,float Y) CameraFrame(Rectangle rect)
    {
        float halfWidth=rect.Width/2,halfHeight=rect.Height/2;
        var rotation=Matrix4x4.CreateRotationZ(_camera.Yaw)*Matrix4x4.CreateRotationX(-_camera.Pitch);
        return (rotation,Math.Min(halfWidth,halfHeight)*.93f*_camera.Zoom,
            halfWidth+_camera.Offset.X,halfHeight+_camera.Offset.Y);
    }

    protected override void DrawContent(Graphics g)
    {
        var rect = LocalBounds;
        if (rect.Width <= 0 || rect.Height <= 0) return;
        g.Save();
        g.ClipRect(rect);
        g.FillRadialGradient(rect, default, Studio,
            new Point(rect.Width*.48f, rect.Height*.38f), Math.Max(rect.Width,rect.Height)*.72f);
        var (rotation,scale,cx,cy)=CameraFrame(rect);
        var lens = Lens;
        Point Project(Vector3 p)
        {
            var v = lens.Project(Vector3.Transform(p, rotation));
            return new(cx + v.X * scale, cy - v.Z * scale);
        }
        DrawGrid(g, rotation, scale, cx, cy);
        if (Mode != Shading.Wire) PaintTextures(g, rect, rotation, scale, cx, cy);
        int group = 0;
        foreach (var (mesh, points, screen, indices) in _meshes)
        {
            bool selected = ReferenceEquals(mesh, _selection);
            Color color = _selection == null ? Palette[group++ % Palette.Length] :
                selected ? new Color(255, 194, 75) : new Color(100, 127, 156);
            if (Mode != Shading.Wire && !(selected && (VertexMode || _paint != null)) && _drawn.Contains(mesh)) continue;
            if (selected && (VertexMode || _paint != null)) color = new Color(75, 186, 206);
            float width = selected && !VertexMode ? 2 : 1;
            ProjectVertices(points, screen, rotation, lens, scale, cx, cy);
            g.DrawWireframe(screen,indices.Span,color,width);
        }
        DrawDiagnostics(g, Project);
        DrawBones(g, Project);
        if (VertexMode && _selection != null && _paint == null)
            foreach (var m in _meshes)
                if (ReferenceEquals(m.Mesh, _selection)) DrawVertices(g, m.Screen);
        DrawEmpty(g);
        if (RigTool) DrawRigTool(g);
        else Gizmo(g, default);
        Compass(g, default);
        if (AssetPreview)
        {
            g.FillRectangle(new Rectangle(0,0,200,27),new Color(255,183,70));
            g.DrawText("PREVIEW  ·  READ ONLY",new Rectangle(0,0,200,27),new Color(34,26,13),EffectiveFont,
                ZeppelinForms.Forms.Enums.HorizontalContentAlignment.Center,ZeppelinForms.Forms.Enums.VerticalContentAlignment.Center);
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
        var ray = Lens.Ray(new Vector2((location.X-origin.X-x-_camera.Offset.X)/scale,
            (y+_camera.Offset.Y-location.Y+origin.Y)/scale));
        var start = Vector3.Transform(ray.Start,inverse);
        var direction = Vector3.TransformNormal(ray.Direction,inverse);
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
        _cursor = At(e.Location);
        _hitMenu = null;
        _cancelClick = e.Button == MouseButton.Right && Transforming;
        if (Transforming)
        {
            e.Handled = true;
            if (e.Button == MouseButton.Right) FinishTransform(false);
            else if (e.Button == MouseButton.Left && !_fromHandle) FinishTransform(true);
            return;
        }
        if (_drag.HasValue) return;
        if (e.Button == MouseButton.Left)
        {
            Focus();
            int view = Compass(null, _cursor);
            if (view != 0) { e.Handled = true; AlignView(view); return; }
        }
        if (RigDown(e.Button, e.Modifiers.HasFlag(KeyModifiers.Shift))) { e.Handled = true; return; }
        if (e.Button == MouseButton.Right && AddMenu != null)
        {
            _hitMenu = null;
            if (Pick(e.Location) is { } hit)
            {
                Focus();
                if (!ReferenceEquals(hit,_selection)) Picked?.Invoke(hit);
                _hitMenu = ObjectMenu?.Invoke();
            }
        }
        if (e.Button == MouseButton.Left && Tool == PointerTool.Select)
        {
            e.Handled = true;
            if (!e.Modifiers.HasFlag(KeyModifiers.Shift) && PickJoint(_cursor)) return;
            int axis = e.Modifiers.HasFlag(KeyModifiers.Shift) ? -1 : Gizmo(null, _cursor);
            if (axis >= 0) StartTransform(_operation, axis, true);
            else if (VertexMode && _selection != null) StartBox(e);
            else Picked?.Invoke(Pick(e.Location));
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
        _cursor = At(e.Location);
        if (RigTool) { ExtendStroke(); InvalidateVisual(); }
        if (Transforming) { SlidePointer(); UpdateTransform(); return; }
        if (!_drag.HasValue) return;
        if (_anchor != null) { _last = Local(e.Location); InvalidateVisual(); return; }
        Vector2 delta = new(e.Location.X - _last.X, e.Location.Y - _last.Y);
        if (_pan) _camera.Pan(delta);
        else { _camera.Orbit(delta); FreeView(); }
        _last = e.Location;
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_brushLast != null && e.Button == MouseButton.Left)
        {
            _cursor = At(e.Location);
            EndStroke();
            return;
        }
        if (_fromHandle && e.Button == MouseButton.Left)
        {
            _cursor = At(e.Location);
            UpdateTransform();
            FinishTransform(_valid);
            return;
        }
        if (_drag != e.Button) return;
        _drag = null;
        FinishBox(e.Location);
        ReleaseMouseCapture();
    }

    protected override void OnPointerCanceled(PointerCancelEventArgs e)
    {
        // Browser blur and lost capture cancel just the in-flight gesture.
        // Leave the selected brush and bone ready for the next stroke.
        _brushLast = null;
        _stroke.Clear();
        _hitMenu = null;
        _cancelClick = true;
        FinishTransform(false);
        _drag = null;
        _anchor = null;
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (_brushLast != null) { e.Handled = true; return; }
        if (_paint != null)
        {
            _brushRadius = Math.Clamp(_brushRadius + 4*Math.Sign(e.Delta),4,160);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (Transforming) { e.Handled = true; return; }
        var origin = GetAbsolutePosition();
        Point local = new(e.Location.X - origin.X, e.Location.Y - origin.Y);
        if (e.Delta != 0)
            _camera.ZoomAt(new(local.X - LocalBounds.Width / 2f, local.Y - LocalBounds.Height / 2f), e.Delta/120f);
        if (e.HorizontalDelta != 0) _camera.Pan(new(-(float)e.HorizontalDelta,0));
        InvalidateVisual();
        e.Handled = true;
    }
}
