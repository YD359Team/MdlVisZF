using System.Numerics;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private byte[] _shadow = [], _blur = [];
    private Vector3[] _footprint = [];

    // Project the posed triangles on the active floor. Accumulate maximum
    // coverage so overlapping faces and duplicate UV rows cannot darken a patch.
    private void ContactShadow(Matrix4x4 rotation,float scale,float cx,float cy,Rectangle rect,int width,int height)
    {
        float floor = (float)(((_grid == GridPlane.Base ? _baseZ : 0)-_z)/_radius);
        if (!float.IsFinite(floor) || _meshes.Count == 0) return;
        int w = (width+3)/4, h = (height+3)/4;
        if (_shadow.Length != w*h) { _shadow = new byte[w*h]; _blur = new byte[w*h]; }
        else Array.Clear(_shadow);
        int budget = 1_500_000;
        bool covered = false;
        var lens = Lens;
        float visibility = Math.Clamp((-_camera.Pitch-.04f)*4,0,1);
        foreach (var (_,points,_,indices) in _meshes)
        {
            if (_footprint.Length < points.Length) _footprint = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var point = points[i];
                float elevation = point.Z-floor;
                point.Z = floor;
                var p = lens.Project(Vector3.Transform(point,rotation));
                _footprint[i] = new((cx+scale*p.X)*w/rect.Width,(cy-scale*p.Z)*h/rect.Height,elevation);
            }
            var faces = indices.Span;
            for (int i = 0; i < faces.Length; i+=3)
            {
                var a = _footprint[faces[i]];
                var b = _footprint[faces[i+1]];
                var c = _footprint[faces[i+2]];
                if (Math.Min(a.Z,Math.Min(b.Z,c.Z)) > .45f || Math.Max(a.Z,Math.Max(b.Z,c.Z)) < -.05f) continue;
                var ab = b-a;
                var ac = c-a;
                float det = ab.X*ac.Y-ab.Y*ac.X;
                if (!float.IsFinite(det) || Math.Abs(det)<1e-6f) continue;
                int left = (int)Math.Clamp(Math.Min(a.X,Math.Min(b.X,c.X)),0,w);
                int right = (int)Math.Clamp(Math.Max(a.X,Math.Max(b.X,c.X)),0,w-1);
                int top = (int)Math.Clamp(Math.Min(a.Y,Math.Min(b.Y,c.Y)),0,h);
                int bottom = (int)Math.Clamp(Math.Max(a.Y,Math.Max(b.Y,c.Y)),0,h-1);
                budget -= (right-left+1)*(bottom-top+1);
                if (budget < 0) return;
                for (int y=top; y<=bottom; y++)
                    for (int x=left; x<=right; x++)
                    {
                        float dx=x+.5f-a.X, dy=y+.5f-a.Y;
                        float u=(dx*ac.Y-dy*ac.X)/det, v=(dy*ab.X-dx*ab.Y)/det;
                        if (u<0 || v<0 || u+v>1) continue;
                        float z = a.Z+ab.Z*u+ac.Z*v;
                        if (z < -.05f || z > .45f) continue;
                        byte opacity = (byte)(152*visibility*MathF.Pow(1-Math.Abs(z)/.45f,2));
                        covered |= opacity != 0;
                        _shadow[y*w+x] = Math.Max(_shadow[y*w+x],opacity);
                    }
            }
        }
        if (!covered) return;
        // Two separable passes at quarter resolution, then bilinear upsampling.
        int radius = Math.Clamp((int)(scale*width/rect.Width*.01f),1,7);
        for (int pass=0; pass<2; pass++)
        {
            Blur(_shadow,_blur,w,h,1,w,radius);
            Blur(_blur,_shadow,h,w,w,1,radius);
        }
        for (int y=0; y<height; y++)
        {
            float sy = Math.Max(0,(y+.5f)*h/height-.5f);
            int y0=(int)sy, y1=Math.Min(y0+1,h-1);
            for (int x=0; x<width; x++)
            {
                int alpha = 4*(y*width+x)+3;
                if (_rgba[alpha]!=0) continue;
                float sx = Math.Max(0,(x+.5f)*w/width-.5f);
                int x0=(int)sx, x1=Math.Min(x0+1,w-1);
                float a = float.Lerp(_shadow[y0*w+x0],_shadow[y0*w+x1],sx-x0);
                float b = float.Lerp(_shadow[y1*w+x0],_shadow[y1*w+x1],sx-x0);
                _rgba[alpha] = (byte)float.Lerp(a,b,sy-y0);
            }
        }
    }

    private static void Blur(byte[] source,byte[] target,int length,int rows,int step,int stride,int radius)
    {
        for (int row=0; row<rows; row++)
        {
            int offset = row*stride, sum = 0;
            for (int i=-radius; i<length; i++)
            {
                if (i+radius < length) sum += source[offset+(i+radius)*step];
                if (i-radius > 0) sum -= source[offset+(i-radius-1)*step];
                if (i>=0) target[offset+i*step] = (byte)(sum/(2*radius+1));
            }
        }
    }
}
