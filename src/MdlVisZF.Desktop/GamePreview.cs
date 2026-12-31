using ZeppelinForms.Forms.Controls.Text;
using MdlVisZF.Core;
using MdlVisZF.GameFiles;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Docking;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly WireView _preview = new() { AssetPreview = true };
    private readonly Label _previewInfo = FolderLabel();
    private void FavoriteIcon(bool starred)
    {
        EditorIcons.Set(_favorite, EditorIcons.Star, starred ? "Unfavorite" : "Favorite");
        if (starred) _favorite.TextColor = new(255,195,77);
    }

    private readonly Button _favorite = new() { Text = "Favorite", IsEnabled = false };
    private readonly Button _variant = new() { Text = "Variant", IsEnabled = false };
    private readonly string _shelfFile = Path.ChangeExtension(GameFolders.SettingsFile, "shelf.json");
    private ModelShelf _shelf = new();
    private ShelfFilter _scope;
    private CancellationTokenSource? _previewRequest;
    private Action? _returnView;
    partial void ReturnToEditor() => _returnView?.Invoke();

    private void SaveShelf()
    {
        _owner.UpdateShelf(this, _shelf);
        try { _shelf.Save(_shelfFile); }
        catch (Exception ex) { _count.Text = ex.Message; }
    }

    private void SetupPreview(DockHost host, DockItem viewport)
    {
        try { _shelf = ModelShelf.Load(_shelfFile); }
        catch (Exception ex) { _lookup.Text = ex.Message; }
        _owner.ShelfChanged += (source, shelf) =>
        {
            if (source == this) return;
            _shelf = new ModelShelf
            {
                Categories = _shelf.Categories, Favorites = shelf.Favorites, Recent = shelf.Recent
            };
            if (_selectedGame is { } item)
                FavoriteIcon(_shelf.Favorites.Contains(item.Key));
            if (_scope != ShelfFilter.All) FilterCatalog();
        };
        var back = new Button { Text = "Back to scene", ToolTip = "Return to editor" };
        var bar = new StackPanel
        {
            Docking = Dock.Top, Orientation = Orientation.Horizontal, Spacing = 5, Padding = new(6),
            OverflowX = Overflow.Auto, Children = { _openGame, back, _favorite, _variant, _preview.GridButton(),
                ScreenshotButton(_preview,()=>_selectedGame?.RelativePath ?? "Preview") }
        };
        EditorIcons.Set(_variant, EditorIcons.Lod, "Variant", "Next model variant");
        FavoriteIcon(false);
        StyleToolbar(bar);
        _previewInfo.Docking = Dock.Bottom;
        _previewInfo.MaxLines = 4;
        _previewInfo.Margin = new(8, 5);
        var preview = new DockItem("preview", "Preview · read only",
            new DockPanel { BorderWidth = 2, BorderColor = new(255,183,70), Children = { bar, _previewInfo, _preview.MotionWorkspace() } }) { CanClose = false };
        host.DockTo(preview, DockPosition.Tabbed, viewport);
        _returnView = () => { _preview.Pause(); host.Show(viewport); };
        _owner.Closed += (_, _) => _preview.Pause();
        back.Click += (_, _) => _returnView?.Invoke();
        _favorite.Click += (_, _) =>
        {
            if (_selectedGame is not GameModel model) return;
            if (!_shelf.Favorites.Add(model.Key)) _shelf.Favorites.Remove(model.Key);
            FavoriteIcon(_shelf.Favorites.Contains(model.Key));
            if (_scope == ShelfFilter.Favorites) FilterCatalog();
            SaveShelf();
        };
        _variant.Click += (_, _) =>
        {
            if (_selectedGame is not GameModel item || _catalog == null) return;
            var variants = _catalog.Variants(item);
            if (variants.Length == 0) return;
            var next = variants[(Array.IndexOf(variants, item) + 1) % variants.Length];
            if (!_rowsShown.Contains(next))
            {
                PresentRows(variants, item);
                _resetCatalog.IsVisible = true;
                _count.Text = $"Variants · {variants.Length} of {_catalog.Models.Length:N0}";
            }
            RevealGame(next);
        };
        GameSelected += model =>
        {
            _previewRequest?.Cancel();
            _preview.BindMotion(null);
            _preview.SetMeshes([], [], true);
            _preview.Bind(null, []);
            _previewInfo.Text = "";
            _favorite.IsEnabled = model != null;
            _variant.IsEnabled = model != null && _catalog?.Variants(model).Length > 1;
            if (model == null)
            {
                _previewInfo.Text = "Select a model in Models to preview it here.";
                return;
            }
            FavoriteIcon(_shelf.Favorites.Contains(model.Key));
            _view.Pause();
            host.Show(preview);
            _previewInfo.Text = $"Loading {model.Name}…";
            _previewRequest = new();
            _ = PreviewAsync(model, _previewRequest);
        };
        host.Show(viewport);
    }

    private async Task PreviewAsync(GameModel item, CancellationTokenSource request)
    {
        var token = request.Token;
        var folders = _folders;
        try
        {
            await Task.Delay(180, token);
            await _archiveGate.WaitAsync(token);
            try
            {
                var data = await Task.Run(() =>
                {
                    using var file = new MemoryStream(item.Read(), false);
                    token.ThrowIfCancellationRequested();
                    var index = MdxIndex.Read(file);
                    var meshes = MdxGeometry.Read(file, index);
                    MdxMotion? rig = null;
                    string? warning = null;
                    try { rig = MdxMotion.Read(file, index); }
                    catch (InvalidDataException ex) { warning = ex.Message; }
                    return (index.Version, meshes, rig, warning, assets: ModelAssets.Read(file, index));
                }, token);
                token.ThrowIfCancellationRequested();
                int lod = data.meshes.Where(m => m.Indices.Length > 0 && m.LevelOfDetail >= 0).Select(m => m.LevelOfDetail).DefaultIfEmpty(-1).Min();
                var visible = data.meshes.Where(m => m.Indices.Length > 0 &&
                    (m.LevelOfDetail < 0 || m.LevelOfDetail == lod)).ToArray();
                _preview.BindMotion(data.rig, data.warning);
                _preview.SetMeshes(visible, visible, true);
                string geometry = visible.Length == 0 ? "No mesh triangles" :
                    $"{visible.Sum(m => m.Indices.Length / 3):N0} triangles";
                _previewInfo.Text = $"{item.Source}   ·   MDX {data.Version}   ·   {geometry}   ·   {item.RelativePath}";
                var result = await Task.Run(() => GameTextures.Resolve(folders, data.assets,
                    item.Edition == ModelEdition.HD, new Dictionary<int, PreviewTexture>(), token,
                    item.Edition != ModelEdition.Classic), token);
                token.ThrowIfCancellationRequested();
                _previewInfo.Text += $"\nTextures {result.Images.Count}/{result.Requested}" +
                    ((data.assets.Warning ?? result.Warnings.FirstOrDefault()) is { } message ? "   ·   " + message : "");
                _previewInfo.ToolTip = string.Join("\n",result.Warnings.Concat(result.Images.Select(p => $"T{p.Key} · {p.Value.Source} · {p.Value.Path}")));
                _preview.Bind(data.assets, result.Images.ToDictionary(p => p.Key, p => p.Value.Image));
            }
            finally { _archiveGate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) _previewInfo.Text = $"{item.Source}   ·   {item.Name}   ·   {ex.Message}"; }
        finally
        {
            if (_previewRequest == request) _previewRequest = null;
            request.Dispose();
        }
    }
}
