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
        void Option(string label,string pickerId,string stem,Func<Stream,byte[]> read,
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
            doc=>doc.ExportFbx(),_=>"static meshes and UV only");
        Option("Skeleton and weights","open-rig","Rig",ModelDocument.FromRiggedFbx,
            doc=>doc.ExportRiggedFbx(),doc=>$"{doc.Motion.Nodes.Count} bones · rest pose only");
        Option("Rig and clips","open-actions","Animated",ModelDocument.FromAnimatedFbx,
            doc=>doc.ExportAnimatedFbx(),doc=>$"{doc.Motion.Clips.Count} clips · {doc.Motion.Nodes.Count} bones");
        return (import,export);
    }

    private async Task ImportFbxAsync(Func<string,string?>? picker,string pickerId,string label,
        Func<Stream,byte[]> read,Func<ModelDocument,string> status)
    {
        try
        {
            if (!await MayReplaceAsync()) return;
            byte[] bytes;
            string name;
            if (picker!=null)
            {
                if (picker(pickerId) is not string path) return;
                name=Path.GetFileName(path);
                using var file=File.OpenRead(path);
                bytes=read(file);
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
                bytes=read(file);
            }
            using var model=new MemoryStream(bytes,false);
            LoadModel(Path.ChangeExtension(name,".mdx"),model);
            _newModel=_document!=null;
            UpdateEditBar();
            _showOutline?.Invoke();
            _view.Focus();
            if (_document!=null) _editStatus.Text="FBX · "+status(_document);
        }
        catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
    }
}
