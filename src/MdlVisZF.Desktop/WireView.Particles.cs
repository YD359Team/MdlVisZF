using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private ModelAssets? _fxAssets;
    private IReadOnlyList<ParticleSource> _sources = [];
    private Dictionary<int,PreviewTexture> _fxImages = [];
    private int _solo = -1, _fxGeneration;
    private long _fxClock, _soloClock = -1;
    private bool HasParticles => _sources.Count>0 && (_position>=0 || _solo>=0 || _meshes.Count==0);

    private void BindParticles(ModelAssets? assets,Dictionary<int,PreviewTexture> images)
    {
        _fxAssets = assets;
        _fxImages = images;
        _sources = _edits?.Particles ?? assets?.Emitters ?? [];
        if (_meshes.Count!=0 || _sources.Count==0) return;
        // Pure effect models have no mesh bounds. Estimate a framing volume at rest.
        var fx = _sources[0];
        double reach = Math.Abs((double)fx.Speed)*fx.Life+.5*Math.Abs((double)fx.Gravity)*fx.Life*fx.Life;
        if (!double.IsFinite(reach) || !float.IsFinite(fx.Pivot.LengthSquared())) return;
        (_x,_y,_z,_radius) = (fx.Pivot.X,fx.Pivot.Y,fx.Pivot.Z,Math.Clamp(reach,16,100000));
    }

    internal async void PreviewParticle(int? index,bool play = false)
    {
        int generation = ++_fxGeneration;
        _solo = index ?? -1;
        _soloClock = play ? 0 : -1;
        _frameDirty = true;
        InvalidateVisual();
        if (!play || index == null) return;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (generation == _fxGeneration)
        {
            await Task.Delay(33);
            if (generation != _fxGeneration) return;
            _soloClock = timer.ElapsedMilliseconds;
            _frameDirty = true;
            InvalidateVisual();
        }
    }

    private void PaintParticles(Matrix4x4 rotation,float scale,float cx,float cy,Rectangle rect,int w,int h)
    {
        if (_fxAssets==null || !HasParticles) return;
        bool isolated = _solo>=0 && (_soloClock>=0 || _position<0);
        long time = isolated && _soloClock>=0 ? _soloClock : _position<0 ? 750 : _position;
        int remaining = 2048, budget = 2_000_000;
        var lens = Lens;
        for (int id=isolated?_solo:0;id<_sources.Count && remaining>0;id++)
        {
            var fx = _sources[id];
            var style = _fxAssets.Style(id);
            if (!isolated && _position>=0 && Motion!=null)
                fx = Motion.SampleEmitter(fx,style,_sequence,_position,_fxClock);
            if (fx.Life>0 && fx.Rate>0 && float.IsFinite(fx.Life+fx.Rate))
            {
                var basis = _pose != null && _pose.TryGetValue(fx.Parent,out var m) ? m : Matrix4x4.Identity;
                var image = Mode==Shading.Textured ? _fxImages.GetValueOrDefault(fx.Texture) : null;
                int count = (int)Math.Clamp(MathF.Ceiling(fx.Life*fx.Rate),1,Math.Min(256,remaining));
                remaining -= count;
                for (int i=0;i<count;i++)
                {
                    float age = (float)((time*.001+i*(double)fx.Life/count)%fx.Life);
                    float seed = (i+1)*2.399963f+id;
                    float angle = MathF.Sin(seed*5)*fx.Latitude*MathF.PI/180;
                    float travel = age*fx.Speed*(1+fx.Variation*MathF.Cos(seed*3));
                    float offset = travel*MathF.Sin(angle);
                    var p = fx.Pivot + new Vector3(MathF.Cos(seed)*offset+fx.Width*.5f*MathF.Sin(seed*2),
                        MathF.Sin(seed)*offset+fx.Length*.5f*MathF.Cos(seed*7),
                        travel*MathF.Cos(angle)-.5f*fx.Gravity*age*age);
                    var camera = Vector3.Transform(NormalizePosition(Vector3.Transform(p,basis)),rotation);
                    float divisor = lens.W(camera.Y);
                    if (divisor<=.05f || !float.IsFinite(camera.LengthSquared())) continue;
                    var point = lens.Project(camera);
                    var (tint,size,tile) = style.Frame(age/fx.Life,fx.Ramp);
                    if (!(size>0 && tint.W>0)) continue;
                    float radius = Math.Clamp(size*(float)(scale/_radius)/divisor*w/rect.Width,1,384);
                    float x = (cx+point.X*scale)*w/rect.Width, y = (cy-point.Z*scale)*h/rect.Height;
                    if (!(x>=-radius && y>=-radius && x<w+radius && y<h+radius)) continue;
                    Sprite(x,y,radius,point.Y,tint,image,style,fx.Ramp.Filter,tile,w,h,ref budget);
                    if (budget<=0) return;
                }
            }
            if (isolated) break;
        }
    }

    private void Sprite(float cx,float cy,float radius,float depth,Vector4 tint,PreviewTexture? image,
        ParticleStyle style,int filter,int tile,int w,int h,ref int budget)
    {
        int left=Math.Max(0,(int)(cx-radius)),right=Math.Min(w-1,(int)(cx+radius));
        int top=Math.Max(0,(int)(cy-radius)),bottom=Math.Min(h-1,(int)(cy+radius));
        int col=tile%style.Columns,row=tile/style.Columns;
        const float unit = 1f/255;
        for (int y=top;y<=bottom;y++)
        for (int x=left;x<=right;x++)
        {
            if (--budget<0) return;
            int pixel=y*w+x;
            if (depth>=_depth[pixel]) continue;
            float u=(x+.5f-cx)/radius,v=(y+.5f-cy)/radius;
            if (Math.Abs(u)>1 || Math.Abs(v)>1) continue;
            var color=tint;
            if (image!=null)
            {
                int tx=Math.Clamp((int)((col+.5f+.49999f*u)*image.Width/style.Columns),0,image.Width-1);
                int ty=Math.Clamp((int)((row+.5f+.49999f*v)*image.Height/style.Rows),0,image.Height-1);
                int k=(ty*image.Width+tx)*4;
                var src=image.Pixels.Span;
                color*=new Vector4(src[k],src[k+1],src[k+2],src[k+3])*unit;
            }
            else color.W*=Math.Max(0,1-u*u-v*v);
            if (color.W<=0 || filter==4 && color.W<.75f) continue;
            int j=pixel*4;
            float alpha=filter==4 ? 1 : color.W;
            float background=_rgba[j+3]*unit;
            bool additive=filter==1;
            float coverage=additive ? Math.Min(1,alpha+background) : alpha+(1-alpha)*background;
            for (int c=0;c<3;c++)
            {
                float dest=_rgba[j+c]*unit;
                float source=filter is 2 or 3 && background>0
                    ? dest*color[c]*(filter==3?2:1) : color[c];
                float mixed=(source*alpha+dest*background*(additive?1:1-alpha))/coverage;
                _rgba[j+c]=(byte)Math.Clamp(mixed*255+.5f,0,255);
            }
            _rgba[j+3]=(byte)(coverage*255+.5f);
        }
    }
}
