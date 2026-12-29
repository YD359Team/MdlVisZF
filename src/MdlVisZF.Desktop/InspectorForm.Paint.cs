using System.Globalization;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _paint = new() { Text = "Paint", ToolTip = "Open texture paint window" };
    private readonly HashSet<int> _paintDirty = [];
    private sealed record Stroke(int Id,PreviewTexture Before,bool WasFixed,bool WasDirty);
    private readonly List<Stroke> _strokes = [];
    private int _paintTarget = -1;
    private uint _brushRgb = 0xf06030;
    private int _paintRadius = 4;

    private void ResetPaint()
    {
        _strokes.Clear();
        _paintDirty.Clear();
        _paintTarget = -1;
    }

    private void RefreshBrush(int texture)
    {
        _paintTarget = texture;
        _paint.IsEnabled = _openUV.IsVisible && _images.ContainsKey(texture);
    }

    private void SetupPaint(Func<string,string?>? picker, Action<string,byte[]>? download)
    {
        _uvTools.Children.Add(_paint);
        _paint.Click += async (_,_) =>
        {
            int id = _paintTarget;
            if (!_images.TryGetValue(id,out var image)) return;
            using var window = CreatePaintWindow(id,image,picker,download);
            await window.ShowDialogAsync<bool>(_owner);
        };
    }

    private Form CreatePaintWindow(int id,PreviewTexture image,Func<string,string?>? picker,Action<string,byte[]>? download)
    {
        var window = new Form
        {
            Title = $"Texture Paint  ·  T{id}  ·  {image.Width} × {image.Height}",
            Size = new Size(Math.Clamp(_owner.ClientSize.Width-56,640,1240),
                Math.Clamp(_owner.ClientSize.Height-72,460,900)),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var canvas = new PaintCanvas(image);
        var done = new Button { Text = "Done painting" };
        var undo = new Button { Text = "Undo paint", ToolTip = "Undo stroke · Ctrl+Z" };
        var fit = new Button { Text = "Fit" };
        var png = new Button { Text = "PNG", ToolTip = "Export this texture separately" };
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 5, Docking = Dock.Top,
            Padding = new(6), OverflowX = Overflow.Auto, Children = { done, undo, fit, png }
        };
        StyleToolbar(bar);
        EditorIcons.Active(done,true);
        var sidebar = new StackPanel
        {
            Docking = Dock.Right, Width = 224, Padding = new(12), Spacing = 8, OverflowY = Overflow.Auto
        };
        var status = new Label { Text = "Wheel to zoom · Middle drag to pan", Docking = Dock.Bottom };
        var info = new Label { Text = $"T{id}  ·  {image.Width} × {image.Height}  ·  Alpha locked" };
        var dropper = new Button { Text = "Eyedropper", ToolTip = "Sample texture RGB · Right-click or Alt+click" };
        var hex = new TextBox { Text = $"#{_brushRgb:X6}", Width = 96, AccessibleName = "Brush HEX" };
        var radius = new TextBox { Text = _paintRadius.ToString(CultureInfo.InvariantCulture), Width = 54,
            AccessibleName = "Brush radius", ToolTip = "Radius in texture pixels · 1–64" };
        static Color FromRgb(uint rgb) => new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        var spectrum = new ColorPicker
        {
            Value = FromRgb(_brushRgb), ShowSpectrum = true, AllowAlpha = false, ShowHex = false,
            Width = 82, Height = 32, AccessibleName = "Color spectrum", ToolTip = "Spectrum and RGB sliders"
        };
        sidebar.Children.Add(info);
        sidebar.Children.Add(new Label { Text = "Brush color" });
        sidebar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { spectrum,hex } });
        uint[] colors =
        [
            0xffffff,0xc3cfda,0x8999ae,0x51637a,0x263346,0x000000,
            0xffc7aa,0xff7965,0xf06030,0xce334e,0x842544,0x4e232d,
            0xffed94,0xffb444,0xb88a59,0x865131,0x5b412f,0x312922,
            0xc5f18e,0x71cb66,0x23875c,0x164637,0x35d5b6,0x14798a,
            0x92e5ff,0x429eff,0x3852c7,0x854bdd,0xd18aff,0xff68ac
        ];
        bool syncing = false;
        void SetColor(uint rgb)
        {
            syncing = true;
            try
            {
                _brushRgb = rgb;
                spectrum.Value = FromRgb(rgb);
                hex.Text = $"#{rgb:X6}";
            }
            finally { syncing = false; }
        }
        foreach (var group in colors.Chunk(6))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (uint rgb in group)
            {
                var color = FromRgb(rgb);
                var swatch = new Button
                {
                    Size = new Size(27,25), Padding = new(0), BackgroundColor = color,
                    HoverBackgroundColor = color, PressedBackgroundColor = color,
                    BorderWidth = 1, BorderColor = new(93,109,128),
                    ToolTip = $"#{rgb:X6}", AccessibleName = $"Swatch #{rgb:X6}"
                };
                swatch.Click += (_,_) => { SetColor(rgb); Pick(false); };
                row.Children.Add(swatch);
            }
            sidebar.Children.Add(row);
        }
        sidebar.Children.Add(dropper);
        sidebar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new Label { Text = "Radius (px)" },radius } });
        sidebar.Children.Add(new Label { Text = "Right-click to sample" });
        sidebar.Children.Add(new Label { Text = "Wheel to zoom" });
        sidebar.Children.Add(new Label { Text = "Middle drag to pan" });
        window.Content = new DockPanel { Children = { bar,sidebar,status,canvas } };

        void Pick(bool active)
        {
            canvas.Picking=active;
            EditorIcons.Active(dropper,active);
            status.Text = active ? "Click a texture pixel · Esc cancels" : $"Brush   #{_brushRgb:X6}";
            canvas.InvalidateVisual();
        }
        bool ParseHex(out uint rgb)
        {
            rgb=0;
            string text=(hex.Text ?? "").Trim();
            if (text.StartsWith('#')) text=text[1..];
            return text.Length==6 && uint.TryParse(text,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out rgb);
        }
        spectrum.ValueChanged += (_,_) =>
        {
            if (syncing) return;
            var c=spectrum.Value;
            SetColor((uint)(c.R<<16 | c.G<<8 | c.B));
            Pick(false);
        };
        hex.TextChanged += (_,_) =>
        {
            if (syncing) return;
            if (!ParseHex(out uint color)) { status.Text="Use six hex digits · #RRGGBB"; return; }
            _brushRgb=color;
            syncing=true;
            try { spectrum.Value=FromRgb(color); }
            finally { syncing=false; }
            Pick(false);
        };
        radius.TextChanged += (_,_) =>
        {
            if (int.TryParse(radius.Text,out int r) && r is >=1 and <=64)
            {
                _paintRadius=r;
                status.Text=$"Brush radius   {r} px";
                canvas.InvalidateVisual();
            }
            else status.Text="Radius must be 1–64 px";
        };
        canvas.Brush = () => ParseHex(out uint rgb) && int.TryParse(radius.Text,out int r) && r is >=1 and <=64
            ? (rgb,r) : null;
        canvas.Status += text => status.Text=text;
        canvas.Picked += rgb => { SetColor(rgb); Pick(false); };
        dropper.Click += (_,_) => Pick(!canvas.Picking);
        fit.Click += (_,_) => canvas.Fit();
        done.Click += (_,_) => window.Accept(true);
        undo.IsEnabled=_strokes.Any(s=>s.Id==id);
        void Show(PreviewTexture current)
        {
            _images[id]=current;
            canvas.UpdateImage(current);
            _view.Bind(_assets,_images);
            RefreshSurface();
            undo.IsEnabled=_strokes.Any(s=>s.Id==id);
        }
        canvas.Painted += (points,r,color) =>
        {
            if (!_images.TryGetValue(id,out var before)) return;
            try
            {
                var after = before.Paint(points,r,color);
                _strokes.Add(new(id,before,_fixedImages.ContainsKey(id),_paintDirty.Contains(id)));
                while (_strokes.Count>64 || _strokes.Sum(s=>(long)s.Before.Pixels.Length)>32*1024*1024)
                    _strokes.RemoveAt(0);
                _paintDirty.Add(id);
                _fixedImages[id] = after;
                Show(after);
            }
            catch (InvalidOperationException ex) { status.Text = ex.Message; }
        };
        void UndoStroke()
        {
            if (canvas.CancelGesture()) return;
            int i = _strokes.FindLastIndex(s=>s.Id==id);
            if (i<0) return;
            var stroke = _strokes[i];
            _strokes.RemoveAt(i);
            if (!stroke.WasDirty) _paintDirty.Remove(id);
            if (stroke.WasFixed) _fixedImages[id] = stroke.Before;
            else _fixedImages.Remove(id);
            Show(stroke.Before);
        }
        undo.Click += (_,_) => UndoStroke();
        window.PreviewKeyDown += (_,e) =>
        {
            if (e.Key==Key.Escape && (canvas.CancelGesture() || canvas.Picking))
            {
                Pick(false);
                e.Handled=true;
            }
            if (e.Key==Key.Z && e.Modifiers.HasFlag(KeyModifiers.Control) && window.FocusedElement is not TextBox)
            {
                UndoStroke();
                e.Handled=true;
            }
        };
        png.Click += async (_,_) =>
        {
            if (!_images.TryGetValue(id,out var current)) return;
            try
            {
                string name = $"Texture-T{id}.png";
                if (download != null) download(name,current.ToPng());
                else
                {
                    string? path = picker != null ? picker("png") :
                        await FileDialog.SaveFileAsync(window,new FileDialogOptions
                        {
                            Title = "Export a new PNG", FileName = name, Filters = [new FileFilter("PNG","png")]
                        });
                    if (string.IsNullOrWhiteSpace(path)) return;
                    if (!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)) path += ".png";
                    var bytes = current.ToPng();
                    using var file = new FileStream(path,FileMode.CreateNew);
                    file.Write(bytes);
                }
                status.Text = $"T{id} · PNG export requested";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(window,ex.Message); }
        };
        return window;
    }
}
