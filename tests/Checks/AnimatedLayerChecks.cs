using System.Numerics;
using System.Text;
using MdlVisZF.Core;

internal static class AnimatedLayerChecks
{
    internal static void Run()
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Encoding.ASCII,true);
        void Header(string tag,int count) { w.Write(Encoding.ASCII.GetBytes(tag)); w.Write(count); }
        w.Write("MDLX"u8); Header("VERS",4); w.Write(800);
        Header("TEXS",268); w.Write(new byte[268]);
        Header("MTLS",80); w.Write(80); w.Write(0); w.Write(0); Header("LAYS",1);
        w.Write(60); w.Write(2); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(1f);
        Header("KMTA",2); w.Write(1); w.Write(-1);
        w.Write(100); w.Write(1f); w.Write(200); w.Write(0f);
        Header("TXAN",52); w.Write(52);
        Header("KTAT",2); w.Write(1); w.Write(-1);
        w.Write(100); w.Write(new byte[12]); w.Write(200); w.Write(1f); w.Write(0f); w.Write(0f);
        ModelAssets Read()
        {
            stream.Position=0;
            return ModelAssets.Read(stream,MdxIndex.Read(stream));
        }
        var assets=Read();
        var clip=new MotionClip("scroll",100,200,false);
        var frame=assets.SampleMaterial(0,clip,50);
        if (!assets.HasAnimatedLayers || assets.Warning!=null || frame.Alpha!=.5f ||
            Vector2.Transform(Vector2.Zero,frame.UV)!=new Vector2(.5f,0) ||
            assets.SampleMaterial(0,clip,100).Alpha!=0 || assets.SampleMaterial(0,clip,0).Alpha!=1)
            throw new Exception("Animated material sampling failed. "+assets.Warning);
        stream.Position=stream.Length-44;
        w.Write(int.MaxValue);
        var broken=Read();
        if (broken.Warning==null || broken.PreviewTextureId(0)!=0) throw new Exception("Bad TXAN hid the diffuse bitmap.");
    }
}
