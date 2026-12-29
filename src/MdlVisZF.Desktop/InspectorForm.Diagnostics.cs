using System.Globalization;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private void ShowDiagnostics(int selected=0)
    {
        if (_document is not { } doc) { _editStatus.Text="Open an editable model first"; return; }
        _view.Pause();
        ClearSelection();
        _showProperties?.Invoke();
        _properties.Children.Clear();
        void Row(string text) => _properties.Children.Add(new Label
        {
            Text=text, ToolTip=text, HorizontalContentAlign=HorizontalContentAlignment.Left,
            TextTrimming=TextTrimming.CharacterEllipsis
        });
        void Command(string text,Action action)
        {
            var button=new Button { Text=text };
            button.Click+=(_,_) =>
            {
                if (doc!=_document) return;
                try { action(); }
                catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or FormatException or OverflowException)
                { _editStatus.Text=ex.Message; }
            };
            _properties.Children.Add(button);
        }
        Row("Model diagnostics · all LODs");
        Command("Close diagnostics",ClearSelection);
        BoundsReport report;
        try { report=doc.DiagnoseBounds(); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        { Row(ex.Message); return; }
        var volumes=doc.Collisions;
        var shape=volumes.Count==0 ? null : volumes[selected%volumes.Count];
        _view.SetDiagnostics(report,shape);
        Row($"Clips {report.ClipsChecked}/{report.ClipsTotal} · {report.Samples} samples");
        Row("Gold stored · Mint sampled");
        Row($"Outside stored bounds · {report.Candidates} records");
        if (report.Candidates>0 || doc.ExpandOnExport)
            Command(doc.ExpandOnExport ? "Keep original bounds" : "Expand on export",()=>
            {
                doc.SetExpandOnExport(!doc.ExpandOnExport);
                ShowDiagnostics(selected);
            });
        if (doc.ExpandOnExport) Row("Expansion enabled · sampled poses");
        if (report.Findings.Count>0) Row(report.Findings[0]);
        Row($"Collision · {volumes.Count} · Blue at rest");
        if (doc.CollisionWarning!=null) Row(doc.CollisionWarning);
        else if (report.Rest is ModelBox rest)
        {
            void Fit(int i,CollisionKind kind)
            {
                if (kind==CollisionKind.Sphere) doc.SetCollision(i,kind,rest.Center,default,rest.Radius);
                else doc.SetCollision(i,kind,rest.Min,rest.Max);
                ShowDiagnostics(selected);
            }
            if (shape==null)
            {
                Command("Create collision box",()=>Fit(-1,CollisionKind.Box));
                Command("Create collision sphere",()=>Fit(-1,CollisionKind.Sphere));
            }
            else
            {
                Row($"{shape.Kind} · {Clean(shape.Name)}");
                if (volumes.Count>1) Command("Next shape",()=>ShowDiagnostics((selected+1)%volumes.Count));
                if (shape.Kind is CollisionKind.Box or CollisionKind.Sphere)
                {
                    bool sphere=shape.Kind==CollisionKind.Sphere;
                    Command("Fit to rest mesh",()=>Fit(selected,shape.Kind));
                    TextBox Field(float value) => new() { Text=value.ToString("R",CultureInfo.InvariantCulture),Width=68 };
                    TextBox[] Fields(string caption,Vector3 value,int n)
                    {
                        Row(caption);
                        var line=new StackPanel { Orientation=Orientation.Horizontal,Spacing=3,OverflowX=Overflow.Auto };
                        var fields=new TextBox[n];
                        for (int i=0;i<n;i++) line.Children.Add(fields[i]=Field(value[i]));
                        _properties.Children.Add(line);
                        return fields;
                    }
                    var first=Fields(sphere?"Center XYZ":"Min XYZ",shape.A,3);
                    var last=Fields(sphere?"Radius":"Max XYZ",sphere?new Vector3(shape.Radius):shape.B,sphere?1:3);
                    static float Read(TextBox input) => float.Parse((input.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
                    static Vector3 PointOf(TextBox[] f) => new(Read(f[0]),Read(f[1]),Read(f[2]));
                    Command("Apply collision",()=>
                    {
                        doc.SetCollision(selected,shape.Kind,PointOf(first),sphere?default:PointOf(last),sphere?Read(last[0]):0);
                        ShowDiagnostics(selected);
                    });
                }
                else Row("Read-only shape");
            }
        }
        if (_assets!=null)
        {
            var missing=_assets.PreviewIds.Where(i=>!_images.ContainsKey(i) && _assets.Textures[i].ReplaceableId==0).ToArray();
            Row($"Unresolved preview textures · {missing.Length}");
            foreach (int i in missing.Take(6)) Row($"T{i} · {Clean(_assets.Textures[i].Path)}");
        }
        foreach (var note in report.Findings.Skip(1)) Row(note);
        Row("Approximate · excludes effects");
        if (doc.BindPoseCount!=0) Row("Bind matrices not evaluated");
    }
}

internal sealed partial class WireView
{
    private BoundsReport? _boundsReport;
    private CollisionVolume? _collision;
    internal void SetDiagnostics(BoundsReport? report,CollisionVolume? collision)
    {
        _boundsReport=report;
        _collision=collision;
        InvalidateVisual();
    }

    private void DrawDiagnostics(Graphics g,Func<Vector3,Point> project)
    {
        if (_boundsReport is not { } report) return;
        void Line(Vector3 a,Vector3 b,Color color)
        {
            var p=project(NormalizePosition(a));
            var q=project(NormalizePosition(b));
            if (float.IsFinite(p.X+p.Y+q.X+q.Y)) g.DrawLine(p,q,color,1.5f);
        }
        void Box(ModelBox box,Color color)
        {
            Vector3 Corner(int i) => new((i&1)==0?box.Min.X:box.Max.X,
                (i&2)==0?box.Min.Y:box.Max.Y,(i&4)==0?box.Min.Z:box.Max.Z);
            for (int i=0;i<8;i++)
                for (int axis=1;axis<=4;axis*=2)
                    if ((i&axis)==0) Line(Corner(i),Corner(i|axis),color);
        }
        if (report.Stored is ModelBox stored) Box(stored,new Color(255,182,52));
        if (report.Observed is ModelBox actual) Box(actual,new Color(76,240,190));
        var blue=new Color(93,155,255);
        if (_collision is not { } shape) return;
        if (shape.Kind==CollisionKind.Box) Box(shape.Box,blue);
        if (shape.Kind!=CollisionKind.Sphere) return;
        for (int axis=0;axis<3;axis++)
        {
            Vector3 At(int t)
            {
                var p=shape.A;
                float angle=t*MathF.Tau/48;
                p[axis]+=MathF.Cos(angle)*shape.Radius;
                p[(axis+1)%3]+=MathF.Sin(angle)*shape.Radius;
                return p;
            }
            for (int t=0;t<48;t++) Line(At(t),At(t+1),blue);
        }
    }
}
