using System.Numerics;
using MdlVisZF.Core;
using SkiaSharp;
using ZeppelinForms.Accessibility;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Enums;
using ZeppelinForms.Headless;
using ZeppelinForms.Input.Keyboard;
using ZeppelinForms.Skia;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    internal void CheckNewControls()
    {
        LoadModel("timing.mdx",new MemoryStream(StarterModel.Cube()));
        _owner.UpdateLayout();
        _view.CheckTimeInput(_owner);
        UVCanvas.CheckCoverage();
        if (_document!.HasEdits) throw new Exception("View operations edited the document.");
    }
}

internal sealed partial class WireView
{
    internal void CheckTimeInput(Form owner)
    {
        _timeline.Focus();
        var peer = _timeline.GetAccessibilityPeer();
        if (peer?.Role != AccessibilityRole.Slider || peer.Range is not { Maximum: 1600, SmallChange: 40 } ||
            !peer.SetRangeValue(400) || FrameMs != 400)
            throw new Exception("Timeline accessibility range or seek");
        MarkEffectKeys([600,600]);
        HeadlessInput.PressKey(owner,Key.Right,KeyModifiers.Control);
        if (FrameMs != 600) throw new Exception("FX navigation");
        HeadlessInput.PressKey(owner,Key.Right,KeyModifiers.Control);
        if (FrameMs != 800) throw new Exception("Bone key after repeated FX markers");
        HeadlessInput.PressKey(owner,Key.Left);
        if (FrameMs != 760) throw new Exception("Timeline step");
        var origin = _timeline.GetAbsolutePosition();
        HeadlessInput.TouchDown(owner,1,origin.X+_timeline.ActualSize.Width/2,origin.Y+10);
        if (FrameMs != 800) throw new Exception("Touch seek");
        HeadlessInput.TouchCancel(owner,1);
        if (FrameMs != 760) throw new Exception("Interrupted seek did not restore the playhead");
        SelectClip(1);
        if (FrameMs != 0 || _timeline.Markers.Contains(TimeSpan.FromMilliseconds(600)))
            throw new Exception("Old clip markers leaked");
        Console.WriteLine("Verified accessible ZF timeline, effect and bone keys, frame step and scrub cancellation.");
    }
}

internal sealed partial class UVCanvas
{
    internal static void CheckCoverage()
    {
        var viewport = new Rectangle(9,12,512,320);
        var camera = new TextureCamera(512,128,16);
        var cursor = new Point(175,144);
        var point = camera.Frame(viewport).ToWorld(cursor,viewport);
        for (int i=0;i<8;i++) camera.Wheel(viewport,cursor,15,0);
        camera.Pan(viewport,32,-8);
        var screen = camera.Frame(viewport).ToScreen(point,viewport);
        if (Point.DistanceBetween(screen,new Point(cursor.X+32,cursor.Y-8)) > .01f ||
            Math.Abs(camera.Magnification-1.25f) > .0001f)
            throw new Exception("Zoom anchor or pan drift on rectangular image");
        camera.Fit();
        if (camera.Frame(viewport).Zoom != 480f/512) throw new Exception("Fit scale");

        // A red opaque TGA and a square split into two halves.
        var tga = new byte[18+12];
        tga[2]=2; tga[12]=2; tga[14]=2; tga[16]=24;
        for (int i=20;i<tga.Length;i+=3) tga[i]=255;
        var image = PreviewTexture.Read(new MemoryStream(tga));
        var mesh = new Geoset(new Vector3[4],new ushort[] {0,1,2,2,1,3},0,0)
        {
            UV = new Vector2[] {Vector2.Zero,Vector2.UnitX,Vector2.UnitY,Vector2.One}
        };
        // Match the last child of the editor's DockPanel. A standalone
        // control otherwise keeps its preferred height of 180 px.
        var canvas = new UVCanvas { Coverage=true, Docking=Dock.Fill };
        canvas.Measure(new Size(218,218));
        canvas.Arrange(new Rectangle(0,0,218,218));
        if (canvas.ActualSize.Width != 218 || canvas.ActualSize.Height != 218)
            throw new Exception("UV fixture must have a 200 px tile with 9 px margins");
        using var bitmap = new SKBitmap(218,218);
        using var target = new SKCanvas(bitmap);
        var graphics = new SkiaGraphics(target);
        void Draw(HashSet<int> faces)
        {
            target.Clear(SKColors.Transparent);
            canvas.Bind(mesh,image,null,true,true,faces,[]);
            canvas.DrawContent(graphics);
            target.Flush();
        }
        Draw([0]);
        if (bitmap.GetPixel(44,44).Red<240 || bitmap.GetPixel(177,177).Red>80)
            throw new Exception("UV coverage leaked beyond the selected face");
        Draw([1]);
        if (bitmap.GetPixel(44,44).Red>80 || bitmap.GetPixel(177,177).Red<240)
            throw new Exception("UV coverage did not follow face selection");
        Draw([]);
        if (bitmap.GetPixel(44,44).Red<240 || bitmap.GetPixel(177,177).Red<240) throw new Exception("UV coverage missed a triangle");
        Console.WriteLine("Verified Camera2D cursor anchor and indexed UV coverage on Skia.");
    }
}
