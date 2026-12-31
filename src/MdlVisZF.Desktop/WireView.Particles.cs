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
        if (index==null) MarkEffectKeys([]);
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

    private void PaintParticles(Matrix4x4 rotation,float scale,float cx,float cy,Rectangle rect,ModelTarget target)
    {
        if (_fxAssets==null || !HasParticles) return;
        int w=target.Width,h=target.Height;
        bool isolated = _solo>=0 && (_soloClock>=0 || _position<0);
        long time = isolated && _soloClock>=0 ? _soloClock : _position<0 ? 750 : _position;
        int remaining = 2048, budget = target.Capture ? 24_000_000 : 2_000_000;
        var lens = Lens;
        for (int id=isolated?_solo:0;id<_sources.Count && remaining>0;id++)
        {
            var fx = _sources[id];
            var style = _fxAssets.Style(id);
            if (!(fx.Life>0) || !float.IsFinite(fx.Life)) { if (isolated) break; continue; }
            var basis = _pose != null && _pose.TryGetValue(fx.Parent,out var m) ? m : Matrix4x4.Identity;
            var image = target.Textured ? _fxImages.GetValueOrDefault(fx.Texture) : null;
            bool clip=!isolated && _position>=0 && Motion!=null;
            int allowance=Math.Min(256,remaining);
            if (fx.Squirt && clip)
            {
                foreach (var burst in Motion!.SampleBursts(fx,_sequence,time,_fxClock))
                {
                    Draw(burst.Source,burst.Count,burst.Age);
                    if (allowance==0 || budget<=0) break;
                }
            }
            else if (fx.Squirt)
            {
                // In isolation replay a single base burst, with a pause between cycles.
                float age=(float)(time*.001%(fx.Life+.25));
                if (age<fx.Life) Draw(fx,MdxMotion.BurstSize(fx.Rate),age);
            }
            else
            {
                if (clip) fx=Motion!.SampleEmitter(fx,_sequence,time,_fxClock);
                if (fx.Rate>0 && float.IsFinite(fx.Rate))
                    Draw(fx,(int)Math.Clamp(MathF.Ceiling(fx.Life*fx.Rate),1,allowance),null);
            }
            if (isolated || budget<=0) break;

            void Draw(ParticleSource emitter,int count,float? burstAge)
            {
                count=Math.Min(count,allowance);
                allowance-=count;
                remaining-=count;
                for (int i=0;i<count && budget>0;i++)
                {
                    float age=burstAge ?? (float)((time*.001+i*(double)emitter.Life/count)%emitter.Life);
                    float seed=(i+1)*2.399963f+id;
                    var (p,tail)=emitter.Trajectory(age,seed);
                    var camera=Vector3.Transform(NormalizePosition(Vector3.Transform(p,basis)),rotation);
                    float divisor=lens.W(camera.Y);
                    if (divisor<=.05f || !float.IsFinite(camera.LengthSquared())) continue;
                    var point=lens.Project(camera);
                    float fraction=age/emitter.Life;
                    var (tint,size,tile)=style.Frame(fraction,emitter.Ramp);
                    if (!(size>0 && tint.W>0)) continue;
                    float radius=Math.Clamp(size*(float)(scale/_radius)/divisor*w/rect.Width,1,384);
                    float x=(cx+point.X*scale)*w/rect.Width, y=(cy-point.Z*scale)*h/rect.Height;
                    if (emitter.Display is ParticleDisplay.Tail or ParticleDisplay.Both && emitter.TailLength>0)
                    {
                        var end=Vector3.Transform(NormalizePosition(Vector3.Transform(tail,basis)),rotation);
                        if (lens.W(end.Y)>.05f && float.IsFinite(end.LengthSquared()))
                        {
                            var q=lens.Project(end);
                            int tailTile=style.Frame(fraction,emitter.Ramp,tail:true).Tile;
                            Sprite(target,x,y,radius,point.Y,tint,image,style,emitter.Ramp.Filter,tailTile,w,h,ref budget,
                                new Vector3((cx+q.X*scale)*w/rect.Width,(cy-q.Z*scale)*h/rect.Height,q.Y));
                        }
                    }
                    if (emitter.Display!=ParticleDisplay.Tail && x>=-radius && y>=-radius && x<w+radius && y<h+radius)
                        Sprite(target,x,y,radius,point.Y,tint,image,style,emitter.Ramp.Filter,tile,w,h,ref budget);
                }
            }
        }
        if (budget<=0 && target.Capture) throw new InvalidOperationException("Particle overdraw limit reached. Zoom out and try again.");
    }

    private static void Sprite(ModelTarget target,float cx,float cy,float radius,float depth,Vector4 tint,PreviewTexture? image,
        ParticleStyle style,int filter,int tile,int w,int h,ref int budget,Vector3? tail=null)
    {
        var end=tail ?? new Vector3(cx,cy,depth);
        var axis=new Vector2(end.X-cx,end.Y-cy);
        float length=axis.Length();
        if (tail!=null && (!float.IsFinite(length) || length<.01f)) return;
        if (tail!=null) axis/=length;
        int left=(int)Math.Clamp(Math.Min(cx,end.X)-radius,0,w),right=(int)Math.Clamp(Math.Max(cx,end.X)+radius,-1,w-1);
        int top=(int)Math.Clamp(Math.Min(cy,end.Y)-radius,0,h),bottom=(int)Math.Clamp(Math.Max(cy,end.Y)+radius,-1,h-1);
        int col=tile%style.Columns,row=tile/style.Columns;
        const float unit = 1f/255;
        for (int y=top;y<=bottom;y++)
        for (int x=left;x<=right;x++)
        {
            if (--budget<0) return;
            int pixel=y*w+x;
            float dx=x+.5f-cx,dy=y+.5f-cy;
            float u=dx/radius,v=dy/radius,z=depth;
            if (tail!=null)
            {
                float t=(dx*axis.X+dy*axis.Y)/length;
                z=float.Lerp(depth,end.Z,t);
                u=(dy*axis.X-dx*axis.Y)/radius;
                v=2*t-1;
            }
            if (z>=target.Depth[pixel]) continue;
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
            else color.W*=tail==null ? Math.Max(0,1-u*u-v*v) : (1-u*u)*(.5f-.5f*v);
            if (color.W<=0 || filter==4 && color.W<.75f) continue;
            int j=pixel*4;
            float alpha=filter==4 ? 1 : color.W;
            float background=target.Pixels[j+3]*unit;
            bool additive=filter==1;
            float coverage=additive ? Math.Min(1,alpha+background) : alpha+(1-alpha)*background;
            for (int c=0;c<3;c++)
            {
                float dest=target.Pixels[j+c]*unit;
                float source=filter is 2 or 3 && background>0
                    ? dest*color[c]*(filter==3?2:1) : color[c];
                float mixed=(source*alpha+dest*background*(additive?1:1-alpha))/coverage;
                target.Pixels[j+c]=(byte)Math.Clamp(mixed*255+.5f,0,255);
            }
            target.Pixels[j+3]=(byte)(coverage*255+.5f);
        }
    }
}
