using System.Runtime.InteropServices.JavaScript;
using MdlVisZF.Desktop;
using ZeppelinForms.Browser;

BrowserFilePicker.Register();
const string demo = "GeometryDemo.mdx";
#if ZF_WEBGL
await BrowserApp.RunWithPlatformAsync(ZF_Wasm.WebGl.CreatePlatform,() =>
#else
await BrowserApp.RunAsync(() =>
#endif
{
    // BrowserApp 0.22 accepts a theme argument but does not apply it.
    ZeppelinForms.App.Theme = InspectorForm.EditorTheme;
    return new InspectorForm(demo,
    download: (name, bytes) => BrowserExport.Download(name, Convert.ToBase64String(bytes)));
}, font: "Inter-Regular.ttf", preload: [demo], fontSize: 13f);

internal static partial class BrowserExport
{
    [JSImport("downloadFile", "zf")]
    internal static partial void Download(string name, string base64);
}
