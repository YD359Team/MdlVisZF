using MdlVisZF.Core;

namespace ChunkStats;

public sealed class ChunkStatsAnalyzer : IMdxAnalyzer
{
    public string Analyze(MdxIndex model)
    {
        var groups = model.Chunks.GroupBy(c => c.Tag)
            .Select(g => new { Tag = g.Key, Count = g.Count(), Bytes = g.Sum(c => (long)c.Size) })
            .OrderByDescending(g => g.Bytes).ToArray();
        string top = string.Join(Environment.NewLine, groups.Take(8)
            .Select(g => $"{g.Tag} × {g.Count} — {g.Bytes:N0} bytes"));
        return $"{groups.Length} unique tags, {groups.Count(g => g.Count > 1)} repeated.\n{top}";
    }
}
