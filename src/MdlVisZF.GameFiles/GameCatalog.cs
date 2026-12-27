using MdlVisZF.Core;
using MdlVisZF.Pack;

namespace MdlVisZF.GameFiles;

public enum ModelEdition { Classic, SD, HD }

public sealed class GameModel
{
    internal GameModel(string archive, string name, bool casc, string codes)
    {
        ArchivePath = archive;
        EntryName = name;
        Path = name.Replace('\\', '/').Replace(':', '/');
        Edition = !casc ? ModelEdition.Classic :
            Path.Split('/').Contains("_hd.w3mod", StringComparer.OrdinalIgnoreCase) ? ModelEdition.HD : ModelEdition.SD;
        Source = casc ? $"Reforged {Edition}" : System.IO.Path.GetFileName(archive);
        Codes = codes;
        IsUnit = codes.Length != 0 || Path.StartsWith("Units/", StringComparison.OrdinalIgnoreCase) ||
            Path.Contains("/Units/", StringComparison.OrdinalIgnoreCase);
    }

    internal string ArchivePath { get; }
    internal string EntryName { get; }
    public string Path { get; }
    public string Source { get; }
    public string Codes { get; }
    public ModelEdition Edition { get; }
    public bool IsUnit { get; }
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    public override string ToString() => $"{Edition}   {Name}" + (Codes.Length == 0 ? "" : $"   ·   {Codes}");

    public byte[] Read()
    {
        bool casc = Edition != ModelEdition.Classic;
        using var reader = new Archive(casc, GameTextures.Library(casc), ArchivePath, wideCasc: true);
        byte[] bytes = reader.ReadExact(EntryName, 128 * 1024 * 1024)
            ?? throw new IOException("Entry unavailable locally. Refresh the catalog.");
        using var stream = new MemoryStream(bytes, false);
        MdxIndex.Read(stream); // Validate before replacing an existing document.
        return bytes;
    }
}

public sealed record GameCatalog(GameModel[] Models, string[] Warnings)
{
    public GameModel[] Search(string text, bool unitsOnly)
    {
        string[] words = text.Replace('\\', '/').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Models.Where(m => (!unitsOnly || m.IsUnit) && words.All(word =>
            m.Path.Contains(word, StringComparison.OrdinalIgnoreCase) ||
            m.Codes.Contains(word, StringComparison.OrdinalIgnoreCase) ||
            m.Source.Contains(word, StringComparison.OrdinalIgnoreCase) ||
            m.Edition.ToString().Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    public static GameCatalog Scan(GameFolders folders, CancellationToken token = default)
    {
        var models = new List<GameModel>();
        var warnings = new List<string>();
        var codes = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        static string Relative(string path)
        {
            var key = path.Replace('\\', '/').Replace(':', '/');
            int mount = key.LastIndexOf(".w3mod/", StringComparison.OrdinalIgnoreCase);
            return mount < 0 ? key : key[(mount + 7)..];
        }

        void Index(string path, bool casc)
        {
            token.ThrowIfCancellationRequested();
            using var reader = new Archive(casc, GameTextures.Library(casc), path, wideCasc: true);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in reader.Models(token)) names.Add(name);

            foreach (bool hd in casc ? new[] { false, true } : new[] { false })
            foreach (bool skin in new[] { false, true })
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    byte[]? table = reader.Read(skin ? "Units/UnitSkin.txt" : "Units/UnitUI.slk", hd);
                    if (table == null) continue;
                    foreach (var (id, raw) in UnitPaths.Read(table, skin))
                    {
                        token.ThrowIfCancellationRequested();
                        string key = raw.Replace('\\', '/').Trim();
                        if (key.Length is < 2 or > 240 || key.Any(char.IsControl) || key.Contains(':') ||
                            key.Split('/').Any(s => s is "" or "." or "..")) continue;
                        if (key.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase) ||
                            key.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase)) key = key[..^4];
                        key += ".mdx";
                        if (!codes.TryGetValue(key, out var ids)) codes[key] = ids = new(StringComparer.Ordinal);
                        ids.Add(id);
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException)
                {
                    warnings.Add(ex.Message);
                }
            }

            // A Classic archive may omit names from its internal listfile.
            if (!casc)
                foreach (string key in codes.Keys)
                {
                    token.ThrowIfCancellationRequested();
                    string name = key.Replace('/', '\\');
                    if (!names.Contains(name) && reader.Contains(name)) names.Add(name);
                }
            foreach (string name in names)
            {
                token.ThrowIfCancellationRequested();
                models.Add(new(path, name, casc, codes.TryGetValue(Relative(name), out var ids)
                    ? string.Join(" ", ids) : ""));
            }
        }

        void TryIndex(string root, string? file)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
                if (file == null) Index(root, true);
                else Index(file, false);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                string message = $"{file ?? "CASC"}: {ex.Message}";
                if (!warnings.Contains(message)) warnings.Add(message);
            }
        }

        if (folders.Classic is string classic)
        {
            try
            {
                foreach (string file in GameTextures.ClassicArchives(classic)) TryIndex(classic, file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add(ex.Message);
            }
        }
        codes.Clear();
        if (folders.Reforged is string reforged) TryIndex(reforged, null);
        return new(models.OrderByDescending(m => m.IsUnit).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Edition).ToArray(), warnings.ToArray());
    }
}
