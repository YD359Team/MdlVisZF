using System.Numerics;
using MdlVisZF.Core;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    internal bool StudioEnabled { get; private set; } = true;
    internal void ToggleStudio()
    {
        StudioEnabled = !StudioEnabled;
        _frameDirty = true;
        InvalidateVisual();
    }

    private readonly record struct Maps(PreviewTexture Image,uint Flags,bool Opaque,
        PreviewTexture? Normal,PreviewTexture? Orm,PreviewTexture? Emission);

    private readonly record struct Lighting(Vector3 Normal,Vector3 Tangent,Vector3 Bitangent,float Gain)
    {
        private static readonly Vector3 Key = new(-.42f,-.62f,.65f);
        private static readonly Vector3 Half = Vector3.Normalize(Key-Vector3.UnitY);
        private static float Diffuse(Vector3 n) =>
            .68f + .47f*Math.Max(0,Vector3.Dot(n,Key)) + .07f*n.Z;

        public static Lighting Face(Vector3 edge,Vector3 other,Vector2 u,Vector2 v,bool mapped)
        {
            var n = Vector3.Normalize(Vector3.Cross(edge,other));
            if (n.Y > 0) n = -n;
            Vector3 t = default, b = default;
            if (mapped)
            {
                float det = u.X*v.Y-u.Y*v.X;
                var direction = edge*v.Y-other*u.Y;
                if (Math.Abs(det) > 1e-8f && direction.LengthSquared() > 1e-16f)
                {
                    t = Vector3.Normalize(direction)*MathF.Sign(det);
                    b = Vector3.Cross(n,t);
                    if (Vector3.Dot(b,(other*u.X-edge*v.X)*MathF.Sign(det)) < 0) b = -b;
                }
            }
            return new(n,t,b,Diffuse(n));
        }

        private static Vector3 Sample(PreviewTexture map,Vector2 uv,uint flags)
        {
            int x = Texel(uv.X,map.Width,(flags&1)!=0), y = Texel(uv.Y,map.Height,(flags&2)!=0);
            var p = map.Pixels.Span.Slice(4*(y*map.Width+x),3);
            return new Vector3(p[0],p[1],p[2]) / 255;
        }

        public void Shade(in Maps maps,Vector2 uv,ReadOnlySpan<byte> color,Span<byte> result)
        {
            var n = Normal;
            float gain = Gain;
            if (maps.Normal is { } normal && Tangent != default)
            {
                var m = Sample(normal,uv,maps.Flags)*2-Vector3.One;
                float z = MathF.Sqrt(Math.Max(.001f,1-m.X*m.X-m.Y*m.Y));
                n = Vector3.Normalize(Tangent*m.X+Bitangent*m.Y+Normal*z);
                gain = Diffuse(n);
            }
            var rgb = new Vector3(color[0],color[1],color[2]);
            var lit = rgb*gain;
            if (maps.Orm is { } orm)
            {
                var p = Sample(orm,uv,maps.Flags);
                float smooth = 1-p.Y;
                float shine = MathF.Pow(Math.Max(0,Vector3.Dot(n,Half)),4+92*smooth*smooth);
                var highlight = Vector3.Lerp(new Vector3(36),rgb,p.Z);
                lit = lit*((.35f+.65f*p.X)*(1-.32f*p.Z)) + highlight*(shine*(.22f+.78f*smooth));
            }
            if (maps.Emission is { } glow) lit += Sample(glow,uv,maps.Flags)*255;
            lit = Vector3.Clamp(lit,Vector3.Zero,new Vector3(255));
            result[0]=(byte)lit.X;
            result[1]=(byte)lit.Y;
            result[2]=(byte)lit.Z;
        }
    }
}
