using System.Numerics;
using System.Runtime.Loader;

namespace MdlVisZF.Core;

public interface IEditorPlugin
{
    string Name { get; }
    void Register(PluginCommands commands);
    Task OnStartAsync(IPluginUi ui) => Task.CompletedTask;
}

public interface IPluginUi
{
    Task MessageAsync(string message);
    Task<string?> PromptAsync(string title, string initialValue);
    Task<bool> ShowDialogAsync<T>(T dialog) where T : class;
    Task<bool> ExportAsync(string fileName, ReadOnlyMemory<byte> bytes);
}

public sealed record PluginCommand(string? Menu, string Label, Func<PluginScene,Task> Execute);

public sealed class PluginCommands
{
    private readonly List<PluginCommand> _items = [];
    public IReadOnlyList<PluginCommand> Items => _items.AsReadOnly();
    public void Button(string label, Func<PluginScene,Task> execute) => Add(null,label,execute);
    public void Menu(string menu,string label,Func<PluginScene,Task> execute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(menu);
        Add(menu,label,execute);
    }
    private void Add(string? menu,string label,Func<PluginScene,Task> execute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(execute);
        if (_items.Any(c=>c.Menu==menu && c.Label==label))
            throw new InvalidOperationException($"Duplicate plugin command {label}.");
        _items.Add(new(menu,label,execute));
    }
}

public sealed record PluginMesh(Vector3[] Positions, ushort[] Indices, Vector2[] UV);

public sealed class PluginScene
{
    private readonly ModelDocument? _document;
    private readonly Geoset[] _meshes;
    private readonly Vector3[] _offsets;
    private Action? _edit;
    private int _target;
    private bool _closed;
    public IPluginUi Ui { get; }
    public int? SelectedMesh { get; }
    public IReadOnlyList<int> SelectedVertices { get; }
    public int MeshCount => _meshes.Length;
    public bool CanEdit => _document != null;

    private PluginScene(IPluginUi ui,ModelDocument? document,int? selected,IEnumerable<int> vertices)
    {
        Ui=ui;
        _document=document;
        SelectedMesh=selected;
        SelectedVertices=Array.AsReadOnly(vertices.ToArray());
        _meshes=document?.Meshes.ToArray() ?? [];
        _offsets=_meshes.Select(m=>document!.Offset(m)).ToArray();
    }

    public PluginMesh ReadMesh(int id)
    {
        var mesh=_meshes[id];
        var positions=mesh.Positions.ToArray();
        for (int i=0;i<positions.Length;i++) positions[i]+=_offsets[id];
        return new(positions,mesh.Indices.ToArray(),mesh.UV.ToArray());
    }

    public byte[] ExportMdx() => Current().ExportGeometry();

    private ModelDocument Current()
    {
        if (_closed || _document==null) throw new InvalidOperationException("No active editable document.");
        if (_document.Meshes.Count!=MeshCount || _meshes.Where((m,i)=>
            !ReferenceEquals(_document.Meshes[i],m) || _document.Offset(m)!=_offsets[i]).Any())
            throw new InvalidOperationException("Scene changed during plugin execution.");
        return _document;
    }

    public void UpdateMesh(int id,PluginMesh data)
    {
        var doc=Current();
        if (_edit!=null) throw new InvalidOperationException("Only one edit per command is supported.");
        if ((uint)id>=MeshCount) throw new ArgumentOutOfRangeException(nameof(id));
        var copy=new PluginMesh(data.Positions.ToArray(),data.Indices.ToArray(),data.UV.ToArray());
        _target=id;
        _edit=()=>doc.ApplyPluginMesh(id,copy);
    }

    public void Translate(int id,Vector3 delta,IEnumerable<int>? vertices=null)
    {
        var doc=Current();
        if (_edit!=null) throw new InvalidOperationException("Only one edit per command is supported.");
        if ((uint)id>=MeshCount) throw new ArgumentOutOfRangeException(nameof(id));
        var rows=vertices?.ToArray();
        _target=id;
        _edit=()=>{
            if (rows==null) doc.Translate(id,delta);
            else doc.MoveVertices(id,rows,delta);
        };
    }

    public static async Task<int?> RunAsync(PluginCommand command,IPluginUi ui,Func<ModelDocument?> current,
        int? selected,IEnumerable<int> vertices)
    {
        var scene=new PluginScene(ui,current(),selected,vertices);
        try
        {
            await command.Execute(scene);
            if (scene._edit==null) return null;
            if (!ReferenceEquals(current(),scene.Current())) throw new InvalidOperationException("Document switched.");
            scene._edit();
            return scene._target;
        }
        finally { scene._closed=true; }
    }
}

public sealed class EditorPluginHost : IDisposable
{
    private readonly AssemblyLoadContext _context=new("MdlVisZF plugin",isCollectible:true);
    public string Name { get; }
    public IReadOnlyList<PluginCommand> Commands { get; }
    private readonly IEditorPlugin _plugin;
    public Task StartAsync(IPluginUi ui)=>_plugin.OnStartAsync(ui);
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Loading a third-party assembly requires an untrimmed desktop host.")]
    public EditorPluginHost(byte[] trustedAssembly)
    {
        try
        {
            using var stream=new MemoryStream(trustedAssembly,false);
            var types=_context.LoadFromStream(stream).GetExportedTypes().Where(t=>
                t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters &&
                typeof(IEditorPlugin).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes)!=null).ToArray();
            if (types.Length!=1) throw new InvalidDataException("Expected one public IEditorPlugin with a default constructor.");
            _plugin=(IEditorPlugin)Activator.CreateInstance(types[0])!;
            Name=_plugin.Name;
            ArgumentException.ThrowIfNullOrWhiteSpace(Name);
            var registry=new PluginCommands();
            _plugin.Register(registry);
            Commands=registry.Items.ToArray();
        }
        catch { _context.Unload(); throw; }
    }
    public void Dispose()
    {
        try { (_plugin as IDisposable)?.Dispose(); }
        finally { _context.Unload(); }
    }
}

public sealed partial class ModelDocument
{
    internal void ApplyPluginMesh(int id,PluginMesh data)
    {
        var mesh=Meshes[id];
        if (data.Positions.Length!=mesh.Positions.Length || data.UV.Length!=mesh.UV.Length ||
            !mesh.Indices.Span.SequenceEqual(data.Indices))
            throw new InvalidOperationException("Plugin edits must preserve triangle indices and row counts.");
        var offset=Offset(mesh);
        var positions=mesh.Positions.ToArray();
        for (int i=0;i<positions.Length;i++)
        {
            if (data.Positions[i]==positions[i]+offset) continue;
            positions[i]=data.Positions[i]-offset;
            if (!Finite(positions[i]) || !Finite(positions[i]+offset)) throw new InvalidDataException("Invalid plugin position.");
        }
        if (data.UV.Any(v=>!float.IsFinite(v.X) || !float.IsFinite(v.Y)))
            throw new InvalidDataException("Invalid plugin UV.");
        if (mesh.Positions.Span.SequenceEqual(positions) && mesh.UV.Span.SequenceEqual(data.UV)) return;
        Commit(id,mesh with { Positions=positions,UV=data.UV.ToArray() },offset);
    }
}
