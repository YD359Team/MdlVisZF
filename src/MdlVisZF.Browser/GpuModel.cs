#if ZF_WEBGL
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private static bool _noWebGl;
    private static int _nextImage, _nextMesh;
    private static readonly ConditionalWeakTable<Geoset,ImageKey> GpuMeshes = new();
    private sealed record ImageKey(int Id);
    private static readonly ConditionalWeakTable<PreviewTexture,ImageKey> GpuImages = new();

    private bool DrawGpu(Matrix4x4 rotation,Rectangle rect,float scale,float cx,float cy,int width,int height,bool[]? mask)
    {
        if (_noWebGl || _meshes.Count == 0) return false;
        try
        {
            Span<float> view = stackalloc float[] {
                rotation.M11, rotation.M12, rotation.M13, rotation.M21, rotation.M22, rotation.M23,
                rotation.M31, rotation.M32, rotation.M33, 2*cx/rect.Width-1, 2*cy/rect.Height-1,
                2*scale/rect.Width, -2*scale/rect.Height, Lens.Strength, .2f/Lens.Extent
            };
            if (!GpuModel.Begin(width,height,MemoryMarshal.AsBytes(view))) { _noWebGl = true; return false; }
            foreach (var (mesh,points,_,indices) in _meshes)
            {
                if (indices.IsEmpty) continue;
                _materials.TryGetValue(mesh.MaterialId,out var maps);
                bool textured = Mode == Shading.Textured && !mesh.UV.IsEmpty && maps.Image != null;
                int flags = mask != null && ReferenceEquals(mesh,_selection) ? 1 : 0;
                if (textured)
                {
                    flags |= 2 | (maps.Opaque ? 4 : 0);
                    Upload(maps.Image!,0);
                    if (!StudioEnabled) flags |= 64;
                    if (StudioEnabled && maps.Normal != null) { Upload(maps.Normal,1); flags |= 8; }
                    if (StudioEnabled && maps.Orm != null) { Upload(maps.Orm,2); flags |= 16; }
                    if (StudioEnabled && maps.Emission != null) { Upload(maps.Emission,3); flags |= 32; }
                }
                GpuModel.Draw(GpuMeshes.GetValue(mesh,static _=>new ImageKey(++_nextMesh)).Id,MemoryMarshal.AsBytes(points.AsSpan()),
                    MemoryMarshal.AsBytes(MemoryMarshal.AsMemory(indices).Span),
                    MemoryMarshal.AsBytes(MemoryMarshal.AsMemory(mesh.UV).Span),flags,(int)(maps.Flags&3));
                _drawn.Add(mesh);
            }
            GpuModel.Read(_rgba);
            // Alpha 254 encodes the nearest selected fragment before the shared outline pass.
            if (mask != null)
                for (int i=0; i<mask.Length; i++)
                    if (_rgba[4*i+3]==254) { mask[i]=true; _rgba[4*i+3]=255; }
            return true;
        }
        catch (JSException ex)
        {
            _noWebGl = true;
            _drawn.Clear();
            Array.Clear(_rgba);
            Console.WriteLine($"MDX WebGL2 fallback: {ex.Message}");
            return false;
        }
    }

    private static void Upload(PreviewTexture image,int slot)
    {
        int key = GpuImages.GetValue(image,_ => new ImageKey(++_nextImage)).Id;
        var pixels=MemoryMarshal.AsMemory(image.Pixels).Span;
        var (x,y,w,h)=image.LastChange;
        var patch=w==0 ? pixels : pixels.Slice((y*image.Width+x)*4,((h-1)*image.Width+w)*4);
        GpuModel.Texture(slot,key,image.Width,image.Height,image.Revision,x,y,w,h,pixels,patch);
    }
}

internal static partial class GpuModel
{
    [JSImport("begin","model")]
    internal static partial bool Begin(int width,int height,[JSMarshalAs<JSType.MemoryView>] Span<byte> view);
    [JSImport("texture","model")]
    internal static partial void Texture(int slot,int id,int width,int height,int revision,int x,int y,int w,int h,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> data,[JSMarshalAs<JSType.MemoryView>] Span<byte> patch);
    [JSImport("draw","model")]
    internal static partial void Draw(int meshId,[JSMarshalAs<JSType.MemoryView>] Span<byte> positions,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> indices,[JSMarshalAs<JSType.MemoryView>] Span<byte> uv,int flags,int wrap);
    [JSImport("read","model")]
    internal static partial void Read([JSMarshalAs<JSType.MemoryView>] Span<byte> pixels);
}
#endif
