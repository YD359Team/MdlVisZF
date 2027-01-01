using MdlVisZF.Core;
using ZeppelinForms.Accessibility;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly ClipRuler _timeline = new()
    {
        Docking = Dock.Bottom, Height = 46, Margin = new(8, 0), IsVisible = false,
        RulerColor = new(230,192,132), PlayheadColor = new(104,221,204),
        AccessibleName = "Animation time in milliseconds",
        ToolTip = "Drag to seek · Left / Right step 40 ms · Ctrl jumps to keys · Home / End"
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
        _timeline.StartScrub = () =>
        {
            Pause();
            if (_position < 0) Seek(0);
        };
        _timeline.PlayheadChanged += (_, _) =>
        {
            if (_sync) return;
            Pause();
            Seek((long)Math.Round(_timeline.Playhead.TotalMilliseconds));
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
            _timeline.Playhead = TimeSpan.Zero;
            _timeline.EffectKeys = [];
            if (!available)
            {
                _timeline.Duration = TimeSpan.Zero;
                _timeline.Keys = [];
                return;
            }
            var clip = Motion!.Clips[_sequence];
            _clips.SelectedIndex = _sequence;
            _clips.ScrollIntoView(_sequence);
            _timeline.Duration = TimeSpan.FromMilliseconds((long)clip.End - clip.Start);
            _timeline.Keys = Motion.KeyTimes(_sequence);
        }
        finally { _sync = false; BindSheet(); }
    }

    internal void MarkEffectKeys(int[] times)=>_timeline.EffectKeys=times;

    private sealed class ClipRuler : Timeline
    {
        internal Action? StartScrub;
        internal int[] EffectKeys
        {
            get;
            set { field = value; RefreshMarkers(); }
        } = [];

        internal int[] Keys
        {
            get;
            set { field = value; RefreshMarkers(); }
        } = [];

        private void RefreshMarkers() => Markers.ReplaceAll(Keys.Concat(EffectKeys)
            .Select(ms => TimeSpan.FromMilliseconds(ms)));

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button == MouseButton.Left) StartScrub?.Invoke();
            base.OnMouseDown(e);
        }

        protected override void DrawContent(Graphics g)
        {
            base.DrawContent(g);
            // The framework paints the time scale, cursor and bone markers.
            // Keep the particle channel identifiable even at a shared key.
            float travel = ActualSize.Width - 8;
            if (travel <= 0 || Duration == TimeSpan.Zero || EffectKeys.Length == 0) return;
            float last = -3;
            foreach (int ms in EffectKeys)
            {
                if (ms < 0 || ms > Duration.TotalMilliseconds) continue;
                float x = 4 + travel * (float)(ms / Duration.TotalMilliseconds);
                if (x-last < 3) continue;
                g.FillRectangle(new Rectangle(x-1.5f,ActualSize.Height-8,3,7),new Color(208,149,255));
                last = x;
            }
        }

        // Timeline 0.23 has no default range peer. Keep desktop readers and
        // the browser accessibility tree in milliseconds, including live seeks.
        protected override AccessibilityPeer CreateAccessibilityPeer() => new TimePeer(this);

        private sealed class TimePeer : UIElementPeer
        {
            private readonly ClipRuler _ruler;
            public TimePeer(ClipRuler ruler) : base(ruler)
            {
                _ruler = ruler;
                ruler.PlayheadChanged += (_,_) => RaisePropertyChanged(AccessibilityProperty.Range);
            }

            protected override AccessibilityRole DefaultRole => AccessibilityRole.Slider;
            protected override AccessibilityActions ControlActions => AccessibilityActions.SetValue;
            public override RangeInfo? Range => new(0,_ruler.Duration.TotalMilliseconds,
                _ruler.Playhead.TotalMilliseconds,_ruler.Step.TotalMilliseconds);
            public override string Value => _ruler.Playhead.TotalMilliseconds.ToString("0");

            public override bool SetRangeValue(double value)
            {
                if (!Owner.IsEffectivelyEnabled || !double.IsFinite(value)) return false;
                _ruler.Playhead = TimeSpan.FromMilliseconds(Math.Clamp(value,0,_ruler.Duration.TotalMilliseconds));
                return true;
            }
        }
    }
}
