using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private const float HandleSize = 74;
    private static readonly Color[] Axes = [new(255,93,94), new(121,225,122), new(83,165,255)];
    private static Point Pixel(Vector2 p) => new(p.X,p.Y);
    private static Rectangle Marker(Vector2 p, float r) => new(p.X-r,p.Y-r,2*r,2*r);

    // Use identical projected strokes for drawing and hit testing.
    private int Gizmo(Graphics? g, Vector2 mouse)
    {
        if (!CanEdit || _edit?.IsEdgeSlide == true || Tool != PointerTool.Select || (_pose != null && !CanPose)) return -1;
        var world = CanPose ? JointWorld() : _edit != null
            ? _edit.Pivot + _edits!.Offset(_selection!) + (_valid ? _edit.Shift : default)
            : ModelPivot ?? (GeometryTransform.Center(_selection!, VertexMode ? Vertices : null) + _edits!.Offset(_selection!));
        var center = PivotPixel(world);
        if (!float.IsFinite(center.LengthSquared())) return -1;
        if (!CanPose && PivotMode != PivotKind.Selection && _operation != Operation.Move)
        {
            g?.DrawEllipse(Marker(center,5),new Color(22,28,38),4);
            g?.DrawEllipse(Marker(center,5),new Color(255,201,97),2);
        }
        float best = 7;
        int hit = -1;
        for (int i = 0; i < 3; i++)
        {
            Color color = i == _axis ? new Color(255,215,90) : Axes[i];
            void Stroke(Vector2 a, Vector2 b)
            {
                if (g != null)
                {
                    g.DrawLine(Pixel(a), Pixel(b), new Color(23,27,34), 4);
                    g.DrawLine(Pixel(a), Pixel(b), color, 2);
                    return;
                }
                var ab = b-a;
                float t = Math.Clamp(Vector2.Dot(mouse-a,ab) / Math.Max(.001f,ab.LengthSquared()),0,1);
                float distance = Vector2.Distance(mouse,a+t*ab);
                if (distance < best) (hit,best) = (i,distance);
            }

            Vector2 label;
            if (_operation == Operation.Rotate)
            {
                Vector2 u = ScreenVector(WorldAxis((i+1)%3),center);
                Vector2 v = ScreenVector(WorldAxis((i+2)%3),center);
                var last = center + u * HandleSize;
                for (int j = 1; j <= 64; j++)
                {
                    var (sin,cos) = MathF.SinCos(j * MathF.Tau / 64);
                    var next = center + (u*cos + v*sin) * HandleSize;
                    Stroke(last,next);
                    last = next;
                }
                label = center + (u+v) * 62;
            }
            else
            {
                var dir = ScreenVector(WorldAxis(i),center);
                if (dir.LengthSquared() < .01f) continue;
                var unit = Vector2.Normalize(dir);
                var end = center + HandleSize * dir;
                Stroke(center + unit * 10, end);
                label = end + unit * 13;
                if (_operation == Operation.Scale) g?.FillRectangle(Marker(end,5),color);
                else
                {
                    var wing = new Vector2(-unit.Y,unit.X)*5;
                    Stroke(end,end - unit*10 + wing);
                    Stroke(end,end - unit*10 - wing);
                }
            }
            g?.DrawText("XYZ"[i].ToString(), new Rectangle(label.X-9,label.Y-10,18,20),color,EffectiveFont,
                HorizontalContentAlignment.Center,VerticalContentAlignment.Center);
        }
        return hit;
    }
}
