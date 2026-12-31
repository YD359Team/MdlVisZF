using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Dialogs;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private Func<string,string?>? _screenshotPicker;
    private Action<string,byte[]>? _screenshotDownload;
    private string _screenshotName="Model";

    private Button ScreenshotButton(WireView view,Func<string> model)
    {
        var button=new Button();
        EditorIcons.Set(button,EditorIcons.Camera,view.AssetPreview ? "Preview screenshot" : "Model screenshot",
            "Transparent PNG or WebP · Current pose without grid, selection or tools");
        List<MenuItem> options=[];
        void Format(bool webp,bool trim)
        {
            string extension=webp ? "webp" : "png";
            var item=new MenuItem { Text=(webp ? "WebP" : "PNG")+(trim ? " · Trimmed" : " · Full view") };
            item.Click+=async (_,_)=>{
                try
                {
                    string stem=Path.GetFileNameWithoutExtension(model().Replace('\\','/'));
                    stem=string.Concat(stem.Where(c=>char.IsLetterOrDigit(c) || c is '-' or '_' or ' ').Take(80)).Trim();
                    if (stem.Length==0) stem="Model";
                    stem+="-view";
                    // Freeze bytes before a native save dialog can advance playback.
                    var shot=view.CaptureModel(webp,trim);
                    var picker=_screenshotPicker;
                    if (await SaveCopy(_owner,stem,extension,()=>shot.Bytes,
                        picker==null ? null : ext=>picker($"screenshot:{stem}.{ext}"),_screenshotDownload))
                        _editStatus.Text=$"{extension.ToUpperInvariant()} · {shot.Width} × {shot.Height} · Transparent";
                }
                catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
            };
            options.Add(item);
        }
        Format(false,true);
        Format(true,true);
        options.Add(MenuItem.Separator);
        Format(false,false);
        Format(true,false);
        button.Click+=(_,_)=>Popup(button,options);
        return button;
    }
}
