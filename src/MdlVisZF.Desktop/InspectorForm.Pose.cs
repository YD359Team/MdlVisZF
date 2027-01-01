using ZeppelinForms.Forms.Controls.Base;
using System.Globalization;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private bool _poseMode;
    private bool _autoKey;
    private Action? _insertPoseKey;

    private void PoseProperties(RigNode joint, Button toggle)
    {
        if (_document is not { } doc) return;
        int bone = joint.Id;
        _view.SetPoseTarget(joint);
        var channelNow = (PoseChannel)_view.CurrentTool;
        var auto = new Button { ToolTip = "Write a key after confirming a viewport transform" };
        void UpdateAuto() => auto.Text = _autoKey ? "Auto Key · On" : "Auto Key · Off";
        UpdateAuto();
        auto.Click += (_, _) => { _autoKey = !_autoKey; UpdateAuto(); _view.Focus(); };
        var graphButton=new Button { Text="Graph", ToolTip="Edit local animation curves · XYZ degrees for rotation" };
        graphButton.Click+=async (_,_)=>await OpenGraph(doc,bone,channelNow);
        var copyPose = new Button { Text = "Copy pose", ToolTip = "Copy all named bones at the current saved frame" };
        var pastePose = new Button { Text = "Paste pose", ToolTip = "Key matching bones in this frame" };
        copyPose.Click += (_,_) =>
        {
            if (_view.Draft != null) { _editStatus.Text = "Set key or clear the preview before copying"; return; }
            _owner.PoseCopy = (doc.Motion,_view.ClipIndex,_view.FrameMs);
            _editStatus.Text = $"Copied rig pose at {_view.FrameMs} ms";
        };
        pastePose.Click += (_,_) =>
        {
            if (_owner.PoseCopy is not { } copy) { _editStatus.Text = "Copy a pose first"; return; }
            if (_view.Draft != null) { _editStatus.Text = "Set key or clear the preview before pasting"; return; }
            try
            {
                int count = doc.PasteRigPose(copy.Motion,copy.Clip,copy.Ms,_view.ClipIndex,_view.FrameMs);
                _view.UpdateKeys(doc.Motion,_view.FrameMs);
                UpdateEditBar();
                _editStatus.Text = $"Pose keyed on {count} matching bones · Ctrl+Z to restore";
                _view.Focus();
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                _editStatus.Text = ex.Message;
            }
        };
        var status = new Label();
        var hint = new Label();
        var previous = new Button { Text = "‹", ToolTip = "Previous key" };
        var next = new Button { Text = "›", ToolTip = "Next key" };
        var insert = new Button { Text = "Set key", ToolTip = "Insert or replace · I in viewport" };
        var remove = new Button { Text = "Delete key" };
        var move = new Button { Text = "Move key" };
        var time = new TextBox { Width = 76, ToolTip = "Time from clip start in milliseconds" };
        var jump = new Button { Text = "Go" };
        var fields = new TextBox[4];
        var values = Line();
        var channels = Line();
        var buttons = new List<Button>();
        int[] keys = [];
        StackPanel Line(params UIElement[] controls)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3,
                CrossAxisAlignment = CrossAxisAlignment.Center, OverflowX = Overflow.Auto };
            foreach (var control in controls) line.Children.Add(control);
            return line;
        }
        foreach (var channel in new[] { PoseChannel.Move, PoseChannel.Rotate, PoseChannel.Scale })
        {
            var button = new Button { Text = channel.ToString() };
            buttons.Add(button);
            button.Click += (_, _) => _view.ChooseOperation((WireView.Operation)channel);
            channels.Children.Add(button);
        }
        for (int i = 0; i < fields.Length; i++)
        {
            fields[i] = new TextBox { Width = 55, ToolTip = i == 3 ? "Angle in degrees" : "XYZ"[i].ToString() };
            values.Children.Add(fields[i]);
        }
        foreach (var row in new UIElement[] { Line(toggle, auto), channels, Line(previous, status, next), hint, values,
            Line(insert, graphButton, remove), Line(time, jump, move), Line(copyPose, pastePose) }) _properties.Children.Add(row);

        void RefreshFrame()
        {
            long ms = _view.FrameMs;
            int clip = _view.ClipIndex;
            copyPose.IsEnabled = pastePose.IsEnabled = ms >= 0 && !_view.Playing;
            for (int i = 0; i < buttons.Count; i++) buttons[i].IsEnabled = i != (int)channelNow;
            bool rotation = channelNow == PoseChannel.Rotate;
            graphButton.IsEnabled=!_view.Playing && _view.ClipIndex>=0 && doc.Motion.Clips.Count>_view.ClipIndex;
            fields[3].IsVisible = rotation;
            hint.Text = rotation ? "Axis X / Y / Z   ·   Degrees" : "Local X / Y / Z";
            keys = [];
            previous.IsEnabled = next.IsEnabled = move.IsEnabled = remove.IsEnabled = insert.IsEnabled = false;
            foreach (var field in fields) field.IsEnabled = false;
            time.Text = Math.Max(ms,0).ToString(CultureInfo.InvariantCulture);
            if (_view.Playing) { status.Text = "Pause to edit"; return; }
            try
            {
                keys = doc.Motion.LocalKeys(bone, channelNow, clip);
                previous.IsEnabled = keys.Any(k => k < ms);
                next.IsEnabled = keys.Any(k => k > ms);
                if (ms < 0) { status.Text = "Rest · Go to a frame"; return; }
                Vector4 v = _view.Draft?.Value ?? doc.Motion.LocalValue(bone, channelNow, clip, ms);
                if (rotation)
                {
                    if (v.W < 0) v = -v;
                    var axis = new Vector3(v.X,v.Y,v.Z);
                    float length = axis.Length();
                    v = new(length > 0 ? axis / length : Vector3.UnitZ,
                        2 * MathF.Atan2(length, v.W) * 180 / MathF.PI);
                }
                bool exact = Array.BinarySearch(keys, (int)ms) >= 0;
                string state = _view.Draft != null ? "Preview" : exact ? "Key" : "Sample";
                status.Text = $"{channelNow} · {ms} ms · {state}";
                for (int i = 0; i < fields.Length; i++)
                {
                    fields[i].Text = v[i].ToString("R", CultureInfo.InvariantCulture);
                    fields[i].IsEnabled = true;
                }
                insert.IsEnabled = true;
                move.IsEnabled = remove.IsEnabled = exact;
            }
            catch (InvalidOperationException ex) { status.Text = ex.Message; }
        }

        long Destination()
        {
            if (!long.TryParse(time.Text, out long ms) || ms < 0 ||
                ms > doc.Motion.Clips[_view.ClipIndex].End - doc.Motion.Clips[_view.ClipIndex].Start)
                throw new InvalidOperationException("Enter a time inside this clip in ms.");
            return ms;
        }
        void Edit(Button action)
        {
            if (!action.IsEnabled || _document != doc || _view.Playing) return;
            try
            {
                long ms = _view.FrameMs;
                int clip = _view.ClipIndex;
                if (action == jump) { _view.JumpTo(Destination()); return; }
                if (action == move)
                {
                    long target = Destination();
                    doc.MoveKey(bone, channelNow, clip, ms, target);
                    ms = target;
                }
                else if (action == remove) doc.RemoveKey(bone, channelNow, clip, ms);
                else
                {
                    Vector4 v = default;
                    for (int i = 0; i < (channelNow == PoseChannel.Rotate ? 4 : 3); i++)
                    {
                        if (!float.TryParse(fields[i].Text?.Replace(',', '.'), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                            throw new InvalidOperationException("Enter finite numeric values.");
                        v[i] = value;
                    }
                    if (channelNow == PoseChannel.Rotate)
                    {
                        var axis = new Vector3(v.X,v.Y,v.Z);
                        if (axis.LengthSquared() < 1e-12f || !float.IsFinite(axis.LengthSquared()))
                            throw new InvalidOperationException("Enter a nonzero rotation axis.");
                        var q = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), v.W * (MathF.PI / 180));
                        v = new(q.X,q.Y,q.Z,q.W);
                    }
                    doc.SetKey(bone, channelNow, clip, ms, v);
                }
                _view.UpdateKeys(doc.Motion, ms);
                UpdateEditBar();
                _view.Focus();
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                _editStatus.Text = ex.Message;
            }
        }
        previous.Click += (_, _) => _view.JumpTo(keys.Last(k => k < _view.FrameMs));
        next.Click += (_, _) => _view.JumpTo(keys.First(k => k > _view.FrameMs));
        foreach (var b in new[] { insert, remove, move, jump }) b.Click += (_, _) => Edit(b);
        _insertPoseKey = () => Edit(insert);
        _view.PoseToolChanged = tool =>
        {
            channelNow = (PoseChannel)tool;
            RefreshFrame();
        };
        _view.Retime = (keys, delta, to, duplicate) =>
        {
            try
            {
                if (duplicate && delta.HasValue) doc.DuplicateKeys(bone,_view.ClipIndex,keys,delta.Value);
                else if (delta.HasValue) doc.ShiftKeys(bone, _view.ClipIndex, keys, delta.Value);
                else doc.DeleteKeys(bone, _view.ClipIndex, keys);
                _view.UpdateKeys(doc.Motion, to);
                UpdateEditBar();
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                _editStatus.Text = ex.Message;
            }
            _view.Focus();
        };
        _view.PoseConfirmed = draft =>
        {
            RefreshFrame();
            if (!_autoKey)
            {
                _editStatus.Text = "Pose preview · I to key · Esc to reset";
                return;
            }
            try
            {
                doc.SetKey(bone, draft.Channel, _view.ClipIndex, _view.FrameMs, draft.Value);
                _view.UpdateKeys(doc.Motion, _view.FrameMs);
                UpdateEditBar();
                _editStatus.Text = $"Keyed {draft.Channel} · {_view.FrameMs} ms";
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                _editStatus.Text = ex.Message;
            }
        };
        _view.FrameChanged = RefreshFrame;
        RefreshFrame();
    }
}
