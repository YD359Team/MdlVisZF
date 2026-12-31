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
    private sealed record ExportChecks(BindingReport Bindings, TextureCheck[] Textures, string? AssetWarning);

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
        var assets = _assets;
        if (assets == null) return new(doc.DiagnoseBindings(),[],"Texture table unavailable");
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
        return new(doc.DiagnoseBindings(),rows,assets.Warning);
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

    private static byte[] ReportBytes(ModelDocument doc,ExportChecks checks)
    {
        var text = new StringBuilder();
        text.AppendLine("MdlVisZF · Export checks · all LODs")
            .AppendLine("Advisory only. Geosets, vertices and texture slots use zero-based indices.")
            .AppendLine().AppendLine("Bindings · one finding per vertex, first example per group")
            .AppendLine(BindingSummary(checks.Bindings));
        foreach (var f in checks.Bindings.Findings) text.AppendLine(Evidence(f));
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

    private void ShowExportChecks()
    {
        if (_document is not { } doc) return;
        _view.Pause();
        ClearSelection();
        _showProperties?.Invoke();
        var checks = CheckExport(doc);
        void Row(string caption) => _properties.Children.Add(new Label
        {
            Text=caption, ToolTip=caption, TextTrimming=TextTrimming.CharacterEllipsis,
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
                var bytes = ReportBytes(doc,checks);
                if (await SaveNamedCopy(_modelName,"-checks","txt",bytes) && _document==doc)
                    _editStatus.Text = "Export checks saved";
            }
            catch (Exception ex) { await MessageBox.ShowAsync(_owner,ex.Message); }
        }
        void Page(bool textures,int start)
        {
            _properties.ScrollTo(0,0);
            _properties.Children.Clear();
            var bindings = checks.Bindings;
            int missing = checks.Textures.Count(t=>t.Unresolved);

            Strip(Command("Save report…",Save,"Save all checks and sampled bounds as UTF-8 text"),
                Command("Refresh",ShowExportChecks), Command("Close",ClearSelection));
            var weights = Command($"Weights · {bindings.AffectedVertices}",()=>Page(false,0),"Vertices to inspect");
            var sources = Command($"Textures · {missing}",()=>Page(true,0),"Unresolved preview textures");
            Strip(weights,sources);
            EditorIcons.Active(weights,!textures);
            EditorIcons.Active(sources,textures);
            if (textures)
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
            int count = textures ? checks.Textures.Length : bindings.Findings.Count;
            if (count>size)
            {
                var previous = Command("Previous",()=>Page(textures,start-size));
                var next = Command("Next",()=>Page(textures,start+size));
                previous.IsEnabled=start>0;
                next.IsEnabled=start+size<count;
                Strip(previous,next);
                Row($"{start+1}–{Math.Min(start+size,count)} of {count}");
            }
            for (int i=start; i<Math.Min(start+size,count); i++)
            {
                if (textures)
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
        Page(checks.Bindings.Findings.Count==0 && checks.Textures.Any(t=>t.Unresolved),0);
    }
}
