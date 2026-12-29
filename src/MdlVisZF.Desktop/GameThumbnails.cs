using System.Numerics;
using MdlVisZF.Core;
using MdlVisZF.GameFiles;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Imaging;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

// ListBox virtualizes its children. Only queue rows that reached a paint pass.
internal sealed class ModelList : ListBox
{
    private const int SizePx = 48;
    private readonly Dictionary<GameModel, Image?> _cache = [];
    private readonly Queue<GameModel> _order = [];
    private readonly List<GameModel> _pending = [];
    private CancellationTokenSource? _work;
    public SemaphoreSlim? Gate { get; set; }

    public ModelList()
    {
        // Scroll also clips the selection and overscan rows to the viewport.
        OverflowY = Overflow.Scroll;
        OverflowX = Overflow.Hidden;
        ItemHeight = SizePx;
        ItemTemplate = value => new ModelRow((GameModel)value, _cache.GetValueOrDefault((GameModel)value));
    }

    private sealed class ModelRow : DockPanel
    {
        public GameModel Model { get; }
        public PictureBox Icon { get; } = new()
        {
            Docking = Dock.Left, Width = SizePx - 6, Height = SizePx - 6,
            Margin = new(3, 3, 8, 3), Background = new(28, 33, 41)
        };

        public ModelRow(GameModel model, Image? image)
        {
            Model = model;
            Icon.SetImage(image);
            Children.Add(Icon);
            Children.Add(new Label
            {
                Docking = Dock.Right, Width = 48, Text = model.Edition.ToString(),
                TextColor = new(129, 210, 202), HorizontalContentAlign = HorizontalContentAlignment.Center,
                VerticalContentAlign = VerticalContentAlignment.Center
            });
            string name = model.Title.Length > 0 ? model.Title : model.Name;
            Children.Add(new Label
            {
                Text = name + (model.Codes.Length > 0 ? "  ·  " + model.Codes : ""),
                HorizontalContentAlign = HorizontalContentAlignment.Left,
                VerticalContentAlign = VerticalContentAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
    }

    public void ResetThumbnails()
    {
        _work?.Cancel();
        _work = null;
        _pending.Clear();
        _order.Clear();
        _cache.Clear();
    }

    protected override void DrawContent(Graphics g)
    {
        base.DrawContent(g);
        _pending.Clear();
        foreach (var row in Children.OfType<ModelRow>())
            if (!_cache.ContainsKey(row.Model)) _pending.Add(row.Model);
        if (_work == null && Gate != null && _pending.Count > 0)
        {
            _work = new();
            _ = RenderBatchAsync(Gate, _work);
        }
    }

    private async Task RenderBatchAsync(SemaphoreSlim gate, CancellationTokenSource request)
    {
        var token = request.Token;
        try
        {
            await Task.Delay(140, token);
            await gate.WaitAsync(token);
            try
            {
                var batch = _pending.Take(6).ToArray();
                if (batch.Length == 0) return;
                var pixels = await Task.Run(() =>
                {
                    var results = new Dictionary<GameModel, byte[]>();
                    GameCatalog.VisitMeshes(batch, (item, meshes) =>
                        results[item] = WireView.Thumbnail(meshes, SizePx, token), token);
                    return results;
                }, token);
                token.ThrowIfCancellationRequested();
                foreach (var item in batch)
                {
                    if (_cache.Count >= 192) _cache.Remove(_order.Dequeue());
                    _order.Enqueue(item);
                    _cache[item] = pixels.TryGetValue(item, out var data) ? new Image(SizePx, SizePx, data) : null;
                }
                foreach (var row in Children.OfType<ModelRow>().ToArray())
                    if (batch.Contains(row.Model)) row.Icon.SetImage(_cache[row.Model]);
            }
            finally { gate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { Gate = null; } // A failed thumbnail must not prevent opening a model.
        finally
        {
            if (_work == request)
            {
                _work = null;
                InvalidateVisual();
            }
            request.Dispose();
        }
    }
}

internal sealed partial class WireView
{
    // Geometry-only thumbnails avoid unpacking textures or constructing a document per row.
    internal static byte[] Thumbnail(Geoset[] meshes, int size, CancellationToken token)
    {
        var pixels = new byte[size*size*4];
        if (meshes.Length == 0) return pixels;
        var depth = new float[size*size];
        Array.Fill(depth, float.PositiveInfinity);
        var rotation = Matrix4x4.CreateRotationZ(-0.65f) * Matrix4x4.CreateRotationX(-0.32f);
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var mesh in meshes)
            foreach (var point in mesh.Positions.Span)
            {
                var v = Vector3.Transform(point, rotation);
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }
        var center = min * .5f + max * .5f;
        float scale = (size-4) / Math.Max(1e-6f, Math.Max(max.X-min.X, max.Z-min.Z));
        int budget = 1_000_000;
        foreach (var mesh in meshes)
        {
            token.ThrowIfCancellationRequested();
            var points = mesh.Positions.ToArray();
            for (int i = 0; i < points.Length; i++)
            {
                var p = (Vector3.Transform(points[i], rotation) - center) * scale;
                points[i] = new(size*.5f + p.X, size*.5f - p.Z, p.Y);
            }
            var faces = mesh.Indices.Span;
            for (int i = 0; i < faces.Length; i += 3)
            {
                var a = points[faces[i]];
                var b = points[faces[i+1]];
                var c = points[faces[i+2]];
                var n = Vector3.Normalize(Vector3.Cross(b-a, c-a));
                if (!float.IsFinite(n.Z)) continue;
                if (n.Z > 0) n = -n;
                byte shade = (byte)(75 + 148 * Math.Clamp(-.45f*n.X - .62f*n.Y - .64f*n.Z, 0, 1));
                Raster(default, a, b, c, default, default, default, null, 0, shade, size, size, pixels, depth, ref budget);
                if (budget < 0) return pixels;
            }
        }
        return pixels;
    }
}
