using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>Orthographic viewport state. All offsets are measured from the viewport center.</summary>
public sealed class OrbitCamera
{
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public float Zoom { get; private set; }
    public Vector2 Offset { get; private set; }

    public OrbitCamera() => Reset();

    public void Reset()
    {
        Yaw = -0.6f;
        Pitch = 0.35f;
        Zoom = 1;
        Offset = Vector2.Zero;
    }

    public void Orbit(Vector2 delta)
    {
        Yaw = MathF.IEEERemainder(Yaw + delta.X * 0.01f, MathF.Tau);
        Pitch = Math.Clamp(Pitch + delta.Y * 0.01f, -MathF.PI / 2, MathF.PI / 2);
    }

    public void Pan(Vector2 delta) => Offset += delta;

    public void ZoomAt(Vector2 cursor, int steps)
    {
        float next = Math.Clamp(Zoom * MathF.Pow(1.15f, steps), 0.1f, 20f);
        if (next == Zoom) return;
        Offset = cursor - (cursor - Offset) * (next / Zoom);
        Zoom = next;
    }
}
