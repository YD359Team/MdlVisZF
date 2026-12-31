using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Dialogs;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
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
                    // Freeze bytes before a native save dialog can advance playback.
                    var shot=view.CaptureModel(webp,trim);
                    if (await SaveNamedCopy(model(),"-view",extension,shot.Bytes))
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
