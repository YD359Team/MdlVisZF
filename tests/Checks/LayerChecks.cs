using MdlVisZF.Core;

internal static class LayerChecks
{
    private static PreviewTexture Pixel(byte value,byte alpha) =>
        PreviewTexture.Read(new MemoryStream([0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,32,40,value,value,value,alpha]));

    public static void Run()
    {
        var model=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        foreach (var mode in Enum.GetValues<LayerFilter>())
            model.CreateMaterial(0,[new(new(0,"A.blp",0)),new(new(0,"B.blp",0),mode)]);
        using var stream=new MemoryStream(model.ExportGeometry());
        var assets=ModelAssets.Read(stream,MdxIndex.Read(stream));
        int[] expected=[128,128,104,208,144,40,80];
        var bottom=Pixel(80,255);
        var top=Pixel(128,128);
        foreach (var mode in Enum.GetValues<LayerFilter>())
        {
            uint material=(uint)mode+1;
            int slot=assets.PreviewTextureId(material);
            var images=new Dictionary<int,PreviewTexture>{{slot,bottom},{slot+1,top}};
            int budget=2;
            var image=assets.Composite(material,images,0,ref budget);
            if (image==null || image.Pixels.Span[0]!=expected[(int)mode] || image.Pixels.Span[3]!=255 ||
                !assets.PreviewIds.Contains(slot+1) || !assets.IsPreviewTexture(slot+1) || budget!=0 ||
                assets.Composite(material,images,0,ref budget)!=null)
                throw new Exception($"Layer preview failed for {mode}.");
            images.Remove(slot+1);
            budget=2;
            if (assets.Composite(material,images,0,ref budget)!=null || budget!=2)
                throw new Exception("Partial stack must fall back to base.");
        }
        Console.WriteLine("Verified seven static layer filters, image discovery and preview budget.");
    }

    public static void Team(ModelDocument model)
    {
        uint id=model.CreateMaterial(0,[new(new(1,"",0)),new(new(0,"Mask.blp",3),LayerFilter.Blend,0,.5f)]);
        using var stream=new MemoryStream(model.ExportGeometry());
        var assets=ModelAssets.Read(stream,MdxIndex.Read(stream));
        var images=new Dictionary<int,PreviewTexture>{{assets.PreviewTextureId(id),Pixel(0,255)}};
        int budget=4;
        var red=assets.Composite(id,images,0xff0000,ref budget);
        var blue=assets.Composite(id,images,0x0000ff,ref budget);
        if (red==null || blue==null || !red.Pixels.Span.SequenceEqual(new byte[]{128,0,0,255}) ||
            !blue.Pixels.Span.SequenceEqual(new byte[]{0,0,128,255}) || budget!=0)
            throw new Exception("Team mask or opacity failed.");
    }
}
