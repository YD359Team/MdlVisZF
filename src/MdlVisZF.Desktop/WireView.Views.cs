using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly Button _orientation = new() { Text = "Persp ›", Width = 84 };
    private readonly Button _projectionButton = new();
    private bool _perspective = true, _orbitPerspective = true;
    private float _extent = 1;
    private ViewProjection Lens => new(_perspective,_extent);
    private int _viewIndex;

    public Button ViewButton()
    {
        _orientation.Click += (_,_) => AlignView(_viewIndex >= 3 ? 0 : _viewIndex+1);
        return _orientation;
    }

    public Button ProjectionButton()
    {
        _projectionButton.Click += (_,_) => ToggleProjection();
        UpdateView();
        return _projectionButton;
    }

    public void ToggleProjection()
    {
        if (Transforming || _drag.HasValue || _brushLast != null) return;
        _perspective = !_perspective;
        if (_viewIndex == 0) _orbitPerspective = _perspective;
        Focus();
        UpdateView();
    }

    private void FreeView()
    {
        bool changed = _viewIndex != 0;
        _viewIndex = 0;
        _perspective = _orbitPerspective;
        if (changed) UpdateView();
    }

    private void UpdateView()
    {
        _orientation.Text = _viewIndex switch { 1 => "Front ›", 2 => "Right ›", 3 => "Top ›",
            4 => "Back ›", 5 => "Left ›", 6 => "Bottom ›", _ => _perspective ? "Persp ›" : "Ortho ›" };
        EditorIcons.Set(_projectionButton,_perspective ?
            "M3 3L21 7V17L3 21Z M9 5V19 M3 12H21" : "M3 4H21V20H3Z M12 4V20 M3 12H21",
            _perspective ? "Use orthographic" : "Use perspective",
            (_perspective ? "Switch to orthographic" : "Switch to perspective") + " · Numpad 5");
        _frameDirty = true;
        InvalidateVisual();
    }

    public void AlignView(int view)
    {
        _camera.Align(view);
        _viewIndex = view;
        _perspective = view == 0 && _orbitPerspective;
        UpdateView();
        Focus();
    }
}
