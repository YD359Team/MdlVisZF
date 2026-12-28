using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly KeySheet _sheet = new() { Docking = Dock.Bottom, Height = 66, IsVisible = false };
    public Action<SelectedKey[],int?,int>? Retime { get; set; }

    private void BindSheet()
    {
        _sheet.Cancel();
        _sheet.Selected.Clear();
        bool visible = _poseTarget != null && Motion?.Clips.Count > 0;
        _sheet.IsVisible = visible;
        _timeline.Margin = new(visible ? 72 : 8, 0, 8, 0);
        if (!visible) return;
        var clip = Motion!.Clips[_sequence];
        _sheet.Duration = clip.End - clip.Start;
        for (int i = 0; i < 3; i++)
        {
            try { _sheet.Rows[i] = Motion.LocalKeys(_poseTarget!.Id, (PoseChannel)i, _sequence); }
            catch (InvalidOperationException) { _sheet.Rows[i] = null; }
        }
        _sheet.Show(_operation, _position);
    }

    private sealed class KeySheet : InteractiveControl
    {
        public int[]?[] Rows { get; } = [null, null, null];
        public long Duration { get; set; }
        public Action<Operation,int>? SelectKey;
        public HashSet<SelectedKey> Selected { get; } = [];
        public Action<SelectedKey[],int?,int>? MoveKey;
        private int _row, _source, _destination;
        private long _position;
        private float? _press;
        private const float Start = 79;
        private float Travel => Math.Max(1, LocalBounds.Width - Start - 15);
        private float X(long ms) => Start + Travel * (float)(ms / (double)Math.Max(1,Duration));
        private static readonly string[] Names = ["Move", "Rotate", "Scale"];

        public void Show(Operation op, long position)
        {
            _row = (int)op;
            _position = position;
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size availableSize) => ResolveSize(new Size(300,66), availableSize);

        protected override void DrawContent(Graphics g)
        {
            g.Save();
            g.ClipRect(LocalBounds);
            for (int i = 0; i < Rows.Length; i++)
            {
                float y = 11 + i*22;
                bool active = _row == i;
                var tint = active ? new Color(111,225,209) : new Color(165,180,195);
                g.FillRectangle(new Rectangle(0,y-11,LocalBounds.Width,21),
                    active ? new Color(41,61,68) : new Color(32,39,49));
                g.DrawText(Names[i], new Rectangle(9,y-11,65,22), tint, EffectiveFont,
                    HorizontalContentAlignment.Left, VerticalContentAlignment.Center);
                if (Rows[i] is not { } keys)
                {
                    g.DrawText("Read only", new Rectangle(Start,y-11,120,22), tint, EffectiveFont,
                        HorizontalContentAlignment.Left, VerticalContentAlignment.Center);
                    continue;
                }
                float last = -3;
                foreach (int key in keys)
                {
                    bool marked = Selected.Contains(new((PoseChannel)i,key));
                    float x = X(marked && _press != null ? key+(long)_destination-_source : key);
                    if (!marked && x-last < 3) continue;
                    Diamond(g,x,y,marked ? new Color(255,157,83) : key == _position ? new Color(255,201,97) : tint);
                    if (!marked) last = x;
                }
                if (active && _press != null)
                {
                    float x = X(_destination);
                    Diamond(g,x,y,new Color(255,221,144));
                    g.DrawText($"{_destination} ms", new Rectangle(x + (x+95 < LocalBounds.Width ? 9 : -92),y-11,83,22),
                        new Color(255,221,144), EffectiveFont, HorizontalContentAlignment.Center, VerticalContentAlignment.Center);
                }
            }
            if (_position >= 0)
                g.DrawLine(new Point(X(_position),0),new Point(X(_position),66),new Color(104,221,204),1);
            g.Restore();
        }

        private static void Diamond(Graphics g, float x, float y, Color tint)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                float half = 4.5f-Math.Abs(dy);
                g.DrawLine(new Point(x-half,y+dy),new Point(x+half,y+dy),tint,1);
            }
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button == MouseButton.Right) { Cancel(); return; }
            if (e.Button != MouseButton.Left || _press != null) return;
            var origin = GetAbsolutePosition();
            int row = (int)((e.Location.Y-origin.Y)/22);
            if ((uint)row >= Rows.Length || Rows[row] is not { } keys) return;
            float x = e.Location.X-origin.X;
            int at = (int)Math.Round(Math.Clamp((x-Start)/Travel,0,1)* (double)Duration);
            int i = Array.BinarySearch(keys,at);
            if (i < 0) i = ~i;
            if (i > 0 && (i == keys.Length || Math.Abs(X(keys[i-1])-x) < Math.Abs(X(keys[i])-x))) i--;
            bool hit = i < keys.Length && Math.Abs(X(keys[i])-x) <= 7;
            if (OperatingSystem.IsBrowser()) Console.WriteLine($"Key sheet · row {row} · hit {hit} · {at} ms · {e.Modifiers} · {Selected.Count} selected");
            SelectKey?.Invoke((Operation)row, hit ? keys[i] : x < Start-7 ? (int)Math.Max(0,_position) : at);
            if (!hit) { Selected.Clear(); InvalidateVisual(); return; }
            var key = new SelectedKey((PoseChannel)row,keys[i]);
            if (e.Modifiers.HasFlag(KeyModifiers.Shift))
            {
                if (!Selected.Add(key)) { Selected.Remove(key); Focus(); InvalidateVisual(); return; }
            }
            else if (!Selected.Contains(key)) { Selected.Clear(); Selected.Add(key); }
            InvalidateVisual();
            Focus();
            _press = e.Location.X;
            _destination = _source = keys[i];
            CaptureMouse();
        }

        private void Drag(float x)
        {
            if (_press is not float start) return;
            _destination = Math.Abs(x-start) < 3 ? _source :
                (int)Math.Clamp(Math.Round(_source + (x-start) * (double)Duration / Travel), 0, Duration);
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseMoveEventArgs e) => Drag(e.Location.X);
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (_press == null || e.Button != MouseButton.Left) return;
            Drag(e.Location.X);
            Cancel();
            if (_destination != _source) MoveKey?.Invoke([.. Selected], _destination-_source, _destination);
        }

        public void Cancel()
        {
            if (_press == null) return;
            _press = null;
            ReleaseMouseCapture();
            InvalidateVisual();
        }

        protected override void OnLostFocus() { Cancel(); base.OnLostFocus(); }
        protected override void OnPointerCanceled(PointerCancelEventArgs e) => Cancel();
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_press == null) Selected.Clear();
                Cancel(); InvalidateVisual(); e.Handled = true;
            }
            else if (e.Key == Key.Delete && Selected.Count > 0 && _press == null)
            {
                MoveKey?.Invoke([.. Selected],null,(int)_position);
                e.Handled = true;
            }
            else base.OnKeyDown(e);
        }
    }
}
