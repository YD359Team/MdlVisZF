using MdlVisZF.GameFiles;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Docking;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class InspectorForm
{
    internal event Action<GameFolders>? FoldersChanged;
    internal void UpdateFolders(GameFolders folders) => FoldersChanged?.Invoke(folders);
    internal event Action<SceneEditor, ModelShelf>? ShelfChanged;
    internal void UpdateShelf(SceneEditor source, ModelShelf shelf) => ShelfChanged?.Invoke(source, shelf);
}

internal sealed partial class SceneEditor
{
    private GameFolders _folders = new();
    private readonly Label _lookup = FolderLabel();
    private static readonly SemaphoreSlim _archiveGate = new(1);
    private CancellationTokenSource? _search;
    private bool _ready;

    private static Label FolderLabel() => new()
    {
        HorizontalContentAlign = HorizontalContentAlignment.Left,
        TextWrapping = TextWrapping.Wrap
    };

    partial void SetupFolders(DockHost host, DockItem outline, DockItem viewport, Func<string, string?>? nativePicker)
    {
        var models = SetupCatalog(host, outline, viewport);
        var panel = new StackPanel { OverflowY = Overflow.Auto, Padding = new(10), Spacing = 8 };
        try { _folders = GameFolders.Load(GameFolders.SettingsFile); }
        catch (Exception ex) { _lookup.Text = ex.Message; }

        Action? refreshPaths = null;
        _owner.FoldersChanged += folders =>
        {
            _folders = folders;
            refreshPaths?.Invoke();
            ReloadCatalog();
            ApplyPack();
            Inspect(_tree.SelectedNode?.Content as Entry);
        };

        void Section(bool classic)
        {
            string title = classic ? "Classic" : "Reforged";
            var choose = new Button { Text = title + " folder…" };
            var clear = new Button { Text = "Clear" };
            var path = FolderLabel();
            void Display()
            {
                string? root = classic ? _folders.Classic : _folders.Reforged;
                clear.IsEnabled = root != null;
                path.Text = root ?? (classic ? "Optional · folder with War3.mpq" : "Optional · CASC installation root");
            }
            void Change(string? root)
            {
                var folders = classic ? _folders with { Classic = root } : _folders with { Reforged = root };
                folders.Save(GameFolders.SettingsFile);
                _owner.UpdateFolders(folders);
                if (root != null) host.Show(models);
            }
            choose.Click += async (_, _) =>
            {
                try
                {
                    var root = nativePicker == null
                        ? await FileDialog.SelectFolderAsync(_owner, new FileDialogOptions { Title = $"Select {title} folder" })
                        : nativePicker(title);
                    if (!string.IsNullOrWhiteSpace(root)) Change(Path.GetFullPath(root));
                }
                catch (Exception ex) { await MessageBox.ShowAsync(_owner, ex.Message); }
            };
            clear.Click += async (_, _) =>
            {
                try { Change(null); }
                catch (Exception ex) { await MessageBox.ShowAsync(_owner, ex.Message); }
            };
            refreshPaths += Display;
            Display();
            panel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6, Children = { choose, clear }
            });
            panel.Children.Add(path);
        }

        var browse = new PrimaryButton { Text = "Browse game models" };
        browse.Click += (_, _) => host.Show(models);
        panel.Children.Add(browse);
        Section(true);
        Section(false);
        var refresh = new Button { Text = "Refresh textures" };
        refresh.Click += (_, _) => { ApplyPack(); Inspect(_tree.SelectedNode?.Content as Entry); };
        panel.Children.Add(refresh);
        panel.Children.Add(_lookup);
        host.DockTo(new DockItem("games", "Game files", panel) { CanClose = false }, DockPosition.Tabbed, outline);
        void InitializeFolders()
        {
            _ready = true;
            StartLookup();
            ReloadCatalog();
            if (_index == null && (_folders.Classic != null || _folders.Reforged != null)) host.Show(models);
        }
        if (_second) InitializeFolders();
        else _owner.Shown += (_, _) => InitializeFolders();
        _owner.Closed += (_, _) => { _ready = false; _games.Gate = null; _games.ResetThumbnails(); _previewRequest?.Cancel(); _search?.Cancel(); _scan?.Cancel(); };
    }

    partial void CancelLookup()
    {
        _search?.Cancel();
        _gameSource.Clear();
        _lookup.Text = "";
    }

    partial void StartLookup()
    {
        CancelLookup();
        if (!_ready || _assets == null || _index == null ||
            (_folders.Classic == null && _folders.Reforged == null)) return;
        _search = new CancellationTokenSource();
        _ = FindTexturesAsync(_search, _assets, _folders, _archiveHd ?? (_index.Version > 800), _archiveHd.HasValue);
    }

    private async Task FindTexturesAsync(CancellationTokenSource request, Core.ModelAssets assets,
        GameFolders folders, bool hd, bool fromCasc)
    {
        _lookup.Text = "Looking for textures…";
        var token = request.Token;
        try
        {
            var snapshot = new Dictionary<int, Core.PreviewTexture>(_images);
            await _archiveGate.WaitAsync(token);
            GameResult result;
            try
            {
                result = await Task.Run(() => GameTextures.Resolve(folders, assets, hd, snapshot, token, fromCasc), token);
            }
            finally { _archiveGate.Release(); }
            if (token.IsCancellationRequested || _assets != assets) return;
            foreach (var (id, match) in result.Images)
            {
                if (_fixedImages.ContainsKey(id)) continue;
                _images[id] = match.Image;
                _gameSource[id] = match.Source + " " + Path.GetExtension(match.Path);
            }
            _lookup.Text = $"Game files   {result.Images.Count} / {result.Requested} matched" +
                string.Concat(result.Warnings.Select(w => "\n" + w)) +
                string.Concat(result.Images.Take(6).Select(pair =>
                    $"\nT{pair.Key} · {pair.Value.Source} · {Path.GetFileName(pair.Value.Path)}"));
            _view.Bind(assets, _images);
            RefreshSurface();
            if (_tree.SelectedNode?.Content is Entry { Kind: Kind.Mesh or Kind.Texture or Kind.Material } entry) Inspect(entry);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) _lookup.Text = ex.Message; }
        finally
        {
            if (_search == request) _search = null;
            request.Dispose();
        }
    }
}
