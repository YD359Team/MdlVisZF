using ZeppelinForms.Forms.Controls;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly Button _orientation = new() { Text = "Ortho ›", Width = 84 };
    private int _viewIndex;

    public Button ViewButton()
    {
        _orientation.Click += (_,_) => AlignView(_viewIndex >= 3 ? 0 : _viewIndex+1);
        return _orientation;
    }

    private void FreeView()
    {
        _viewIndex = 0;
        _orientation.Text = "Ortho ›";
    }

    public void AlignView(int view)
    {
        _camera.Align(view);
        _viewIndex = view;
        _orientation.Text = view switch { 1 => "Front ›", 2 => "Right ›", 3 => "Top ›",
            4 => "Back ›", 5 => "Left ›", 6 => "Bottom ›", _ => "Ortho ›" };
        Focus();
        InvalidateVisual();
    }
}
