using MdlVisZF.GameFiles;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Docking;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly ModelList _games = new();
    private readonly TextBox _query = new();
    private readonly Label _count = FolderLabel();
    private readonly Button _openGame = new PrimaryButton { Text = "Open in scene", IsEnabled = false };
    private GameCatalog? _catalog;
    private CancellationTokenSource? _scan;
    private bool _opening, _clearingFilters;
    private readonly CheckBox _unitsOnly = new() { Text = "Units only" };
    private readonly Button _resetCatalog = new() { Text = "Show all", IsVisible = false, ToolTip = "Clear search, units and collection filters" };
    private readonly Dictionary<ShelfFilter,Button> _collections = [];

    private GameModel[] _rowsShown = [];

    private DockItem SetupCatalog(DockHost host, DockItem outline, DockItem viewport)
    {
        SetupPreview(host, viewport);
        var collections = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, OverflowX = Overflow.Auto };
        foreach (var scope in Enum.GetValues<ShelfFilter>())
        {
            var button = new Button { Text = scope == ShelfFilter.All ? "Library" : scope.ToString(), Padding = new(7,4) };
            EditorIcons.Set(button, scope switch
            {
                ShelfFilter.All => EditorIcons.Lod,
                ShelfFilter.Favorites => EditorIcons.Star,
                _ => EditorIcons.History
            }, button.Text!);
            EditorIcons.Active(button, scope == _scope);
            _collections.Add(scope,button);
            button.Click += (_,_) => { _scope = scope; FilterCatalog(); };
            collections.Children.Add(button);
        }
        StyleToolbar(collections);
        _query.Watermark = "Name, race or rawcode";
        _unitsOnly.CheckedChanged += (_,_) => FilterCatalog();
        _resetCatalog.Click += (_,_) =>
        {
            _clearingFilters = true;
            try
            {
                _unitsOnly.IsChecked = false;
                _scope = ShelfFilter.All;
                _query.Text = "";
            }
            finally { _clearingFilters = false; }
            FilterCatalog();
        };
        var refresh = new Button { Text = "Rescan" };
        refresh.Click += (_, _) => ReloadCatalog();
        _query.TextChanged += (_, _) => FilterCatalog();
        var categories = SetupCategories();
        _openGame.Click += async (_, _) => await OpenGameAsync();
        _games.DoubleClick += async (_, _) => await OpenGameAsync();
        _games.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await OpenGameAsync();
        };
        _query.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || _rowsShown.Length == 0) return;
            e.Handled = true;
            RevealGame(_rowsShown[0]);
            await OpenGameAsync();
        };
        refresh.Docking = _resetCatalog.Docking = Dock.Right;
        EditorIcons.Set(refresh, EditorIcons.Refresh, "Rescan", "Rescan game archives");
        EditorIcons.Set(_resetCatalog, EditorIcons.Close, "Show all", "Clear search and filters");
        _resetCatalog.TextColor = new(103, 226, 206);
        _resetCatalog.Margin = new(4, 0, 0, 0);
        var header = new StackPanel
        {
            Docking = Dock.Top, Spacing = 5, Padding = new(6),
            Children =
            {
                collections,
                new DockPanel { Children = { categories, _query } },
                new DockPanel { Children = { _resetCatalog, refresh, _unitsOnly } },
                _count
            }
        };
        categories.Docking = Dock.Right;
        categories.Margin = new(4, 0, 0, 0);
        _count.MaxLines = 2;
        var tab = new DockItem("models", "Models",
            new DockPanel { Children = { header, _games, _categories } }) { CanClose = false };
        host.DockTo(tab, DockPosition.Tabbed, outline);
        return tab;
    }

    private void FilterCatalog()
    {
        if (_catalog == null || _clearingFilters) return;
        foreach (var (scope,button) in _collections)
            EditorIcons.Active(button, scope == _scope);
        bool searching = !string.IsNullOrWhiteSpace(_query.Text);
        _resetCatalog.IsVisible = searching || _unitsOnly.IsChecked || _scope != ShelfFilter.All;
        var rows = _shelf.Filter(_catalog.Search(_query.Text ?? "", _unitsOnly.IsChecked), _scope);
        PresentRows(rows, _selectedGame);
        string label = _scope != ShelfFilter.All ? _scope.ToString() : searching ? "Search" :
            _unitsOnly.IsChecked ? "Units" : "Library";
        _count.Text = (_resetCatalog.IsVisible ? $"{label} · {rows.Length:N0} of {_catalog.Models.Length:N0}" :
            $"Library · {rows.Length:N0} models") +
            (_catalog.Warnings.FirstOrDefault() is string warning ? "\n" + warning :
                _catalog.Models.Length == 0 ? "\nNo named MDX files. Check Game files." : "");
    }

    private void ReloadCatalog()
    {
        _scan?.Cancel();
        GameTextures.ClearIndex();
        _games.ResetThumbnails();
        _games.Gate = _archiveGate;
        _catalog = null;
        PresentRows([], null);
        if (_folders.Classic == null && _folders.Reforged == null)
        {
            _count.Text = "Choose a folder in Game files.";
            return;
        }
        _count.Text = "Scanning local archives…";
        _scan = new CancellationTokenSource();
        _ = ScanAsync(_scan, _folders);
    }

    private async Task ScanAsync(CancellationTokenSource request, GameFolders folders)
    {
        var token = request.Token;
        try
        {
            await _archiveGate.WaitAsync(token);
            GameCatalog catalog;
            try { catalog = await Task.Run(() => GameCatalog.Scan(folders, token), token); }
            finally { _archiveGate.Release(); }
            if (token.IsCancellationRequested) return;
            _catalog = catalog;
            FilterCatalog();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) _count.Text = ex.Message; }
        finally
        {
            if (_scan == request) _scan = null;
            request.Dispose();
        }
    }

    private async Task OpenGameAsync()
    {
        if (_opening || _selectedGame is not { } item) return;
        var catalog = _catalog;
        var index = _index;
        _previewRequest?.Cancel();
        _opening = true;
        _openGame.IsEnabled = false;
        _openGame.Text = "Reading…";
        try
        {
            await _archiveGate.WaitAsync();
            byte[] bytes;
            try { bytes = await Task.Run(item.Read); }
            finally { _archiveGate.Release(); }
            if (!_ready || _catalog != catalog || _index != index || _selectedGame != item) return;
            if (!await MayReplaceAsync() || !_ready || _catalog != catalog || _index != index) return;
            using var stream = new MemoryStream(bytes, false);
            bool? hd = item.Edition == ModelEdition.Classic ? null : item.Edition == ModelEdition.HD;
            LoadModel(item.Path, stream, hd);
            if (_index == null) return;
            _shelf.Opened(item);
            SaveShelf();
            _returnView?.Invoke();
            _summary.Text = $"{item.Name}   /   {item.Source}   /   MDX {_index.Version}";
        }
        catch (Exception ex) { if (_ready) await MessageBox.ShowAsync(_owner, ex.Message); }
        finally
        {
            _opening = false;
            _openGame.Text = "Open in scene";
            _openGame.IsEnabled = _selectedGame != null;
        }
    }
}
