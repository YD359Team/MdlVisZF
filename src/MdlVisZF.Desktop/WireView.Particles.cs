using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private ParticleSource? _emitter;
    private int _fxGeneration;
    private float _fxTime;

    internal async void PreviewParticle(ParticleSource? source,bool play = false)
    {
        int generation = ++_fxGeneration;
        _emitter = source;
        _fxTime = .75f;
        InvalidateVisual();
        if (!play || source == null) return;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (generation == _fxGeneration)
        {
            await Task.Delay(33);
            if (generation != _fxGeneration) return;
            _fxTime = (float)timer.Elapsed.TotalSeconds;
            InvalidateVisual();
        }
    }

    private void DrawParticles(Graphics g,Func<Vector3,Point> project)
    {
        if (_emitter is not { } fx || !(fx.Life>0 && fx.Rate>0)) return;
        var basis = _pose != null && _pose.TryGetValue(fx.Parent,out var m) ? m : Matrix4x4.Identity;
        int count = (int)Math.Clamp(MathF.Ceiling(fx.Life*fx.Rate),1,256);
        for (int i=0;i<count;i++)
        {
            float age = (_fxTime+i*fx.Life/count)%fx.Life;
            float seed = i*2.399963f;
            float angle = MathF.Sin(seed*5)*fx.Latitude*MathF.PI/180;
            float travel = age*fx.Speed*(1+fx.Variation*MathF.Cos(seed*3));
            float offset = travel*MathF.Sin(angle);
            var p = fx.Pivot + new Vector3(MathF.Cos(seed)*offset+fx.Width*.5f*MathF.Sin(seed*2),
                MathF.Sin(seed)*offset+fx.Length*.5f*MathF.Cos(seed*7),
                travel*MathF.Cos(angle)-.5f*fx.Gravity*age*age);
            var at = project(NormalizePosition(Vector3.Transform(p,basis)));
            if (!float.IsFinite(at.X+at.Y+age)) continue;
            float r = 3.5f*(1-age/fx.Life);
            g.FillEllipse(new Rectangle(at.X-r,at.Y-r,2*r,2*r),new Color(255,184,69));
        }
    }
}
