using System.Numerics;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private enum GridPlane { World, Base, Off }
    private GridPlane _grid;
    private double _baseZ;

    public Button GridButton()
    {
        var button = new Button { Text = "Grid: Z = 0", Width = 104 };
        button.Click += (_, _) =>
        {
            _grid = _grid switch
            {
                GridPlane.World => GridPlane.Base,
                GridPlane.Base => GridPlane.Off,
                _ => GridPlane.World
            };
            button.Text = _grid switch
            {
                GridPlane.World => "Grid: Z = 0",
                GridPlane.Base => "Grid: Base",
                _ => "Grid: Off"
            };
            InvalidateVisual();
        };
        return button;
    }

    private void DrawGrid(Graphics g, Func<Vector3, Point> project, float scale)
    {
        if (_grid == GridPlane.Off || scale <= 0) return;
        // The viewport normalizes around its bounds. Transform the original
        // coordinate plane exactly once, independently of mesh edits and pose.
        double height = ((_grid == GridPlane.World ? 0 : _baseZ) - _z) / _radius;
        if (Math.Abs(height) > 1e6) return;
        float z = (float)height;
        double step = Math.Pow(2, Math.Ceiling(Math.Log2(20 * _radius / scale)));
        float spacing = (float)(step / _radius);
        int half = Math.Clamp((int)(Math.Max(LocalBounds.Width, LocalBounds.Height) / 22), 16, 100);
        float extent = (half + 1) * spacing;
        for (int i = -half; i <= half; i++)
        {
            Line(_x, true);
            Line(_y, false);
            void Line(double center, bool alongY)
            {
                double offset = center % step;
                double coordinate = i * step - offset;
                bool axis = Math.Abs(center + coordinate) < step * .001;
                bool major = Math.Abs(Math.IEEERemainder(center + coordinate, step * 4)) < step * .001;
                float t = (float)(coordinate / _radius);
                Color color = axis ? (alongY ? new(62, 115, 93) : new(138, 72, 79)) :
                    major ? new(52, 60, 73) : new(36, 42, 52);
                var a = alongY ? new Vector3(t, -extent, z) : new Vector3(-extent, t, z);
                var b = alongY ? new Vector3(t, extent, z) : new Vector3(extent, t, z);
                g.DrawLine(project(a), project(b), color, axis ? 1.5f : 1);
            }
        }
    }
}
