using System.Text;
using MdlVisZF.Core;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;

namespace MdlVisZF.Desktop;

internal sealed partial class SceneEditor
{
    private readonly HashSet<int> _overrides = [];
    private sealed record TextureCheck(int Id, string Source, string Path, bool Unresolved);
    private sealed record ExportChecks(BindingReport Bindings, TextureCheck[] Textures, string? AssetWarning,
        IReadOnlyList<KeyOrderFinding> Timing);
    private enum CheckPage { Weights, Textures, Keys }
    private readonly Label _timingSummary = new() { TextTrimming=TextTrimming.CharacterEllipsis };

    private string ImageSource(int id)
    {
        if (_paintDirty.Contains(id)) return "Painted · save separately";
        if (_overrides.Contains(id)) return "Preview override";
        if (_fixedImages.ContainsKey(id)) return "Local preview";
        if (_gameSource.TryGetValue(id,out var source)) return Clean(source);
        return _pack != null ? "Texture ZIP" : "Local preview";
    }

    private ExportChecks CheckExport(ModelDocument doc)
    {
        var bindings = doc.DiagnoseBindings();
        var timing = bindings.SkeletonWarning == null ? doc.Motion.DiagnoseKeyOrder() : [];
        var assets = _assets;
        if (assets == null) return new(bindings,[],"Texture table unavailable",timing);
        var preview = assets.PreviewIds.ToHashSet();
        var rows = assets.Textures.Select((entry,id) =>
        {
            bool loaded = _images.ContainsKey(id);
            bool replaceable = entry.ReplaceableId != 0;
            bool unresolved = !loaded && !replaceable && preview.Contains(id);
            string source = loaded ? ImageSource(id) : replaceable ? "Replaceable" :
                unresolved ? "Unresolved" : "Not previewed";
            string path = Clean(entry.Path);
            if (replaceable) path = $"#{entry.ReplaceableId} {entry.Name} {path}".TrimEnd();
            else if (string.IsNullOrWhiteSpace(path)) path = "(empty path)";
            return new TextureCheck(id,source,path,unresolved);
        }).OrderByDescending(t => t.Unresolved).ToArray();
        return new(bindings,rows,assets.Warning,timing);
    }

    private static (string Title,string Detail,string Action) Explain(BindingFinding f) => f.Problem switch
    {
        BindingProblem.Unweighted => ("No weights","No active influences","Bind vertices to a bone"),
        BindingProblem.MissingNode => ("Missing node",$"Unknown node #{f.Evidence}","Check the skeleton before rebinding"),
        BindingProblem.Helper => ("Helper weight",$"SKIN targets helper #{f.Evidence}","HD weight tools require a bone"),
        BindingProblem.WeightTotal => ("Weight total",$"Sum {f.Evidence} of 255","Use Normalize on the selection"),
        BindingProblem.DuplicateInfluence => ("Repeated bone",$"Repeated bone #{f.Evidence}","Use Normalize to merge slots"),
        BindingProblem.InvalidGroup => ("Matrix group",f.Evidence<0 ? "Missing group index" : $"Unknown group {f.Evidence}",f.Evidence<0 ? "Check Classic matrix groups" : "Bind vertices at 100%"),
        BindingProblem.IncompleteSkin => ("Partial SKIN",$"{f.Evidence} values for {f.Vertices.Count} vertices","Inspect the source SKIN table"),
        BindingProblem.UnsupportedGroups => ("Group table","Incomplete or unsupported Classic groups","Inspect the source matrix table"),
        _ => throw new ArgumentOutOfRangeException(nameof(f))
    };

    private static string Evidence(BindingFinding f)
    {
        var (title,detail,action) = Explain(f);
        string level = f.LevelOfDetail<0 ? "Shared" : $"LOD {f.LevelOfDetail}";
        return $"G{f.Geoset} · {level} · {title} · {f.Vertices.Count} vertices · V{f.Vertices[0]} · {detail} · {action}";
    }

    private static string BindingSummary(BindingReport report) => report.SkeletonWarning != null
        ? "Node references unchecked · " + Clean(report.SkeletonWarning)
        : report.BoneCount == 0 ? "No bones · static meshes can be unrigged"
        : $"{report.BoneCount} bones · {report.AffectedVertices} / {report.VertexCount} vertices flagged";

    private static string TimingEvidence(KeyOrderFinding issue)
    {
        string scope = issue.Global >= 0 ? $"global #{issue.Global}" : "local";
        string order = issue.Unordered ? "out of order" : "sorted";
        string repeat = issue.FirstRepeat == null ? "" :
            $" · repeated timestamps {issue.RepeatedTimes} · first at {issue.FirstRepeat} ms · conflicts {issue.Conflicts}";
        return $"Node #{issue.Node} · {issue.Channel} · {scope} · {order}{repeat}";
    }

