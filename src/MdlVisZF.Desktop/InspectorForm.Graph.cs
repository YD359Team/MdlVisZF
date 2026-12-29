using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Base;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;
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
            var keys=motion.LocalKeys(bone,channel,clip);
            var duration=checked((int)(motion.Clips[clip].End-motion.Clips[clip].Start));
            var graph=new PoseGraph { Docking=Dock.Fill,Duration=duration,Keys=keys };
            var dialog=new Form { Title=$"Graph · {channel} · {motion.Clips[clip].Name}",Size=new Size(720,410),
                WindowStartupLocation=WindowStartupLocation.CenterOwner };
            var status=new Label();
            var bar=new StackPanel { Docking=Dock.Bottom,Orientation=Orientation.Horizontal,Spacing=6,Padding=new(8) };
            var apply=new PrimaryButton { Text="Apply key" };
            var cancel=new Button { Text="Cancel" };
            var axes=new Button[3];
            void Axis(int axis)
            {
                for (int i=0;i<3;i++) EditorIcons.Active(axes[i],i==axis);
                graph.Bind(axis,(int)Math.Clamp(_view.FrameMs,0,duration),
                    motion.LocalCurve(bone,channel,clip,axis));
            }
            graph.Changed=()=>status.Text=$"{graph.Time} ms   ·   {"XYZ"[graph.Axis]} {graph.Value:G6}";
            for (int i=0;i<3;i++)
            {
                int axis=i;
                axes[i]=new Button { Text="XYZ"[axis].ToString() };
                axes[i].Click+=(_,_)=>Axis(axis);
                bar.Children.Add(axes[i]);
            }
            Axis(0);
            apply.Click+=(_,_)=>dialog.Accept(true);
            cancel.Click+=(_,_)=>dialog.Accept(false);
            bar.Children.Add(apply);
            bar.Children.Add(cancel);
            bar.Children.Add(status);
            dialog.Content=new DockPanel { Children={bar,graph} };
            var result=await dialog.ShowDialogAsync<bool>(_owner);
            if (!result.IsAccepted || !result.Value || _document!=doc || doc.Motion!=motion) return;
            var value=motion.LocalValue(bone,channel,clip,graph.Time);
            value[graph.Axis]=graph.Value;
            doc.SetKey(bone,channel,clip,graph.Time,value);
            _view.UpdateKeys(doc.Motion,graph.Time);
            UpdateEditBar();
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or OverflowException)
        { _editStatus.Text=ex.Message; }
    }

    private sealed class PoseGraph : InteractiveControl
    {
        public int Duration;
        public int[] Keys=[];
        public int Axis,Time;
        public float Value;
        public Action? Changed;
        private Func<int,float> _sample=null!;
        private double _bottom,_range;
        private bool _drag;
        private float WidthOfPlot=>Math.Max(1,LocalBounds.Width-98);
        private float HeightOfPlot=>Math.Max(1,LocalBounds.Height-58);
        private float X(int time)=>76+WidthOfPlot*(time/(float)Math.Max(Duration,1));
        private float Y(float value)=>18+HeightOfPlot*(float)(1-(value-_bottom)/_range);

        public void Bind(int axis,int time,Func<int,float> sample)
        {
            _sample=sample;
            Axis=axis;
            Time=time;
            Value=sample(time);
            double min=Value,max=Value;
            foreach (int key in Keys)
            {
                float v=sample(key);
                min=Math.Min(min,v);
                max=Math.Max(max,v);
            }
            double pad=Math.Max(.5,(max-min)*.15);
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
            Point last=new(X(0),Y(_sample(0)));
            int steps=(int)Math.Clamp(WidthOfPlot,1,2048);
            for (int i=1;i<=steps;i++)
            {
                int ms=(int)(Duration*(long)i/steps);
                Point point=new(X(ms),Y(_sample(ms)));
                g.DrawLine(last,point,accent,2);
                last=point;
            }
            float previous=-10;
            foreach (int key in Keys)
            {
                float x=X(key);
                if (x-previous<2) continue;
                g.FillRectangle(new Rectangle(x-3,Y(_sample(key))-3,6,6),tint);
                previous=x;
            }
            var gold=new Color(255,201,97);
            g.DrawLine(new Point(X(Time),Y(_sample(Time))),new Point(X(Time),Y(Value)),gold,1);
            g.DrawRectangle(new Rectangle(X(Time)-5,Y(Value)-5,10,10),gold,2);
            g.Restore();
        }

        private void Pick(Point location)
        {
            var origin=GetAbsolutePosition();
            float x=location.X-origin.X;
            float y=location.Y-origin.Y;
            int ms=(int)Math.Round(Math.Clamp((x-76)/WidthOfPlot,0,1)*(double)Duration);
            int i=Array.BinarySearch(Keys,ms);
            if (i<0) i=~i;
            if (i>0 && (i==Keys.Length || Math.Abs(X(Keys[i-1])-x)<Math.Abs(X(Keys[i])-x))) i--;
            Time=i<Keys.Length && Math.Abs(X(Keys[i])-x)<7 ? Keys[i] : ms;
            Value=(float)(_bottom+_range*(1-Math.Clamp((y-18)/HeightOfPlot,0,1)));
            Changed?.Invoke();
            InvalidateVisual();
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button!=MouseButton.Left) return;
            _drag=true;
            CaptureMouse();
            Pick(e.Location);
        }
        protected override void OnMouseMove(MouseMoveEventArgs e) { if (_drag) Pick(e.Location); }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (!_drag) return;
            _drag=false;
            ReleaseMouseCapture();
        }
        protected override void OnPointerCanceled(PointerCancelEventArgs e) => _drag=false;
    }
}
