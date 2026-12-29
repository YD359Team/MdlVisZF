using System.Globalization;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _paint = new() { Text = "Paint" };
    private readonly Button _undoStroke = new() { Text = "Undo paint" };
    private readonly StackPanel _brushBar = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 3, Docking = Dock.Top,
        Padding = new(3), OverflowX = Overflow.Auto, IsVisible = false
    };
    private readonly HashSet<int> _paintDirty = [];
    private sealed record Stroke(int Id,PreviewTexture Before,bool WasFixed,bool WasDirty);
    private readonly List<Stroke> _strokes = [];
    private int _paintTarget = -1;
    private readonly TextBox _hex = new() { Text = "#F06030", Width = 84, ToolTip = "Brush RGB" };
    private readonly TextBox _radius = new() { Text = "4", Width = 38, ToolTip = "Radius in pixels (1–64)" };

    private void ResetPaint()
    {
        _strokes.Clear();
        _paintDirty.Clear();
        _uv.Brush = null;
        _brushBar.IsVisible = false;
        _paintTarget = -1;
    }

    private (uint Color,int Radius)? ReadBrush()
    {
        string hex = (_hex.Text ?? "").Trim().TrimStart('#');
        if (hex.Length==6 && uint.TryParse(hex,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var color)
            && int.TryParse(_radius.Text,out int radius) && radius is >=1 and <=64) return (color,radius);
        _uvScope.Text = "Use #RRGGBB and radius 1–64";
        return null;
    }

    private void RefreshBrush(int texture)
    {
        _paintTarget = texture;
        _paint.IsEnabled = _openUV.IsVisible && _images.ContainsKey(texture);
        if (!_paint.IsEnabled) _uv.Brush = null;
        bool active = _uv.Brush != null;
        _paint.Text = active ? "Edit UV" : "Paint";
        _brushBar.IsVisible = active;
        foreach (var b in _uvTools.Children.OfType<Button>().Skip(2)) b.IsVisible = !active;
        _undoStroke.IsEnabled = _strokes.Any(s=>s.Id==texture);
        if (active)
        {
            var image = _images[texture];
            _uvScope.Text = $"T{texture} · {image.Width}×{image.Height} · RGB · alpha locked";
        }
    }

    private void SetupPaint(Func<string,string?>? picker, Action<string,byte[]>? download)
    {
        _uvTools.Children.Add(_paint);
        _paint.Click += (_,_) =>
        {
            _uv.Brush = _uv.Brush == null ? ReadBrush : null;
            RefreshSurface();
        };
        var png = new Button { Text = "PNG", ToolTip = "Export this texture separately" };
        _brushBar.Children.Add(_hex);
        _brushBar.Children.Add(_radius);
        _brushBar.Children.Add(png);
        _brushBar.Children.Add(_undoStroke);
        StyleToolbar(_brushBar);
        void Show(int id,PreviewTexture image)
        {
            _images[id] = image;
            _view.Bind(_assets,_images);
            RefreshSurface();
        }
        _uv.Painted += points =>
        {
            int id = _paintTarget;
            if (!_images.TryGetValue(id,out var before) || ReadBrush() is not { } brush) return;
            try
            {
                var after = before.Paint(points,brush.Radius,brush.Color);
                _strokes.Add(new(id,before,_fixedImages.ContainsKey(id),_paintDirty.Contains(id)));
                while (_strokes.Count>64 || _strokes.Sum(s=>(long)s.Before.Pixels.Length)>32*1024*1024)
                    _strokes.RemoveAt(0);
                _paintDirty.Add(id);
                _fixedImages[id] = after;
                Show(id,after);
            }
            catch (InvalidOperationException ex) { _uvScope.Text = ex.Message; }
        };
        _undoStroke.Click += (_,_) =>
        {
            int i = _strokes.FindLastIndex(s=>s.Id==_paintTarget);
            if (i<0) return;
            var stroke = _strokes[i];
            _strokes.RemoveAt(i);
            if (!stroke.WasDirty) _paintDirty.Remove(stroke.Id);
            if (stroke.WasFixed) _fixedImages[stroke.Id] = stroke.Before;
            else _fixedImages.Remove(stroke.Id);
            Show(stroke.Id,stroke.Before);
        };
        png.Click += async (_,_) =>
        {
            int id = _paintTarget;
            if (!_images.TryGetValue(id,out var image)) return;
            try
            {
                string name = $"Texture-T{id}.png";
                if (download != null) download(name,image.ToPng());
                else
                {
                    string? path = picker != null ? picker("png") :
                        await FileDialog.SaveFileAsync(_owner,new FileDialogOptions
                        {
                            Title = "Export a new PNG", FileName = name, Filters = [new FileFilter("PNG","png")]
                        });
                    if (string.IsNullOrWhiteSpace(path)) return;
                    if (!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)) path += ".png";
                    var bytes = image.ToPng();
                    using var file = new FileStream(path,FileMode.CreateNew);
                    file.Write(bytes);
                }
                _editStatus.Text = $"T{id} · PNG export requested";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
        };
    }
}
