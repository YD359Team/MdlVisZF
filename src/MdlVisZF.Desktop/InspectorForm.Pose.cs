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
    private PoseChannel _channel;
    private Action? _insertPoseKey;

    private void PoseProperties(int bone)
    {
        if (_document is not { } doc) return;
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
            button.Click += (_, _) => { _channel = channel; RefreshFrame(); };
            channels.Children.Add(button);
        }
        for (int i = 0; i < fields.Length; i++)
        {
            fields[i] = new TextBox { Width = 55, ToolTip = i == 3 ? "Angle in degrees" : "XYZ"[i].ToString() };
            values.Children.Add(fields[i]);
        }
        foreach (var row in new UIElement[] { channels, Line(previous, status, next), hint, values,
            Line(insert, remove), Line(time, jump, move) }) _properties.Children.Add(row);

        void RefreshFrame()
        {
            long ms = _view.FrameMs;
            int clip = _view.ClipIndex;
            for (int i = 0; i < buttons.Count; i++) buttons[i].IsEnabled = i != (int)_channel;
            bool rotation = _channel == PoseChannel.Rotate;
            fields[3].IsVisible = rotation;
            hint.Text = rotation ? "Axis X / Y / Z   ·   Degrees" : "Local X / Y / Z";
            keys = [];
            previous.IsEnabled = next.IsEnabled = move.IsEnabled = remove.IsEnabled = insert.IsEnabled = false;
            foreach (var field in fields) field.IsEnabled = false;
            time.Text = Math.Max(ms,0).ToString(CultureInfo.InvariantCulture);
            if (_view.Playing) { status.Text = "Pause to edit"; return; }
            try
            {
                keys = doc.Motion.LocalKeys(bone, _channel, clip);
                previous.IsEnabled = keys.Any(k => k < ms);
                next.IsEnabled = keys.Any(k => k > ms);
                if (ms < 0) { status.Text = "Rest · Go to a frame"; return; }
                Vector4 v = doc.Motion.LocalValue(bone, _channel, clip, ms);
                if (rotation)
                {
                    if (v.W < 0) v = -v;
                    var axis = new Vector3(v.X,v.Y,v.Z);
                    float length = axis.Length();
                    v = new(length > 0 ? axis / length : Vector3.UnitZ,
                        2 * MathF.Atan2(length, v.W) * 180 / MathF.PI);
                }
                bool exact = Array.BinarySearch(keys, (int)ms) >= 0;
                status.Text = $"{_channel} · {ms} ms · {(exact ? "Key" : "Sample")}";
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
                    doc.MoveKey(bone, _channel, clip, ms, target);
                    ms = target;
                }
                else if (action == remove) doc.RemoveKey(bone, _channel, clip, ms);
                else
                {
                    Vector4 v = default;
                    for (int i = 0; i < (_channel == PoseChannel.Rotate ? 4 : 3); i++)
                    {
                        if (!float.TryParse(fields[i].Text?.Replace(',', '.'), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                            throw new InvalidOperationException("Enter finite numeric values.");
                        v[i] = value;
                    }
                    if (_channel == PoseChannel.Rotate)
                    {
                        var axis = new Vector3(v.X,v.Y,v.Z);
                        if (axis.LengthSquared() < 1e-12f || !float.IsFinite(axis.LengthSquared()))
                            throw new InvalidOperationException("Enter a nonzero rotation axis.");
                        var q = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), v.W * (MathF.PI / 180));
                        v = new(q.X,q.Y,q.Z,q.W);
                    }
                    doc.SetKey(bone, _channel, clip, ms, v);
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
        _view.FrameChanged = RefreshFrame;
        RefreshFrame();
    }
}
