using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

// Center stays in image units when the panel resizes. Both drawing and
// hit-testing use the same camera. UVs may lie outside the unit square.
internal sealed class TextureCamera(float width, float height, float inset, bool uv = false)
{
    internal Rectangle World { get; } = new(0,0,width,height);
    private Point _center = new(width/2,height/2);
    internal float Magnification { get; private set; } = 1;

    internal void Fit()
    {
        _center = World.Center;
        Magnification = 1;
    }

    internal Camera2D Frame(Rectangle viewport)
    {
        var available = new Rectangle(0,0,Math.Max(1,viewport.Width-2*inset),Math.Max(1,viewport.Height-2*inset));
        return new Camera2D(_center,Camera2D.Fit(World,available).Zoom*Magnification);
    }

    private void Limit(Point center) => _center = new(
        Math.Clamp(center.X,uv ? -4 : 0,uv ? 5 : World.Width),
        Math.Clamp(center.Y,uv ? -4 : 0,uv ? 5 : World.Height));

    internal void Pan(Rectangle viewport,float dx,float dy) =>
        Limit(Frame(viewport).Pan(dx,dy).Center);

    internal void Wheel(Rectangle viewport,Point cursor,int vertical,int horizontal)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0) return;
        if (vertical != 0)
        {
            var before = Frame(viewport);
            float next = Math.Clamp(Magnification * MathF.Pow(1.25f,vertical/120f),uv ? .125f : 1,32);
            if (next != Magnification)
            {
                Magnification = next;
                Limit(before.ZoomAt(cursor,Frame(viewport).Zoom,viewport).Center);
            }
        }
        if (horizontal != 0) Pan(viewport,-(float)horizontal,0);
    }
}
