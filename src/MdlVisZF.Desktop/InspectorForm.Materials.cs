using System.Globalization;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private async Task EditLayers(int id)
    {
        if (_document is not { } doc || _assets is not { } assets) return;
        var source=_meshes[id].MaterialId;
        var layers=doc.ReadLayers(source).ToList();
        bool fresh=layers.Count==0;
        if (fresh) layers.Add(new(new(0,"Textures\\New.blp",0)));
        var dialog=new Form
        {
            Title=$"Material layers · G{id}", Size=new Size(640,450),
            WindowStartupLocation=WindowStartupLocation.CenterOwner
        };
        var panel=new StackPanel { Spacing=10,Padding=new(16),OverflowY=Overflow.Auto };
        dialog.Content=panel;
        void Row(params Button[] buttons)
        {
            var row=new StackPanel { Orientation=Orientation.Horizontal,Spacing=6,OverflowX=Overflow.Auto };
            foreach (var button in buttons) row.Children.Add(button);
            panel.Children.Add(row);
        }
        Button ActionButton(string name,Action action)
        {
            var b=new Button { Text=name };
            b.Click+=(_,_)=>action();
            return b;
        }
        panel.Children.Add(new Label { Text=fresh ? $"M{source} uses unsupported layers. Create a new static material for G{id}." :
            $"M{source} · {_meshes.Count(m=>m.MaterialId==source)} linked meshes · Save a copy for G{id} only" });
        var path=new TextBox { AccessibleName="Texture path",Watermark="Textures\\Image.blp" };
        var opacity=new TextBox { AccessibleName="Layer opacity",Watermark="Opacity from 0 to 1" };
        var status=new Label { Text="Layer 1 is the base. More → Layers changes the preview team color." };
        int i=0;
        bool loading=false;
        var filter=new Button();
        var bitmap=new Button();
        var previous=new Button { Text="‹ Previous" };
        var next=new Button { Text="Next ›" };
        var remove=new Button { Text="Remove layer" };
        var earlier=new Button { Text="Move down",ToolTip="Move toward the base layer" };
        var later=new Button { Text="Move up",ToolTip="Move toward the top layer" };
        var number=new Label();
        var flags=new List<(Button Button,uint Flag,string Text,bool Wrap)>();
        void Toggle(uint flag,string text,bool wrap=false)
        {
            var button=ActionButton(text,()=>{
                var l=layers[i];
                layers[i]=wrap ? l with {Texture=l.Texture with {Flags=l.Texture.Flags^flag}} : l with {Shading=l.Shading^flag};
                RefreshFlags();
            });
            flags.Add((button,flag,text,wrap));
        }
        void RefreshFlags()
        {
            foreach (var (b,flag,text,wrap) in flags)
            {
                bool active=((wrap ? layers[i].Texture.Flags : layers[i].Shading)&flag)!=0;
                b.Text=(active ? "✓ " : "")+text;
                EditorIcons.Active(b,active);
            }
        }
        void Show(int index)
        {
            loading=true;
            i=index;
            var l=layers[i];
            number.Text=$"Layer {i+1} / {layers.Count}    ·    Opacity (0–1)";
            path.Text=l.Texture.Path;
            bitmap.Text=l.Texture.ReplaceableId==0 ? "Bitmap" : l.Texture.Name;
            opacity.Text=l.Opacity.ToString("R",CultureInfo.InvariantCulture);
            filter.Text=$"Blend mode · {l.Filter}";
            previous.IsEnabled=earlier.IsEnabled=i>0;
            next.IsEnabled=later.IsEnabled=i+1<layers.Count;
            remove.IsEnabled=layers.Count>1;
            RefreshFlags();
            loading=false;
        }
        bool Store()
        {
            if (!float.TryParse(opacity.Text?.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float alpha)
                || !float.IsFinite(alpha) || alpha is <0 or >1)
            { status.Text="Enter opacity between 0 and 1."; return false; }
            var l=layers[i];
            layers[i]=l with { Opacity=alpha,Texture=l.Texture with {Path=path.Text?.Trim() ?? ""} };
            return true;
        }
        path.TextChanged+=(_,_)=>{
            if (loading) return;
            var l=layers[i];
            layers[i]=l with { Texture=l.Texture with {ReplaceableId=0},SourceId=-1 };
            bitmap.Text="Bitmap";
        };
        bitmap.Click+=(_,_)=>{
            if (!Store()) return;
            var l=layers[i];
            uint kind=l.Texture.ReplaceableId switch { 0=>1u,1=>2u,_=>0u };
            layers[i]=l with { Texture=new(kind,kind==0 ? "Textures\\New.blp" : "",l.Texture.Flags),SourceId=-1 };
            Show(i);
        };
        filter.Click+=(_,_)=>{
            if (!Store()) return;
            layers[i]=layers[i] with { Filter=(LayerFilter)(((int)layers[i].Filter+1)%7) };
            Show(i);
        };
        void MoveLayer(int to)
        {
            if (!Store() || (uint)to>=layers.Count) return;
            (layers[i],layers[to])=(layers[to],layers[i]);
            Show(to);
        }
        earlier.Click+=(_,_)=>MoveLayer(i-1);
        later.Click+=(_,_)=>MoveLayer(i+1);
        previous.Click+=(_,_)=>{ if (Store()) Show(i-1); };
        next.Click+=(_,_)=>{ if (Store()) Show(i+1); };
        remove.Click+=(_,_)=>{ layers.RemoveAt(i); Show(Math.Min(i,layers.Count-1)); };
        var add=ActionButton("Add layer",()=>{
            if (!Store() || layers.Count>=256) return;
            layers.Insert(i+1,layers[i] with { Filter=LayerFilter.Blend });
            Show(i+1);
        });
        var apply=ActionButton("Apply to mesh",()=>{
            if (!Store() || _document!=doc || _assets!=assets) return;
            try
            {
                int first=assets.Textures.Count;
                var material=doc.CreateMaterial(id,layers);
                _redoImages.Clear();
                for (int j=0;j<layers.Count;j++)
                    if (_images.TryGetValue(layers[j].SourceId,out var image)) _fixedImages[first+j]=image;
                RefreshMaterials();
                RebuildScene(id);
                _editStatus.Text=$"G{id} · M{material} · {layers.Count} layers";
                dialog.Accept(true);
            }
            catch (Exception ex) { status.Text=ex.Message; }
        });
        EditorIcons.Active(apply,true);
        Row(previous,next,add,remove);
        panel.Children.Add(number);
        panel.Children.Add(opacity);
        Row(bitmap,filter,earlier,later);
        panel.Children.Add(path);
        Toggle(1,"Unshaded"); Toggle(16,"Two sided"); Toggle(32,"Unfogged"); Toggle(1,"Wrap U",true); Toggle(2,"Wrap V",true);
        Row(flags.Select(f=>f.Button).ToArray());
        panel.Children.Add(status);
        Row(apply,ActionButton("Cancel",()=>dialog.Accept(false)));
        Show(0);
        await dialog.ShowDialogAsync<bool>(_owner);
    }
}
