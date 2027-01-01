using System.Text.Json;

namespace MdlVisZF.GameFiles;

public enum ShelfFilter { All, Favorites, Recent }

public sealed class ModelShelf
{
    public bool Categories { get; set; }
    public HashSet<string> Favorites { get; init; } = [];
    public List<string> Recent { get; init; } = [];

    public void Opened(GameModel model)
    {
        Recent.Remove(model.Key);
        Recent.Insert(0, model.Key);
        if (Recent.Count > 32) Recent.RemoveRange(32, Recent.Count - 32);
    }

    public GameModel[] Filter(GameModel[] matches, ShelfFilter scope) => scope switch
    {
        ShelfFilter.Favorites => matches.Where(m => Favorites.Contains(m.Key)).ToArray(),
        ShelfFilter.Recent => matches.Where(m => Recent.Contains(m.Key)).OrderBy(m => Recent.IndexOf(m.Key)).ToArray(),
        _ => matches
    };

    public static ModelShelf Load(string path)
    {
        if (!File.Exists(path)) return new();
        var data = JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJson.Default.ModelShelf);
        return data is { Favorites: not null, Recent.Count: <= 32 } ? data : new();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, SettingsJson.Default.ModelShelf));
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }
}
