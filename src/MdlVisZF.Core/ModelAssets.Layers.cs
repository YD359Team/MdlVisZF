using System.Numerics;

namespace MdlVisZF.Core;

public sealed partial class ModelAssets
{
    private readonly record struct Pass(int Texture,LayerFilter Filter,float Opacity);
    private readonly Dictionary<uint,Pass[]> _stacks=[];
    private readonly HashSet<int> _layerIds=[];

    // Build once at texture binding time. Both renderers use the same UV0 image.
    public PreviewTexture? Composite(uint material,IReadOnlyDictionary<int,PreviewTexture> images,
        uint teamRgb,ref int remainingSamples)
    {
        int baseId=PreviewTextureId(material);
        if (baseId<0 || !_stacks.TryGetValue(material,out var stack)) return null;
        List<PreviewTexture.Layer> layers=[];
        int width=1,height=1;
        foreach (var pass in stack)
        {
            if ((uint)pass.Texture>=_textures.Count) return null;
            var texture=_textures[pass.Texture];
            if (!images.TryGetValue(pass.Texture,out var image))
            {
                if (texture.ReplaceableId!=1) return null;
                image=PreviewTexture.Team(teamRgb);
            }
            if ((texture.Flags&3)!=(_textures[baseId].Flags&3) && (image.Width>1 || image.Height>1))
                return null;
            width=Math.Max(width,image.Width);
            height=Math.Max(height,image.Height);
            layers.Add(new(image,pass.Filter,pass.Opacity));
        }
        int cost=checked(width*height);
        if (cost>4*1024*1024 || cost>remainingSamples/layers.Count) return null;
        remainingSamples-=cost*layers.Count;
        return PreviewTexture.BlendLayers(width,height,layers.ToArray());
    }
}

public sealed partial class PreviewTexture
{
    internal readonly record struct Layer(PreviewTexture Image,LayerFilter Filter,float Opacity);

    internal static PreviewTexture Team(uint rgb)
    {
        var t=new PreviewTexture(1,1);
        t._pixels[0]=(byte)(rgb>>16);
        t._pixels[1]=(byte)(rgb>>8);
        t._pixels[2]=(byte)rgb;
        t._pixels[3]=255;
        return t;
    }

    internal static PreviewTexture BlendLayers(int width,int height,Layer[] layers)
    {
        var result=new PreviewTexture(width,height);
        for (int y=0;y<height;y++)
        for (int x=0;x<width;x++)
        {
            Vector3 rgb=default;
            float coverage=0;
            foreach (var layer in layers)
            {
                var image=layer.Image;
                int u=(2*x+1)*image.Width/(2*width),v=(2*y+1)*image.Height/(2*height);
                int i=4*(v*image.Width+u);
                var p=image._pixels;
                var color=new Vector3(p[i],p[i+1],p[i+2]);
                float alpha=layer.Opacity*p[i+3]/255f;
                switch (layer.Filter)
                {
                    case LayerFilter.None:
                        alpha=layer.Opacity;
                        break;
                    case LayerFilter.Transparent:
                        if (alpha<.5f) continue;
                        alpha=1;
                        break;
                    case LayerFilter.Additive:
                    case LayerFilter.AddAlpha:
                        float gain=layer.Filter==LayerFilter.Additive ? layer.Opacity : alpha;
                        rgb=Vector3.Min(rgb+color*gain,new Vector3(255));
                        coverage=Math.Max(coverage,gain);
                        continue;
                    case LayerFilter.Modulate:
                    case LayerFilter.Modulate2X:
                        float factor=layer.Filter==LayerFilter.Modulate ? 1f : 2f;
                        rgb=Vector3.Lerp(rgb,Vector3.Min(rgb*color*(factor/255),new Vector3(255)),layer.Opacity);
                        continue;
                }
                float total=alpha+coverage*(1-alpha);
                if (total>0) rgb=Vector3.Lerp(rgb,color,alpha/total);
                coverage=total;
            }
            int offset=4*(y*width+x);
            result._pixels[offset]=(byte)MathF.Round(rgb.X);
            result._pixels[offset+1]=(byte)MathF.Round(rgb.Y);
            result._pixels[offset+2]=(byte)MathF.Round(rgb.Z);
            result._pixels[offset+3]=(byte)MathF.Round(coverage*255);
        }
        return result;
    }
}
