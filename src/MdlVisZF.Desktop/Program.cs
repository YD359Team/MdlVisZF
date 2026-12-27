using ZeppelinForms;
using ZeppelinForms.Windows;

namespace MdlVisZF.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        App app = new(new WindowsPlatform()) { MainForm = new InspectorForm(args.FirstOrDefault()) };
        app.Run();
    }
}
