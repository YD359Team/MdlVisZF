using MdlVisZF.Core;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Controls;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private sealed record ImageSlot(int Id,PreviewTexture Image,bool Dirty,bool Override=false);
    private readonly Dictionary<int,List<ImageSlot>> _redoImages=[];

    private async Task PasteWithMaterial()
    {
        if (_document==null || _assets==null || _owner.ClipboardMesh is not { } copy) return;
        try
        {
            int? bone=null;
            if (_tree.SelectedNode?.Content is Entry { Kind:Kind.Joint } e && _view.Motion is { } motion)
            {
                var target=motion.Nodes[e.Id];
                if (target.Helper) throw new InvalidOperationException("Choose a bone instead of a helper.");
                bone=target.Id;
            }
            int first=_assets.Textures.Count;
            var images=new List<ImageSlot>();
            for (int i=0;i<copy.TextureIds.Count;i++)
                if (_owner.ClipboardImages.TryGetValue(copy.TextureIds[i],out var image))
                    images.Add(new(first+i,image,false));
            if (_images.Values.Concat(images.Select(t=>t.Image)).Distinct().Sum(t=>(long)t.Pixels.Length)>64*1024*1024)
                throw new InvalidOperationException("Texture preview budget exceeded (64 MiB).");
            int id=_document.PasteComponent(copy,bone);
            _redoImages.Clear();
            foreach (var item in images) _fixedImages[item.Id]=item.Image;
            RefreshMaterials();
            RebuildScene(id);
            _showOutline?.Invoke();
            _view.Focus();
            _editStatus.Text=$"G{id} · M{_meshes[id].MaterialId} · {images.Count}/{copy.TextureIds.Count} images · "+
                (bone==null ? "original position" : $"bone #{bone}");
        }
        catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
    }

    private void RefreshMaterials(bool? redo=null)
    {
        if (_document==null) return;
        using var file=new MemoryStream(_document.ExportGeometry(),false);
        _assets=ModelAssets.Read(file,MdxIndex.Read(file));
        _assets.SetParticleTextures(_document.Particles);
        int count=_assets.Textures.Count;
        if (redo==false)
        {
            var removed=new List<ImageSlot>();
            foreach (int id in _fixedImages.Keys.Where(i=>i>=count).ToArray())
            {
                removed.Add(new(id,_fixedImages[id],_paintDirty.Remove(id),_overrides.Remove(id)));
                _fixedImages.Remove(id);
            }
            _strokes.ForgetFrom(count);
            _redoImages[_document.ImportedMaterials+1]=removed;
        }
        if (redo==true && _redoImages.Remove(_document.ImportedMaterials,out var restored))
            foreach (var item in restored)
            {
                _fixedImages[item.Id]=item.Image;
                if (item.Dirty) _paintDirty.Add(item.Id);
                if (item.Override) _overrides.Add(item.Id);
            }
        ApplyPack();
    }
}
