using MdlVisZF.Desktop;
using ZeppelinForms.Browser;

BrowserFilePicker.Register();
await BrowserApp.RunAsync(() => new InspectorForm(null), font: "Inter-Regular.ttf");
