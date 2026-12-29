using MdlVisZF.GameFiles;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Tree;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly TreeView _categories = new()
    {
        IsVisible = false, Indent = 14, ItemHeight = 26,
        ItemText = node => node.Content?.ToString() ?? ""
    };
    private readonly Dictionary<GameModel, TreeNode> _leaves = [];
    private readonly Dictionary<string, TreeNode> _branches = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private bool _changingRows, _searchTree;
    private GameModel? _selectedGame;
    private event Action<GameModel?>? GameSelected;

    private void SelectGame(GameModel? model)
    {
        if (_changingRows || _selectedGame == model) return;
        _selectedGame = model;
        _openGame.IsEnabled = model != null && !_opening;
        GameSelected?.Invoke(model);
    }

    private Button SetupCategories()
    {
        var toggle = new Button();
        void RefreshIcon() => EditorIcons.Set(toggle, _shelf.Categories ? EditorIcons.List : EditorIcons.Tree,
            _shelf.Categories ? "List" : "Categories", _shelf.Categories ? "Switch to list" : "Browse by folder");
        RefreshIcon();
        toggle.Click += (_, _) =>
        {
            _shelf.Categories = !_shelf.Categories;
            RefreshIcon();
            PresentRows(_rowsShown, _selectedGame);
            SaveShelf();
        };
        _games.SelectionChanged += (_, _) =>
        {
            if (!_shelf.Categories) SelectGame(_games.SelectedItem as GameModel);
        };
        _categories.SelectionChanged += (_, node) =>
        {
            if (_shelf.Categories) SelectGame(node?.Content as GameModel);
        };
        _categories.NodeInvoked += async (_, e) =>
        {
            if (e.Node.Content is not GameModel model) return;
            e.Handled = true;
            SelectGame(model);
            await OpenGameAsync();
        };
        _games.IsVisible = !_shelf.Categories;
        _categories.IsVisible = _shelf.Categories;
        return toggle;
    }

    private void PresentRows(GameModel[] rows, GameModel? keep)
    {
        if (keep != null && !rows.Contains(keep)) keep = null;
        _rowsShown = rows;
        _changingRows = true;
        try
        {
            if (!_searchTree && _branches.Count > 0)
            {
                _expanded.Clear();
                foreach (var (path, node) in _branches)
                    if (node.IsExpanded) _expanded.Add(path);
            }
            _leaves.Clear();
            _branches.Clear();
            _games.IsVisible = !_shelf.Categories;
            _categories.IsVisible = _shelf.Categories;
            _games.SelectedIndex = -1;
            _games.DataSource = _shelf.Categories ? Array.Empty<GameModel>() : rows;
            _games.ScrollTo(0, 0);
            _searchTree = !string.IsNullOrWhiteSpace(_query.Text);
            _categories.BeginUpdate();
            try
            {
                _categories.SelectedNode = null;
                _categories.Nodes.Clear();
                if (_shelf.Categories) Fill(ModelFolder.Build(rows), _categories.Nodes);
            }
            finally { _categories.EndUpdate(); }
        }
        finally { _changingRows = false; }
        if (keep != null) RevealGame(keep);
        else SelectGame(null);

        void Fill(ModelFolder folder, IList<TreeNode> nodes)
        {
            foreach (var child in folder.Children)
            {
                var branch = new TreeNode(child);
                Fill(child, branch.Children);
                branch.IsExpanded = (_searchTree && rows.Length <= 200) || _expanded.Contains(child.Path);
                _branches.Add(child.Path, branch);
                nodes.Add(branch);
            }
            foreach (var item in folder.Files)
            {
                var leaf = new TreeNode(item);
                _leaves[item] = leaf;
                nodes.Add(leaf);
            }
        }
    }

    private void RevealGame(GameModel model)
    {
        if (_shelf.Categories)
        {
            if (!_leaves.TryGetValue(model, out var node)) return;
            node.ExpandAncestors();
            _categories.SelectedNode = node;
        }
        else
        {
            _games.SelectedIndex = Array.IndexOf(_rowsShown, model);
            _games.ScrollIntoView(_games.SelectedIndex);
        }
        SelectGame(model);
    }
}
