using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly Dictionary<long, int> _ribbonTimes = [];
    private readonly List<MdxMotion.Playback> _ribbonSamples = [];

    private bool HasRibbons=>_position>0 && _solo<0 && _edits is { Ribbons.Count:>0 } &&
        Motion!=null && (uint)_sequence<Motion.Clips.Count;

    // Sample backwards from the playhead rather than accumulating trail points
    // across frames. Seeking backwards produces the same geometry as playback.
    private void PaintRibbons(Matrix4x4 rotation,float scale,float cx,float cy,Rectangle rect,int w,int h)
    {
        if (!HasRibbons) return;
        var motion=Motion!;
        _ribbonTimes.Clear();
        int poseLimit=Math.Clamp(32768/Math.Max(1,motion.Nodes.Count),4,64);
        int budget=2_000_000;
        var lens=Lens;
        Vector3 Project(Vector3 p)
        {
            var camera=Vector3.Transform(NormalizePosition(p),rotation);
            if (lens.W(camera.Y)<=.05f || !float.IsFinite(camera.LengthSquared())) return new(float.NaN);
            var point=lens.Project(camera);
            return new((cx+scale*point.X)*w/rect.Width,(cy-scale*point.Z)*h/rect.Height,point.Y);
        }
        foreach (var r in _edits!.Ribbons.Take(64))
        {
            if (r.Rate<=0 || !(r.Alpha>0 && r.Alpha<=1) || !(r.Life>0) ||
                r.Rows is <1 or >1024 || r.Columns is <1 or >1024 || (uint)r.Tile>=r.Rows*r.Columns ||
                !float.IsFinite(r.Color.LengthSquared())) continue;
            float length=Math.Min(_position*.001f,r.Life);
            int steps=(int)Math.Clamp(Math.Ceiling((double)length*r.Rate),1,poseLimit-1);
            var tint=new Vector4(Vector3.Clamp(r.Color,Vector3.Zero,Vector3.One),r.Alpha);
            var texture=Mode==Shading.Textured ? _materials.GetValueOrDefault((uint)r.Material).Image : null;
            float v=(float)(r.Tile/r.Columns)/r.Rows,vEnd=v+1f/r.Rows;
            Vector3 top=default,bottom=default;
            float u=0;
            for (int i=0;i<=steps;i++)
            {
                float age=length*i/steps;
                long time=Math.Max(0,_position-(long)Math.Round(age*1000));
                if (!_ribbonTimes.TryGetValue(time,out int slot))
                {
                    slot = _ribbonTimes.Count;
                    if (slot >= poseLimit) break;
                    if (slot == _ribbonSamples.Count) _ribbonSamples.Add(Playback.CreateCursor());
                    _ribbonSamples[slot].Sample(_sequence, time, false);
                    _ribbonTimes.Add(time, slot);
                }
                var frame = _ribbonSamples[slot].TryGetValue(r.Parent, out var matrix) ? matrix : Matrix4x4.Identity;
                var drop=Vector3.UnitZ*(.5f*r.Gravity*age*age);
                var a=Project(Vector3.Transform(r.Pivot+Vector3.UnitZ*r.Above,frame)-drop);
                var b=Project(Vector3.Transform(r.Pivot-Vector3.UnitZ*r.Below,frame)-drop);
                float next=(r.Tile%r.Columns+(float)i/steps)/r.Columns;
                if (i>0)
                {
                    Raster(lens,top,bottom,b,new(u,v),new(u,vEnd),new(next,vEnd),
                        texture,0,0,w,h,_rgba,_depth,ref budget,ribbon:tint);
                    Raster(lens,top,b,a,new(u,v),new(next,vEnd),new(next,v),
                        texture,0,0,w,h,_rgba,_depth,ref budget,ribbon:tint);
                    if (budget<0) return;
                }
                top=a; bottom=b; u=next;
            }
        }
    }
}
