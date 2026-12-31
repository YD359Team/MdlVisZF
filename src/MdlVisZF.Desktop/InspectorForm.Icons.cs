using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;

namespace MdlVisZF.Desktop;

// Stroked contours on a 24-unit design grid. Keep the action name available
// to the platform's accessibility tree even when the caption is hidden.
internal static class EditorIcons
{
    internal const string Open = "M2 19V5H9L12 8H20V11 M2 19L6 11H23L19 20H2Z";
    internal const string New = "M14 21H4V3H14L20 9V12 M14 3V9H20 M14 17H22 M18 13V21";
    internal const string Export = "M3 15V21H21V15 M12 16V3 M6 9L12 3L18 9";
    internal const string Split = "M2 4H22V20H2Z M12 4V20";
    internal const string Single = "M2 4H22V20H2Z M8 9L5 12L8 15 M16 9L19 12L16 15";
    internal const string Undo = "M8 4L2 10L8 16 M3 10H14Q21 10 21 18";
    internal const string Redo = "M16 4L22 10L16 16 M21 10H10Q3 10 3 18";
    internal const string More = "M3 11H5V13H3Z M11 11H13V13H11Z M19 11H21V13H19Z";
    internal const string Add = "M3 7L11 3L19 7L11 11Z M3 7V16L11 21V11 M19 7V10 M15 16H23 M19 12V20";
    internal const string Object = "M3 7L12 2L21 7V17L12 22L3 17Z M3 7L12 12L21 7 M12 12V22";
    internal const string Vertices = "M2 2H7V7H2Z M17 2H22V7H17Z M2 17H7V22H2Z M17 17H22V22H17Z M7 4H17 M4 7V17 M20 7V17 M7 20H17";
    internal const string Move = "M2 12H22 M6 8L2 12L6 16 M18 8L22 12L18 16 M12 2V22 M8 6L12 2L16 6 M8 18L12 22L16 18";
    internal const string Rotate = "M20 9C18 2 8 1 4 8C0 16 9 25 17 20Q20 18 21 15 M14 9H21V2 M11 11H13V13H11Z";
    internal const string Scale = "M3 13H11V21H3Z M11 13L21 3 M13 3H21V11 M4 7V3H8 M17 21H21V17";
    internal const string Delete = "M3 6H21 M9 6V3H15V6 M5 6L7 21H17L19 6 M10 10V17 M14 10V17";
    internal const string Select = "M4 2L20 13L13 14L10 21Z";
    internal const string Orbit = "M5 10C-2 17 2 22 13 17C24 12 25 3 16 6 M6 7Q11 0 17 6Q23 12 17 18Q11 24 6 18Q1 13 6 7";
    internal const string Pan = "M9 10V4Q11 1 13 4V10 M13 6Q15 3 17 6V11 M17 9Q19 6 21 9V15L18 21H9L2 13Q2 10 6 12V6Q7 4 9 6";
    internal const string Fit = "M3 9V3H9 M15 3H21V9 M3 15V21H9 M15 21H21V15 M8 8H16V16H8Z";
    internal const string Lod = "M2 7L12 2L22 7L12 12Z M2 12L12 17L22 12 M2 17L12 22L22 17";
    internal const string Eye = "M2 12Q12 -3 22 12Q12 27 2 12Z M9 12C9 8 15 8 15 12C15 16 9 16 9 12Z";
    internal const string Grid = "M2 19L7 5H17L22 19Z M5 10H19 M4 14H20 M10 5L9 19 M14 5L15 19";
    internal const string Base = Grid + " M2 23H22";
    internal const string Off = "M2 19L6 8 M10 5H17L21 16 M9 19H17 M3 3L22 22";
    internal const string Texture = "M3 3H21V21H3Z M3 12H21 M12 3V21 M6 6H9V9H6Z M15 15H18V18H15Z";
    internal const string Solid = "M12 2C25 2 25 22 12 22C-1 22 -1 2 12 2Z M6 10Q7 6 11 6";
    internal const string Wire = Object + " M3 17L12 12L21 17";
    internal const string Copy = "M9 9H21V22H9Z M5 16H3V3H15V5";
    internal const string Paste = "M8 5H4V22H20V5H16 M8 3H16V8H8Z M8 13H16 M8 17H14";
    internal const string Cut = "M8 8L21 21 M8 16L21 3 M8 6C8 2 2 2 2 6C2 10 8 10 8 6Z M8 18C8 14 2 14 2 18C2 22 8 22 8 18Z";
    internal const string All = "M3 7V3H7 M11 3H13 M17 3H21V7 M3 11V13 M21 11V13 M3 17V21H7 M11 21H13 M17 21H21V17 M8 8H16V16H8Z";
    internal const string Vertex = "M2 7L10 15 M14 15L22 7 M10 14H14V18H10Z";
    internal const string Edge = "M2 17H7V22H2Z M17 2H22V7H17Z M7 17L17 7";
    internal const string Face = "M3 20L10 3L21 8L17 20Z M8 16L11 9L16 11L14 16Z";
    internal const string Merge = "M2 2L8 8 M3 8H8V3 M22 22L16 16 M21 16H16V21 M22 2L16 8 M21 8H16V3 M2 22L8 16 M3 16H8V21";
    internal const string Fill = "M3 20L11 4L21 20Z M8 16H16 M10 12H14";
    internal const string Extrude = "M2 11L12 16L22 11V17L12 22L2 17Z M12 16V22 M12 11V2 M8 6L12 2L16 6";
    internal const string Camera = "M2 7H7L9 4H15L17 7H22V20H2Z M8 13C8 8 16 8 16 13C16 18 8 18 8 13Z";
    internal const string Image = "M2 4H22V20H2Z M2 17L8 11L14 17L18 13L22 17 M15 8H17V10H15Z";
    internal const string Back = "M21 12H3 M11 4L3 12L11 20";
    internal const string Star = "M12 2L15 9L22 10L17 15L18 22L12 18L6 22L7 15L2 10L9 9Z";
    internal const string History = "M2 3V10H9 M3 9C7 -2 22 2 22 12C22 23 8 25 4 17 M12 7V13L16 15";
    internal const string List = "M3 5H5 M9 5H21 M3 12H5 M9 12H21 M3 19H5 M9 19H21";
    internal const string Tree = "M2 2H8V8H2Z M5 8V19H13 M5 11H13 M13 9H21V13H13Z M13 17H21V21H13Z";
    internal const string Refresh = "M21 3V10H14 M20 9C17 1 6 1 3 9 M3 21V14H10 M4 15C7 23 18 23 21 15";
    internal const string Close = "M4 4L20 20 M4 20L20 4";
    internal const string FlipU = "M12 2V22 M3 5V19L8 14V10Z M21 5V19L16 14V10Z";
    internal const string FlipV = "M2 12H22 M5 3H19L14 8H10Z M5 21H19L14 16H10Z";

    internal static void Set(Button b, string path, string caption, string? hint = null)
    {
        if (b.AccessibleName == caption && b.Icon != null) return;
        b.AccessibleName = caption;
        b.ToolTip = hint ?? caption;
        b.Text = null;
        b.Icon = IconSource.FromPath(path, 1.9f);
        b.Width = 34;
        b.Height = 32;
        b.IconSize = 18;
        b.Padding = new(0);
        b.DisabledTextColor = new(112,129,150);
        b.DisabledBackgroundColor = new(30,40,54);
        Active(b, false);
    }

    internal static void Active(Button b, bool active)
    {
        b.TextColor = active ? new(11,30,39) : new(222,232,245);
        b.BackgroundColor = active ? new(86,224,205) : new(42,54,71);
        b.HoverBackgroundColor = active ? new(131,244,221) : new(67,89,116);
        b.PressedBackgroundColor = active ? new(49,196,179) : new(27,107,112);
        b.BorderColor = active ? new(149,255,230) : new(64,79,98);
    }
}
