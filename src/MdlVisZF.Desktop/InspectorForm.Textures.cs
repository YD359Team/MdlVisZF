using MdlVisZF.Core;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Dialogs;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Dictionary<int, PreviewTexture> _images = [];
    private readonly Button _saveTexture = new() { Text="Save texture…", IsVisible=false };
    private readonly Button _loadTexture = new() { Text = "Load texture…" };
    private readonly Button _mode = new() { Text = "View: Textured" };

    private int TextureTarget(Entry? entry)
    {
        if (_assets == null || entry == null || entry.Kind is Kind.Joint or Kind.Clip) return -1;
        if (entry.Kind==Kind.Ribbon && _document!=null)
            return _assets.PreviewTextureId((uint)_document.Ribbons[entry.Id].Material);
        if (entry.Kind == Kind.Particle && _document != null)
        {
            int texture = _document.Particles[entry.Id].Texture;
            return (uint)texture<_assets.Textures.Count ? texture : -1;
        }
        if (entry.Kind == Kind.Texture)
            return (uint)entry.Id<_assets.Textures.Count ? entry.Id : -1;
        uint material = entry.Kind == Kind.Mesh ? _meshes[entry.Id].MaterialId : (uint)entry.Id;
        return _assets.PreviewTextureId(material);
    }

    private void ReadDemoTextures(Stream file)
    {
        // Private synthetic fixture chunks only. Never follow a model-supplied path.
        if (_index == null || _assets == null) return;
        int id = 0;
        foreach (var chunk in _index.Chunks.Where(c => c.Tag == "ZFTX").Take(2))
        {
            if (id >= _assets.Textures.Count || chunk.Size > 8192) break;
            file.Position = chunk.DataOffset;
            var data = new byte[chunk.Size];
            file.ReadExactly(data);
            try
            {
                using var stream = new MemoryStream(data, false);
                _fixedImages[id] = PreviewTexture.Read(stream);
            }
            catch (InvalidDataException) { }
            id++;
        }
        ApplyPack();
    }

    private readonly Func<string,string?>? _savePicker;
    private readonly Action<string,byte[]>? _downloadCopy;
    private string _modelName = "Model";

    private Task<bool> SaveNamedCopy(string name,string suffix,string format,byte[] content)
    {
        string stem=Path.GetFileNameWithoutExtension(name.Replace('\\','/'));
        stem=string.Concat(stem.Where(c=>char.IsLetterOrDigit(c) || c is '-' or '_' or ' ').Take(80)).Trim();
        stem=(stem.Length==0 ? "Model" : stem)+suffix;
        return SaveCopy(_owner,stem,format,()=>content,
            _savePicker==null ? null : ext=>_savePicker($"save-copy:{stem}.{ext}"),_downloadCopy);
    }

    private static Task<bool> SaveTexture(Form owner,int id,PreviewTexture texture,string format,
        Func<string,string?>? picker,Action<string,byte[]>? download) =>
        SaveCopy(owner,$"Texture-T{id}",format,()=>format switch
        {
            "blp"=>texture.ToBlp(), "tga"=>texture.ToTga(), _=>texture.ToPng()
        },picker,download);

    private static async Task<bool> SaveCopy(Form owner,string stem,string format,Func<byte[]> generate,
        Func<string,string?>? picker,Action<string,byte[]>? download)
    {
        string name=$"{stem}.{format}";
        if (download!=null) { download(name,generate()); return true; }
        string? path=picker!=null ? picker(format) :
            await FileDialog.SaveFileAsync(owner,new FileDialogOptions
            {
                Title=$"Export a new {format.ToUpperInvariant()} file", FileName=name,
                Filters=[new FileFilter(format.ToUpperInvariant(),format)]
            });
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (!path.EndsWith("."+format,StringComparison.OrdinalIgnoreCase)) path+="."+format;
        var bytes=generate();
        using var output=new FileStream(path,FileMode.CreateNew);
        output.Write(bytes);
        return true;
    }

    private void SetupTextures(Func<string, string?>? nativePicker,Action<string,byte[]>? download)
    {
        _saveTexture.Click += (_,_) =>
        {
            int id=TextureTarget(_tree.SelectedNode?.Content as Entry);
            if (!_images.TryGetValue(id,out var image)) return;
            List<MenuItem> items=[];
            foreach (string ext in new[]{"png","tga","blp"})
            {
                var option=new MenuItem { Text=ext=="blp"?"BLP1 · 256 colors + alpha":ext.ToUpperInvariant() };
                option.Click+=async (_,_) =>
                {
                    try { await SaveTexture(_owner,id,image,ext,nativePicker,download); }
                    catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
                };
                items.Add(option);
            }
            Popup(_saveTexture,items);
        };
        _loadTexture.IsEnabled = false;
        _mode.Click += (_, _) =>
        {
            _view.SetMode(_view.Mode switch
            {
                WireView.Shading.Textured => WireView.Shading.Solid,
                WireView.Shading.Solid => WireView.Shading.Wire,
                _ => WireView.Shading.Textured
            });
            EditorIcons.Set(_mode, _view.Mode switch
            {
                WireView.Shading.Textured => EditorIcons.Texture,
                WireView.Shading.Solid => EditorIcons.Solid,
                _ => EditorIcons.Wire
            }, $"View: {_view.Mode}", $"{_view.Mode} · Cycle viewport shading");
        };
        _loadTexture.Click += async (_, _) =>
        {
            var model = _assets;
            int id = TextureTarget(_tree.SelectedNode?.Content as Entry);
            if (id < 0) return;
            if (_paintDirty.Contains(id) && !await MessageBox.ConfirmAsync(_owner,"Replace the painted texture and discard its strokes?")) return;
            try
            {
                PreviewTexture texture;
                if (nativePicker != null)
                {
                    if (nativePicker("texture") is not string path) return;
                    using var file = File.OpenRead(path);
                    texture = PreviewTexture.Read(file);
                }
                else
                {
                    var selected = await FileDialog.PickFileAsync(_owner, new FileDialogOptions
                    {
                        Title = $"Preview texture T{id}",
                        Filters = [new FileFilter("BLP1, DDS, PNG or TGA", "blp", "dds", "png", "tga")]
                    });
                    if (selected == null) return;
                    await using var file = await selected.OpenReadAsync();
                    texture = PreviewTexture.Read(file);
                }
                if (model != _assets) return;
                if (_images.Where(p => p.Key != id).Select(p => p.Value).Distinct().Sum(t => (long)t.Pixels.Length) +
                    texture.Pixels.Length > 64 * 1024 * 1024)
                    throw new InvalidDataException("Texture preview budget exceeded (64 MiB).");
                _strokes.Forget(id);
                _paintDirty.Remove(id);
                _overrides.Add(id);
                _fixedImages[id] = texture;
                ApplyPack();
                _view.SetMode(WireView.Shading.Textured);
                EditorIcons.Set(_mode, EditorIcons.Texture, "View: Textured", "Textured · Cycle viewport shading");
                Inspect(_tree.SelectedNode?.Content as Entry);
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner, ex.Message); }
        };
    }
}
