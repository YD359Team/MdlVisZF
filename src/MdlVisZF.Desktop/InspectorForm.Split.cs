using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class InspectorForm : Form
{
    internal static bool CanLoadPlugins =>
        !OperatingSystem.IsBrowser() && System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported;

    internal static ZeppelinForms.Drawing.Imaging.Icon EditorIcon { get; } = LoadIcon();

    private static ZeppelinForms.Drawing.Imaging.Icon LoadIcon()
    {
        using var stream=typeof(InspectorForm).Assembly.GetManifestResourceStream("MdlVisZF.ico")
            ?? throw new InvalidOperationException("Missing MdlVisZF.ico resource.");
        return ZeppelinForms.Drawing.Imaging.Icon.FromStream(stream);
    }

    internal static ZeppelinForms.Theming.Theme EditorTheme => SceneEditor.EditorTheme;
    private readonly SceneEditor _left;
    private readonly Lazy<SceneEditor> _right;
    private readonly DockPanel _workspace = new();
    private readonly SplitContainer _split = new()
    {
        FirstMinSize = 340, SecondMinSize = 340, SplitterThickness = 6,
        SplitterColor = new(54, 68, 80), SplitterHoverColor = new(96, 219, 207)
    };

    internal ModelDocument.MeshCopy? ClipboardMesh { get; private set; }
    private WeakReference<ModelDocument>? _local;
    internal event Action? ClipboardChanged;

    internal Dictionary<int,PreviewTexture> ClipboardImages { get; } = [];

    internal void Copy(ModelDocument document, ModelDocument.MeshCopy copy, bool local,Dictionary<int,PreviewTexture> images)
    {
        ClipboardMesh = copy;
        ClipboardImages.Clear();
        foreach (int id in copy.TextureIds)
            if (images.TryGetValue(id,out var image)) ClipboardImages[id]=image;
        _local = local ? new(document) : null;
        ClipboardChanged?.Invoke();
    }

    internal bool IsLocal(ModelDocument? document) =>
        _local != null && _local.TryGetTarget(out var source) && source == document;

    public InspectorForm(string? initialPath, Func<string, string?>? nativePicker = null, Action<string, byte[]>? download = null)
    {
        Icon = EditorIcon;
        Title = "MdlVisZF  •  Model editor";
        Size = new Size(1140, 760);
        _left = new SceneEditor(this, false, initialPath, nativePicker, download);
        _right = new(() => new SceneEditor(this, true, null, nativePicker, download));
        _workspace.Children.Add(_left.Root);
        Content = new DockPanel { Children = { RetargetPanel, _workspace } };
        if (CanLoadPlugins) SetupPlugins(new SceneEditor.PluginUi(this,nativePicker));
    }

    internal void ToggleSplit()
    {
        CloseRetarget?.Invoke();
        var right = _right.Value;
        if (_split.First == null)
        {
            _workspace.Children.Remove(_left.Root);
            _left.SplitMode(true);
            right.SplitMode(true);
            _split.First = _left.Root;
            _split.Second = right.Root;
            _workspace.Children.Add(_split);
        }
        else
        {
            right.SuspendScene();
            _split.First = _split.Second = null;
            _workspace.Children.Remove(_split);
            _left.SplitMode(false);
            _workspace.Children.Add(_left.Root);
        }
    }
}

internal sealed partial class SceneEditor
{
    private readonly InspectorForm _owner;
    private readonly bool _second;
    private readonly DockPanel _header;
    private readonly PictureBox _logo;
    private readonly Label _brand;
    private readonly StackPanel _actions;
    private readonly Button _splitButton = new() { Docking = Dock.Left, Text = "Split", ToolTip = "Show or hide scene B" };
    private readonly Button _copyMesh = new() { Text = "Copy mesh", IsVisible = false, ToolTip = "Copy rest geometry and UV0 · Ctrl+C" };
    private readonly Button _pasteMesh = new() { Text = "Paste mesh", IsVisible = false, ToolTip = "Paste with target material and matching rigid bone when unique · Ctrl+V" };
    internal DockPanel Root { get; }

    internal void SuspendScene()
    {
        _view.PreviewParticle(null);
        _view.Pause();
        ReturnToEditor();
    }

    internal void SplitMode(bool split)
    {
        if (_copyMesh.IsVisible == split) return;
        _logo.IsVisible = !split;
        _brand.Text = split ? (_second ? "B" : "A") : "MdlVisZF";
        EditorIcons.Set(_splitButton, split ? EditorIcons.Single : EditorIcons.Split,
            split ? "Single" : "Split", split ? "Single view · Hide scene B" : "Split view · Show scene B");
        EditorIcons.Active(_splitButton, split);
        _retarget.IsVisible = _copyMesh.IsVisible = _pasteMesh.IsVisible = split;
        if (split)
        {
            _header.Children.Remove(_actions);
            _actions.Docking = Dock.Top;
            Root.Children.Insert(1, _actions);
        }
        else
        {
            Root.Children.Remove(_actions);
            _actions.Docking = Dock.Right;
            _header.Children.Insert(_header.Children.Count-1, _actions);
        }
        UpdateTransfer();
    }

    private bool ForeignCopy => _owner.ClipboardMesh != null && !_owner.IsLocal(_document);

    private void UpdateTransfer()
    {
        _copyMesh.IsEnabled = _document != null && _activeMesh >= 0 &&
            (!_view.VertexMode || (_view.Vertices.Count > 0 && _view.Mode3D != WireView.Element.Edge));
        _pasteMesh.IsEnabled = _document != null && _owner.ClipboardMesh != null;
        _paste.IsEnabled = _document != null && (ForeignCopy || _activeMesh >= 0 && _document.CanPaste(_activeMesh));
    }

    private ModelDocument.MeshCopy Snapshot() => _document!.CopyMesh(_activeMesh,
        _view.VertexMode ? _view.Vertices : null, _view.VertexMode && _view.Mode3D == WireView.Element.Face ? _view.Faces : null);

    private void CopyGeometry()
    {
        if (!_copyMesh.IsEnabled || _document == null) return;
        try
        {
            var copy = Snapshot();
            _owner.Copy(_document, copy, false,_images);
            _editStatus.Text = $"Copied G{_activeMesh} · {copy.VertexCount} vertices";
        }
        catch (InvalidOperationException ex) { _editStatus.Text = ex.Message; }
        _view.Focus();
    }

    private void PasteGeometry()
    {
        if (_document == null || _owner.ClipboardMesh is not { } copy) return;
        uint material = _activeMesh >= 0 ? _meshes[_activeMesh].MaterialId : 0;
        try
        {
            int id = _document.PasteMesh(copy, material);
            RebuildScene(id);
            _showOutline?.Invoke();
            string binding = _meshes[id].RigidBone is int bone
                ? $"{Clean(copy.BoneName!)} (#{bone})" : "node 0 · check binding";
            _editStatus.Text = $"Pasted G{id} · M{material} · {binding}";
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
        {
            _editStatus.Text = ex.Message;
        }
        _view.Focus();
    }
}
