using ZeppelinForms;
using ZeppelinForms.Windows;

namespace MdlVisZF.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        App app = new(new WindowsPlatform()) { Icon = InspectorForm.EditorIcon, StartupTheme = InspectorForm.EditorTheme, MainForm = new InspectorForm(args.FirstOrDefault()) };
        app.Run();
    }
}
