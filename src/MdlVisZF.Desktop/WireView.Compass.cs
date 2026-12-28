using System.Numerics;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private static readonly (Vector3 Direction, string Label, int View, Color Tint)[] CompassAxes =
    [
        (Vector3.UnitX, "X", 2, new(252,105,117)), (-Vector3.UnitX, "−X", 5, new(252,105,117)),
        (Vector3.UnitY, "Y", 4, new(143,216,100)), (-Vector3.UnitY, "−Y", 1, new(143,216,100)),
        (Vector3.UnitZ, "Z", 3, new(91,161,255)), (-Vector3.UnitZ, "−Z", 6, new(91,161,255))
    ];

    // Use the same projected positions for painting and picking. Spread coincident
    // endpoints so both directions remain reachable in axis-aligned views.
    private int Compass(Graphics? g, Vector2 cursor)
    {
        if (LocalBounds.Width < 150 || LocalBounds.Height < 140) return 0;
        var center = new Vector2(LocalBounds.Width-66, 66);
        var rotation = Matrix4x4.CreateRotationZ(_camera.Yaw) * Matrix4x4.CreateRotationX(-_camera.Pitch);
        Span<Vector2> tips = stackalloc Vector2[6];
        for (int i = 0; i < tips.Length; i++)
        {
            var v = Vector3.Transform(CompassAxes[i].Direction, rotation);
            tips[i] = center + new Vector2(v.X, -v.Z) * 42;
        }
        for (int pass = 0; pass < 5; pass++)
            for (int i = 0; i < tips.Length; i++)
                for (int j = 0; j < i; j++)
                {
                    Vector2 d = tips[i] - tips[j];
                    float length = d.Length();
                    if (length >= 27) continue;
                    var push = (length < .01f ? new Vector2(.707f,.707f) : d/length) * ((27-length)/2);
                    tips[i] += push;
                    tips[j] -= push;
                }

        if (g != null)
        {
            g.FillEllipse(new Rectangle(center.X-60,center.Y-60,120,120), new Color(155,19,23,31));
            for (int i = 0; i < tips.Length; i++)
                g.DrawLine(new Point(center.X,center.Y),new Point(tips[i].X,tips[i].Y),CompassAxes[i].Tint,2);
        }
        var dark = new Color(24,30,40);
        for (int i = 0; i < tips.Length; i++)
        {
            var axis = CompassAxes[i];
            if (g == null)
            {
                if (Vector2.DistanceSquared(tips[i],cursor) <= 169) return axis.View;
                continue;
            }
            var bubble = new Rectangle(tips[i].X-12,tips[i].Y-12,24,24);
            bool positive = i % 2 == 0;
            g.FillEllipse(bubble, positive ? axis.Tint : dark);
            g.DrawEllipse(bubble, _viewIndex == axis.View ? new Color(255,255,255) : axis.Tint, 1.5f);
            g.DrawText(axis.Label,bubble,positive ? dark : axis.Tint,EffectiveFont,
                HorizontalContentAlignment.Center,VerticalContentAlignment.Center);
        }
        return 0;
    }
}
