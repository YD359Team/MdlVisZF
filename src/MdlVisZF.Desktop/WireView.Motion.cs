using System.Diagnostics;
using System.Numerics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class WireView
{
    private readonly Button _play = new PrimaryButton() { Text = "Play", Width = 72 };
    private readonly Button _bones = new() { Text = "Bones", Width = 104 };
    private readonly Button _clip = new();
    private readonly Label _time = new();
    private readonly StackPanel _bar = new()
    {
        Docking = Dock.Bottom, Orientation = Orientation.Horizontal, Spacing = 4,
        Padding = new(6, 4), OverflowX = Overflow.Auto, IsVisible = false
    };
    private readonly Stopwatch _clock = new();
    private bool _overlay;
    private int _sequence, _run;
    private long _position = -1;
    private MdxMotion.Playback? _pose, _playback;

    private void SetMotion(MdxMotion? motion)
    {
        Motion = motion;
        _pose = _playback = null;
        _ribbonSamples.Clear();
        _ribbonTimes.Clear();
    }

    private MdxMotion.Playback Playback => _playback ??= new(Motion!);
    private ModelDocument? _edits;
    private double _x, _y, _z, _radius = 1;
    public MdxMotion? Motion { get; private set; }

    public int ClipIndex => _sequence;
    public long FrameMs => _position;
    public bool Playing => _clock.IsRunning;
    public Action? FrameChanged { get; set; }

    public void JumpTo(long ms)
    {
        Pause();
        Seek(ms);
    }

    public void UpdateKeys(MdxMotion motion, long ms)
    {
        Pause();
        SetMotion(motion);
        if (motion.Clips.Count == 0) return;
        _timeline.Keys = motion.KeyTimes(_sequence);
        BindSheet();
        Seek(ms);
    }

    private StackPanel MotionControls()
    {
        var rest = new Button { Text = "Rest" };
        var step = new Button { Text = "+40 ms" };
        _play.Click += async (_, _) =>
        {
            if (_clock.IsRunning) Pause();
            else await PlayAsync();
        };
        rest.Click += (_, _) => { Pause(); Seek(-1); };
        step.Click += (_, _) => { Pause(); Seek(_position < 0 ? 0 : _position + 40); };
        _clip.Click += (_, _) =>
        {
            if (Motion == null || Motion.Clips.Count == 0) return;
            SelectClip((_sequence + 1) % Motion.Clips.Count);
        };
        _bones.Click += (_, _) =>
        {
            _overlay = !_overlay;
            _bones.Text = _overlay ? "Hide bones" : "Bones";
            InvalidateVisual();
        };
        foreach (var b in new[] { _showClips, _play, rest, step, _bones, _clip }) _bar.Children.Add(b);
        _bar.Children.Add(_time);
        SceneEditor.StyleToolbar(_bar);
        return _bar;
    }

    private async Task PlayAsync()
    {
        if (Motion == null || Motion.Clips.Count == 0) return;
        var clip = Motion.Clips[_sequence];
        long length = clip.End - clip.Start;
        if (length == 0) { Seek(0); return; }
        long start = _position < 0 || _position >= length ? 0 : _position;
        int run = ++_run;
        _clock.Restart();
        _play.Text = "Pause";
        FrameChanged?.Invoke();
        while (run == _run)
        {
            long t = start + _clock.ElapsedMilliseconds;
            Seek(t, playing: true);
            if (!clip.Loop && t >= length) { Pause(); break; }
            await Task.Delay(33);
        }
    }

    public void Pause()
    {
        _run++;
        bool running = _clock.IsRunning;
        _clock.Stop();
        if (running) FrameChanged?.Invoke();
        _play.Text = "Play";
    }

    public void BindMotion(MdxMotion? motion, string? error = null)
    {
        EndRigTool();
        FrameChanged = null;
        SetPoseTarget(null);
        Pause();
        SetMotion(motion);
        _position = -1;
        _sequence = 0;
        _overlay = false;
        _weightBone = null;
        _jointHits.Clear();
        _bones.Text = "Bones";
        _bones.IsEnabled = motion?.Nodes.Count > 0;
        _bar.IsVisible = error != null || _bones.IsEnabled || motion?.Clips.Count > 0;
        _time.Text = error ?? "Rest";
        _play.IsEnabled = _clip.IsEnabled = motion?.Clips.Count > 0;
        foreach (var button in _bar.Children.OfType<Button>())
            button.IsVisible = button == _bones ? _bones.IsEnabled : _play.IsEnabled;
        _time.IsVisible = error != null || _play.IsEnabled;
        SyncClip(reload: true);
        _clip.Text = _clip.IsEnabled ? motion!.Clips[0].Name + "  ›" : "No clips";
    }

    public event Action<int>? ClipChanged;

    public void SelectClip(int index, bool play = false)
    {
        if (Motion == null || index < 0 || index >= Motion.Clips.Count) return;
        bool resume = play || _clock.IsRunning;
        Pause();
        _sequence = index;
        SyncClip(reload: false);
        _clip.Text = Motion.Clips[index].Name + "  ›";
        Seek(0);
        ClipChanged?.Invoke(index);
        if (resume) _ = PlayAsync();
    }

    private void Seek(long position, bool playing = false)
    {
        EndRigTool();
        if (Motion == null || Motion.Clips.Count == 0) return;
        _preview = null;
        long duration = Motion.Clips[_sequence].End - Motion.Clips[_sequence].Start;
        bool loop = playing && Motion.Clips[_sequence].Loop && duration > 0;
        long shown = loop ? position % duration : Math.Clamp(position, 0, duration);
        _position = position < 0 ? -1 : shown;
        _fxClock = loop ? position : shown;
        if (_sheet.IsVisible) _sheet.Show(_operation, _position);
        _pose = position < 0 ? null : Playback.Sample(_sequence, playing ? position : shown, wrap: playing);
        _sync = true;
        try { _timeline.Playhead = TimeSpan.FromMilliseconds(shown); }
        finally { _sync = false; }
        _time.Text = position < 0 ? "Rest" : $"{shown} / {duration} ms";
        ApplyPose();
        if (!playing) FrameChanged?.Invoke();
    }

    private Vector3 NormalizePosition(Vector3 p) =>
        new((float)((p.X - _x)/_radius), (float)((p.Y - _y)/_radius), (float)((p.Z - _z)/_radius));

    private void ApplyPose()
    {
        float maxSquared = _edit == null ? 1 : _extent*_extent;
        foreach (var (mesh, points, _, _) in _meshes)
        {
            if (_edit != null && !ReferenceEquals(mesh, _selection)) continue;
            var offset = _edits?.Offset(mesh) ?? Vector3.Zero;
            var source = _edit != null && _valid && ReferenceEquals(mesh, _selection)
                ? _edit.Positions.Span : mesh.Positions.Span;
            for (int i = 0; i < points.Length; i++)
            {
                var p = source[i] + offset;
                points[i] = NormalizePosition(_pose == null ? p : mesh.DeformSample(i, p, _pose));
                maxSquared = Math.Max(maxSquared,points[i].LengthSquared());
            }
        }
        _extent = MathF.Sqrt(maxSquared);
        _frameDirty = true;
        InvalidateVisual();
    }

    public event Action<int>? JointPicked;
    private readonly Dictionary<int, Point> _jointHits = [];
    private int? _weightBone;

    public void ShowWeights(int? id)
    {
        _weightBone = id;
        if (id.HasValue)
        {
            _overlay = true;
            _bones.Text = "Hide bones";
        }
        InvalidateVisual();
    }

    private bool PickJoint(Vector2 point)
    {
        if (!_overlay || VertexMode || JointPicked == null) return false;
        int closest = -1;
        float distance = 81;
        foreach (var (id, p) in _jointHits)
        {
            float d = Vector2.DistanceSquared(point, new Vector2(p.X,p.Y));
            if (d <= distance) { distance = d; closest = id; }
        }
        if (closest < 0) return false;
        JointPicked.Invoke(closest);
        return true;
    }

    private void DrawBones(Graphics g, Func<Vector3, Point> project)
    {
        _jointHits.Clear();
        if (!_overlay || Motion == null) return;
        if (_weightBone is int bone)
            foreach (var (mesh, vertices, _, _) in _meshes)
                for (int i = 0; i < vertices.Length; i++)
                {
                    float w = mesh.Weight(i, bone);
                    if (w <= 0) continue;
                    var pt = project(vertices[i]);
                    g.FillRectangle(new Rectangle(pt.X-2,pt.Y-2,4,4),
                        new Color((byte)(55+200*w), (byte)(162-16*w), (byte)(255-222*w)));
                }
        var points = _jointHits;
        foreach (var node in Motion.Nodes)
        {
            Vector3 p = node.Pivot;
            if (_pose != null) p = Vector3.Transform(p, _pose[node.Id]);
            if (!float.IsFinite(p.LengthSquared())) continue;
            Point joint = project(NormalizePosition(p));
            points[node.Id] = joint;
            Color color = node.Helper ? new(177, 152, 250) : new(255, 202, 82);
            if (points.TryGetValue(node.Parent, out var parent))
            {
                if (node.Helper) g.DrawLine(parent,joint,color,1);
                else DrawBoneLink(g,parent,joint,node.Id == _weightBone);
            }
            if (node.Id == _weightBone)
                g.DrawEllipse(new Rectangle(joint.X-7,joint.Y-7,14,14), new Color(102,234,216), 2);
            g.DrawLine(new(joint.X-3, joint.Y), new(joint.X+3, joint.Y), color, 2);
            g.DrawLine(new(joint.X, joint.Y-3), new(joint.X, joint.Y+3), color, 2);
        }
    }

    // Faceted links are a screen-space overlay. Cap their width on close-ups.
    private static void DrawBoneLink(Graphics g, Point a, Point b, bool selected)
    {
        float length = Point.DistanceBetween(a,b);
        Color light = selected ? new(115,255,215) : new(255,215,119);
        Color shade = selected ? new(31,157,150) : new(176,107,48);
        if (length < 14)
        {
            g.DrawLine(a,b,light,2);
            return;
        }
        float dx = b.X-a.X, dy = b.Y-a.Y;
        float r = Math.Min(10,length*.105f)/length;
        float x = a.X+dx*.22f, y = a.Y+dy*.22f;
        Point left = new(x-dy*r,y+dx*r), right = new(x+dy*r,y-dx*r);
        Span<Point> vertices = stackalloc Point[] { a,left,b,right };
        g.FillTriangles(vertices,[0,1,2],light);
        g.FillTriangles(vertices,[2,3,0],shade);
        g.DrawLines([a,left,left,b,b,right,right,a],new Color(30,34,47),1);
    }
}
