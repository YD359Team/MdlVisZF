using System.Globalization;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Controls.Tree;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly List<TreeNode> _ribbonNodes=[];

    private void AddRibbon()
    {
        if (_document is not { } doc) return;
        if (_tree.SelectedNode?.Content is not Entry { Kind:Kind.Joint } entry || _view.Motion==null)
        {
            _editStatus.Text="Choose a moving bone in Skeleton first.";
            return;
        }
        var bone=_view.Motion.Nodes[entry.Id];
        try { RefreshRibbon(doc.AddRibbon(bone.Id,bone.Pivot)); }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
        { _editStatus.Text=ex.Message; }
    }

    private void RefreshRibbon(int index)
    {
        RebuildScene(-1);
        _showOutline?.Invoke();
        _showProperties?.Invoke();
        if ((uint)index>=_ribbonNodes.Count) return;
        var node=_ribbonNodes[index];
        node.ExpandAncestors();
        _tree.SelectedNode=node;
    }

    private void RibbonProperties(int index)
    {
        var doc=_document!;
        var r=doc.Ribbons[index];
        var apply=new Button { Text="Apply ribbon" };
        var reset=new Button { Text="Reset fields" };
        _properties.Children.Add(new StackPanel { Orientation=Orientation.Horizontal,Spacing=4,Children={apply,reset} });
        _properties.Children.Add(new Label { Text=$"Parent #{r.Parent} · Play a clip to see the trail" });
        if (r.Animated) _properties.Children.Add(new Label { Text=r.ChannelCount==0 ? "Node animation preserved" :
            $"Clip preview · {r.ChannelCount} channels · Edit base values" });
        TextBox Field(string title,object value)
        {
            var input=new TextBox { Width=104,Text=Convert.ToString(value,CultureInfo.InvariantCulture),AccessibleName="Ribbon "+title };
            _properties.Children.Add(new StackPanel { Orientation=Orientation.Horizontal,Spacing=6,
                Children={new Label { Text=title,Width=106 },input} });
            return input;
        }
        var material=Field("Material ID",r.Material);
        var above=Field("Above",r.Above);
        var below=Field("Below",r.Below);
        var life=Field("Life (s)",r.Life);
        var rate=Field("Rate / s",r.Rate);
        var gravity=Field("Gravity",r.Gravity);
        var alpha=Field("Alpha (0–1)",r.Alpha);
        static byte Byte(float v)=>(byte)Math.Clamp(MathF.Round(v*255),0,255);
        var color=new ColorPicker { Value=new(Byte(r.Color.X),Byte(r.Color.Y),Byte(r.Color.Z)),
            ShowSpectrum=true,ShowHex=true,AllowAlpha=false,Width=100,Height=32,AccessibleName="Ribbon color" };
        var initial=color.Value;
        _properties.Children.Add(new StackPanel { Orientation=Orientation.Horizontal,Spacing=6,
            Children={new Label { Text="Tint",Width=106 },color} });
        var rows=Field("Atlas rows",r.Rows);
        var columns=Field("Columns",r.Columns);
        var tile=Field("Tile",r.Tile);
        static float Number(TextBox b)=>float.Parse((b.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
        static int Int(TextBox b)=>int.Parse(b.Text??"",CultureInfo.InvariantCulture);
        reset.Click+=(_,_)=>RefreshRibbon(index);
        apply.Click+=(_,_)=>{
            if (_document!=doc) return;
            try
            {
                var c=color.Value;
                doc.EditRibbon(index,r with { Material=Int(material),Above=Number(above),Below=Number(below),
                    Life=Number(life),Rate=Int(rate),Gravity=Number(gravity),Alpha=Number(alpha),
                    Color=c.Equals(initial) ? r.Color : new(c.R/255f,c.G/255f,c.B/255f),
                    Rows=Int(rows),Columns=Int(columns),Tile=Int(tile) });
                RefreshRibbon(index);
                _editStatus.Text="Ribbon updated";
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidOperationException or InvalidDataException)
            { _editStatus.Text=ex.Message; }
        };
    }
}
