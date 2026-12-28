using MdlVisZF.Core;
using MdlVisZF.Pack;

namespace MdlVisZF.GameFiles;

public sealed record GameImage(PreviewTexture Image, string Source, string Path);
public sealed record GameResult(Dictionary<int, GameImage> Images, int Requested, List<string> Warnings);

public static partial class GameTextures
{
    internal static IEnumerable<string> ClassicArchives(string root)
    {
        string[] priority = ["War3Patch.mpq", "War3xLocal.mpq", "War3x.mpq", "War3.mpq"];
        return Directory.EnumerateFiles(root)
            .Where(path => path.EndsWith(".mpq", StringComparison.OrdinalIgnoreCase))
            .Where(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
            .OrderBy(path => Array.FindIndex(priority, name =>
                name.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)) is >= 0 and var rank
                ? rank : priority.Length)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase);
    }

    // Resolve one component at a time. Never concatenate an MDX path to a filesystem root.
    internal static string? Child(string root, string name, bool directory)
    {
        if (name is "" or "." or ".." || name.EndsWith('.') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        string? found = null;
        foreach (var item in Directory.EnumerateFileSystemEntries(root))
        {
            if (!string.Equals(Path.GetFileName(item), name, StringComparison.OrdinalIgnoreCase)) continue;
            if (found != null) return null;
            var attr = File.GetAttributes(item);
            if ((attr & FileAttributes.ReparsePoint) != 0 || attr.HasFlag(FileAttributes.Directory) != directory)
                return null;
            found = item;
        }
        return found;
    }

    private static string? Loose(string root, string key)
    {
        var parts = key.Split('/');
        if (parts.Length > 32) return null;
        for (int i = 0; i < parts.Length; i++)
        {
            var next = Child(root, parts[i], i < parts.Length - 1);
            if (next == null) return null;
            root = next;
        }
        return root;
    }

    internal static string Library(bool casc)
    {
        string name = OperatingSystem.IsWindows() ? (casc ? "CascLib.dll" : "StormLib.dll") :
            (casc ? "libcasc" : "libstorm") + (OperatingSystem.IsMacOS() ? ".dylib" : ".so");
        return OperatingSystem.IsMacOS() && Environment.ProcessPath is string exe && exe.Contains(".app/Contents/MacOS/")
            ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe)!, "..", "Frameworks", name))
            : Path.Combine(AppContext.BaseDirectory, name);
    }

    public static GameResult Resolve(GameFolders folders, ModelAssets assets, bool hd,
        IReadOnlyDictionary<int, PreviewTexture> existing, CancellationToken token = default, bool preferReforged = false)
    {
        var entries = assets.Textures;
        var pending = assets.Uses.Select(u => assets.PreviewTextureId((uint)u.Material)).Distinct()
            .Where(id => id >= 0 && !existing.ContainsKey(id) && entries[id].ReplaceableId == 0).ToHashSet();
        var result = new GameResult([], pending.Count, []);
        long remaining = 64L * 1024 * 1024 - existing.Values.Distinct().Sum(i => (long)i.Pixels.Length);

        var ambiguousNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failures = new Dictionary<int, string>();
        void Warn(string message)
        {
            if (result.Warnings.Count < 8 && !result.Warnings.Contains(message)) result.Warnings.Add(message);
        }

        void Search(string label, Func<string, Stream?> open, Func<string,string?>? locate = null)
        {
            var cache = new Dictionary<string, PreviewTexture?>(StringComparer.OrdinalIgnoreCase);
            foreach (int id in pending.ToArray())
            {
                token.ThrowIfCancellationRequested();

                foreach (var candidate in TexturePack.Candidates(entries[id].Path))
                {
                    string? key = locate == null ? candidate : locate(candidate);
                    if (key == null) continue;
                    if (!cache.TryGetValue(key, out var image))
                    {
                        if (remaining < 4)
                        {
                            failures.TryAdd(id, "Texture memory limit reached.");
                            continue;
                        }
                        try
                        {
                            using var stream = open(key);
                            if (stream != null)
                            {
                                image = PreviewTexture.Read(stream, remaining, remaining / pending.Count);
                                remaining -= image.Pixels.Length;
                            }
                        }
                        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
                        {
                            failures.TryAdd(id, $"{label} / {Path.GetFileName(key)} · {e.Message}");
                        }
                        cache[key] = image;
                    }
                    if (image == null) continue;
                    result.Images.Add(id, new(image, label, key));
                    pending.Remove(id);
                    break;
                }
            }
        }

        void ReadArchive(bool casc, string path, string label)
        {
            if (pending.Count == 0) return;
            token.ThrowIfCancellationRequested();
            try
            {
                using var archive = new Archive(casc, Library(casc), path, wideCasc: true);
                Stream? Read(string key, bool high) => archive.Read(key, high) is byte[] bytes
                    ? new MemoryStream(bytes, false) : null;
                if (casc && hd) Search("CASC HD", key => Read(key, true));
                Search(label, key => Read(key, false));
                if (casc && !hd && pending.Count > 0)
                    Search("CASC HD fallback", key => Read(key, true));
                if (casc && pending.Count > 0)
                {
                    var index = IndexFor(path, archive, token);
                    Stream? Exact(string name) => archive.ReadExact(name, 33554432) is byte[] data
                        ? new MemoryStream(data, false) : null;
                    foreach (bool byName in new[] { false, true })
                    foreach (bool high in new[] { hd, !hd })
                    {
                        if (pending.Count == 0) return;
                        Search(high ? "CASC HD index" : "CASC SD index", Exact, key =>
                        {
                            string? match = index.Find(key, high, byName, out bool ambiguous);
                            if (ambiguous && byName) ambiguousNames.Add(key);
                            return match;
                        });
                    }
                }
            }
            catch (Exception e) when (e is IOException or DllNotFoundException or EntryPointNotFoundException
                or BadImageFormatException or UnauthorizedAccessException)
            {
                Warn($"{label}: {e.Message}");
            }
        }

        void Visit(string? root, bool casc)
        {
            if (root == null || pending.Count == 0) return;
            string label = casc ? "Reforged" : "Classic";
            if (!Directory.Exists(root)) { Warn($"{label} folder unavailable."); return; }
            Search(label + " files", key => Loose(root, key) is string path ? File.OpenRead(path) : null);
            if (pending.Count == 0) return;
            try
            {
                if (casc)
                {
                    // Use the same storage probe as GameCatalog. CascLib can resolve
                    // a selected subdirectory even if metadata lives above it.
                    ReadArchive(true, root, "CASC");
                }
                else
                {
                    bool found = false;
                    foreach (var path in ClassicArchives(root))
                    {
                        found = true;
                        ReadArchive(false, path, Path.GetFileName(path));
                    }
                    if (!found) Warn("No Classic MPQ detected.");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Warn($"{label}: {e.Message}");
            }
        }

        if (hd || preferReforged) Visit(folders.Reforged, true);
        Visit(folders.Classic, false);
        if (!hd && !preferReforged) Visit(folders.Reforged, true);
        foreach (int id in pending.Take(8))
        {
            if (failures.TryGetValue(id, out var error)) Warn($"T{id} · {error}");
            else if (TexturePack.Candidates(entries[id].Path).Any(ambiguousNames.Contains))
                Warn($"T{id} · Multiple CASC matches · {entries[id].Path}");
            else
            {
                string tried = string.Join(", ", TexturePack.Candidates(entries[id].Path).Select(k => Path.GetExtension(k)));
                Warn(tried.Length == 0 ? $"T{id} · Unsupported path · {entries[id].Path}" :
                    $"T{id} · Not found ({tried}) · {entries[id].Path}");
            }
        }
        return result;
    }
}
