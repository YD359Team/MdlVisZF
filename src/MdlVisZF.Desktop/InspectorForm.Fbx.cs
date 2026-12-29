using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Dialogs;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private (MenuItem Import,MenuItem Export) FbxMenus(Func<string,string?>? picker,Action<string,byte[]>? download)
    {
        var import=new MenuItem { Text="Import FBX" };
        var export=new MenuItem { Text="Export FBX" };
        bool embed=false;
        void Option(string label,string pickerId,string stem,Func<Stream,Dictionary<int,PreviewTexture>,byte[]> read,
            Func<ModelDocument,byte[]> write,Func<ModelDocument,string> status)
        {
            var open=new MenuItem { Text=label+"…" };
            open.Click+=async (_,_)=>await ImportFbxAsync(picker,pickerId,label,read,status);
            import.Items.Add(open);
            var save=new MenuItem { Text=label+"…" };
            save.Click+=async (_,_) =>
            {
                if (_document is not { } doc) return;
                try
                {
                    if (await SaveCopy(_owner,stem,"fbx",()=>write(doc),picker,download) && doc==_document)
                        _editStatus.Text="FBX · "+status(doc);
                }
                catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
            };
            export.Items.Add(save);
        }
        Option("Static meshes","open-fbx","Geometry",ModelDocument.FromFbx,
            doc=>doc.ExportFbx(embed ? _images : null),_=>"static meshes and UV");
        Option("Skeleton and weights","open-rig","Rig",ModelDocument.FromRiggedFbx,
            doc=>doc.ExportRiggedFbx(embed ? _images : null),doc=>$"{doc.Motion.Nodes.Count} bones · rest pose only");
        Option("Rig and clips","open-actions","Animated",ModelDocument.FromAnimatedFbx,
            doc=>doc.ExportAnimatedFbx(embed ? _images : null),doc=>$"{doc.Motion.Clips.Count} clips · {doc.Motion.Nodes.Count} bones");
        var clips=new MenuItem { Text="Clip onto current rig…" };
        clips.Click+=async (_,_)=>await OpenFbxClips(picker);
        import.Items.Add(clips);
        var toggle=new MenuItem { Text="Embed diffuse PNG · Off" };
        toggle.Click+=(_,_)=>{
            embed=!embed;
            toggle.Text="Embed diffuse PNG · "+(embed ? "On" : "Off");
        };
        export.Items.Add(toggle);
        return (import,export);
    }

    private async Task OpenFbxClips(Func<string,string?>? picker)
    {
        if (_document is not { } doc || !doc.Motion.Nodes.Any(n=>!n.Helper))
        {
            _editStatus.Text="Open a model with bones before importing a clip.";
            return;
        }
        try
        {
            MdxMotion clips;
            if (picker!=null)
            {
                if (picker("open-actions") is not string path) return;
                using var file=File.OpenRead(path);
                clips=ModelDocument.ReadFbxClips(file);
            }
            else
            {
                var selected=await FileDialog.PickFileAsync(_owner,new FileDialogOptions
                {
                    Title="Import clip onto current rig",Filters=[new FileFilter("Binary FBX","fbx")]
                });
                if (selected==null) return;
                await using var file=await selected.OpenReadAsync();
                clips=ModelDocument.ReadFbxClips(file);
            }
            if (_document==doc) _owner.BeginFbxRetarget(this,clips);
        }
        catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
    }

    private async Task ImportFbxAsync(Func<string,string?>? picker,string pickerId,string label,
        Func<Stream,Dictionary<int,PreviewTexture>,byte[]> read,Func<ModelDocument,string> status)
    {
        try
        {
            if (!await MayReplaceAsync()) return;
            var images=new Dictionary<int,PreviewTexture>();
            byte[] bytes;
            string name;
            if (picker!=null)
            {
                if (picker(pickerId) is not string path) return;
                name=Path.GetFileName(path);
                using var file=File.OpenRead(path);
                bytes=read(file,images);
            }
            else
            {
                var selected=await FileDialog.PickFileAsync(_owner,new FileDialogOptions
                {
                    Title=$"Import binary FBX · {label}", Filters=[new FileFilter("Binary FBX","fbx")]
                });
                if (selected==null) return;
                name=selected.Name;
                await using var file=await selected.OpenReadAsync();
                bytes=read(file,images);
            }
            using var model=new MemoryStream(bytes,false);
            LoadModel(Path.ChangeExtension(name,".mdx"),model);
            if (_document!=null && images.Count>0)
            {
                foreach (var pair in images) _fixedImages[pair.Key]=pair.Value;
                ApplyPack();
            }
            _newModel=_document!=null;
            UpdateEditBar();
            _showOutline?.Invoke();
            _view.Focus();
            if (_document!=null) _editStatus.Text="FBX · "+status(_document)+$" · {images.Count} embedded maps";
        }
        catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
    }
}
