using System.Diagnostics;
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class InspectorForm
{
    internal readonly StackPanel RetargetPanel = new()
    {
        Docking = Dock.Bottom, Orientation = Orientation.Vertical, Background = new(23,32,46),
        Padding = new(8,5), Spacing = 3, IsVisible = false
    };
    internal Action? CloseRetarget;
    internal void BeginRetarget(SceneEditor target)
    {
        if (_split.First == null) return;
        CloseRetarget?.Invoke();
        target.MapFrom(target == _left ? _right.Value : _left);
        _workspace.IsEnabled = CloseRetarget == null;
    }

    internal void BeginFbxRetarget(SceneEditor target,MdxMotion clips)
    {
        CloseRetarget?.Invoke();
        target.MapClip(clips,0,null);
        _workspace.IsEnabled=CloseRetarget==null;
    }

    internal void EndRetarget()
    {
        CloseRetarget = null;
        _workspace.IsEnabled = true;
        RetargetPanel.IsVisible = false;
        RetargetPanel.Children.Clear();
    }
}

internal sealed partial class SceneEditor
{
    private readonly Button _retarget = new()
    {
        Text = "Retarget…", IsVisible = false, ToolTip = "Import the other scene’s current clip into this model"
    };

    internal void MapFrom(SceneEditor source)
    {
        if (_document == null || _view.Motion == null || source._document is not { } origin ||
            source._view.Motion == null || origin.Motion.Clips.Count == 0)
        {
            _editStatus.Text = "Open two editable rigs and select a clip in the other scene.";
            return;
        }
        MapClip(origin.Motion,source._view.ClipIndex,source);
    }

