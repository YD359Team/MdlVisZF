using MdlVisZF.Pack;

namespace MdlVisZF.GameFiles;

public static partial class GameTextures
{
    private static TextureIndex? _cached;
    public static void ClearIndex() => Interlocked.Exchange(ref _cached, null);

    private static TextureIndex IndexFor(string path, Archive archive, CancellationToken token)
    {
        var cached = Volatile.Read(ref _cached);
        if (cached?.Path == path) return cached;
        var index = new TextureIndex(path);
        foreach (string extension in new[] { ".dds", ".blp" })
            foreach (string name in archive.Entries(extension, token)) index.Add(name);
        token.ThrowIfCancellationRequested();
        Volatile.Write(ref _cached, index);
        return index;
    }

    // CASC may expose bare names, nested TVFS mounts or flattened paths. Use
    // normalized keys for lookup only. CascOpenFile receives the enumerated name.
    private sealed class TextureIndex(string path)
    {
        public string Path { get; } = path;
        private readonly Dictionary<string,string?> _paths = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,string?> _names = new(StringComparer.OrdinalIgnoreCase);

        public void Add(string name)
        {
            string key = name.Replace('\\','/').Replace(':','/').TrimStart('/');
            string edition = key.Split('/').Contains("_hd.w3mod", StringComparer.OrdinalIgnoreCase) ? "H/" : "S/";
            int mount = key.LastIndexOf(".w3mod/", StringComparison.OrdinalIgnoreCase);
            if (mount >= 0) key = key[(mount+7)..].TrimStart('/');
            Insert(_paths, edition + key);
            Insert(_names, edition + System.IO.Path.GetFileName(key));
            void Insert(Dictionary<string,string?> entries, string lookup)
            {
                if (!entries.TryAdd(lookup,name) && entries[lookup] != name) entries[lookup] = null;
            }
        }

        public string? Find(string key, bool high, bool byName, out bool ambiguous)
        {
            string prefix = high ? "H/" : "S/";
            string lookup = prefix + (byName ? System.IO.Path.GetFileName(key) : key);
            var entries = byName ? _names : _paths;
            ambiguous = entries.TryGetValue(lookup, out string? match) && match == null;
            return match;
        }
    }
}
