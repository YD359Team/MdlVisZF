using System.Globalization;
using System.Numerics;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;
using PivotKind = MdlVisZF.Desktop.WireView.PivotKind;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly Button _pivotMenu = new();

    private void SetupPivot()
    {
        EditorIcons.Set(_pivotMenu, "M2 12H8 M16 12H22 M12 2V8 M12 16V22 M6 6H18V18H6Z M11 12H13",
            "Transform pivot", "Rotation and scale pivot · Selection center");
        _coordinates.Children.Add(_pivotMenu);
        _pivotMenu.Click += (_,_) =>
        {
            if (_document is not { } doc || (uint)_activeMesh >= _meshes.Count || _meshes[_activeMesh].Positions.IsEmpty) return;
            bool selected = !_view.VertexMode || _view.Vertices.Count > 0;
            Vector3 center = doc.Position(_activeMesh, selected && _view.VertexMode ? _view.Vertices : null);
            List<MenuItem> options = [];
            void Item(string label, PivotKind kind)
            {
                var item = new MenuItem { Text = (_view.PivotMode == kind ? "• " : "") + label };
                item.Click += (_,_) => UsePivot(kind);
                options.Add(item);
            }
            Item("Selection center", PivotKind.Selection);
            Item("Mesh center", PivotKind.Mesh);
            Item("Model origin", PivotKind.Origin);
            var pin = new MenuItem { Text = "Pin selection center", IsEnabled = selected };
            pin.Click += (_,_) => UsePivot(PivotKind.Pinned, center);
            var custom = new MenuItem { Text = "Set coordinates…" };
            custom.Click += async (_,_) =>
            {
                var initial = _view.PivotMode switch
                {
                    PivotKind.Pinned => _view.PinnedPoint,
                    PivotKind.Origin => Vector3.Zero,
                    PivotKind.Mesh => doc.Position(_activeMesh),
                    _ => center
                };
                var point = await EditPivotAsync(initial);
                if (point.HasValue && _document == doc) UsePivot(PivotKind.Pinned, point.Value);
            };
            options.Add(pin);
            options.Add(custom);
            Popup(_pivotMenu,options);
        };
    }

    private void UsePivot(PivotKind kind, Vector3 point = default, bool focus = true)
    {
        _view.SetPivot(kind,point);
        string label = kind switch
        {
            PivotKind.Pinned => $"Pinned  {point.X:G5}  {point.Y:G5}  {point.Z:G5}",
            PivotKind.Origin => "Model origin",
            PivotKind.Mesh => "Mesh center",
            _ => "Selection center"
        };
        EditorIcons.Active(_pivotMenu,kind != PivotKind.Selection);
        _pivotMenu.ToolTip = $"Rotation and scale pivot · {label}";
        if (!focus) return;
        _view.Focus();
        _editStatus.Text = $"Pivot · {label} · R to rotate · S to scale";
    }

    private async Task<Vector3?> EditPivotAsync(Vector3 point)
    {
        var dialog = new Form { Title = "Transform pivot", Size = new Size(440,200),
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Padding = new(12), Spacing = 10, Orientation = Orientation.Vertical };
        var hint = new Label { Text = "Model coordinates for rotation and scale" };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, CrossAxisAlignment = CrossAxisAlignment.Center };
        var fields = new TextBox[3];
        for (int i=0;i<3;i++)
        {
            string axis = "XYZ"[i].ToString();
            row.Children.Add(new Label { Text=axis });
            fields[i] = new TextBox { Width=98, AccessibleName="Pivot "+axis, Text=point[i].ToString("R",CultureInfo.InvariantCulture) };
            row.Children.Add(fields[i]);
        }
        var accept = new PrimaryButton { Text="Pin pivot" };
        var cancel = new Button { Text="Cancel" };
        accept.Click += (_,_) =>
        {
            Vector3 value = default;
            for (int i=0;i<3;i++)
            {
                if (!float.TryParse(fields[i].Text?.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float v) ||
                    !float.IsFinite(v))
                {
                    fields[i].Focus();
                    hint.Text = "Enter finite X, Y and Z coordinates";
                    return;
                }
                value[i]=v;
            }
            point=value;
            dialog.Accept(true);
        };
        cancel.Click += (_,_)=>dialog.Accept(false);
        body.Children.Add(hint);
        body.Children.Add(row);
        body.Children.Add(new StackPanel { Orientation=Orientation.Horizontal, Spacing=6, Children={accept,cancel} });
        dialog.Content=body;
        var result=await dialog.ShowDialogAsync<bool>(_owner);
        return result.IsAccepted && result.Value ? point : null;
    }
}
