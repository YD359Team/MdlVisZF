using System.Runtime.InteropServices.JavaScript;
using MdlVisZF.Desktop;
using ZeppelinForms.Browser;

// JS interop otherwise reports only the exception's resource key.
ZeppelinForms.App.UnhandledException += (_, e) => Console.Error.WriteLine(e.Exception);
BrowserFilePicker.Register();
const string demo = "GeometryDemo.mdx";
#if ZF_WEBGL
await BrowserApp.RunWithPlatformAsync(ZF_Wasm.WebGl.CreatePlatform,() =>
#else
await BrowserApp.RunAsync(() =>
#endif
{
    // BrowserApp 0.23 constructs App after calling this factory. Set the theme before creating controls.
    ZeppelinForms.App.Theme = InspectorForm.EditorTheme;
    return new InspectorForm(demo,
    download: (name, bytes) => BrowserExport.Download(name, Convert.ToBase64String(bytes)));
}, font: "Inter-Regular.ttf", preload: [demo], fontSize: 13f);

internal static partial class BrowserExport
{
    [JSImport("downloadFile", "zf")]
    internal static partial void Download(string name, string base64);
}
