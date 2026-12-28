namespace MdlVisZF.GameFiles;

/// <summary>Merge equal game paths across mounts, keeping each edition as a leaf.</summary>
public sealed class ModelFolder(string name, string path)
{
    private readonly SortedDictionary<string, ModelFolder> _children = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<GameModel> _files = [];
    public string Name { get; } = name;
    public string Path { get; } = path;
    public int Count { get; private set; }
    public IEnumerable<ModelFolder> Children => _children.Values;
    public IReadOnlyList<GameModel> Files => _files;
    public override string ToString() => $"{Name}  ({Count})";

    public static ModelFolder Build(IEnumerable<GameModel> models)
    {
        var root = new ModelFolder("", "");
        foreach (var model in models)
        {
            var current = root;
            current.Count++;
            var parts = model.RelativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length - 1 && i < 32; i++)
            {
                string key = parts[i];
                if (!current._children.TryGetValue(key, out var child))
                    current._children[key] = child = new ModelFolder(key, current.Path + "/" + key);
                current = child;
                current.Count++;
            }
            current._files.Add(model);
        }
        return root;
    }
}
