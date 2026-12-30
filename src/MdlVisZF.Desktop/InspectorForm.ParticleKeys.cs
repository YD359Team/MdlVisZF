using System.Globalization;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private void ParticleKeyPanel(ModelDocument doc,int index,StackPanel body,Action changed)
    {
        var channel=new Button { ToolTip="Choose an animated particle property" };
        var value=new TextBox { Width=84,AccessibleName="Particle key value" };
        var previous=new Button { Text="‹",ToolTip="Previous effect key" };
        var next=new Button { Text="›",ToolTip="Next effect key" };
        var status=new Label();
        var time=new TextBox { Width=80,AccessibleName="Effect time in milliseconds",ToolTip="Milliseconds from the start of this clip" };
        var jump=new Button { Text="Go",ToolTip="Seek to exact millisecond" };
        var absolute=new Label();
        var insert=new Button { Text="Set FX key",ToolTip="Insert or update at the playhead" };
        var delete=new Button { Text="Delete key" };
        var controls=ToolGroup();
        controls.Children.Add(channel);
        controls.Children.Add(value);
        body.Children.Add(controls);
        var navigation=ToolGroup();
        navigation.Children.Add(previous);
        navigation.Children.Add(status);
        navigation.Children.Add(next);
        body.Children.Add(navigation);
        var commands=ToolGroup();
        commands.Children.Add(insert);
        commands.Children.Add(delete);
        body.Children.Add(commands);
        var timing=ToolGroup();
        timing.Children.Add(time);
        timing.Children.Add(jump);
        timing.Children.Add(absolute);
        body.Children.Add(timing);

        int loadedClip=-1;
        int[] times=[];
        int before=-1,after=0;
        string Name(ParticleChannel property)=>property==ParticleChannel.Rate && doc.Particles[index].Squirt ?
            "Burst count" : property.ToString();

        void Refresh()
        {
            int clip=_view.ClipIndex;
            long ms=_view.FrameMs;
            channel.Text=Name(_particleChannel)+" ▾";
            previous.IsEnabled=next.IsEnabled=value.IsEnabled=insert.IsEnabled=delete.IsEnabled=false;
            absolute.Text=ms<0 || _view.Playing ? "" : $"MDX {doc.Motion.Clips[clip].Start+ms}";
            time.Text=Math.Max(ms,0).ToString(CultureInfo.InvariantCulture);
            try
            {
                if (loadedClip!=clip)
                {
                    _view.MarkEffectKeys([]);
                    times=doc.ParticleKeys(index,_particleChannel,clip).Select(k=>k.Milliseconds).ToArray();
                    _view.MarkEffectKeys(times);
                    loadedClip=clip;
                }
                if (_view.Playing) { status.Text="Pause to edit"; return; }
                int at=ms>int.MaxValue ? ~times.Length : Array.BinarySearch(times,(int)ms);
                before=(at>=0 ? at : ~at)-1;
                after=at>=0 ? at+1 : ~at;
                previous.IsEnabled=before>=0;
                next.IsEnabled=after<times.Length;
                if (ms<0) { status.Text="Choose a frame"; return; }
                bool exact=at>=0;
                status.Text=$"{ms} ms · {(exact?"Key":"Frame")}";
                value.Text=doc.ParticleValue(index,_particleChannel,clip,ms).ToString("R",CultureInfo.InvariantCulture);
                value.IsEnabled=insert.IsEnabled=true;
                delete.IsEnabled=exact;
            }
            catch (InvalidOperationException ex) { value.Text=""; status.Text=ex.Message; }
        }
        channel.Click+=(_,_)=>{
            List<MenuItem> options=[];
            foreach (var property in Enum.GetValues<ParticleChannel>())
            {
                var item=new MenuItem { Text=Name(property) };
                item.Click+=(_,_)=>{ _particleChannel=property; loadedClip=-1; Refresh(); };
                options.Add(item);
            }
            Popup(channel,options);
        };
        previous.Click+=(_,_)=>_view.JumpTo(times[before]);
        next.Click+=(_,_)=>_view.JumpTo(times[after]);
        jump.Click+=(_,_)=>{
            var clip=doc.Motion.Clips[_view.ClipIndex];
            if (long.TryParse(time.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out long ms) &&
                ms>=0 && ms<=clip.End-clip.Start) _view.JumpTo(ms);
            else _editStatus.Text=$"Enter 0–{clip.End-clip.Start} ms from the clip start";
        };
        void Commit(bool remove)
        {
            if (_document!=doc || _view.Playing || _view.FrameMs<0) return;
            try
            {
                float? n=remove ? null : float.Parse((value.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
                doc.SetParticleKey(index,_particleChannel,_view.ClipIndex,_view.FrameMs,n);
                changed();
                _view.PreviewParticle(index);
                UpdateEditBar();
                loadedClip=-1;
                Refresh();
                _editStatus.Text=$"{Name(_particleChannel)} · {_view.FrameMs} ms · {(remove?"Key deleted":"Key saved")}";
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or InvalidDataException)
            { _editStatus.Text=ex.Message; }
        }
        insert.Click+=(_,_)=>Commit(false);
        delete.Click+=(_,_)=>Commit(true);
        _view.FrameChanged=Refresh;
        Refresh();
    }
}