    private static byte[] ReportBytes(ModelDocument doc,ExportChecks checks)
    {
        var text = new StringBuilder();
        text.AppendLine("MdlVisZF · Export checks · all LODs")
            .AppendLine("Advisory only. Geosets, vertices and texture slots use zero-based indices.")
            .AppendLine().AppendLine("Bindings · one finding per vertex, first example per group")
            .AppendLine(BindingSummary(checks.Bindings));
        foreach (var f in checks.Bindings.Findings) text.AppendLine(Evidence(f));
        text.AppendLine().AppendLine("Animation keys · BONE and HELP");
        if (checks.Bindings.SkeletonWarning != null) text.AppendLine("Key order unchecked");
        else
        {
            text.AppendLine($"{checks.Timing.Count(t=>t.Unordered)} out-of-order tracks · {checks.Timing.Sum(t=>t.RepeatedTimes)} repeated times · {checks.Timing.Sum(t=>t.Conflicts)} conflicting");
            if (checks.Timing.Count != 0)
                text.AppendLine("Preview and sampled bounds use time order. At an exact tie the last source key wins.");
            var names = doc.Motion.Nodes.ToDictionary(n=>n.Id,n=>Clean(n.Name));
            foreach (var issue in checks.Timing)
                text.AppendLine($"{TimingEvidence(issue)} · {names[issue.Node]}");
        }
        text.AppendLine().AppendLine("Textures · recorded MDX paths and local preview sources")
            .AppendLine("Save painted and replacement images separately. MDX export keeps its texture references.");
        if (checks.AssetWarning != null) text.AppendLine(Clean(checks.AssetWarning));
        foreach (var t in checks.Textures) text.AppendLine($"T{t.Id} · {t.Source} · {t.Path}");
        text.AppendLine().AppendLine("Sampled bounds · excludes effects and bind matrices");
        try
        {
            var b = doc.DiagnoseBounds();
            text.AppendLine($"{b.ClipsChecked}/{b.ClipsTotal} clips · {b.Samples} samples · {b.Candidates} bounds to expand")
                .AppendLine(doc.ExpandOnExport ? "Expand on export enabled" : "Preserve stored bounds");
            if (b.Findings.Count == 32) text.AppendLine("Showing the first 32 observations.");
            foreach (var note in b.Findings) text.AppendLine(note);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or OverflowException)
        { text.AppendLine("Bounds unavailable · " + Clean(ex.Message)); }
        text.AppendLine($"Collision shapes · {doc.Collisions.Count}");
        foreach (var warning in new[]{doc.CollisionWarning,doc.ParticleWarning,doc.RibbonWarning})
            if (warning != null) text.AppendLine(Clean(warning));
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private void SelectBinding(BindingFinding finding)
    {
        _view.SetVertexMode(true);
        RevealMove(finding.Geoset);
        _view.Vertices.UnionWith(finding.Vertices);
        _view.RefreshVertices();
        UpdateEditBar();
        _editStatus.Text = Explain(finding).Action;
        _view.Focus();
        _owner.UpdateLayout();
        if (finding.Problem is BindingProblem.WeightTotal or BindingProblem.DuplicateInfluence)
            _normalizeSkin?.BringIntoView(3);
        else if (_bindBone.IsVisible) _bindBone.BringIntoView(3);
    }

    private void RevealTexture(int id)
    {
        if (_textureRoot == null || (uint)id >= _textureRoot.Children.Count) return;
        var node = _textureRoot.Children[id];
        node.ExpandAncestors();
        _tree.SelectedNode = node;
        _editStatus.Text = $"T{id} · Preview images are saved separately";
    }

    private void ShowExportChecks() => ShowExportChecks(null);

    private void ShowExportChecks(CheckPage? preferred)
    {
        if (_document is not { } doc) return;
        _view.Pause();
        ClearSelection();
        _showProperties?.Invoke();
        var checks = CheckExport(doc);
        void Row(string caption,string? tip=null) => _properties.Children.Add(new Label
        {
            Text=caption, ToolTip=tip ?? caption, TextTrimming=TextTrimming.CharacterEllipsis,
            HorizontalAlignment=HorizontalAlignment.Stretch,
            HorizontalContentAlign=HorizontalContentAlignment.Left
        });
        Button Command(string text,Action click,string? tip=null)
        {
            var button = new Button { Text=text, ToolTip=tip ?? text };
            button.Click += (_,_) => { if (_document==doc) click(); };
            return button;
        }
        void Result(string text,Action click,string evidence)
        {
            var button = Command(text,click,evidence);
            button.HorizontalAlignment=HorizontalAlignment.Stretch;
            button.HorizontalContentAlign=HorizontalContentAlignment.Left;
            _properties.Children.Add(button);
        }
        void Strip(params Button[] buttons)
        {
            var line = ToolGroup();
            foreach (var button in buttons) line.Children.Add(button);
            StyleToolbar(line);
            _properties.Children.Add(line);
        }
        async void Save()
        {
            try
            {
                var bytes = ReportBytes(doc,CheckExport(doc));
                if (await SaveNamedCopy(_modelName,"-checks","txt",bytes) && _document==doc)
                    _editStatus.Text = "Export checks saved";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
        }
        void SortKeys()
        {
            try
            {
                doc.SortAnimationKeys();
                _view.UpdateKeys(doc.Motion,_view.FrameMs);
                UpdateEditBar();
                ShowExportChecks(CheckPage.Keys);
                _editStatus.Text = "Sorted animation keys · all equal-time keys kept";
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
            { _editStatus.Text = ex.Message; }
        }
        void Page(CheckPage page,int start)
        {
            _properties.ScrollTo(0,0);
            _properties.Children.Clear();
            bool textures = page == CheckPage.Textures;
            bool keys = page == CheckPage.Keys;
            var bindings = checks.Bindings;
            int missing = checks.Textures.Count(t=>t.Unresolved);

            Strip(Command("Save report…",Save,"Save all checks and sampled bounds as UTF-8 text"),
                Command("Refresh",()=>ShowExportChecks(page)), Command("Close",ClearSelection));
            var weights = Command($"Weights · {bindings.AffectedVertices}",()=>Page(CheckPage.Weights,0),"Vertices to inspect");
            var sources = Command($"Textures · {missing}",()=>Page(CheckPage.Textures,0),"Unresolved preview textures");
            var timing = Command($"Keys · {checks.Timing.Count}",()=>Page(CheckPage.Keys,0),"Tracks with unordered or repeated keys");
            timing.IsEnabled = bindings.SkeletonWarning == null;
            Strip(weights,sources,timing);
            EditorIcons.Active(weights,page == CheckPage.Weights);
            EditorIcons.Active(sources,textures);
            EditorIcons.Active(timing,keys);
            if (keys)
            {
                int unordered = checks.Timing.Count(t => t.Unordered);
                _timingSummary.Text = _timingSummary.ToolTip = $"{unordered} out of order · {checks.Timing.Sum(t=>t.Conflicts)} conflicting times";
                _properties.Children.Add(_timingSummary);
                if (unordered > 0)
                {
                    Row("Preview uses time order");
                    Strip(Command("Sort keys",SortKeys,"Sort all bone and helper tracks in one undo step. Keep all equal-time keys."));
                }
                if (checks.Timing.Any(t => t.RepeatedTimes > 0)) Row("At equal times, preview uses the last key");
                if (checks.Timing.Count == 0) Row("No timing issues found in BONE or HELP");
            }
            else if (textures)
            {
                Row($"{missing} unresolved · {checks.Textures.Length} slots");
                if (checks.AssetWarning != null) Row(Clean(checks.AssetWarning));
                Row("Select a slot to inspect its path");
            }
            else
            {
                Row(BindingSummary(bindings));
                if (bindings.Findings.Count!=0) Row("All LODs · click to select vertices");
            }
            const int size = 8;
            int count = keys ? checks.Timing.Count : textures ? checks.Textures.Length : bindings.Findings.Count;
            if (count>size)
            {
                var previous = Command("Previous",()=>Page(page,start-size));
                var next = Command("Next",()=>Page(page,start+size));
                previous.IsEnabled=start>0;
                next.IsEnabled=start+size<count;
                Strip(previous,next);
                Row($"{start+1}–{Math.Min(start+size,count)} of {count}");
            }
            for (int i=start; i<Math.Min(start+size,count); i++)
            {
                if (keys)
                {
                    var issue = checks.Timing[i];
                    string action = issue.Channel switch { "KGTR" => "Move", "KGRT" => "Rotate", _ => "Scale" };
                    string reason = issue.Conflicts > 0 ? "Conflict" : issue.Unordered ? "Out of order" : "Repeated";
                    string title = $"#{issue.Node} · {action} · {reason}";
                    string evidence = TimingEvidence(issue);
                    var clips = doc.Motion.Clips;
                    int clip = -1;
                    if (issue.Global < 0 && issue.FirstRepeat is int time)
                        for (int j=0; j<clips.Count; j++)
                            if (time >= clips[j].Start && time <= clips[j].End) { clip=j; break; }
                    if (clip >= 0)
                    {
                        long ms = issue.FirstRepeat!.Value - (long)clips[clip].Start;
                        Result(title,()=>{ _view.SelectClip(clip); _view.JumpTo(ms); },
                            $"Jump to {Clean(clips[clip].Name)} +{ms} ms · {evidence}");
                    }
                    else Row(title,evidence);
                    if (issue.FirstRepeat is int at)
                    {
                        string scope = issue.Global >= 0 ? $"Global #{issue.Global}" : "Local";
                        Row($"{scope} · {at} ms · conflicts {issue.Conflicts}",evidence);
                    }
                }
                else if (textures)
                {
                    var t=checks.Textures[i];
                    Result($"T{t.Id} · {t.Source}",()=>RevealTexture(t.Id),t.Path);
                    Row(t.Path);
                }
                else
                {
                    var f=bindings.Findings[i];
                    string title=Explain(f).Title;
                    Result($"G{f.Geoset} · {title} · {f.Vertices.Count}",()=>SelectBinding(f),Evidence(f));
                }
            }
        }
        Page(preferred ?? (checks.Bindings.Findings.Count != 0 ? CheckPage.Weights :
            checks.Timing.Count != 0 ? CheckPage.Keys :
            checks.Textures.Any(t=>t.Unresolved) ? CheckPage.Textures : CheckPage.Weights),0);
    }
}
