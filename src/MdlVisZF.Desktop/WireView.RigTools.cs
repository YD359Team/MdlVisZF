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
    private Action<int[]>? _painted;
    private readonly HashSet<int> _stroke = [];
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

    internal void PaintWeights(int bone, Action<int[]> commit)
    {
        PrepareRigTool();
        _paint = bone;
        _painted = commit;
    }

    private Vector2 PivotPixel(Vector3 pivot) =>
        new Vector2(LocalBounds.Width,LocalBounds.Height)*.5f + _camera.Offset +
        ScreenVector(NormalizePosition(pivot))*Pixels;

    private bool RigDown(MouseButton button)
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
            // Orthographic projection: retain the pivot's camera-space depth.
            Vector2 d = _cursor - PivotPixel(_place.Pivot);
            if (d.LengthSquared() >= 4)
            {
                var delta = new Vector3(d.X,0,-d.Y) * (float)(_radius/Pixels);
                var pivot = _place.Pivot + Vector3.TransformNormal(delta,Matrix4x4.Transpose(CameraRotation));
                if (float.IsFinite(pivot.LengthSquared())) _placed?.Invoke(pivot);
            }
        }
        else if (_paint != null)
        {
            _brushLast = _cursor;
            CaptureMouse();
            ExtendStroke();
        }
        return true;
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
            var p = mesh.Screen[i];
            var v = new Vector2(p.X,p.Y)-a;
            float t = length == 0 ? 0 : Math.Clamp(Vector2.Dot(v,segment)/length,0,1);
            if ((v-segment*t).LengthSquared() <= _brushRadius*_brushRadius) _stroke.Add(i);
        }
        _brushLast = _cursor;
        InvalidateVisual();
    }

    private void EndStroke()
    {
        ExtendStroke();
        _brushLast = null;
        int[] picked = [.._stroke];
        _stroke.Clear();
        ReleaseMouseCapture();
        InvalidateVisual();
        if (picked.Length > 0) _painted?.Invoke(picked);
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
            var p = mesh.Screen[i];
            float w = mesh.Mesh.Weight(i,bone);
            Color tint = _stroke.Contains(i) ? mint : w <= 0 ? new Color(74,114,170) :
                new Color((byte)(55+200*w),(byte)(180-34*w),(byte)(255-222*w));
            g.FillRectangle(new Rectangle(p.X-3,p.Y-3,6,6),tint);
        }
        float r = _brushRadius;
        var ring = new Rectangle(_cursor.X-r,_cursor.Y-r,2*r,2*r);
        g.DrawEllipse(ring,new Color(12,21,34),3);
        g.DrawEllipse(ring,mint,1.5f);
    }
}
