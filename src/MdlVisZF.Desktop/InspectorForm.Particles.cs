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
        _properties.Children.Add(new Label { Text = fx.Animated ? "Play clip for animated fields" :
            $"Emitter · parent {fx.Parent}" });
        TextBox Field(string title,float v)
        {
            var input = new TextBox { Text = v.ToString("R",CultureInfo.InvariantCulture), Width = 96 };
            _properties.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4,
                Children = { new Label { Text = title, Width = 102 }, input } });
            return input;
        }
        var speed = Field("Speed",fx.Speed);
        var rate = Field("Rate / s",fx.Rate);
        var life = Field("Life (s)",fx.Life);
        var gravity = Field("Gravity",fx.Gravity);
        var angle = Field("Latitude",fx.Latitude);
        var variation = Field("Variation",fx.Variation);
        var length = Field("Length",fx.Length);
        var width = Field("Width",fx.Width);
        var texture = Field("Texture ID",fx.Texture);
        static float Read(TextBox box) => float.Parse((box.Text ?? "").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
        apply.Click += (_,_) =>
        {
            if (_document != doc) return;
            try
            {
                doc.EditParticle(index,fx with { Speed=Read(speed), Rate=Read(rate), Life=Read(life),
                    Gravity=Read(gravity), Latitude=Read(angle), Variation=Read(variation),
                    Length=Read(length), Width=Read(width), Texture=int.Parse(texture.Text ?? "",CultureInfo.InvariantCulture) });
                fx = doc.Particles[index];
                RefreshParticleTextures();
                _view.PreviewParticle(index,running);
                UpdateEditBar();
                _editStatus.Text = "Emitter updated";
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or InvalidDataException)
            { _editStatus.Text = ex.Message; }
        };
    }
}
