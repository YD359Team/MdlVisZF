using MdlVisZF.Desktop;
using ZeppelinForms.Browser;

BrowserFilePicker.Register();
const string demo = "GeometryDemo.mdx";
await BrowserApp.RunAsync(() => new InspectorForm(demo), font: "Inter-Regular.ttf", preload: [demo]);
