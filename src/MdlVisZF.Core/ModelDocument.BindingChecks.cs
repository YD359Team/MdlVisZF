namespace MdlVisZF.Core;

public enum BindingProblem
{
    IncompleteSkin, UnsupportedGroups, InvalidGroup, Unweighted, MissingNode, Helper, WeightTotal, DuplicateInfluence
}

/// <summary>One group of indexed vertices in one geoset. Evidence describes the first row.</summary>
public sealed record BindingFinding(int Geoset, int LevelOfDetail, BindingProblem Problem,
    IReadOnlyList<int> Vertices, int Evidence);

public sealed record BindingReport(int VertexCount, int BoneCount, string? SkeletonWarning,
    IReadOnlyList<BindingFinding> Findings)
{
    public int AffectedVertices => Findings.Sum(f => f.Vertices.Count);
}

public sealed partial class ModelDocument
{
    /// <summary>
    /// Inspect live bindings across all LODs. A vertex belongs to just one group.
    /// Resolve structure and references before offering numerical weight corrections.
    /// </summary>
    public BindingReport DiagnoseBindings()
    {
        Dictionary<int,RigNode>? nodes = null;
        string? warning = null;
        try { nodes = Motion.Nodes.ToDictionary(n => n.Id); }
        catch (InvalidDataException ex) { warning = ex.Message; }

        List<BindingFinding> findings = [];
        int total = 0;
        for (int id = 0; id < Meshes.Count; id++)
        {
            var mesh = Meshes[id];
            int count = mesh.Positions.Length;
            if (count == 0) continue;
            total += count;
            Dictionary<BindingProblem,(List<int> Rows,int Evidence)> groups = [];
            void Note(int vertex, BindingProblem problem, int evidence = 0)
            {
                if (!groups.TryGetValue(problem, out var group))
                    groups[problem] = group = ([],evidence);
                group.Rows.Add(vertex);
            }

            // Never interpret a partial HD table as Classic or infer missing IDs
            // from a Classic table that exceeded the reader's supported limits.
            if (mesh.HasSkin && mesh.Skin.Length != count * 8)
            {
                findings.Add(new(id,mesh.LevelOfDetail,BindingProblem.IncompleteSkin,
                    Array.AsReadOnly(Enumerable.Range(0,count).ToArray()),mesh.Skin.Length));
                continue;
            }
            if (!mesh.HasSkin && !mesh.CompleteGroups)
            {
                findings.Add(new(id,mesh.LevelOfDetail,BindingProblem.UnsupportedGroups,
                    Array.AsReadOnly(Enumerable.Range(0,count).ToArray()),0));
                continue;
            }
            for (int vertex = 0; vertex < count; vertex++)
            {
                if (!mesh.HasSkin)
                {
                    int group = vertex < mesh.Groups.Length ? mesh.Groups[vertex] : -1;
                    if ((uint)group >= mesh.Matrices.Length)
                        Note(vertex,BindingProblem.InvalidGroup,group);
                    else
                    {
                        var ids = mesh.Matrices[group];
                        if (ids.Length == 0) Note(vertex,BindingProblem.Unweighted);
                        else if (nodes != null)
                            foreach (int node in ids)
                                if (!nodes.ContainsKey(node))
                                {
                                    Note(vertex,BindingProblem.MissingNode,node);
                                    break;
                                }
                    }
                    continue;
                }

                var row = mesh.Skin.AsSpan(vertex*8,8);
                int sum = 0, missing = -1, helper = -1, duplicate = -1;
                for (int j = 0; j < 4; j++)
                {
                    if (row[j+4] == 0) continue;
                    int node = row[j];
                    sum += row[j+4];
                    if (nodes != null)
                    {
                        if (!nodes.TryGetValue(node,out var joint)) missing = node;
                        else if (joint.Helper) helper = node;
                    }
                    for (int k = 0; k < j; k++)
                        if (row[k+4] != 0 && row[k] == node) duplicate = node;
                }
                if (sum == 0) Note(vertex,BindingProblem.Unweighted);
                else if (missing >= 0) Note(vertex,BindingProblem.MissingNode,missing);
                else if (helper >= 0) Note(vertex,BindingProblem.Helper,helper);
                else if (sum != 255) Note(vertex,BindingProblem.WeightTotal,sum);
                else if (duplicate >= 0) Note(vertex,BindingProblem.DuplicateInfluence,duplicate);
            }
            foreach (var (problem, group) in groups)
                findings.Add(new(id,mesh.LevelOfDetail,problem,group.Rows.AsReadOnly(),group.Evidence));
        }
        return new(total,nodes?.Values.Count(n => !n.Helper) ?? 0,warning,findings.AsReadOnly());
    }
}
