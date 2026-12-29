using MdlVisZF.Core;
using ZeppelinForms.Forms.Dialogs;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private async Task ImportFbxAsync(Func<string,string?>? picker,bool rigged=false)
    {
        try
        {
            if (!await MayReplaceAsync()) return;
            byte[] bytes;
            string name;
            if (picker!=null)
            {
                if (picker(rigged ? "open-rig" : "open-fbx") is not string path) return;
                name=Path.GetFileName(path);
                using var file=File.OpenRead(path);
                bytes=rigged ? ModelDocument.FromRiggedFbx(file) : ModelDocument.FromFbx(file);
            }
            else
            {
                var selected=await FileDialog.PickFileAsync(_owner,new FileDialogOptions
                {
                    Title=rigged ? "Import skeleton and weights · binary FBX 7.x" : "Import static meshes · binary FBX 7.x", Filters=[new FileFilter("Binary FBX","fbx")]
                });
                if (selected==null) return;
                name=selected.Name;
                await using var file=await selected.OpenReadAsync();
                bytes=rigged ? ModelDocument.FromRiggedFbx(file) : ModelDocument.FromFbx(file);
            }
            using var model=new MemoryStream(bytes,false);
            LoadModel(Path.ChangeExtension(name,".mdx"),model);
            _newModel=_document!=null;
            UpdateEditBar();
            _showOutline?.Invoke();
            _view.Focus();
            _editStatus.Text=rigged ? $"FBX · {_document?.Motion.Nodes.Count} bones · rest pose only" : "FBX · static meshes and UV only";
        }
        catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
    }
}
