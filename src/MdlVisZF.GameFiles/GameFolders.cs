using System.Text.Json;

namespace MdlVisZF.GameFiles;

public sealed record GameFolders(string? Classic = null, string? Reforged = null)
{
    public static string SettingsFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MdlVisZF", "folders.json");

    public static GameFolders Load(string file)
    {
        if (!File.Exists(file)) return new();
        var folders = JsonSerializer.Deserialize(File.ReadAllText(file), SettingsJson.Default.GameFolders)
            ?? throw new InvalidDataException("Invalid game folders.");
        if (new[] { folders.Classic, folders.Reforged }.Any(p => p != null && !Path.IsPathFullyQualified(p)))
            throw new InvalidDataException("Expected absolute game folders.");
        return folders;
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temporary = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, SettingsJson.Default.GameFolders));
            File.Move(temporary, file, true);
        }
        finally { File.Delete(temporary); }
    }
}
