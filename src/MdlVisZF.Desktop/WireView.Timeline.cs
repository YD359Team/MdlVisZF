using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly Timeline _timeline = new()
    {
        Docking = Dock.Bottom, Height = 42, Margin = new(8, 0), Step = 40,
        IsVisible = false, TrackColor = new(64, 77, 90), FillColor = new(104, 221, 204)
    };
    private sealed class ClipList : ListBox
    {
        public bool OnRow(Point point)
        {
            if (IsOverScrollBar(point) || SelectedIndex < 0 || ContainerFromIndex(SelectedIndex) is not { } row)
                return false;
            float y = point.Y - row.GetAbsolutePosition().Y;
            return y >= 0 && y < row.ActualSize.Height;
        }
    }

    private readonly ClipList _clips = new()
    {
        ItemHeight = 24, OverflowY = Overflow.Auto, OverflowX = Overflow.Hidden,
        ItemTemplate = item => new Label
        {
            Width = 148, Height = 24, Margin = new(0), Text = ((MotionClip)item).Name, Padding = new(8, 0),
            HorizontalContentAlign = HorizontalContentAlignment.Left,
            VerticalContentAlign = VerticalContentAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        }
    };
    private readonly DockPanel _clipPanel = new()
    {
        Docking = Dock.Left, Width = 172, IsVisible = false
    };
    private readonly Button _showClips = new() { Text = "Clips", Width = 64 };
    private bool _sync, _collapsed;

    public DockPanel MotionWorkspace()
    {
        _clipPanel.Children.Add(new Label
        {
            Text = "Animations", Docking = Dock.Top, Padding = new(8, 6),
            HorizontalContentAlign = HorizontalContentAlignment.Left, TextColor = new(104, 221, 204)
        });
        _clipPanel.Children.Add(_clips);
        _showClips.Click += (_, _) =>
        {
            _collapsed = !_collapsed;
            _clipPanel.IsVisible = !_collapsed;
            if (!_collapsed) _clips.ScrollIntoView(_sequence);
        };
        _clips.SelectionChanged += (_, _) =>
        {
            if (!_sync && _clips.SelectedIndex >= 0) SelectClip(_clips.SelectedIndex);
        };
        _clips.DoubleClick += (_, e) =>
        {
            if (!_clips.OnRow(e.Location)) return;
            e.Handled = true;
            SelectClip(_clips.SelectedIndex, play: true);
        };
        _timeline.ValueChanged += (_, _) =>
        {
            if (_sync) return;
            Pause();
            Seek((long)Math.Round(_timeline.Value));
        };
        _sheet.SelectKey = (operation, ms) =>
        {
            JumpTo(ms);
            ChooseOperation(operation);
        };
        _sheet.MoveKey = (keys, delta, to, duplicate) => Retime?.Invoke(keys, delta, to, duplicate);
        return new DockPanel { Children = { MotionControls(), _sheet, _timeline, _clipPanel, this } };
    }

    private void SyncClip(bool reload)
    {
        _sync = true;
        try
        {
            if (reload) _clips.DataSource = Motion?.Clips.ToArray() ?? Array.Empty<MotionClip>();
            bool available = Motion?.Clips.Count > 0;
            _showClips.IsEnabled = _timeline.IsVisible = available;
            _clipPanel.IsVisible = available && !_collapsed;
            _timeline.Value = 0;
            if (!available) { _timeline.Keys = []; return; }
            var clip = Motion!.Clips[_sequence];
            _clips.SelectedIndex = _sequence;
            _clips.ScrollIntoView(_sequence);
            _timeline.Maximum = clip.End - clip.Start;
            _timeline.Keys = Motion.KeyTimes(_sequence);
        }
        finally { _sync = false; BindSheet(); }
    }

    internal void MarkEffectKeys(int[] times)=>_timeline.EffectKeys=times;

    private sealed class Timeline : TrackBar
    {
        internal int[] EffectKeys
        {
            get;
            set { field = value; InvalidateVisual(); }
        } = [];

        internal int[] Keys
        {
            get;
            set { field = value; InvalidateVisual(); }
        } = [];

        protected override void DrawContent(Graphics g)
        {
            base.DrawContent(g);
            float width = LocalBounds.Width - 14;
            if (width <= 0 || Maximum <= 0) return;
            float y = LocalBounds.Height / 2;
            int divisions = Math.Clamp((int)(width / 90), 1, 12);
            var muted = new Color(159, 175, 190);
            for (int i = 0; i <= divisions; i++)
            {
                float fraction = i / (float)divisions;
                float x = 7 + width * fraction;
                g.DrawLine(new Point(x, y + 5), new Point(x, y + 9), muted, 1);
                if (width < 140) continue;
                float left = Math.Clamp(x - 40, 0, LocalBounds.Width - 80);
                g.DrawText($"{Maximum * fraction / 1000:0.##}s",
                    new Rectangle(new Point(left, 0), new Size(80, 16)), muted, EffectiveFont,
                    i == 0 ? HorizontalContentAlignment.Left : i == divisions ?
                        HorizontalContentAlignment.Right : HorizontalContentAlignment.Center, VerticalContentAlignment.Center);
            }
            // Bucket dense keys into columns, so draw calls scale with viewport width.
            float last = -3;
            foreach (int key in Keys)
            {
                float x = 7 + width * (key / Maximum);
                if (x - last < 2) continue;
                g.DrawLine(new Point(x, y + 10), new Point(x, y + 15), new Color(239, 185, 97), 2);
                last = x;
            }
            last=-3;
            foreach (int key in EffectKeys)
            {
                float x=7+width*(key/Maximum);
                if (x-last<3) continue;
                g.DrawLine(new Point(x,y-7),new Point(x,y-2),new Color(208,149,255),3);
                last=x;
            }
            float head = 7 + width * (Value / Maximum);
            g.DrawLine(new Point(head, y + 6), new Point(head, LocalBounds.Height), FillColor, 2);
        }
    }
}
