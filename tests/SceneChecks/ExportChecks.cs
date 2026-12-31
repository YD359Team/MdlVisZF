using System.Text;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Headless;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    internal void CheckExportTools(byte[] demo)
    {
        using var stream = new MemoryStream(demo,false);
        LoadModel("geometry.mdx",stream);
        var doc = _document!;
        var data = doc.ExportGeometry();
        var report = CheckExport(doc);
        var textures = report.Textures;
        if (textures.Length!=2 || textures[0].Source!="Local preview" || !textures[1].Path.Contains("Team color"))
            throw new Exception("Fixture texture origins");
        var image = _images[0];
        _images.Clear();
        _fixedImages.Clear();
        var missing = CheckExport(doc);
        if (!missing.Textures[0].Unresolved || missing.Textures[1].Unresolved ||
            missing.Textures[1].Source!="Replaceable") throw new Exception("Team color flagged as missing");
        var text = Encoding.UTF8.GetString(ReportBytes(doc,missing));
        if (!text.Contains(@"T0 · Unresolved · Textures\Crystal.blp") || !text.Contains("G2 · LOD 1"))
            throw new Exception("Missing texture path or hidden LOD in export report");
        _gameSource[0]="CASC HD .dds";
        _images[0]=image;
        if (CheckExport(doc).Textures[0].Source!="CASC HD .dds") throw new Exception("Game source");
        _overrides.Add(0);
        if (CheckExport(doc).Textures[0].Source!="Preview override") throw new Exception("Manual source");
        _paintDirty.Add(0);
        if (!CheckExport(doc).Textures[0].Source.StartsWith("Painted")) throw new Exception("Paint priority");
        _paintDirty.Clear();
        _gameSource.Clear();

        ShowExportChecks();
        _owner.UpdateLayout();
        var button = _properties.Children.OfType<Button>().Single(b=>b.Text?.StartsWith("G2 · ")==true);
        var p = button.GetAbsolutePosition();
        HeadlessInput.Click(_owner,p.X+button.ActualSize.Width/2,p.Y+button.ActualSize.Height/2);
        if (_activeMesh!=2 || _levels[_level]!=1 || !_view.VertexMode || !_view.Vertices.SetEquals(Enumerable.Range(0,6)))
            throw new Exception($"Finding did not reveal hidden LOD vertices · {_activeMesh}, {_level}, {_view.Vertices.Count}");
        ShowExportChecks();
        RevealTexture(0);
        if (_tree.SelectedNode?.Content is not Entry { Kind: Kind.Texture, Id: 0 } ||
            !_loadTexture.IsVisible || doc.HasEdits || doc.CanUndo || !doc.ExportGeometry().SequenceEqual(data))
            throw new Exception("Texture navigation or read-only export checks");
        var cube = new ModelDocument(new MemoryStream(StarterModel.Cube()));
        var rig = ModelDocument.FromRiggedFbx(new MemoryStream(cube.ExportRiggedFbx()));
        int row = rig.AsSpan().IndexOf("SKIN"u8)+8;
        rig[row+4]=60;
        rig[row+8+4]=0;
        LoadModel("low.mdx",new MemoryStream(rig,false));
        ShowExportChecks();
        _owner.UpdateLayout();
        button = _properties.Children.OfType<Button>().Single(b=>b.Text=="G0 · Weight total · 1");
        p = button.GetAbsolutePosition();
        HeadlessInput.Click(_owner,p.X+button.ActualSize.Width/2,p.Y+button.ActualSize.Height/2);
        _owner.UpdateLayout();
        if (_normalizeSkin==null || !_view.Vertices.SetEquals([0])) throw new Exception("Incorrect weight selection");
        p = _normalizeSkin.GetAbsolutePosition();
        HeadlessInput.Click(_owner,p.X+_normalizeSkin.ActualSize.Width/2,p.Y+_normalizeSkin.ActualSize.Height/2);
        var fixedModel = _document!.ExportGeometry();
        if (fixedModel[row+4]!=255 || fixedModel[row+8+4]!=0 ||
            _document.DiagnoseBindings().AffectedVertices!=1)
            throw new Exception($"Normalize missed its target at {p} · {_editStatus.Text}");
        History(false);
        if (_document.HasEdits || !_document.ExportGeometry().SequenceEqual(rig))
            throw new Exception("Repair undo changed the original");
        var raw = StarterModel.Cube();
        int offset = raw.AsSpan().IndexOf("KGTR"u8)+16;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(offset),1200);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(offset+32),800);
        LoadModel("timing.mdx",new MemoryStream(raw,false));
        ShowExportChecks();
        void ClickCommand(Button command)
        {
            _owner.UpdateLayout();
            var pos = command.GetAbsolutePosition();
            HeadlessInput.Click(_owner,pos.X+command.ActualSize.Width/2,pos.Y+command.ActualSize.Height/2);
        }
        var timing = CheckExport(_document!);
        if (!Encoding.UTF8.GetString(ReportBytes(_document!,timing)).Contains("first at 800 ms"))
            throw new Exception("Missing repeated timestamp");
        ClickCommand(_properties.Children.OfType<Button>().Single(b=>b.Text=="#0 · Move · Conflict"));
        if (_view.FrameMs!=800 || _document!.CanUndo) throw new Exception("Key conflict navigation");
        ClickCommand(_properties.Children.OfType<ZeppelinForms.Forms.Controls.StackPanel>()
            .SelectMany(line=>line.Children.OfType<Button>()).Single(b=>b.Text=="Sort keys"));
        if (_document!.Motion.DiagnoseKeyOrder().Single() is not { Unordered: false, Conflicts: 1 } ||
            _view.Motion!=_document.Motion || _view.FrameMs!=800)
            throw new Exception("Stable sort did not update playback");
        History(false);
        if (!_document.ExportGeometry().SequenceEqual(raw) || _timingSummary.Text?.StartsWith("1 out")!=true)
            throw new Exception("Sort undo did not refresh the original report");
        Console.WriteLine("Verified export report, texture sources, hidden LOD selection, targeted repair and key order.");
    }
}
