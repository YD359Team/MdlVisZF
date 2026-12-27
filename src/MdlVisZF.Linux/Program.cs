using MdlVisZF.Desktop;
using ZeppelinForms;
using ZeppelinForms.Linux;

var app = new App(LinuxPlatform.Create()) { MainForm = new InspectorForm(args.FirstOrDefault()) };
app.Run();
