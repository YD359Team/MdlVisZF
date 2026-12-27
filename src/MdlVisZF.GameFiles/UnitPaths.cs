using System.Text;

namespace MdlVisZF.GameFiles;

internal static class UnitPaths
{
    // Only read the unitUIID and file fields. Accept sparse SYLK cell coordinates.
    internal static IEnumerable<(string Id, string Path)> Read(byte[] data, bool skin)
    {
        using var reader = new StreamReader(new MemoryStream(data, false), Encoding.UTF8);
        int x = 0, y = 0, idColumn = -1, fileColumn = -1;
        string id = "", path = "";
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 4096) continue;
            if (skin)
            {
                line = line.Trim();
                if (line.StartsWith('[')) id = line.Trim('[', ']');
                else if (line.StartsWith("file=", StringComparison.OrdinalIgnoreCase) && id.Length == 4)
                    yield return (id, line[5..].Trim(' ', '"'));
                continue;
            }
            if (!line.StartsWith("C;", StringComparison.Ordinal)) continue;
            string? value = null;
            int row = y;
            foreach (string cell in line.Split(';'))
            {
                if (cell.StartsWith('X')) int.TryParse(cell.AsSpan(1), out x);
                if (cell.StartsWith('Y')) int.TryParse(cell.AsSpan(1), out row);
                if (cell.StartsWith('K')) value = cell[1..].Trim('"');
            }
            if (row != y)
            {
                if (id.Length == 4 && path.Length > 0) yield return (id, path);
                y = row;
                id = path = "";
            }
            if (value == null) continue;
            if (y == 1)
            {
                if (value.Equals("unitUIID", StringComparison.OrdinalIgnoreCase)) idColumn = x;
                if (value.Equals("file", StringComparison.OrdinalIgnoreCase)) fileColumn = x;
            }
            else
            {
                if (x == idColumn) id = value;
                if (x == fileColumn) path = value;
            }
        }
        if (!skin && id.Length == 4 && path.Length > 0) yield return (id, path);
    }
}
