using MdlVisZF.GameFiles;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Docking;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class InspectorForm
{
    private readonly ModelList _games = new();
    private readonly TextBox _query = new();
    private readonly Label _count = FolderLabel();
    private readonly Label _location = FolderLabel();
    private readonly Button _openGame = new PrimaryButton { Text = "Open model", IsEnabled = false };
    private GameCatalog? _catalog;
    private CancellationTokenSource? _scan;
    private bool _unitsOnly, _opening;

    private GameModel[] _rowsShown = [];

    private DockItem SetupCatalog(DockHost host, DockItem outline, DockItem viewport)
    {
        SetupPreview(host, viewport);
        var scope = new Button { Text = "Library" };
        scope.Click += (_, _) =>
        {
            _scope = (ShelfFilter)(((int)_scope + 1) % 3);
            scope.Text = _scope == ShelfFilter.All ? "Library" : _scope.ToString();
            FilterCatalog();
        };
        var units = new Button { Text = "All models" };
        units.Click += (_, _) =>
        {
            _unitsOnly = !_unitsOnly;
            units.Text = _unitsOnly ? "Units only" : "All models";
            FilterCatalog();
        };
        var refresh = new Button { Text = "Rescan" };
        refresh.Click += (_, _) => ReloadCatalog();
        _query.TextChanged += (_, _) => FilterCatalog();
        _games.SelectionChanged += (_, _) =>
        {
            var item = _games.SelectedItem as GameModel;
            _openGame.IsEnabled = item != null && !_opening;
            _location.Text = item == null ? "" : $"{item.Source}   ·   {item.Path}";
        };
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
            if (e.Key != Key.Enter || _games.Items.Count == 0) return;
            e.Handled = true;
            _games.SelectedIndex = 0;
            await OpenGameAsync();
        };
        var header = new StackPanel
        {
            Docking = Dock.Top, Spacing = 5, Padding = new(6),
            Children =
            {
                new Label { Text = "Name, race, category or rawcode" }, _query,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, OverflowX = Overflow.Auto, Children = { units, scope, refresh } },
                _count
            }
        };
        _location.MaxLines = 3;
        _count.MaxLines = 3;
        var footer = new StackPanel
        {
            Docking = Dock.Bottom, Spacing = 4, Padding = new(6), Children = { _location }
        };
        var tab = new DockItem("models", "Models",
            new DockPanel { Children = { header, footer, _games } }) { CanClose = false };
        host.DockTo(tab, DockPosition.Tabbed, outline);
        return tab;
    }

    private void FilterCatalog()
    {
        if (_catalog == null) return;
        var rows = _rowsShown = _shelf.Filter(_catalog.Search(_query.Text ?? "", _unitsOnly), _scope);
        _games.SelectedIndex = -1;
        _games.DataSource = rows;
        _games.ScrollTo(0, 0);
        _count.Text = $"{rows.Length:N0} / {_catalog.Models.Length:N0} models" +
            (_catalog.Warnings.FirstOrDefault() is string warning ? "\n" + warning :
                _catalog.Models.Length == 0 ? "\nNo named MDX files. Check Game files." : "");
    }

    private void ReloadCatalog()
    {
        _scan?.Cancel();
        _games.ResetThumbnails();
        _games.Gate = _archiveGate;
        _catalog = null;
        _rowsShown = [];
        _games.SelectedIndex = -1;
        _games.DataSource = Array.Empty<GameModel>();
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
        if (_opening || _games.SelectedItem is not GameModel item) return;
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
            if (!_ready || _catalog != catalog || _index != index || _games.SelectedItem != item) return;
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
        catch (Exception ex) { if (_ready) await MessageBox.ShowAsync(this, ex.Message); }
        finally
        {
            _opening = false;
            _openGame.Text = "Open model";
            _openGame.IsEnabled = _games.SelectedItem != null;
        }
    }
}
