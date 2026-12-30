using System.Globalization;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Tree;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly List<TreeNode> _fxNodes = [];
    private bool _showParticleKeys;
    private ParticleChannel _particleChannel;

    private void AddEmitter()
    {
        if (_document == null) { _editStatus.Text = "Open an editable model first"; return; }
        var entry = _tree.SelectedNode?.Content as Entry;
        var joint = entry?.Kind == Kind.Joint ? _view.Motion?.Nodes[entry.Id] : null;
        var pivot = joint?.Pivot ?? (_activeMesh < 0 ? Vector3.Zero : _document.Position(_activeMesh));
        try
        {
            RefreshEmitter(_document.AddParticle(pivot,joint?.Id ?? -1,Math.Max(0,TextureTarget(entry))));
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
        { _editStatus.Text = ex.Message; }
    }

    private void RefreshEmitter(int index)
    {
        RebuildScene(-1);
        RefreshParticleTextures();
        _showOutline?.Invoke();
        _showProperties?.Invoke();
        if ((uint)index >= _fxNodes.Count) return;
        var node = _fxNodes[index];
        node.ExpandAncestors();
        _tree.SelectedNode = node;
    }

    private void RefreshParticleTextures()
    {
        if (_document == null || _assets == null) return;
        var previous = _assets.PreviewIds.ToArray();
        _assets.SetParticleTextures(_document.Particles);
        if (_assets.PreviewIds.SequenceEqual(previous)) return;
        ApplyPack();
    }

    private void ParticleProperties(int index)
    {
        var doc = _document!;
        var fx = doc.Particles[index];
        _view.PreviewParticle(index);
        var apply = new Button { Text = "Apply FX" };
        var play = new Button { Text = "Play FX" };
        bool running = false;
        var style=new Button { Text="Style…",ToolTip="Lifetime colors, alpha, size and blending" };
        style.Click+=async (_,_)=>{
            var ramp=await EditRamp(fx.Ramp);
            if (ramp==null || _document!=doc || doc.Particles[index]!=fx) return;
            try
            {
                doc.EditParticle(index,fx with { Ramp=ramp });
                fx=doc.Particles[index];
                _view.PreviewParticle(index,running);
                UpdateEditBar();
                _editStatus.Text="Particle style updated";
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            { _editStatus.Text=ex.Message; }
        };
        play.Click += (_,_) =>
        {
            running = !running;
            play.Text = running ? "Stop FX" : "Play FX";
            _view.PreviewParticle(index,running);
        };
        _properties.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4,
            Children = { apply, play, style } });
        var mode=fx.Display;
        bool squirt=fx.Squirt;
        var shape=new Button { ToolTip="Head, Tail or Both · Apply FX to save" };
        var flow=new Button { ToolTip="Stream per second or burst at each rate key · Apply FX to save" };
        var keys=new Button { Text="FX keys", ToolTip="Edit this emitter at the playhead", IsEnabled=_view.Motion?.Clips.Count>0 };
        var modes=ToolGroup();
        modes.Children.Add(shape);
        modes.Children.Add(flow);
        modes.Children.Add(keys);
        _properties.Children.Add(modes);
        var keyPanel=new StackPanel { Spacing=5,IsVisible=false };
        var fields=new StackPanel { Spacing=5 };
        _properties.Children.Add(keyPanel);
        _properties.Children.Add(fields);
        var hint=new Label();
        fields.Children.Add(hint);
        var rateLabel=new Label { Width=102 };
        TextBox Field(string title,float v)
        {
            var input = new TextBox { Text = v.ToString("R",CultureInfo.InvariantCulture), Width = 96,
                AccessibleName="Particle "+title };
            var row=ToolGroup();
            row.Children.Add(title=="Rate" ? rateLabel : new Label { Text=title, Width=102 });
            row.Children.Add(input);
            fields.Children.Add(row);
            return input;
        }
        var tail = Field("Tail (s)",fx.TailLength);
        var rate = Field("Rate",fx.Rate);
        var speed = Field("Speed",fx.Speed);
        var life = Field("Life (s)",fx.Life);
        var gravity = Field("Gravity",fx.Gravity);
        var angle = Field("Latitude",fx.Latitude);
        var variation = Field("Variation",fx.Variation);
        var length = Field("Length",fx.Length);
        var width = Field("Width",fx.Width);
        var texture = Field("Texture ID",fx.Texture);
        static float Read(TextBox box) => float.Parse((box.Text ?? "").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
        void RefreshModes()
        {
            shape.Text=mode+" ›";
            flow.Text=squirt?"Burst ›":"Stream ›";
            rateLabel.Text=squirt?"Burst count":"Rate / s";
            bool pending=mode!=fx.Display || squirt!=fx.Squirt;
            keys.IsEnabled=!pending && _view.Motion?.Clips.Count>0;
            hint.Text=pending ? "Apply FX to save the mode" :
                fx.Animated ? "Play a clip for animated fields" : $"Emitter · parent {fx.Parent}";
        }
        shape.Click+=(_,_)=>{
            mode=mode switch { ParticleDisplay.Head=>ParticleDisplay.Tail,ParticleDisplay.Tail=>ParticleDisplay.Both,_=>ParticleDisplay.Head };
            if (mode!=ParticleDisplay.Head && tail.Text=="0") tail.Text="0.12";
            RefreshModes();
        };
        flow.Click+=(_,_)=>{ squirt=!squirt; RefreshModes(); };
        RefreshModes();
        void ShowKeys(bool show)
        {
            _showParticleKeys=keyPanel.IsVisible=show;
            fields.IsVisible=shape.IsVisible=flow.IsVisible=play.IsVisible=apply.IsVisible=!show;
            keys.Text=show?"Base fields":"FX keys";
            if (!show)
            {
                _view.FrameChanged=null;
                _view.MarkEffectKeys([]);
                RefreshModes();
                return;
            }
            running=false;
            play.Text="Play FX";
            _view.PreviewParticle(index);
            _view.Pause();
            if (_view.FrameMs<0) _view.JumpTo(0);
            keyPanel.Children.Clear();
            ParticleKeyPanel(doc,index,keyPanel,()=>fx=doc.Particles[index]);
        }
        keys.Click+=(_,_)=>ShowKeys(!keyPanel.IsVisible);
        if (_showParticleKeys && keys.IsEnabled && _view.FrameMs>=0) ShowKeys(true);
        apply.Click += (_,_) =>
        {
            if (_document != doc) return;
            try
            {
                doc.EditParticle(index,fx with { Display=mode,TailLength=Read(tail),Squirt=squirt,Speed=Read(speed), Rate=Read(rate), Life=Read(life),
                    Gravity=Read(gravity), Latitude=Read(angle), Variation=Read(variation),
                    Length=Read(length), Width=Read(width), Texture=int.Parse(texture.Text ?? "",CultureInfo.InvariantCulture) });
                fx = doc.Particles[index];
                RefreshParticleTextures();
                RefreshModes();
                _view.PreviewParticle(index,running);
                UpdateEditBar();
                _editStatus.Text = "Emitter updated";
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or InvalidDataException)
            { _editStatus.Text = ex.Message; }
        };
    }
}
