using System.Numerics;
using MdlVisZF.Core;
using SkiaSharp;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    internal static void CheckScreenshots()
    {
        var view=new WireView();
        var bounds=new Rectangle(0,0,512,320);
        try { view.CaptureModel(bounds,false,true); throw new Exception("Empty screenshot accepted"); }
        catch (InvalidOperationException) { }

        var doc=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        view.SetMotion(doc.Motion);
        view.SetMeshes([..doc.Meshes],doc.Meshes,true,doc);
        view.JumpTo(320);
        var full=view.CaptureModel(bounds,false,false);
        var image=PreviewTexture.Read(new MemoryStream(full.Bytes));
        if (image.Width!=512 || image.Height!=320 || image.Pixels.Span[3]!=0)
            throw new Exception("Expected a transparent viewport-size PNG");
        var pixels=image.Pixels.Span;
        int partial=0,solid=0;
        for (int i=3;i<pixels.Length;i+=4)
        {
            if (pixels[i]==255) solid++;
            else if (pixels[i]>0) partial++;
        }
        if (partial<10 || solid<100) throw new Exception("Missing model or antialiased edges");

        var cache=view._rgba;
        view.Highlight(doc.Meshes[0]);
        view._overlay=true;
        view._frameDirty=false;
        var selected=view.CaptureModel(bounds,false,false);
        if (!selected.Bytes.SequenceEqual(full.Bytes) || view._selection!=doc.Meshes[0] ||
            view.FrameMs!=320 || view._frameDirty || view._rgba!=cache || doc.HasEdits)
            throw new Exception("Selection leaked or screenshot changed the editor");

        var cropped=view.CaptureModel(bounds,false,true);
        var png=PreviewTexture.Read(new MemoryStream(cropped.Bytes));
        var webp=view.CaptureModel(bounds,true,true);
        using var decoded=SKBitmap.Decode(webp.Bytes);
        if (decoded==null || !webp.Bytes.AsSpan(0,4).SequenceEqual("RIFF"u8) ||
            !webp.Bytes.AsSpan(8,8).SequenceEqual("WEBPVP8L"u8) ||
            decoded.Width!=png.Width || decoded.Height!=png.Height || png.Width>=image.Width ||
            decoded.GetPixel(0,0).Alpha!=0 || png.Pixels.Span[3]!=0)
            throw new Exception("Trimmed PNG and lossless WebP mismatch");
        int covered=0;
        for (int y=0;y<png.Height;y++)
        for (int x=0;x<png.Width;x++)
        {
            byte alpha=png.Pixels.Span[(y*png.Width+x)*4+3];
            if (decoded.GetPixel(x,y).Alpha!=alpha) throw new Exception("WebP lost alpha");
            if (alpha>0) covered++;
        }
        if (covered!=partial+solid) throw new Exception("Trim removed model pixels");
        view._camera.Pan(new Vector2(24,0));
        if (view.CaptureModel(bounds,false,false).Bytes.SequenceEqual(full.Bytes))
            throw new Exception("Screenshot ignored camera pan");
        view._camera.Pan(new Vector2(5000,0));
        try { view.CaptureModel(bounds,false,true); throw new Exception("Offscreen model produced a blank file"); }
        catch (InvalidOperationException) { }

        byte[] edge=[255,64,16,255, 0,0,0,0, 0,0,0,0, 0,0,0,0];
        ResolveEdges(edge,1,1);
        if (edge[0]!=255 || edge[1]!=64 || edge[2]!=16 || edge[3]!=64)
            throw new Exception("Dark fringe in transparent edge resolve");
        Console.WriteLine($"Verified transparent PNG and WebP, crop, pan and editor isolation · {covered} pixels.");
    }
}
