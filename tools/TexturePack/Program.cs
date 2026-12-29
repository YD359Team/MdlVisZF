using System.IO.Compression;
using MdlVisZF.Core;
using MdlVisZF.Pack;

if (args.Length < 5 || args[0] is not ("mpq" or "casc" or "casc-hd"))
{
    Console.Error.WriteLine("Usage: MdlVisZF.Pack mpq|casc|casc-hd trusted-library archive-or-storage output.zip input.mdx [...]");
    return 2;
}
try
{
    var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (string path in args.Skip(4))
    {
        using var model = File.OpenRead(path);
        var assets = ModelAssets.Read(model, MdxIndex.Read(model));
        if (assets.Warning != null) Console.Error.WriteLine(assets.Warning);
        foreach (var entry in assets.Textures)
            if (entry.ReplaceableId == 0 && TexturePack.Candidates(entry.Path).FirstOrDefault() is string key) paths.Add(key);
    }
    if (paths.Count is 0 or > 8192) throw new InvalidDataException("Expected 1 to 8192 texture paths.");
    using var archive = new Archive(args[0] != "mpq", args[1], args[2]);
    bool[] tiers = args[0] == "casc-hd" ? [true, false] : [false];
    var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    using var output = new MemoryStream();
    int remaining = TexturePack.MaxBytes, missing = 0;
    using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
    {
        foreach (string path in paths)
        {
            bool found = false;
            foreach (var (hd, key) in tiers.SelectMany(hd => TexturePack.Candidates(path).Select(key => (hd, key))))
            {
                if (written.Contains(key)) { found = true; break; }
                var bytes = archive.Read(key, hd);
                if (bytes == null) continue;
                if (bytes.Length > remaining) throw new InvalidDataException("Split this batch into smaller packs.");
                remaining -= bytes.Length;
                using var entry = zip.CreateEntry(key, CompressionLevel.Fastest).Open();
                entry.Write(bytes);
                written.Add(key);
                found = true;
                break;
            }
            if (!found) { Console.Error.WriteLine($"Missing: {path}"); missing++; }
        }
    }
    if (written.Count == 0 || output.Length > TexturePack.MaxBytes)
        throw new InvalidDataException("No matches or ZIP exceeds 32 MiB.");
    using var destination = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write);
    output.WriteTo(destination);
    Console.WriteLine($"Packed {written.Count} textures, missing {missing}.");
    return missing == 0 ? 0 : 3;
}
catch (Exception e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
