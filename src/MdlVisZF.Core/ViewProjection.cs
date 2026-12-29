using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>Camera space is X right, Y away, Z up. The focus plane has unit magnification.</summary>
public readonly record struct ViewProjection
{
    public float Strength { get; }
    public float Extent { get; }

    public ViewProjection(bool perspective, float extent)
    {
        Extent = float.IsFinite(extent) ? Math.Max(1,extent) : 1;
        // Keep even displaced meshes in front of the eye without changing the focus-plane scale.
        Strength = perspective ? Math.Min(.36f,.78f/Extent) : 0;
    }

    public float W(float depth) => 1 + Strength*depth;

    public Vector3 Project(Vector3 camera) => camera / Math.Max(.05f,W(camera.Y));

    // Projected depth is affine across a triangle. It also recovers reciprocal W for UVs.
    public float ReciprocalW(float projectedDepth) => 1 - Strength*projectedDepth;

    public (Vector3 Start,Vector3 Direction) Ray(Vector2 plane)
    {
        var direction = new Vector3(plane.X*Strength,1,plane.Y*Strength);
        return (new Vector3(plane.X,0,plane.Y) - direction*(Extent*1.1f),direction);
    }

    // Clip grid lines before division. A large grid can extend behind the eye.
    public bool ClipGrid(ref Vector3 a, ref Vector3 b)
    {
        if (Strength == 0) return true;
        if (b.Y < a.Y) (a,b) = (b,a);
        float near = -.85f/Strength, far = 4/Strength;
        if (b.Y <= near || a.Y >= far) return false;
        if (a.Y < near) a = Vector3.Lerp(a,b,(near-a.Y)/(b.Y-a.Y));
        if (b.Y > far) b = Vector3.Lerp(a,b,(far-a.Y)/(b.Y-a.Y));
        return true;
    }
}
