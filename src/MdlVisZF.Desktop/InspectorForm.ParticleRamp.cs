using System.Globalization;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private async Task<ParticleRamp?> EditRamp(ParticleRamp ramp)
    {
        var window=new Form { Title="Particle lifetime", Size=new Size(520,400),
            WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var body=new StackPanel { Spacing=10,Padding=new(16),OverflowY=Overflow.Auto };
        window.Content=body;
        StackPanel Row()
        {
            var row=new StackPanel { Orientation=Orientation.Horizontal,Spacing=8,OverflowX=Overflow.Auto };
            body.Children.Add(row);
            return row;
        }
        var header=Row();
        foreach (var title in new[]{"Stage","Color","Alpha 0–255","Size"})
            header.Children.Add(new Label { Text=title,Width=100 });
        var colors=new ColorPicker[3];
        var alpha=new TextBox[3];
        var sizes=new TextBox[3];
        string[] names=["Birth","Middle","End"];
        for (int i=0;i<3;i++)
        {
            var row=Row();
            row.Children.Add(new Label { Text=names[i],Width=100 });
            row.Children.Add(colors[i]=new ColorPicker { AccessibleName=names[i]+" color",Width=100,Height=32,
                AllowAlpha=false,ShowSpectrum=true,ShowHex=true });
            row.Children.Add(alpha[i]=new TextBox { AccessibleName=names[i]+" alpha",Width=100 });
            row.Children.Add(sizes[i]=new TextBox { AccessibleName=names[i]+" size",Width=100 });
        }
        var timing=Row();
        timing.Children.Add(new Label { Text="Middle (0–1)" });
        var middle=new TextBox { Width=72,AccessibleName="Middle time" };
        timing.Children.Add(middle);
        string[] modes=["Blend","Additive","Modulate","Modulate 2×","Alpha key"];
        var filter=new Button();
        timing.Children.Add(filter);
        int mode=0;
        void SetMode(int index)
        {
            mode=index;
            filter.Text="Mode · "+((uint)index<modes.Length ? modes[index] : "Unknown");
        }
        filter.Click+=(_,_)=>SetMode((uint)mode<modes.Length ? (mode+1)%modes.Length : 0);
        static byte Channel(float c)=>(byte)MathF.Round(c*255);
        static Color Rgb(Vector4 c)=>new(Channel(c.X),Channel(c.Y),Channel(c.Z));
        void Set(ParticleRamp value)
        {
            SetMode(value.Filter);
            middle.Text=value.Middle.ToString("R",CultureInfo.InvariantCulture);
            Vector4[] tints=[value.Birth,value.Peak,value.End];
            for (int i=0;i<3;i++)
            {
                colors[i].Value=Rgb(tints[i]);
                alpha[i].Text=Channel(tints[i].W).ToString(CultureInfo.InvariantCulture);
                sizes[i].Text=value.Sizes[i].ToString("R",CultureInfo.InvariantCulture);
            }
        }
        Set(ramp);
        var presets=Row();
        void Preset(string label,ParticleRamp value)
        {
            var b=new Button { Text=label };
            b.Click+=(_,_)=>Set(value);
            presets.Children.Add(b);
        }
        Preset("Original",ramp);
        Preset("Embers",new(1,.35f,new(1,.95f,.45f,1),new(1,.25f,0,.8f),new(.4f,0,0,0),new(4,2,.25f)));
        Preset("Frost",new(1,.2f,new(1,1,1,0),new(.25f,.8f,1,1),new(.15f,.25f,1,0),new(.5f,5,2)));
        Preset("Smoke",new(0,.3f,new(.25f,.25f,.25f,0),new(.5f,.5f,.5f,.6f),new(.8f,.8f,.8f,0),new(2,6,14)));
        var status=new Label { Text="Middle is a fraction of the particle lifetime." };
        body.Children.Add(status);
        var actions=Row();
        var apply=new Button { Text="Apply style" };
        var cancel=new Button { Text="Cancel" };
        actions.Children.Add(apply);
        actions.Children.Add(cancel);
        EditorIcons.Active(apply,true);
        cancel.Click+=(_,_)=>window.Accept(false);
        ParticleRamp? result=null;
        static float Read(TextBox box)=>float.Parse((box.Text ?? "").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
        Vector4 Tint(int i,Vector4 original)
        {
            var color=colors[i].Value;
            float opacity=byte.Parse(alpha[i].Text ?? "",CultureInfo.InvariantCulture)/255f;
            // Preserve float RGB precision when only alpha or size changed.
            return color.Equals(Rgb(original)) ? original with { W=opacity } :
                new Vector4(color.R/255f,color.G/255f,color.B/255f,opacity);
        }
        apply.Click+=(_,_)=>{
            try
            {
                var values=new Vector3(Read(sizes[0]),Read(sizes[1]),Read(sizes[2]));
                var value=new ParticleRamp(mode,Read(middle),Tint(0,ramp.Birth),Tint(1,ramp.Peak),Tint(2,ramp.End),values);
                value.Validate();
                result=value;
                window.Accept(true);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException)
            { status.Text="Use alpha 0–255, size ≥ 0 and middle time 0–1."; }
        };
        await window.ShowDialogAsync<bool>(_owner);
        return result;
    }
}
