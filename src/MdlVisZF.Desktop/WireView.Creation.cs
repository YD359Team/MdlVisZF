using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Input.Keyboard;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    public List<MenuItem>? AddMenu { get; set; }
    // A right click that cancels a transform must not also open Add.
    private bool _cancelClick;
    private List<MenuItem>? _hitMenu;
    internal Func<List<MenuItem>>? ObjectMenu { get; set; }

    protected override List<MenuItem>? GetDefaultContextMenu() =>
        _cancelClick || Transforming || _drag.HasValue ? null : _hitMenu ?? AddMenu;

    public event Action<Point>? AddRequested;
    public bool EmptyDocument { get; set; }

    public bool AddShortcut(KeyEventArgs e)
    {
        if (e.Key != Key.A || e.Modifiers != KeyModifiers.Shift || Transforming || _drag.HasValue)
            return false;
        var origin = GetAbsolutePosition();
        AddRequested?.Invoke(new Point(origin.X + (_cursor.X > 0 ? _cursor.X : LocalBounds.Width/2),
            origin.Y + (_cursor.Y > 0 ? _cursor.Y : LocalBounds.Height/2)));
        return true;
    }

    private void DrawEmpty(Graphics g)
    {
        if (HasParticles || !EmptyDocument || _meshes.Count > 0 || (_overlay && Motion?.Nodes.Count > 0)) return;
        float y = LocalBounds.Height/2;
        g.FillRectangle(new Rectangle(0,y-24,LocalBounds.Width,48),new Color(230,23,27,34));
        g.DrawText("Add a mesh   ·   Shift + A   or   right-click",
            new Rectangle(0,y-20,LocalBounds.Width,40),new Color(142,225,212),EffectiveFont,
            HorizontalContentAlignment.Center,VerticalContentAlignment.Center);
    }
}
