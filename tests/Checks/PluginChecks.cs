using System.Numerics;
using System.Text;
using MdlVisZF.Core;

internal sealed class PluginChecks : IPluginUi
{
    private string? _message;
    private string? _csv;
    public Task MessageAsync(string message) { _message=message; return Task.CompletedTask; }
    public Task<string?> PromptAsync(string title,string initialValue)=>Task.FromResult<string?>("2.5");
    public Task<bool> ShowDialogAsync<T>(T dialog) where T:class=>throw new NotSupportedException();
    public Task<bool> ExportAsync(string fileName,ReadOnlyMemory<byte> bytes)
    {
        if (fileName!="Vertices.csv") throw new Exception(fileName);
        _csv=Encoding.UTF8.GetString(bytes.Span);
        return Task.FromResult(true);
    }

    internal static async Task Run(string path)
    {
        var ui=new PluginChecks();
        using var host=new EditorPluginHost(File.ReadAllBytes(path));
        await host.StartAsync(ui);
        var doc=new ModelDocument(new MemoryStream(StarterModel.Cube()));
        Task<int?> Execute(PluginCommand command)=>PluginScene.RunAsync(command,ui,()=>doc,0,[]);
        await Execute(host.Commands.Single(c=>c.Label=="Scene summary"));
        if (ui._message!="Started = True, meshes = 1") throw new Exception(ui._message);
        var before=doc.Position(0);
        if (await Execute(host.Commands.Single(c=>c.Menu==null))!=0 || doc.Position(0)!=before+Vector3.UnitZ*2.5f)
            throw new Exception("Plugin move failed.");
        await Execute(host.Commands.Single(c=>c.Label.StartsWith("Export vertices")));
        if (ui._csv?.Split('\n').Length!=26 || !ui._csv.Contains("-13.5")) throw new Exception("Plugin export failed.");
        if (doc.Undo()!=0 || doc.Position(0)!=before || doc.CanUndo) throw new Exception("Plugin undo failed.");
        try
        {
            await Execute(new(null,"Fail",scene=>{
                scene.ReadMesh(0).Positions[0]=default;
                scene.Translate(0,Vector3.UnitZ);
                throw new FormatException();
            }));
            throw new Exception("Expected plugin failure.");
        }
        catch (FormatException) { }
        if (doc.CanUndo || doc.Position(0)!=before) throw new Exception("Failed command changed the scene.");
        var original=doc.ExportGeometry();
        await Execute(new(null,"Deform",scene=>{
            var data=scene.ReadMesh(0);
            data.Positions[0]+=Vector3.UnitX;
            data.UV[0]=new(.2f,.6f);
            scene.UpdateMesh(0,data);
            data.Positions[0]=default;
            return Task.CompletedTask;
        }));
        var result=new ModelDocument(new MemoryStream(doc.ExportGeometry())).Meshes[0];
        if (result.Positions.Span[0].X!=17 || result.UV.Span[0]!=new Vector2(.2f,.6f))
            throw new Exception("Plugin deformation was lost.");
        doc.Undo();
        if (!doc.ExportGeometry().SequenceEqual(original)) throw new Exception("Plugin deformation undo failed.");
        Console.WriteLine("Plugin startup, menu, edit, export, undo and rollback passed.");
    }
}
