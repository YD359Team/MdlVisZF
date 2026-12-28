using MdlVisZF.Core;
using System.Numerics;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private RigNode? _poseTarget;
    private PoseOverride? _originalPose, _preview;
    private Vector4 _initial;
    private bool _posing;
    private bool Transforming => _edit != null || _posing;
    private bool CanPose => _poseTarget != null && !VertexMode && !Playing && _position >= 0 && _pose != null;
    public Action<Operation>? PoseToolChanged { get; set; }
    public Action<PoseOverride>? PoseConfirmed { get; set; }
    public Operation CurrentTool => _operation;
    public PoseOverride? Draft => _preview;

    public void SetPoseTarget(RigNode? target)
    {
        FinishTransform(false);
        PoseToolChanged = null;
        PoseConfirmed = null;
        Retime = null;
        _poseTarget = target;
        BindSheet();
        if (_preview != null) Preview(null);
        InvalidateVisual();
    }

    private void Preview(PoseOverride? edit)
    {
        _preview = edit;
        if (_position >= 0 && Motion != null)
        {
            _pose = Motion.Pose(_sequence, _position, false, edit);
            ApplyPose();
        }
    }

    private Vector2 JointCenter()
    {
        var joint = _poseTarget!;
        var p = Vector3.Transform(joint.Pivot, _pose![joint.Id]);
        return new Vector2(LocalBounds.Width, LocalBounds.Height)*.5f + _camera.Offset +
            ScreenVector(NormalizePosition(p))*Pixels;
    }

    // Translation and incremental rotation use the parent's coordinate system.
    // Scale is applied before rotation, so its axes follow the bone itself.
    private Matrix4x4 ParentBasis => CanPose && _pose!.TryGetValue(_poseTarget!.Parent, out var matrix)
        ? matrix : Matrix4x4.Identity;

    private Vector3 WorldAxis(int i)
    {
        if (!CanPose) return Axis(i);
        var basis = _operation == Operation.Scale ? _pose![_poseTarget!.Id] : ParentBasis;
        var dir = Vector3.TransformNormal(Axis(i), basis);
        return dir.LengthSquared() > 1e-12f ? Vector3.Normalize(dir) : Vector3.Zero;
    }

    private bool BeginPose()
    {
        try
        {
            var channel = (PoseChannel)_operation;
            _originalPose = _preview;
            _initial = _preview?.Value ?? Motion!.LocalValue(_poseTarget!.Id, channel, _sequence, _position);
            _center = JointCenter();
            _posing = true;
            return true;
        }
        catch (InvalidOperationException ex)
        {
            TransformStatus?.Invoke(ex.Message);
            return false;
        }
    }

    private bool PreviewTransform(Vector3 move, Quaternion rotation, Vector3 scale)
    {
        Vector4 value;
        if (_operation == Operation.Rotate)
        {
            Quaternion prior = new(_initial.X, _initial.Y, _initial.Z, _initial.W);
            if (prior.LengthSquared() < 1e-12f) prior = Quaternion.Identity;
            var q = Quaternion.Normalize(rotation * prior);
            value = new(q.X,q.Y,q.Z,q.W);
        }
        else if (_operation == Operation.Scale) value = _initial * new Vector4(scale, 0);
        else value = _initial + new Vector4(move, 0);
        if (!float.IsFinite(value.LengthSquared())) return false;
        Preview(new PoseOverride(_poseTarget!.Id, (PoseChannel)_operation, value));
        return true;
    }

    private void FinishPose(bool apply)
    {
        _posing = false;
        var prior = _originalPose;
        _originalPose = null;
        if (!apply || _preview == null || _preview.Value.Value == _initial)
        {
            Preview(prior);
            FrameChanged?.Invoke();
            TransformStatus?.Invoke(prior == null ? "Pose unchanged" : "Pose preview · I to key");
            return;
        }
        PoseConfirmed?.Invoke(_preview.Value);
    }
}
