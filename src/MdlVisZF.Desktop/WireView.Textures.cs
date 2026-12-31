using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Imaging;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    public enum Shading { Textured, Solid, Wire }
    public Shading Mode { get; private set; }
    private ModelAssets? _animatedLayers;
    private Vector2[] _animatedUv=[];
    private readonly Dictionary<uint, Maps> _materials = [];
    private readonly HashSet<Geoset> _drawn = new(ReferenceEqualityComparer.Instance);
    // Retain one working set per viewport, including while a pose invalidates the image.
    private WritableBitmap? _bitmap;
    private byte[] _rgba = [];
    private float[] _depth = [];
    private bool[] _mask = [];
    private Vector3[] _projection = [];
    private bool _frameDirty = true;
    private (float Width, float Height, float Scale, float X, float Y, Matrix4x4 Rotation) _frame;

    public void SetMode(Shading mode)
    {
        if (mode == Mode) return;
        Mode = mode;
        _frameDirty = true;
        InvalidateVisual();
    }

    internal uint? TeamRgb { get; set; } = 0xff0303;

    public void Bind(ModelAssets? assets, Dictionary<int, PreviewTexture> textures)
    {
        _frameDirty = true;
        _materials.Clear();
        _animatedLayers=assets?.HasAnimatedLayers==true ? assets : null;
        BindParticles(assets,textures);
        _drawn.Clear();
        if (assets != null)
        {
            var entries = assets.Textures;
            // At least two samples per output pixel, at most 32 MiB of composites per view.
            int samples=16*1024*1024;
            for (uint material = 0; material < assets.MaterialCount; material++)
            {
                int id = assets.PreviewTextureId(material);
                var composite=TeamRgb is uint team ? assets.Composite(material,textures,team,ref samples) : null;
                var image=composite ?? textures.GetValueOrDefault(id);
                if (image!=null)
                {
                    PreviewTexture? Map(int slot) => textures.GetValueOrDefault(assets.MapId(material,slot));
                    _materials.Add(material,new(image,entries[id].Flags,composite==null && assets.IsOpaque(material),Map(1),Map(2),Map(3)));
                }
            }
        }
        InvalidateVisual();
    }

    // Interpolate depth after projection and UVs using reciprocal W. Bound the
    // framebuffer and overdraw so very large files can fall back to the wire view.
    private void PaintTextures(Graphics g, Rectangle rect, Matrix4x4 rotation, float scale, float cx, float cy)
    {
        var frame = (rect.Width, rect.Height, scale, cx, cy, rotation);
        if (_frameDirty || _bitmap == null || frame != _frame)
        {
            _drawn.Clear();

            float ratio = Math.Min(1f, 1280f / Math.Max(rect.Width, rect.Height));
            int w = Math.Max(1, (int)(rect.Width * ratio)), h = Math.Max(1, (int)(rect.Height * ratio));
            if (_bitmap == null || _bitmap.Width != w || _bitmap.Height != h)
            {
                _bitmap = new WritableBitmap(w,h);
                _rgba = new byte[w*h*4];
                _depth = new float[w*h];
                _mask = [];
            }
            else Array.Clear(_rgba);
            var pixels = _rgba;
            var depth = _depth;
            bool[]? selection = null;
            if (_selection != null && !VertexMode)
            {
                if (_mask.Length != w*h) _mask = new bool[w*h];
                else Array.Clear(_mask);
                selection = _mask;
            }
            RenderModel(rotation,scale,cx,cy,rect,new(w,h,pixels,depth,Mode==Shading.Textured,false),selection);
            _bitmap.UpdatePixels(pixels);
            _frame = frame;
            _frameDirty = false;
        }
        g.DrawImage(rect, _bitmap.Image);
    }

    private readonly record struct ModelTarget(int Width,int Height,byte[] Pixels,float[] Depth,bool Textured,bool Capture);

    // A capture has its own color and depth buffers. Leave the interactive bitmap,
    // WebGL state, picking mask and visible-mesh cache intact.
    private void RenderModel(Matrix4x4 rotation,float scale,float cx,float cy,Rectangle rect,ModelTarget target,bool[]? selection)
    {
        int w=target.Width,h=target.Height;
        var pixels=target.Pixels;
        var depth=target.Depth;
        Array.Fill(depth, float.PositiveInfinity);
        var lens = Lens;
        int budget = target.Capture ? 96_000_000 : 16_000_000;
        bool gpu = false;
#if ZF_WEBGL
        if (!target.Capture && (_animatedLayers==null || _position<0) && _paint == null && !HasParticles && !HasRibbons) gpu = DrawGpu(rotation,rect,scale,cx,cy,w,h,selection);
#endif
        if (!gpu) foreach (var (mesh, points, _, indices) in _meshes)
        {
            _materials.TryGetValue(mesh.MaterialId, out var material);
            var texture = target.Textured && !mesh.UV.IsEmpty ? material.Image : null;
            if (_projection.Length < points.Length) _projection = new Vector3[points.Length];
            var projected = _projection;
            for (int i = 0; i < points.Length; i++)
            {
                var p = lens.Project(Vector3.Transform(points[i], rotation));
                projected[i] = new((cx + scale * p.X) * w / rect.Width,
                    (cy - scale * p.Z) * h / rect.Height, p.Y);
            }
            var uv = mesh.UV.Span;
            float opacity=1;
            if (texture!=null && _animatedLayers!=null && _position>=0 && Motion!=null && _sequence<Motion.Clips.Count)
            {
                var layerFrame=_animatedLayers.SampleMaterial(mesh.MaterialId,Motion.Clips[_sequence],_position);
                opacity=layerFrame.Alpha;
                if (!layerFrame.UV.IsIdentity)
                {
                    if (_animatedUv.Length<uv.Length) _animatedUv=new Vector2[uv.Length];
                    for (int j=0;j<uv.Length;j++) _animatedUv[j]=Vector2.Transform(uv[j],layerFrame.UV);
                    uv=_animatedUv.AsSpan(0,uv.Length);
                }
            }
            var faces = indices.Span;
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                byte shade = 0;
                var edge = Vector3.TransformNormal(points[b]-points[a],rotation);
                var other = Vector3.TransformNormal(points[c]-points[a],rotation);
                if (Vector3.Cross(edge,other).LengthSquared() == 0) continue;
                var lighting = Lighting.Face(edge,other,uv.IsEmpty ? default : uv[b]-uv[a],
                    uv.IsEmpty ? default : uv[c]-uv[a],texture != null && material.Normal != null);
                if (texture == null)
                {
                    var normal = lighting.Normal;
                    float light = -.42f * normal.X - .62f * normal.Y + .65f * normal.Z;
                    // Strong key, soft sky fill and a glancing rim on untextured faces.
                    float rim = MathF.Pow(1 - Math.Clamp(-normal.Y,0,1), 3);
                    shade = (byte)Math.Clamp(72 + 145*Math.Max(light,0) + 18*normal.Z + 38*rim, 59, 232);
                }
                Raster(lens,projected[a], projected[b], projected[c],
                    uv.IsEmpty ? default : uv[a], uv.IsEmpty ? default : uv[b], uv.IsEmpty ? default : uv[c],
                    texture, material.Flags, shade, w, h, pixels, depth, ref budget, material.Opaque, selection, ReferenceEquals(mesh, _selection),material,lighting,StudioEnabled,opacity:opacity,straight:target.Capture);
                if (budget < 0) break;
            }
            if (budget < 0)
            {
                if (target.Capture) throw new InvalidOperationException("Model exceeds the screenshot budget. Zoom out and try again.");
                _drawn.Clear();
                Array.Clear(pixels);
                break;
            }
            if (!target.Capture) _drawn.Add(mesh);
        }
        if (selection != null && budget >= 0) Outline(pixels,selection,w,h);
        if (!target.Capture && StudioEnabled && budget >= 0 && _grid != GridPlane.Off && _camera.Pitch < -.04f)
            ContactShadow(rotation,scale,cx,cy,rect,w,h);
        if (budget>=0) PaintRibbons(rotation,scale,cx,cy,rect,target);
        if (budget>=0) PaintParticles(rotation,scale,cx,cy,rect,target);
    }

    // Use the nearest visible fragment, including texture cutouts. No back edges
    // or interior triangle seams should obscure the texture in object mode.
    private static void Outline(byte[] pixels, bool[] selected, int width, int height)
    {
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int p = y*width+x;
                bool inside = selected[p];
                if ((x == 0 || selected[p-1] == inside) && (x+1 == width || selected[p+1] == inside) &&
                    (y == 0 || selected[p-width] == inside) && (y+1 == height || selected[p+width] == inside))
                    continue;
                pixels[p*4] = 255;
                pixels[p*4+1] = 183;
                pixels[p*4+2] = 55;
                pixels[p*4+3] = 255;
            }
    }

    private static int Texel(float t, int size, bool wrap)
    {
        if (wrap) t -= MathF.Floor(t);
        return Math.Min(size - 1, (int)(Math.Clamp(t, 0, 1) * size));
    }

    private static void Raster(ViewProjection lens, Vector3 a, Vector3 b, Vector3 c, Vector2 ta, Vector2 tb, Vector2 tc,
        PreviewTexture? texture, uint flags, byte shade, int w, int h, byte[] pixels, float[] depth, ref int budget, bool opaque = false,
        bool[]? selection = null, bool selected = false, Maps maps = default, Lighting lighting = default, bool studio = false,Vector4? ribbon=null,float opacity=1,bool straight=false)
    {
        if (opacity<=0) return;
        Vector3 ab = b - a, ac = c - a;
        float det = ab.X * ac.Y - ab.Y * ac.X;
        if (!float.IsFinite(det) || MathF.Abs(det) < 1e-6f) return;
        int left = (int)Math.Clamp(Math.Min(a.X, Math.Min(b.X, c.X)), 0, w);
        int top = (int)Math.Clamp(Math.Min(a.Y, Math.Min(b.Y, c.Y)), 0, h);
        int right = (int)Math.Clamp(Math.Max(a.X, Math.Max(b.X, c.X)), 0, w - 1);
        int bottom = (int)Math.Clamp(Math.Max(a.Y, Math.Max(b.Y, c.Y)), 0, h - 1);
        budget -= (right - left + 1) * (bottom - top + 1);
        if (budget < 0) return;
        if (texture != null && lens.Strength != 0)
        {
            ta *= lens.ReciprocalW(a.Z);
            tb *= lens.ReciprocalW(b.Z);
            tc *= lens.ReciprocalW(c.Z);
        }
        var source = texture == null ? ReadOnlySpan<byte>.Empty : texture.Pixels.Span;
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                float dx = x + .5f - a.X, dy = y + .5f - a.Y;
                float u = (dx * ac.Y - dy * ac.X) / det;
                float v = (dy * ab.X - dx * ab.Y) / det;
                if (u < 0 || v < 0 || u + v > 1) continue;
                int p = y * w + x;
                float z = a.Z + u * ab.Z + v * ac.Z;
                if (z >= depth[p]) continue;
                if (ribbon is Vector4 tint)
                {
                    if (texture!=null)
                    {
                        var st=ta*(1-u-v)+tb*u+tc*v;
                        if (lens.Strength!=0) st/=lens.ReciprocalW(z);
                        if (!float.IsFinite(st.LengthSquared())) continue;
                        int t=4*(Texel(st.Y,texture.Height,false)*texture.Width+Texel(st.X,texture.Width,false));
                        tint*=new Vector4(source[t],source[t+1],source[t+2],source[t+3])/255f;
                    }
                    if (tint.W<=0) continue;
                    int j=p*4;
                    float under=pixels[j+3]/255f*(1-tint.W);
                    float alpha=tint.W+under;
                    for (int channel=0;channel<3;channel++)
                        pixels[j+channel]=(byte)Math.Clamp((255*tint[channel]*tint.W+pixels[j+channel]*under)/alpha+.5f,0,255);
                    pixels[j+3]=(byte)Math.Clamp(alpha*255+.5f,0,255);
                    depth[p]=z;
                    continue;
                }
                if (texture == null)
                {
                    if (selection != null) selection[p] = selected;
                    depth[p] = z;
                    pixels[p * 4] = shade;
                    pixels[p * 4 + 1] = (byte)(shade + 10);
                    pixels[p * 4 + 2] = (byte)(shade + 22);
                    pixels[p * 4 + 3] = 255;
                    continue;
                }
                var uv = ta * (1 - u - v) + tb * u + tc * v;
                if (lens.Strength != 0) uv /= lens.ReciprocalW(z);
                if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y)) continue;
                int tx = Texel(uv.X, texture.Width, (flags & 1) != 0);
                int ty = Texel(uv.Y, texture.Height, (flags & 2) != 0);
                int index = 4 * (ty * texture.Width + tx);
                if (!opaque && source[index + 3] < 128) continue;
                depth[p] = z;
                if (selection != null) selection[p] = selected;
                if (studio) lighting.Shade(maps,uv,source.Slice(index,3),pixels.AsSpan(p*4));
                else source.Slice(index,3).CopyTo(pixels.AsSpan(p*4));
                if (!straight && opacity<1) for (int k=p*4;k<p*4+3;k++) pixels[k]=(byte)(pixels[k]*opacity+.5f);
                pixels[p * 4 + 3] = (byte)(255*opacity+.5f);
            }
    }
}