    internal void MapClip(MdxMotion origin,int index,SceneEditor? source)
    {
        if (_document is not { } target || (uint)index>=origin.Clips.Count) return;
        var map = new RetargetMap(origin,target.Motion);
        var bones = map.Source.Nodes.Where(n => !n.Helper).ToArray();
        var choices = map.Target.Nodes.Where(n => !n.Helper).OrderBy(n => n.Name,StringComparer.OrdinalIgnoreCase).ToArray();
        var names = map.Target.Clips.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string ClipName(int id)
        {
            string basis=Clean(map.Source.Clips[id].Name);
            if (string.IsNullOrWhiteSpace(basis) || System.Text.Encoding.UTF8.GetByteCount(basis)>70) basis="Animation";
            string title=basis;
            for (int i=2;names.Contains(title);i++) title=$"{basis} {i}";
            return title;
        }
        string name=ClipName(index);
        source?._view.Pause();
        _view.Pause();
        var panel = _owner.RetargetPanel;
        static StackPanel Row() => new()
        {
            Orientation = Orientation.Horizontal, Spacing = 6, OverflowX = Overflow.Auto,
            CrossAxisAlignment = CrossAxisAlignment.Center
        };
        static Label Caption(string text, int width) => new()
        {
            Text = text, ToolTip = text, Width = width, TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalContentAlign = HorizontalContentAlignment.Left
        };
        var bar = Row();
        var rows = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        var status = new Label { HorizontalContentAlign = HorizontalContentAlignment.Left };
        var search = new TextBox { Width = 128, ToolTip = "Filter source bones by name or ID" };
        var preview = new Button { Text = "Preview" };
        var scale = new Button { Text = "Scale moves", ToolTip = "Scale translations by matched parent distances. Roots stay unchanged." };
        var apply = new PrimaryButton { Text = "Import clip" };
        var close = new Button { Text = "Cancel" };
        var reset = new Button { Text = "Auto map" };
        var prev = new Button { Text = "‹", ToolTip = "Previous bones" };
        var next = new Button { Text = "›", ToolTip = "Next bones" };
        var pages = new Label();
        int start = 0, generation = 0;
        const int size = 4;
        bool playing = false;
        if (source==null)
        {
            var picker=new Button { Text=$"FBX · {name} ›",Width=165,ToolTip="Choose an animation from the FBX" };
            picker.Click+=(_,_)=>{
                Stop();
                List<MenuItem> options=[];
                for (int i=0;i<origin.Clips.Count;i++)
                {
                    int selected=i;
                    var item=new MenuItem { Text=ClipName(i) };
                    item.Click+=(_,_)=>{
                        index=selected;
                        name=ClipName(index);
                        picker.Text=$"FBX · {name} ›";
                        Refresh();
                    };
                    if (origin.Clips.Count<=16) options.Add(item);
                    else
                    {
                        if (i%16==0) options.Add(new MenuItem { Text=$"{i+1}–{Math.Min(i+16,origin.Clips.Count)}" });
                        options[^1].Items.Add(item);
                    }
                }
                Popup(picker,options);
            };
            bar.Children.Add(picker);
        }
        else bar.Children.Add(Caption($"{(_second ? "A → B" : "B → A")}   {name}",165));
        foreach (var b in new Button[] { preview,apply,close,reset,scale }) bar.Children.Add(b);
        bar.Children.Add(new Label { Text = "Find" });
        bar.Children.Add(search);
        bar.Children.Add(prev);
        bar.Children.Add(pages);
        bar.Children.Add(next);
        StyleToolbar(bar);
        panel.Children.Add(bar);
        panel.Children.Add(rows);
        panel.Children.Add(status);
        panel.IsVisible = true;

        void Stop()
        {
            generation++;
            if (!playing) return;
            playing = false;
            preview.Text = "Preview";
            source?._view.RestoreFrame();
            _view.RestoreFrame();
        }
        void Close()
        {
            Stop();
            _owner.EndRetarget();
        }
        _owner.CloseRetarget = Close;
        static string Title(RigNode bone) => $"#{bone.Id}  {Clean(bone.Name)}";
        void Choose(Button button, int id)
        {
            List<MenuItem> options = [];
            MenuItem Item(string title, int? destination)
            {
                var item = new MenuItem { Text = title };
                item.Click += (_,_) => { map.Assign(id,destination); Refresh(); };
                return item;
            }
            options.Add(Item("Skip",null));
            int count = 0;
            foreach (var bone in choices)
            {
                if (map.IsUsed(bone.Id)) continue;
                var item = Item(Title(bone),bone.Id);
                if (choices.Length <= 16) options.Add(item);
                else
                {
                    if (count++ % 16 == 0) options.Add(new MenuItem { Text = Title(bone) + " …" });
                    options[^1].Items.Add(item);
                }
            }
            Popup(button,options);
        }
        void Refresh()
        {
            Stop();
            rows.Children.Clear();
            var filtered = bones.Where(n => Title(n).Contains(search.Text ?? "",StringComparison.OrdinalIgnoreCase)).ToArray();
            prev.IsEnabled = start > 0;
            next.IsEnabled = start + size < filtered.Length;
            pages.Text = $"{(filtered.Length == 0 ? 0 : start/size+1)} / {(filtered.Length+size-1)/size}";
            foreach (var bone in filtered.Skip(start).Take(size))
            {
                var dest = map.Destination(bone.Id);
                var row = Row();
                row.Children.Add(Caption(Title(bone),216));
                row.Children.Add(new Label { Text = "→" });
                string label = dest == null ? "Choose bone…" : Title(dest);
                var button = new Button { Text = label, ToolTip = label, Width = 216 };
                button.Click += (_,_) => Choose(button,bone.Id);
                row.Children.Add(button);
                string info = map.Reason(bone.Id);
                if (dest != null && !map.ParentsMatch(bone.Id)) info += " · different parent";
                if (map.Factor(bone.Id) != 1) info += $" · ×{map.Factor(bone.Id):0.###}";
                row.Children.Add(new Label { Text = info });
                StyleToolbar(row);
                rows.Children.Add(row);
            }
            status.Text = $"{map.Count} / {bones.Length} linked   ·   Skip a link to free its destination. Only local bone keys are copied.";
            apply.IsEnabled = preview.IsEnabled = map.Count > 0;
        }
        reset.Click += (_,_) => { map.AutoMap(); Refresh(); };
        scale.Click += (_,_) =>
        {
            map.ScaleTranslations = !map.ScaleTranslations;
            EditorIcons.Active(scale,map.ScaleTranslations);
            scale.Text = map.ScaleTranslations ? "Scaled ✓" : "Scale moves";
            Refresh();
        };
        search.TextChanged += (_,_) => { start = 0; Refresh(); };
        prev.Click += (_,_) => { start -= size; Refresh(); };
        next.Click += (_,_) => { start += size; Refresh(); };
        close.Click += (_,_) => Close();
        preview.Click += async (_,_) =>
        {
            if (playing) { Stop(); return; }
            try
            {
                var clip=map.Source.Clips[index];
                var sample = target.PreviewBoneClip(map,index,name);
                var originCursor = source == null ? null : new MdxMotion.Playback(map.Source);
                var targetCursor = new MdxMotion.Playback(sample);
                int run = ++generation;
                playing = true;
                preview.Text = "Stop";
                var clock = Stopwatch.StartNew();
                while (generation == run)
                {
                    long ms = clock.ElapsedMilliseconds % Math.Max(1L,clip.End-clip.Start);
                    source?._view.SampleFrame(originCursor!,index,ms);
                    _view.SampleFrame(targetCursor,sample.Clips.Count-1,ms);
                    await Task.Delay(33);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                Stop();
                status.Text = ex.Message;
            }
        };
        apply.Click += (_,_) =>
        {
            Stop();
            try
            {
                var result = target.ImportBoneClip(map.Source,index,name,map);
                Close();
                RefreshClips(result.Clip);
                _editStatus.Text = $"Imported {name} · {result.Matched} animated bones";
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            {
                status.Text = ex.Message;
            }
        };
        Refresh();
        close.Focus();
    }
}

internal sealed partial class WireView
{
    internal void SampleFrame(MdxMotion.Playback sample, int clip, long ms)
    {
        _pose = sample.Sample(clip,ms,false);
        ApplyPose();
    }

    internal void RestoreFrame()
    {
        _pose = _position < 0 || Motion == null || Motion.Clips.Count == 0 ? null :
            Playback.Sample(_sequence,_position,false,_preview);
        ApplyPose();
    }
}
