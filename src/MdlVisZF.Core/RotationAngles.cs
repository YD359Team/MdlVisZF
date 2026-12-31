using System.Numerics;

namespace MdlVisZF.Core;

/// <summary>Local XYZ angles in degrees. Choose the representation closest to a reference in the same space.</summary>
internal static class RotationAngles
{
    internal static Vector3 Near(Quaternion q, Vector3 reference)
    {
        var m = Matrix4x4.CreateFromQuaternion(q);
        float cy = MathF.Sqrt(m.M11*m.M11 + m.M12*m.M12);
        const float degrees = 180/MathF.PI;
        static float Wrap(float angle) => MathF.IEEERemainder(angle,360);
        Vector3 Closest(Vector3 v) => new(
            reference.X + Wrap(v.X-reference.X),
            reference.Y + Wrap(v.Y-reference.Y),
            reference.Z + Wrap(v.Z-reference.Z));
        float y = MathF.Atan2(-m.M13,cy)*degrees;
        if (cy < 1e-5f)
        {
            // At a pole only X - sign(Y)*Z is determined. Share the correction
            // between the two free angles instead of abruptly resetting Z.
            float sign = MathF.CopySign(1,y);
            float correction = Wrap(MathF.Atan2(-m.M32,m.M22)*degrees - reference.X + sign*reference.Z)/2;
            return new(reference.X+correction, reference.Y+Wrap(y-reference.Y), reference.Z-sign*correction);
        }
        var xyz = new Vector3(MathF.Atan2(m.M23,m.M33)*degrees, y, MathF.Atan2(m.M12,m.M11)*degrees);
        var a = Closest(xyz);
        var b = Closest(new(xyz.X+180, 180-xyz.Y, xyz.Z+180));
        return Vector3.DistanceSquared(a,reference) <= Vector3.DistanceSquared(b,reference) ? a : b;
    }

    internal static Vector4 QuaternionValue(Vector3 degrees)
    {
        static float Radians(float angle) => MathF.IEEERemainder(angle,360)*(MathF.PI/180);
        var x = Quaternion.CreateFromAxisAngle(Vector3.UnitX,Radians(degrees.X));
        var y = Quaternion.CreateFromAxisAngle(Vector3.UnitY,Radians(degrees.Y));
        var z = Quaternion.CreateFromAxisAngle(Vector3.UnitZ,Radians(degrees.Z));
        var q = Quaternion.Normalize(z*y*x);
        return new(q.X,q.Y,q.Z,q.W);
    }
}
