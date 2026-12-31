using System.Globalization;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    public enum Operation { Move, Rotate, Scale }
    internal enum PivotKind { Selection, Mesh, Origin, Pinned }
    internal PivotKind PivotMode { get; private set; }
    internal Vector3 PinnedPoint { get; private set; }

    internal void SetPivot(PivotKind mode, Vector3 point = default)
    {
        FinishTransform(false);
        PivotMode = mode;
        PinnedPoint = point;
        InvalidateVisual();
    }

    // Only the geometry rotation and scale tools use a pivot override.
    private Vector3? ModelPivot => _operation == Operation.Move ? null : PivotMode switch
    {
        PivotKind.Mesh => GeometryTransform.Center(_selection!, null) + _edits!.Offset(_selection!),
        PivotKind.Origin => Vector3.Zero,
        PivotKind.Pinned => PinnedPoint,
        _ => null
    };

    private Operation _operation;
    internal int MirrorAxis { get; set; } = -1;
    private GeometryTransform? _edit;
    private Vector2 _cursor, _start, _center;
    private int _axis = -1;
    private string _number = "";
    private bool _fromHandle, _valid;
    public event Action<string>? TransformStatus;
    public event Action<GeometryTransform>? Transformed;
    public event Action<Operation>? OperationChanged;

    private Matrix4x4 CameraRotation =>
        Matrix4x4.CreateRotationZ(_camera.Yaw) * Matrix4x4.CreateRotationX(-_camera.Pitch);
    private float Pixels => Math.Min(LocalBounds.Width, LocalBounds.Height) * .465f * _camera.Zoom;
    private static Vector3 Axis(int index) => index switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };
    private float _pivotW;
    private Vector2 ScreenOrigin => new Vector2(LocalBounds.Width, LocalBounds.Height)*.5f + _camera.Offset;
    private void SetTransformCenter(Vector3 world)
    {
        _center = PivotPixel(world);
        _pivotW = Lens.W(CameraPoint(world).Y);
    }

    private Vector2 ScreenVector(Vector3 v, Vector2 center)
    {
        var p = Vector3.TransformNormal(v, CameraRotation);
        return new Vector2(p.X,-p.Z) - (center-ScreenOrigin)*(Lens.Strength*p.Y/Pixels);
    }

    private Vector2 At(Point absolute)
    {
        var p = Local(absolute);
        return new(p.X, p.Y);
    }

    public void ChooseOperation(Operation operation)
    {
        EndRigTool();
        Tool = PointerTool.Select;
        FinishTransform(false);
        if (_operation != operation && _preview != null) Preview(null);
        _operation = operation;
        Pause();
        if (_poseTarget != null)
        {
            if (_position < 0) Seek(0);
            _sheet.Show(operation, _position);
            PoseToolChanged?.Invoke(operation);
        }
        else if (_pose != null) Seek(-1);
        OperationChanged?.Invoke(operation);
        Focus();
        InvalidateVisual();
    }

    private bool CanEdit => CanPose || _edits != null && _selection != null && !_selection.Positions.IsEmpty &&
        (!VertexMode || Vertices.Count > 0) && _meshes.Any(m => ReferenceEquals(m.Mesh, _selection));

    private void StartTransform(Operation operation, int axis, bool handle)
    {
        if (!CanEdit || _drag.HasValue || Pixels <= 0) return;
        ChooseOperation(operation);
        if (CanPose)
        {
            if (!BeginPose()) return;
        }
        else
        {
            var document = _edits!;
            int id = 0;
            while (id < document.Meshes.Count && !ReferenceEquals(document.Meshes[id], _selection)) id++;
            if (id == document.Meshes.Count) return;
            var rows = VertexMode ? Vertices : null;
            int mirror = VertexMode ? MirrorAxis : -1;
            try
            {
                _edit = ModelPivot is { } pivot ? document.BeginTransformAt(id,pivot,rows,mirror)
                    : document.BeginTransform(id,rows,mirror);
            }
            catch (InvalidOperationException ex) { TransformStatus?.Invoke(ex.Message); return; }
            SetTransformCenter(_edit.Pivot + _edits!.Offset(_selection!));
        }
        _start = _cursor;
        _number = "";
        _axis = axis;
        _fromHandle = handle;
        if (handle) CaptureMouse();
        UpdateTransform();
    }

    private bool _waitForSlidePointer;

    internal void StartEdgeSlide(bool fromMenu = true)
    {
        if (!CanEdit || CanPose || !VertexMode || Mode3D != Element.Edge || _drag.HasValue ||
            _edits is not { } doc || _selection == null) return;
        ChooseOperation(Operation.Move);
        int id = 0;
        while (id < doc.Meshes.Count && !ReferenceEquals(doc.Meshes[id], _selection)) id++;
        if (id == doc.Meshes.Count) return;
        try
        {
            _edit = doc.BeginEdgeSlide(id, Edges);
            _start = _cursor;
            _waitForSlidePointer = fromMenu;
            _axis = -1;
            _number = "";
            _fromHandle = false;
            UpdateTransform();
        }
        catch (InvalidOperationException ex) { TransformStatus?.Invoke(ex.Message); }
    }

    private void SlidePointer()
    {
        if (_edit?.IsEdgeSlide != true || !_waitForSlidePointer) return;
        _waitForSlidePointer = false;
        _start = _cursor;
    }

    private void UpdateTransform()
    {
        if (!Transforming) return;
        _valid = false;
        float value = 0;
        bool typed = _number.Length > 0;
        if (typed && (!float.TryParse(_number, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || !float.IsFinite(value)))
        {
            string tool = _edit?.IsEdgeSlide == true ? "Slide" : _operation.ToString();
            TransformStatus?.Invoke($"{tool}  {_number}…   ·   Esc cancels");
            return;
        }

        if (_edit?.IsEdgeSlide == true)
        {
            float percent = typed ? value : Math.Clamp((_cursor.X-_start.X)*.5f,_edit.CanSlideBack ? -99 : 0,99);
            _valid = _edit.PreviewSlide(percent/100);
            ApplyPose();
            string slideHint = _edit.CanSlideBack ? "Drag left or right" : "Drag right · border";
            TransformStatus?.Invoke(_valid
                ? $"Slide  {percent:G5}%  ·  {slideHint} or type %  ·  Enter applies  ·  Esc cancels"
                : "Invalid slide · Stay below 100% and avoid flipped faces · Esc cancels");
            return;
        }
        var inverse = Matrix4x4.Transpose(CameraRotation);
        Vector3 axis = _axis < 0 ? Vector3.TransformNormal(Vector3.UnitY, inverse) : Axis(_axis);
        var delta = _cursor - _start;
        var a = _start - _center;
        var b = _cursor - _center;
        var worldAxis = _axis < 0 ? axis : WorldAxis(_axis);
        if (_posing && _operation == Operation.Move && _axis >= 0)
            worldAxis = Vector3.TransformNormal(axis, ParentBasis);
        var direction = ScreenVector(worldAxis,_center);
        float along = direction.LengthSquared() < .01f ? -delta.Y :
            Vector2.Dot(delta, direction) / direction.LengthSquared();
        Vector3 move = default, scale = Vector3.One;
        Quaternion rotation = Quaternion.Identity;
        string label;
        if (_operation == Operation.Move)
        {
            if (_axis >= 0)
            {
                float depth = Vector3.TransformNormal(worldAxis, CameraRotation).Y;
                float denominator = Pixels - along*Lens.Strength*depth;
                move = axis * (typed ? value : (float)(along * _radius * _pivotW / Math.Max(.1f*Pixels,denominator)));
            }
            else
            {
                var world = Vector3.TransformNormal(new Vector3(delta.X, 0, -delta.Y), inverse);
                if (_posing)
                {
                    if (!Matrix4x4.Invert(ParentBasis, out var local))
                    {
                        TransformStatus?.Invoke("Parent scale is singular · choose an axis");
                        return;
                    }
                    world = Vector3.TransformNormal(world, local);
                }
                move = typed ? (world.LengthSquared() > 0 ? Vector3.Normalize(world) : Vector3.UnitX) * value
                    : world * (float)(_radius * _pivotW / Pixels);
            }
            label = $"{move.X:G4}, {move.Y:G4}, {move.Z:G4}";
        }
        else if (_operation == Operation.Rotate)
        {
            if (!typed)
            {
                value = RotationDegrees(a, b, delta, axis);
            }
            if (_posing && _axis < 0)
            {
                axis = Vector3.TransformNormal(axis, Matrix4x4.Transpose(ParentBasis));
                if (axis.LengthSquared() < 1e-12f) return;
                axis = Vector3.Normalize(axis);
            }
            rotation = Quaternion.CreateFromAxisAngle(axis, value * (MathF.PI / 180));
            label = $"{value:G5}°";
        }
        else
        {
            if (!typed) value = _fromHandle && _axis >= 0 ? 1 + along / HandleSize :
                a.Length() < 5 ? 1 + delta.X / 100 : b.Length() / a.Length();
            scale = _axis < 0 ? new Vector3(value) : Vector3.One + axis * (value - 1);
            label = $"× {value:G5}";
        }
        if (_posing) _valid = PreviewTransform(move, rotation, scale);
        else
        {
            _valid = _edit!.Preview(move, rotation, scale);
            ApplyPose();
        }
        string constraint = _axis < 0 ? "" : " " + "XYZ"[_axis];
        TransformStatus?.Invoke(_valid
            ? $"{_operation}{constraint}   {label}   ·   X Y Z   ·   Enter applies   ·   Esc cancels"
            : "Position out of range · Esc cancels");
    }

    private float RotationDegrees(Vector2 a, Vector2 b, Vector2 delta, Vector3 axis)
    {
        static float Cross(Vector2 u, Vector2 v) => u.X*v.Y - u.Y*v.X;
        if (a.Length() < 5 || b.Length() < 1) return delta.X;
        float sign = Vector3.TransformNormal(axis, CameraRotation).Y < 0 ? -1 : 1;
        if (_fromHandle)
        {
            // Recover the polar angles in the ring plane, even when it projects
            // as a narrow ellipse. Edge-on rings have no invertible projection.
            var u = ScreenVector(WorldAxis((_axis+1)%3),_center);
            var v = ScreenVector(WorldAxis((_axis+2)%3),_center);
            if (Math.Abs(Cross(u,v)) < .05f) return delta.X - delta.Y;
            a = new(Cross(a,v), Cross(u,a));
            b = new(Cross(b,v), Cross(u,b));
            sign = 1;
        }
        return sign * MathF.Atan2(Cross(a,b), Vector2.Dot(a,b)) * (180 / MathF.PI);
    }

    private void FinishTransform(bool apply)
    {
        if (!Transforming || (apply && !_valid)) return;
        var edit = _edit;
        _edit = null;
        bool release = _fromHandle;
        _fromHandle = false;
        _axis = -1;
        if (_posing) FinishPose(apply);
        if (release) ReleaseMouseCapture();
        if (edit == null) return;
        ApplyPose();
        if (apply) Transformed?.Invoke(edit);
        SelectionUpdated?.Invoke();
    }

    protected override void OnLostFocus()
    {
        FinishTransform(false);
        base.OnLostFocus();
    }

    public bool TransformKey(KeyEventArgs e)
    {
        if (!Transforming)
        {
            if (e.Key == Key.Escape && _preview != null)
            {
                Preview(null);
                FrameChanged?.Invoke();
                TransformStatus?.Invoke("Pose preview cleared");
                return true;
            }
            if (!CanEdit || e.Modifiers != KeyModifiers.None || e.Key is not (Key.G or Key.R or Key.S))
                return false;
            StartTransform(e.Key == Key.G ? Operation.Move : e.Key == Key.R ? Operation.Rotate : Operation.Scale, -1, false);
            return true;
        }
        if (e.Key == Key.G && !e.IsRepeat && e.Modifiers == KeyModifiers.None &&
            !_fromHandle && _edit?.IsEdgeSlide == false && _operation == Operation.Move && _axis < 0 &&
            _number.Length == 0 && VertexMode && Mode3D == Element.Edge)
        {
            StartEdgeSlide(false);
            return true;
        }
        if (e.Key == Key.Escape) FinishTransform(false);
        else if (e.Key == Key.Enter) FinishTransform(true);
        else if (!_fromHandle)
        {
            if (e.Key is Key.X or Key.Y or Key.Z)
            {
                if (_edit?.IsEdgeSlide == true) return true;
                int axis = (int)e.Key - (int)Key.X;
                if (!e.IsRepeat) _axis = _axis == axis ? -1 : axis;
            }
            else if (e.Key == Key.Backspace && _number.Length > 0) _number = _number[..^1];
            else if (_number.Length < 14)
            {
                int code = (int)e.Key;
                if (code >= (int)Key.D0 && code <= (int)Key.D9) _number += code - (int)Key.D0;
                else if (code >= (int)Key.NumPad0 && code <= (int)Key.NumPad9) _number += code - (int)Key.NumPad0;
                else if (e.Key is Key.OemMinus or Key.Subtract) _number = _number.StartsWith('-') ? _number[1..] : "-" + _number;
                else if ((e.Key is Key.OemComma or Key.OemPeriod or Key.Decimal) && !_number.Contains('.')) _number += ".";
            }
            UpdateTransform();
        }
        return true;
    }
}
