using System.Globalization;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Input.Mouse;
using ZeppelinForms.Input.Pointer;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private async Task OpenGraph(ModelDocument doc,int bone,PoseChannel channel)
    {
        try
        {
            if (_view.Draft!=null) throw new InvalidOperationException("Commit or cancel the pose preview first.");
            _view.Pause();
            int clip=_view.ClipIndex;
            var motion=doc.Motion;
            var edit=motion.BeginCurveEdit(bone,channel,clip);
            int start=(int)Math.Clamp(_view.FrameMs,0,edit.Duration);
            var graph=new PoseGraph { Docking=Dock.Fill, Edit=edit, Time=start };
            var dialog=new Form { Title=$"Graph · {channel} · {motion.Clips[clip].Name}",Size=new Size(780,440),
                WindowStartupLocation=WindowStartupLocation.CenterOwner };
            var status=new Label { HorizontalContentAlign=HorizontalContentAlignment.Left };
            var bar=new StackPanel { Docking=Dock.Bottom,Orientation=Orientation.Horizontal,Spacing=6,Padding=new(8),
                CrossAxisAlignment=CrossAxisAlignment.Center, OverflowX=Overflow.Auto };
            var apply=new PrimaryButton { Text="Apply keys" };
            var cancel=new Button { Text="Cancel" };
            var all=new Button { Text="All keys", ToolTip="Select every key in this clip and channel" };
            var reset=new Button { Text="Reset", ToolTip="Discard changes on all three axes" };
            var numeric=new TextBox { Width=88, Watermark=edit.IsRotation ? "Degrees" : "Value",
                AccessibleName="Curve value",ToolTip="Enter a number. Press Enter to add it to selected keys." };
            var offset=new Button { Text="Offset", ToolTip="Add this amount to selected keys" };
            var set=new Button { Text="Set value", ToolTip="Set all selected keys to this value" };
            string unit=edit.IsRotation ? "°" : "";
            void Adjust(bool relative)
            {
                if (!float.TryParse(numeric.Text?.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float value)
                    || !float.IsFinite(value))
                {
                    status.Text="Enter a finite number";
                    return;
                }
                try { graph.Adjust(value,relative); }
                catch (InvalidOperationException ex) { status.Text=ex.Message; }
            }
            offset.Click+=(_,_)=>Adjust(true);
            set.Click+=(_,_)=>Adjust(false);
            numeric.KeyDown+=(_,e)=>
            {
                if (e.Key!=Key.Enter) return;
                e.Handled=true;
                Adjust(true);
            };
            var axes=new Button[3];
            void Axis(int axis)
            {
                for (int i=0;i<3;i++) EditorIcons.Active(axes[i],i==axis);
                graph.Bind(axis,motion.LocalCurve(bone,channel,clip,axis));
            }
            graph.Changed=()=>
            {
                offset.IsEnabled=set.IsEnabled=graph.SelectedCount>0;
                status.Text=$"{graph.SelectedCount} selected   ·   {graph.Time} ms   ·   {"XYZ"[graph.Axis]} {graph.Value:G6}{unit}";
            };
            for (int i=0;i<3;i++)
            {
                int axis=i;
                axes[i]=new Button { Text="XYZ"[axis].ToString() };
                axes[i].Click+=(_,_)=>Axis(axis);
                bar.Children.Add(axes[i]);
            }
            Axis(0);
            all.Click+=(_,_)=>graph.SelectAll();
            reset.Click+=(_,_)=>graph.Reset(motion.BeginCurveEdit(bone,channel,clip),start);
            apply.Click+=(_,_)=>dialog.Accept(true);
            cancel.Click+=(_,_)=>dialog.Accept(false);
            bar.Children.Add(all);
            bar.Children.Add(reset);
            bar.Children.Add(apply);
            bar.Children.Add(cancel);
            bar.Children.Add(status);
            var hint=new Label { Text="Click to insert   ·   Shift+click to toggle keys   ·   Drag vertically" };
            var tools=new StackPanel { Docking=Dock.Top, Orientation=Orientation.Horizontal, Spacing=6, Padding=new(8),
                CrossAxisAlignment=CrossAxisAlignment.Center, OverflowX=Overflow.Auto, Children={numeric,offset,set,hint} };
            dialog.Content=new DockPanel { Children={tools,bar,graph} };
            var result=await dialog.ShowDialogAsync<bool>(_owner);
            if (!result.IsAccepted || !result.Value || _document!=doc || doc.Motion!=motion) return;
            if (!doc.ApplyCurve(graph.Edit)) return;
            _view.UpdateKeys(doc.Motion,graph.Time);
            UpdateEditBar();
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or OverflowException)
        { _editStatus.Text=ex.Message; }
    }

    private sealed class PoseGraph : InteractiveControl
    {
        public required MdxMotion.CurveEdit Edit;
        private int Duration=>Edit.Duration;
        public int Axis,Time;
        public float Value=>Edit.Sample(Time)[Axis];
        public int SelectedCount=>_selected.Count;
        public Action? Changed;
        private readonly HashSet<int> _selected=[];
        private readonly List<(int Key,float Value)> _drag=[];
        private Func<int,float> _original=null!;
        private double _bottom,_range;
        private float _pressY;
        private Point[] _lines=[];
        private float WidthOfPlot=>Math.Max(1,LocalBounds.Width-98);
        private float HeightOfPlot=>Math.Max(1,LocalBounds.Height-58);
        private float X(int time)=>76+WidthOfPlot*(time/(float)Math.Max(Duration,1));
        private float Y(float value)=>18+HeightOfPlot*(float)(1-(value-_bottom)/_range);

        public void Reset(MdxMotion.CurveEdit edit,int time)
        {
            _selected.Clear();
            Edit=edit;
            Time=time;
            Fit();
        }

        public void Adjust(float amount,bool relative)
        {
            Edit.AdjustValues(_selected,Axis,amount,relative);
            int index=Edit.LowerBound(Time);
            if (!_selected.Contains(index) || Edit.TimeAt(index)!=Time) Time=Edit.TimeAt(_selected.Min());
            Fit();
        }

        public void SelectAll()
        {
            for (int i=0;i<Edit.Count;i++) _selected.Add(i);
            Changed?.Invoke();
            InvalidateVisual();
        }

        public void Bind(int axis,Func<int,float> original)
        {
            _original=original;
            Axis=axis;
            Fit();
        }

        private void Fit()
        {
            double min=Value,max=Value;
            for (int i=0;i<Edit.Count;i++)
            {
                float v=Edit.ValueAt(i)[Axis], old=_original(Edit.TimeAt(i));
                min=Math.Min(min,Math.Min(old,v));
                max=Math.Max(max,Math.Max(old,v));
            }
            double pad=Math.Max(Edit.IsRotation ? 15 : .5,(max-min)*.15);
            _bottom=min-pad;
            _range=max-min+2*pad;
            Changed?.Invoke();
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size size)=>ResolveSize(new Size(600,300),size);
        protected override void DrawContent(Graphics g)
        {
            g.Save();
            g.ClipRect(LocalBounds);
            g.FillRectangle(LocalBounds,new Color(18,24,34));
            var tint=new Color(172,190,212);
            var line=new Color(49,64,82);
            var accent=Axis switch { 0=>new Color(255,120,105),1=>new Color(88,221,153),_=>new Color(111,175,255) };
            void LabelAt(string text,float x,float y)=>g.DrawText(text,new Rectangle(x,y,74,20),tint,EffectiveFont,
                HorizontalContentAlignment.Center,VerticalContentAlignment.Center);
            for (int i=0;i<=4;i++)
            {
                float y=18+HeightOfPlot*i/4;
                LabelAt((_bottom+_range*(4-i)/4).ToString("G4"),0,y-10);
                g.DrawLine(new Point(76,y),new Point(76+WidthOfPlot,y),line,1);
                int ms=(int)(Duration*(long)i/4);
                float x=X(ms);
                g.DrawLine(new Point(x,18),new Point(x,18+HeightOfPlot),line,1);
                LabelAt(ms.ToString(),x-37,20+HeightOfPlot);
            }
            int steps=(int)Math.Clamp(WidthOfPlot,1,2048);
            if (_lines.Length!=steps*2) _lines=new Point[steps*2];
            void Curve(bool original,Color color,float width)
            {
                float Sample(int ms)=>original ? _original(ms) : Edit.Sample(ms)[Axis];
                Point last=new(X(0),Y(Sample(0)));
                for (int i=1;i<=steps;i++)
                {
                    int ms=(int)(Duration*(long)i/steps);
                    _lines[2*i-2]=last;
                    last=new Point(X(ms),Y(Sample(ms)));
                    _lines[2*i-1]=last;
                }
                g.DrawLines(_lines,color,width);
            }
            Curve(true,new Color(106,122,142),1);
            Curve(false,accent,2);
            var gold=new Color(255,201,97);
            float previous=-10;
            for (int i=0;i<Edit.Count;i++)
            {
                float x=X(Edit.TimeAt(i));
                bool selected=_selected.Contains(i);
                if (x-previous<(selected ? 1 : 2)) continue;
                float r=selected ? 5 : 3;
                g.FillRectangle(new Rectangle(x-r,Y(Edit.ValueAt(i)[Axis])-r,2*r,2*r),selected ? gold : tint);
                previous=x;
            }
            g.DrawRectangle(new Rectangle(X(Time)-6,Y(Value)-6,12,12),gold,1);
            g.Restore();
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button!=MouseButton.Left || _drag.Count!=0) return;
            var origin=GetAbsolutePosition();
            float x=e.Location.X-origin.X, y=e.Location.Y-origin.Y;
            if (x<69 || x>83+WidthOfPlot || y<11 || y>25+HeightOfPlot) return;
            int ms=(int)Math.Round(Math.Clamp((x-76)/WidthOfPlot,0,1)*(double)Duration);
            int i=Edit.LowerBound(ms);
            if (i>0 && (i==Edit.Count || Math.Abs(X(Edit.TimeAt(i-1))-x)<Math.Abs(X(Edit.TimeAt(i))-x))) i--;
            bool hit=i<Edit.Count && Math.Abs(X(Edit.TimeAt(i))-x)<7;
            bool toggle=e.Modifiers.HasFlag(KeyModifiers.Shift);
            if (hit)
            {
                Time=Edit.TimeAt(i);
                if (toggle)
                {
                    if (!_selected.Add(i)) _selected.Remove(i);
                    Changed?.Invoke();
                    InvalidateVisual();
                    return;
                }
                if (!_selected.Contains(i)) { _selected.Clear(); _selected.Add(i); }
            }
            else
            {
                if (toggle) return;
                Time=ms;
                i=Edit.Insert(ms);
                double value=_bottom+_range*(1-Math.Clamp((y-18)/HeightOfPlot,0,1));
                Edit.SetValue(i,Axis,(float)Math.Clamp(value,-float.MaxValue,float.MaxValue));
                _selected.Clear();
                _selected.Add(i);
            }
            _pressY=e.Location.Y;
            foreach (int key in _selected) _drag.Add((key,Edit.ValueAt(key)[Axis]));
            CaptureMouse();
            Changed?.Invoke();
            InvalidateVisual();
        }

        private void Drag(float y)
        {
            double delta=(_pressY-y)*_range/HeightOfPlot;
            foreach (var (_,value) in _drag)
                if (Math.Abs(value+delta)>float.MaxValue) return;
            foreach (var (index,value) in _drag) Edit.SetValue(index,Axis,(float)(value+delta));
            Changed?.Invoke();
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseMoveEventArgs e)
        {
            if (_drag.Count!=0) Drag(e.Location.Y);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (_drag.Count==0 || e.Button!=MouseButton.Left) return;
            Drag(e.Location.Y);
            _drag.Clear();
            ReleaseMouseCapture();
            Fit();
        }

        protected override void OnPointerCanceled(PointerCancelEventArgs e)
        {
            foreach (var (index,value) in _drag) Edit.SetValue(index,Axis,value);
            _drag.Clear();
            Fit();
        }
    }
}
