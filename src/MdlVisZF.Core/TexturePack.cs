using System.IO.Compression;

namespace MdlVisZF.Core;

/// <summary>Session-local texture source. Never extracts files or opens paths supplied by an MDX.</summary>
public sealed class TexturePack
{
    public const int MaxBytes = 32 * 1024 * 1024;
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);

    public static string? Key(string path)
    {
        string key = path.Replace('\\', '/');
        if (key.Length is 0 or > 512 || key.Contains(':') || key.Any(char.IsControl) ||
            key.Split('/').Any(s => s is "" or "." or ".." || s.Trim() != s)) return null;
        return key.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || key.EndsWith(".tga", StringComparison.OrdinalIgnoreCase) || key.EndsWith(".blp", StringComparison.OrdinalIgnoreCase) ||
            key.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) ? key : null;
    }

    public static IEnumerable<string> Candidates(string path)
    {
        // Reforged TEXS often stores the artist's source name. Resolve the
        // compiled game texture without treating TIFF as a supported ZIP entry.
        string extension = Path.GetExtension(path);
        if (extension.Equals(".png",StringComparison.OrdinalIgnoreCase) || extension.Equals(".tga",StringComparison.OrdinalIgnoreCase))
        {
            if (Key(path) is string exact) yield return exact;
            if (extension.Equals(".png",StringComparison.OrdinalIgnoreCase)) yield break;
        }
        if (extension.Equals(".tif", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase))
            path = path[..^extension.Length] + ".dds";
        else if (path.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) path = path[..^4] + ".blp";
        else if (extension.Length == 0 && path.Length > 0 && !path.EndsWith('.')) path += ".blp";
        if (Key(path) is not string key) yield break;
        yield return key;
        yield return key[..^4] + (key.EndsWith(".blp", StringComparison.OrdinalIgnoreCase) ? ".dds" : ".blp");
    }

    private static IEnumerable<string> PackCandidates(string path)
    {
        string? first=null;
        foreach (var candidate in Candidates(path))
        {
            first??=candidate;
            yield return candidate;
        }
        if (first==null) yield break;
        foreach (string ext in new[]{".png",".tga"})
            if (!first.EndsWith(ext,StringComparison.OrdinalIgnoreCase)) yield return first[..^4]+ext;
    }

    public static TexturePack Read(Stream input)
    {
        if (!input.CanSeek || input.Length > MaxBytes)
            throw new InvalidDataException("Use a seekable ZIP up to 32 MiB.");
        var result = new TexturePack();
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, true);
        if (archive.Entries.Count > 8192) throw new InvalidDataException("Too many pack entries.");
        int remaining = MaxBytes;
        foreach (var item in archive.Entries)
        {
            if (Key(item.FullName) is not string key) continue;
            if (item.Length <= 0 || item.Length > remaining)
                throw new InvalidDataException("Empty texture or more than 32 MiB unpacked.");
            if (result._files.ContainsKey(key))
                throw new InvalidDataException($"Ambiguous texture path: {key}");
            remaining -= (int)item.Length;
            byte[] data = new byte[(int)item.Length];
            using var file = item.Open();
            file.ReadExactly(data);
            if (file.ReadByte() != -1) throw new InvalidDataException("Invalid ZIP entry length.");
            result._files.Add(key, data);
        }
        if (result._files.Count == 0) throw new InvalidDataException("No BLP, DDS, PNG or TGA files in this ZIP.");
        return result;
    }

    public (int Matched, int Requested, int Failed) Apply(ModelAssets assets, Dictionary<int, PreviewTexture> images)
    {
        int requested = 0, matched = 0, failed = 0;
        long remaining = 64 * 1024 * 1024 - images.Values.Distinct().Sum(i => (long)i.Pixels.Length);
        var cache = new Dictionary<byte[], PreviewTexture?>();
        var textures = assets.Textures;
        foreach (int id in assets.PreviewIds)
        {
            if (id < 0 || images.ContainsKey(id) || textures[id].ReplaceableId != 0) continue;
            requested++;
            bool unreadable = false;
            foreach (string path in PackCandidates(textures[id].Path))
            {
                if (!_files.TryGetValue(path, out var bytes)) continue;
                if (!cache.TryGetValue(bytes, out var image))
                {
                    try
                    {
                        using var stream = new MemoryStream(bytes, false);
                        image = PreviewTexture.Read(stream, remaining);
                        remaining -= image.Pixels.Length;
                    }
                    catch (InvalidDataException) { image = null; }
                    cache.Add(bytes, image);
                }
                if (image != null)
                {
                    images.Add(id, image);
                    matched++;
                    unreadable = false;
                    break;
                }
                unreadable = true;
            }
            if (unreadable) failed++;
        }
        return (matched, requested, failed);
    }
}
