using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Input.Mouse;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private RigNode? _place;
    private Action<Vector3>? _placed;
    private int? _paint;
    private Action<IReadOnlyDictionary<int,float>,bool>? _painted;
    private readonly Dictionary<int,float> _stroke = [];
    internal bool SmoothBrush { get; set; }
    private bool _smoothing;
    internal bool SoftBrush { get; set; }
    internal bool MaskBrush { get; set; }
    private bool BrushIncludes(int row) => !MaskBrush || VertexMode && Vertices.Contains(row);
    internal bool VisibleBrush { get; set; }
    private Vector2? _brushLast;
    private int _brushRadius = 32;
    internal bool RigTool => _place != null || _paint != null;
    internal event Action? RigToolEnded;

    internal void EndRigTool()
    {
        if (!RigTool) return;
        _placed = null;
        _place = null;
        _painted = null;
        if (_paint != null) _frameDirty = true;
        _paint = null;
        _stroke.Clear();
        if (_brushLast != null)
        {
            _brushLast = null;
            ReleaseMouseCapture();
        }
        RigToolEnded?.Invoke();
        InvalidateVisual();
    }

    private void PrepareRigTool()
    {
        EndRigTool();
        FinishTransform(false);
        JumpTo(-1);
        Focus();
        InvalidateVisual();
    }

    internal void PlaceJoint(RigNode parent, Action<Vector3> commit)
    {
        PrepareRigTool();
        _place = parent;
        _placed = commit;
    }

    internal void PaintWeights(int bone, Action<IReadOnlyDictionary<int,float>,bool> commit)
    {
        PrepareRigTool();
        _frameDirty = true;
        _paint = bone;
        _painted = commit;
    }

    private Vector3 CameraPoint(Vector3 pivot) => Vector3.Transform(NormalizePosition(pivot),CameraRotation);

    private Vector2 PivotPixel(Vector3 pivot)
    {
        var p = Lens.Project(CameraPoint(pivot));
        return ScreenOrigin + new Vector2(p.X,-p.Z)*Pixels;
    }

    private bool RigDown(MouseButton button, bool shift)
    {
        if (!RigTool) return false;
        if (button == MouseButton.Right)
        {
            _cancelClick = true;
            EndRigTool();
            return true;
        }
        if (_brushLast != null) return true;
        if (button != MouseButton.Left) return false;
        if (_place != null && Pixels > 0)
        {
            // Retain the pivot's camera-space depth.
            Vector2 d = _cursor - PivotPixel(_place.Pivot);
            if (d.LengthSquared() >= 4)
            {
                var delta = new Vector3(d.X,0,-d.Y) * (float)(_radius*Lens.W(CameraPoint(_place.Pivot).Y)/Pixels);
                var pivot = _place.Pivot + Vector3.TransformNormal(delta,Matrix4x4.Transpose(CameraRotation));
                if (float.IsFinite(pivot.LengthSquared())) _placed?.Invoke(pivot);
            }
        }
        else if (_paint != null)
        {
            _smoothing = (SmoothBrush || shift) && _selection?.HasSkin == true;
            _brushLast = _cursor;
            CaptureMouse();
            ExtendStroke();
        }
        return true;
    }

    // Sample the nearest covered pixels around a projected vertex, including silhouettes.
    private bool BrushVisible(Point point, Vector3 position)
    {
        if (!VisibleBrush) return true;
        if (_bitmap == null || _frameDirty || Mode == Shading.Wire || _drawn.Count == 0) return false;
        int w = _bitmap.Width, h = _bitmap.Height;
        int x = (int)(point.X*w/_frame.Width), y = (int)(point.Y*h/_frame.Height);
        float z = Lens.Project(Vector3.Transform(position,_frame.Rotation)).Y;
        float tolerance = 2*_frame.Width/(w*_frame.Scale);
        for (int j = Math.Max(0,y-1); j <= Math.Min(h-1,y+1); j++)
            for (int i = Math.Max(0,x-1); i <= Math.Min(w-1,x+1); i++)
            {
                float depth = _depth[j*w+i];
                if (float.IsFinite(depth) && MathF.Abs(z-depth) <= tolerance) return true;
            }
        return false;
    }

    private void ExtendStroke()
    {
        if (_brushLast is not Vector2 a) return;
        Vector2 segment = _cursor-a;
        float length = segment.LengthSquared();
        var mesh = _meshes.Find(m => ReferenceEquals(m.Mesh,_selection));
        if (mesh.Mesh == null) return;
        // Test the swept disk, including all coincident UV seam vertices.
        for (int i = 0; i < mesh.Screen.Length; i++)
        {
            if (!BrushIncludes(i)) continue;
            var p = mesh.Screen[i];
            var v = new Vector2(p.X,p.Y)-a;
            float t = length == 0 ? 0 : Math.Clamp(Vector2.Dot(v,segment)/length,0,1);
            float d2 = (v-segment*t).LengthSquared();
            if (d2 > _brushRadius*_brushRadius || !BrushVisible(p,mesh.Points[i])) continue;
            float amount = 1;
            if (SoftBrush && mesh.Mesh.HasSkin)
            {
                float f = 1-MathF.Sqrt(d2)/_brushRadius;
                amount = f*f*(3-2*f);
            }
            if (amount > _stroke.GetValueOrDefault(i)) _stroke[i] = amount;
        }
        _brushLast = _cursor;
        InvalidateVisual();
    }

    private void EndStroke()
    {
        ExtendStroke();
        _brushLast = null;
        var picked = new Dictionary<int,float>(_stroke);
        _stroke.Clear();
        ReleaseMouseCapture();
        InvalidateVisual();
        if (picked.Count > 0) _painted?.Invoke(picked, _smoothing);
    }

    private void DrawRigTool(Graphics g)
    {
        var mint = new Color(84,242,196);
        if (_place != null)
        {
            var start = PivotPixel(_place.Pivot);
            g.DrawLine(new Point(start.X,start.Y),new Point(_cursor.X,_cursor.Y),mint,2);
            g.DrawEllipse(new Rectangle(_cursor.X-5,_cursor.Y-5,10,10),mint,2);
        }
        if (_paint is not int bone) return;
        var mesh = _meshes.Find(m => ReferenceEquals(m.Mesh,_selection));
        if (mesh.Mesh == null) return;
        for (int i = 0; i < mesh.Screen.Length; i++)
        {
            if (!BrushIncludes(i)) continue;
            var p = mesh.Screen[i];
            if (!BrushVisible(p,mesh.Points[i])) continue;
            float w = mesh.Mesh.Weight(i,bone);
            Color tint = _stroke.TryGetValue(i,out float strength) ? new Color(84,(byte)(120+122*strength),196) : w <= 0 ? new Color(74,114,170) :
                new Color((byte)(55+200*w),(byte)(180-34*w),(byte)(255-222*w));
            g.FillRectangle(new Rectangle(p.X-3,p.Y-3,6,6),tint);
        }
        float r = _brushRadius;
        var ring = new Rectangle(_cursor.X-r,_cursor.Y-r,2*r,2*r);
        g.DrawEllipse(ring,new Color(12,21,34),3);
        bool smooth = _brushLast != null ? _smoothing : SmoothBrush && mesh.Mesh.HasSkin;
        g.DrawEllipse(ring, smooth ? new Color(255,195,82) : mint, 1.5f);
    }
}
