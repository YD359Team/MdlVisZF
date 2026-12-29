using System.Numerics;

namespace MdlVisZF.Core;

public sealed record ParticleRamp(int Filter,float Middle,Vector4 Birth,Vector4 Peak,Vector4 End,Vector3 Sizes)
{
    public void Validate()
    {
        static bool Color(Vector4 t) => t.X is >=0 and <=1 && t.Y is >=0 and <=1 &&
            t.Z is >=0 and <=1 && t.W is >=0 and <=1;
        if (Filter is <0 or >4 || !(Middle is >=0 and <=1) ||
            !Color(Birth) || !Color(Peak) || !Color(End) ||
            !float.IsFinite(Sizes.X) || !float.IsFinite(Sizes.Y) || !float.IsFinite(Sizes.Z) ||
            Sizes.X<0 || Sizes.Y<0 || Sizes.Z<0)
            throw new InvalidOperationException("Check particle color, blend mode, size and middle time.");
    }

    internal void Write(BinaryWriter writer)
    {
        writer.Write(Middle);
        foreach (var color in new[]{Birth,Peak,End})
        {
            writer.Write(color.Z); writer.Write(color.Y); writer.Write(color.X);
        }
        foreach (var color in new[]{Birth,Peak,End}) writer.Write((byte)MathF.Round(color.W*255));
        writer.Write(Sizes.X); writer.Write(Sizes.Y); writer.Write(Sizes.Z);
    }
}
