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
    private readonly Dictionary<uint, (PreviewTexture Image, uint Flags, bool Opaque)> _materials = [];
    private readonly HashSet<Geoset> _drawn = new(ReferenceEqualityComparer.Instance);
    private Image? _surface;
    private (float Width, float Height, float Scale, float X, float Y, Matrix4x4 Rotation) _frame;

    public void SetMode(Shading mode)
    {
        if (mode == Mode) return;
        Mode = mode;
        _surface = null;
        InvalidateVisual();
    }

    public void Bind(ModelAssets? assets, Dictionary<int, PreviewTexture> textures)
    {
        _surface = null;
        _materials.Clear();
        _drawn.Clear();
        if (assets != null)
        {
            var entries = assets.Textures;
            for (uint material = 0; material < assets.MaterialCount; material++)
            {
                int id = assets.PreviewTextureId(material);
                if (textures.TryGetValue(id, out var image))
                    _materials.Add(material, (image, entries[id].Flags, assets.IsOpaque(material)));
            }
        }
        InvalidateVisual();
    }

    // Orthographic projection permits affine UV interpolation. Bound both the
    // framebuffer and overdraw so very large files can fall back to the wire view.
    private void PaintTextures(Graphics g, Rectangle rect, Matrix4x4 rotation, float scale, float cx, float cy)
    {
        var frame = (rect.Width, rect.Height, scale, cx, cy, rotation);
        if (_surface == null || frame != _frame)
        {
            _drawn.Clear();
            _frame = frame;
            float ratio = Math.Min(1f, 1280f / Math.Max(rect.Width, rect.Height));
            int w = Math.Max(1, (int)(rect.Width * ratio)), h = Math.Max(1, (int)(rect.Height * ratio));
            var pixels = new byte[w * h * 4];
            var depth = new float[w * h];
            Array.Fill(depth, float.PositiveInfinity);
            int budget = 16_000_000;
            foreach (var (mesh, points, _, indices) in _meshes)
            {
                _materials.TryGetValue(mesh.MaterialId, out var material);
                var texture = Mode == Shading.Textured && !mesh.UV.IsEmpty ? material.Image : null;
                var projected = new Vector3[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    var p = Vector3.Transform(points[i], rotation);
                    projected[i] = new((cx + scale * p.X) * w / rect.Width,
                        (cy - scale * p.Z) * h / rect.Height, p.Y);
                }
                var uv = mesh.UV.Span;
                var faces = indices.Span;
                for (int i = 0; i < faces.Length; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                    byte shade = 0;
                    if (texture == null)
                    {
                        var normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                        if (normal.LengthSquared() == 0) continue;
                        normal = Vector3.TransformNormal(Vector3.Normalize(normal), rotation);
                        if (normal.Y > 0) normal = -normal;
                        float light = -.42f * normal.X - .62f * normal.Y + .65f * normal.Z;
                        shade = (byte)(72 + 139 * Math.Clamp(light, 0, 1));
                    }
                    Raster(projected[a], projected[b], projected[c],
                        uv.IsEmpty ? default : uv[a], uv.IsEmpty ? default : uv[b], uv.IsEmpty ? default : uv[c],
                        texture, material.Flags, shade, w, h, pixels, depth, ref budget, material.Opaque);
                    if (budget < 0) break;
                }
                if (budget < 0)
                {
                    _drawn.Clear();
                    Array.Clear(pixels);
                    break;
                }
                _drawn.Add(mesh);
            }
            _surface = new Image(w, h, pixels);
        }
        g.DrawImage(rect, _surface);
    }

    private static int Texel(float t, int size, bool wrap)
    {
        if (wrap) t -= MathF.Floor(t);
        return Math.Min(size - 1, (int)(Math.Clamp(t, 0, 1) * size));
    }

    private static void Raster(Vector3 a, Vector3 b, Vector3 c, Vector2 ta, Vector2 tb, Vector2 tc,
        PreviewTexture? texture, uint flags, byte shade, int w, int h, byte[] pixels, float[] depth, ref int budget, bool opaque = false)
    {
        Vector3 ab = b - a, ac = c - a;
        float det = ab.X * ac.Y - ab.Y * ac.X;
        if (!float.IsFinite(det) || MathF.Abs(det) < 1e-6f) return;
        int left = (int)Math.Clamp(Math.Min(a.X, Math.Min(b.X, c.X)), 0, w);
        int top = (int)Math.Clamp(Math.Min(a.Y, Math.Min(b.Y, c.Y)), 0, h);
        int right = (int)Math.Clamp(Math.Max(a.X, Math.Max(b.X, c.X)), 0, w - 1);
        int bottom = (int)Math.Clamp(Math.Max(a.Y, Math.Max(b.Y, c.Y)), 0, h - 1);
        budget -= (right - left + 1) * (bottom - top + 1);
        if (budget < 0) return;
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
                if (texture == null)
                {
                    depth[p] = z;
                    pixels[p * 4] = shade;
                    pixels[p * 4 + 1] = (byte)(shade + 10);
                    pixels[p * 4 + 2] = (byte)(shade + 22);
                    pixels[p * 4 + 3] = 255;
                    continue;
                }
                var uv = ta * (1 - u - v) + tb * u + tc * v;
                if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y)) continue;
                int tx = Texel(uv.X, texture.Width, (flags & 1) != 0);
                int ty = Texel(uv.Y, texture.Height, (flags & 2) != 0);
                int index = 4 * (ty * texture.Width + tx);
                if (!opaque && source[index + 3] < 128) continue;
                depth[p] = z;
                source.Slice(index, 3).CopyTo(pixels.AsSpan(p * 4));
                pixels[p * 4 + 3] = 255;
            }
    }
}
