using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly Dictionary<long, int> _ribbonTimes = [];
    private readonly List<MdxMotion.Playback> _ribbonSamples = [];

    private bool HasRibbons=>_position>0 && _soloClock<0 && _edits is { Ribbons.Count:>0 } &&
        Motion!=null && (uint)_sequence<Motion.Clips.Count;

    // Sample backwards from the playhead rather than accumulating trail points
    // across frames. Seeking backwards produces the same geometry as playback.
    private void PaintRibbons(Matrix4x4 rotation,float scale,float cx,float cy,Rectangle rect,ModelTarget target)
    {
        if (!HasRibbons) return;
        int w=target.Width,h=target.Height;
        var motion=Motion!;
        _ribbonTimes.Clear();
        int poseLimit=Math.Clamp(32768/Math.Max(1,motion.Nodes.Count),4,64);
        int budget=target.Capture?24_000_000:2_000_000;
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
            if (r.Rate<=0 || !(r.Life>0) || !float.IsFinite(r.Life) ||
                r.Rows is <1 or >1024 || r.Columns is <1 or >1024) continue;
            float length=Math.Min(_position*.001f,r.Life);
            int steps=(int)Math.Clamp(Math.Ceiling((double)length*r.Rate),1,poseLimit-1);
            var texture=target.Textured ? _materials.GetValueOrDefault((uint)r.Material).Image : null;
            Vector3 top=default,bottom=default;
            bool connected=false;
            for (int i=0;i<=steps;i++)
            {
                float age=length*i/steps;
                long time=Math.Max(0,_position-(long)Math.Round(age*1000));
                var edge=motion.SampleRibbon(r,_sequence,time,_fxClock-_position+time);
                if (!edge.Visible || !(edge.Alpha>0 && edge.Alpha<=1) || (uint)edge.Tile>=r.Rows*r.Columns ||
                    !float.IsFinite(edge.Color.LengthSquared()) || !float.IsFinite(edge.Above+edge.Below))
                {
                    connected=false;
                    continue;
                }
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
                var a=Project(Vector3.Transform(r.Pivot+Vector3.UnitY*edge.Above,frame)-drop);
                var b=Project(Vector3.Transform(r.Pivot-Vector3.UnitY*edge.Below,frame)-drop);
                if (connected)
                {
                    // Both ends of the segment must use the same atlas cell.
                    var tint=new Vector4(Vector3.Clamp(edge.Color,Vector3.Zero,Vector3.One),edge.Alpha);
                    float v=(float)(edge.Tile/r.Columns)/r.Rows,vEnd=v+1f/r.Rows;
                    float u=(edge.Tile%r.Columns+length*(i-1)/steps/r.Life)/r.Columns;
                    float next=(edge.Tile%r.Columns+age/r.Life)/r.Columns;
                    Raster(lens,top,bottom,b,new(u,v),new(u,vEnd),new(next,vEnd),
                        texture,0,0,w,h,target.Pixels,target.Depth,ref budget,ribbon:tint);
                    Raster(lens,top,b,a,new(u,v),new(next,vEnd),new(next,v),
                        texture,0,0,w,h,target.Pixels,target.Depth,ref budget,ribbon:tint);
                    if (budget<0 && target.Capture) throw new InvalidOperationException("Trail overdraw limit reached. Zoom out and try again.");
                    if (budget<0) return;
                }
                top=a; bottom=b; connected=true;
            }
        }
    }
}
