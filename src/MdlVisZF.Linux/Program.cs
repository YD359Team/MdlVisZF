using MdlVisZF.Desktop;
using ZeppelinForms;
using ZeppelinForms.Linux;

var app = new App(LinuxPlatform.Create()) { Icon = InspectorForm.EditorIcon, StartupTheme = InspectorForm.EditorTheme, MainForm = new InspectorForm(args.FirstOrDefault()) };
app.Run();
