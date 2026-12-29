using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Dialogs;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private Func<Task> _choosePack = () => Task.CompletedTask;
    private readonly Button _packButton = new() { Text = "Textures ZIP…", IsVisible = false };
    private readonly Button _detach = new() { Text = "Detach", IsVisible = false };
    private TexturePack? _pack;
    private readonly Dictionary<int, PreviewTexture> _fixedImages = [];

    private void ApplyPack()
    {
        _images.Clear();
        foreach (var pair in _fixedImages) _images.Add(pair.Key, pair.Value);
        _packButton.IsVisible = _detach.IsVisible = _pack != null;
        _packButton.Text = _pack == null ? "Textures ZIP…" : "ZIP active…";
        if (_pack != null && _assets != null)
        {
            var (matched, requested, failed) = _pack.Apply(_assets, _images);
            _packButton.Text = $"ZIP {matched}/{requested}" + (failed == 0 ? "…" : $" · {failed} failed…");
        }
        _view.Bind(_assets, _images);
        RefreshSurface();
        StartLookup();
    }

    private void SetupPacks(Func<string, string?>? nativePicker)
    {
        using var embedded = typeof(InspectorForm).Assembly.GetManifestResourceStream("MdlVisZF.Textures.zip");
        if (embedded != null)
        {
            _pack = TexturePack.Read(embedded);
            ApplyPack();
        }
        _detach.Click += (_, _) =>
        {
            _pack = null;
            ApplyPack();
            Inspect(_tree.SelectedNode?.Content as Entry);
        };
        _packButton.Click += async (_, _) => await _choosePack();
        _choosePack = async () =>
        {
            try
            {
                TexturePack pack;
                if (nativePicker != null)
                {
                    if (nativePicker("zip") is not string path) return;
                    using var stream = File.OpenRead(path);
                    pack = TexturePack.Read(stream);
                }
                else
                {
                    var selected = await FileDialog.PickFileAsync(_owner, new FileDialogOptions
                    {
                        Title = "Choose a ZIP with game-relative BLP, DDS, PNG or TGA paths",
                        Filters = [new FileFilter("Texture pack", "zip")]
                    });
                    if (selected == null) return;
                    await using var stream = await selected.OpenReadAsync();
                    pack = TexturePack.Read(stream);
                }
                _pack = pack;
                ApplyPack();
                Inspect(_tree.SelectedNode?.Content as Entry);
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner, ex.Message); }
        };
    }
}
