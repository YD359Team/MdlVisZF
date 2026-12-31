using System.Buffers.Binary;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Headless;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    internal static void CheckParticleRendering()
    {
        var doc=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        doc.AddParticle(default,-1,0);
        doc.EditParticle(0,doc.Particles[0] with
        {
            Squirt=true, Display=ParticleDisplay.Both, TailLength=.25f,
            Speed=40,Variation=0,Gravity=0,Latitude=0,Width=0,Length=0,Life=.5f,
            Ramp=new(0,.5f,Vector4.One,Vector4.One,Vector4.One,new Vector3(3))
        });
        doc.SetParticleKey(0,ParticleChannel.Rate,0,200,1);
        doc.SetParticleKey(0,ParticleChannel.Visibility,0,0,1);
        doc.SetParticleKey(0,ParticleChannel.Visibility,0,300,0);
        byte[] file=doc.ExportGeometry();
        int fields=file.AsSpan().IndexOf("PRE2"u8)+108;
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(fields+40),2);
        // Red head and green tail in both lifetime intervals.
        foreach (int offset in new[]{131,135,143,147})
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(fields+offset),1);
        byte[] tga=[0,0,2,0,0,0,0,0,0,0,0,0,2,0,1,0,24,32,0,0,255,0,255,0];
        using var stream=new MemoryStream(file);
        var assets=ModelAssets.Read(stream,MdxIndex.Read(stream));
        var view=new WireView();
        view.SetMotion(doc.Motion);
        view.BindParticles(assets,new() { [0]=PreviewTexture.Read(new MemoryStream(tga)) });
        const int size=128;
        view._radius=32;
        view._rgba=new byte[size*size*4];
        view._depth=new float[size*size];

        (int Red,int Green) Render(int ms,ParticleDisplay mode,float depth=float.PositiveInfinity)
        {
            Array.Clear(view._rgba);
            Array.Fill(view._depth,depth);
            view._position=view._fxClock=ms;
            view._sources=[assets.Emitters.Single() with { Display=mode }];
            view.PaintParticles(Matrix4x4.Identity,50,64,64,new Rectangle(0,0,size,size),
                new(size,size,view._rgba,view._depth,true,false));
            int red=0,green=0;
            for (int i=0;i<view._rgba.Length;i+=4)
            {
                if (view._rgba[i]>0) red++;
                if (view._rgba[i+1]>0) green++;
            }
            return (red,green);
        }

        var both=Render(500,ParticleDisplay.Both);
        byte[] pixels=[..view._rgba];
        var head=Render(500,ParticleDisplay.Head);
        var tail=Render(500,ParticleDisplay.Tail);
        if (head.Red==0 || head.Green!=0 || tail.Red!=0 || tail.Green<=head.Red ||
            both.Red!=head.Red || both.Green<=0 || both.Green>=tail.Green ||
            Render(199,ParticleDisplay.Both)!=(0,0) || Render(700,ParticleDisplay.Both)!=(0,0) ||
            Render(500,ParticleDisplay.Both,-1)!=(0,0) || Render(500,ParticleDisplay.Both)!=both ||
            !view._rgba.SequenceEqual(pixels))
            throw new Exception($"PRE2 rendering mismatch. Head {head}, tail {tail}, both {both}.");
        Console.WriteLine($"Verified PRE2 atlas, depth and reverse scrub. Head {both.Red} px, tail {both.Green} px.");
    }
}

internal sealed partial class SceneEditor
{
    internal void CheckParticleControls()
    {
        using var stream=new MemoryStream(StarterModel.Cube());
        LoadModel("fx.mdx",stream);
        AddEmitter();
        var doc=_document!;
        static IEnumerable<Button> Commands(StackPanel panel)
        {
            foreach (var child in panel.Children)
            {
                if (!child.IsVisible) continue;
                if (child is Button button) yield return button;
                if (child is StackPanel row)
                    foreach (var nested in Commands(row)) yield return nested;
            }
        }
        void Click(string caption)
        {
            _owner.UpdateLayout();
            var target=Commands(_properties).FirstOrDefault(b=>b.Text==caption && b.IsEnabled)
                ?? throw new Exception($"Missing FX command {caption} · {_editStatus.Text}");
            var origin=target.GetAbsolutePosition();
            HeadlessInput.Click(_owner,origin.X+target.ActualSize.Width/2,origin.Y+target.ActualSize.Height/2);
        }

        Click("Head ›");
        Click("Tail ›");
        Click("Stream ›");
        Click("Apply FX");
        if (doc.Particles.Single() is not { Squirt:true,Display:ParticleDisplay.Both,TailLength:>0 })
            throw new Exception("Particle mode controls");
        var baseline=doc.ExportGeometry();
        _view.SelectClip(1);
        Click("FX keys");
        _view.JumpTo(320);
        Click("Set FX key");
        if (doc.ParticleKeys(0,ParticleChannel.Rate,1).Single()!=new ParticleKey(320,20))
            throw new Exception("Particle key controls");
        _view.JumpTo(40);
        Click("›");
        if (_view.FrameMs!=320) throw new Exception("Next effect key");
        Click("Delete key");
        if (!doc.ExportGeometry().SequenceEqual(baseline)) throw new Exception("Particle key removal");
        Click("Base fields");
        Console.WriteLine("Verified particle mode and key buttons on the second clip.");
    }
}
