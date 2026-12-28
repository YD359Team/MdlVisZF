using System.Numerics;
using MdlVisZF.Core;

static MemoryStream Model(uint version)
{
    var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
    writer.Write("MDLXVERS"u8);
    writer.Write(4u);
    writer.Write(version);
    writer.Write("UNKN"u8);
    writer.Write(3u);
    writer.Write("abc"u8);
    writer.Write("UNKN"u8);
    writer.Write(0u);
    stream.Position = 0;
    return stream;
}

static void Reject(byte[] bytes)
{
    using var stream = new MemoryStream(bytes);
    try { MdxIndex.Read(stream); }
    catch (InvalidDataException) { return; }
    throw new Exception($"Accepted malformed input of size {bytes.Length}.");
}

foreach (uint version in new uint[] { 800, 900, 1000, 1100, 9999 })
{
    using var stream = Model(version);
    var index = MdxIndex.Read(stream);
    if (index.Version != version || index.Chunks.Count != 3 ||
        index.Chunks[1] != new MdxChunk("UNKN", 24, 3) ||
        index.Chunks[2] != new MdxChunk("UNKN", 35, 0) ||
        stream.Position != stream.Length)
        throw new Exception($"Invalid index for {version}.");
}

using var valid = Model(1100);
byte[] data = valid.ToArray();
for (int length = 0; length < data.Length; length++)
    if (length is not (16 or 27)) Reject(data[..length]);
Reject([.. data, .. data[4..16]]);
Reject([.. data[..4], .. data[16..]]);
Reject([.. data[..20], 255, 255, 255, 255]);
data[8] = 3;
Reject(data);
data[8] = 4;
data[0] = 0;
Reject(data);
Console.WriteLine("MDX index checks passed.");

MotionChecks.Run();
GeometryChecks.Run(args.ElementAtOrDefault(1));

if (args.Length >= 1)
{
    using var source = Model(1000);
    var index = MdxIndex.Read(source);
    for (int i = 0; i < 2; i++)
    {
        var report = AnalyzerHost.RunTrusted(args[0], index);
        if (!report.Contains("2 unique tags, 1 repeated.") || !report.Contains("UNKN × 2"))
            throw new Exception(report);
    }
    try
    {
        AnalyzerHost.RunTrusted(typeof(MdxIndex).Assembly.Location, index);
        throw new Exception("Assembly without analyzer accepted.");
    }
    catch (InvalidDataException) { }
    Console.WriteLine("Analyzer DLL checks passed.");
}

var camera = new OrbitCamera();
camera.Pan(new(40, -70));
Vector2 cursor = new(154, -98);
Vector2 anchor = (cursor - camera.Offset) / camera.Zoom;
foreach (int steps in new[] { 1, 5, 100, 1, -100, -1 })
{
    camera.ZoomAt(cursor, steps);
    if (Vector2.Distance(anchor * camera.Zoom + camera.Offset, cursor) > 0.001f ||
        camera.Zoom is < 0.1f or > 20f)
        throw new Exception("Zoom lost its cursor anchor or exceeded limits.");
}
var axes = new[] { -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, -Vector3.UnitX, -Vector3.UnitZ };
for (int i = 0; i < axes.Length; i++)
{
    camera.Align(i+1);
    var rotation = Matrix4x4.CreateRotationZ(camera.Yaw) * Matrix4x4.CreateRotationX(-camera.Pitch);
    if (Vector3.Distance(Vector3.Transform(axes[i], rotation), -Vector3.UnitY) > .0001f ||
        Vector2.Distance(anchor * camera.Zoom + camera.Offset, cursor) > .001f)
        throw new Exception("Compass direction or framing changed.");
}
camera.Orbit(new(30, 900));
if (camera.Pitch != MathF.PI / 2) throw new Exception("Orbit flipped.");
camera.Reset();
if (camera.Offset != Vector2.Zero || camera.Zoom != 1 || camera.Yaw != -0.6f || camera.Pitch != 0.35f)
    throw new Exception("Camera reset failed.");
Console.WriteLine("Camera checks passed.");

Vector3[] vertices = [new(-1,1,-1), new(1,1,-1), new(0,1,1),
                      new(-1,0,-1), new(1,0,-1), new(0,0,1)];
Vector3 eye = new(0,-2,0);
if (MeshPicker.Nearest(vertices, [0,1,2,5,4,3], eye, Vector3.UnitY) != 2 ||
    MeshPicker.Nearest(vertices, [3,4,5,0,1,2], eye, Vector3.UnitY) != 2 ||
    MeshPicker.Nearest(vertices, [0,1,2], eye, Vector3.UnitY) != 3 ||
    !float.IsPositiveInfinity(MeshPicker.Nearest(vertices, [0,0,0], eye, Vector3.UnitY)) ||
    !float.IsPositiveInfinity(MeshPicker.Nearest(vertices, [0,1,2], eye, -Vector3.UnitY)) ||
    !float.IsPositiveInfinity(MeshPicker.Nearest(vertices, [0,1,2], new(5,-2,0), Vector3.UnitY)))
    throw new Exception("Geoset picking failed.");
Console.WriteLine("Picking checks passed.");
