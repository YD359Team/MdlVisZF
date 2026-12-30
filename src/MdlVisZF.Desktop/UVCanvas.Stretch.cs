using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;

namespace MdlVisZF.Desktop;

internal sealed partial class UVCanvas
{
    internal bool ShowStretch { get; set; }
    private int[][]? _bands;
    private static readonly Color[] StretchColors =
    [
        new(170,24,164,132), new(196,239,177,49), new(214,227,64,62), new(220,193,89,255)
    ];

    private void DrawStretch(Graphics g, ReadOnlySpan<Point> points, Geoset mesh)
    {
        if (_bands == null)
        {
            // Group once per changed mesh or texture. Draw at most four batches per frame.
            var ratios = UVInspection.StretchRatios(mesh,_surface?.Source.Width ?? 1,_surface?.Source.Height ?? 1);
            static int Band(float r) => !float.IsFinite(r) ? 3 : r >= 2 ? 2 : r >= 1.25f ? 1 : 0;
            Span<int> counts = stackalloc int[4];
            counts.Clear();
            foreach (float ratio in ratios) counts[Band(ratio)] += 3;
            _bands = new int[4][];
            for (int i=0;i<4;i++) _bands[i] = new int[counts[i]];
            counts.Clear();
            var indices = mesh.Indices.Span;
            for (int f=0;f<ratios.Length;f++)
            {
                int band=Band(ratios[f]);
                for (int i=0;i<3;i++) _bands[band][counts[band]++] = indices[3*f+i];
            }
        }
        for (int i=0;i<_bands.Length;i++)
            if (_bands[i].Length > 0) g.FillTriangles(points,_bands[i],StretchColors[i]);
    }
}
