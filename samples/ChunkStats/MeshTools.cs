using MdlVisZF.Core;
using System.Numerics;
using System.Globalization;
using System.Text;

namespace ChunkStats;

public sealed class MeshTools : IEditorPlugin
{
    public string Name => "Mesh tools";
    private bool _started;
    public Task OnStartAsync(IPluginUi ui)
    {
        _started=true;
        return Task.CompletedTask;
    }

    public void Register(PluginCommands commands)
    {
        commands.Button("Lift",async scene=>{
            if (scene.SelectedMesh is not int id) { await scene.Ui.MessageAsync("Select a mesh first."); return; }
            var value=await scene.Ui.PromptAsync("Move along Z in model units","10");
            if (value==null) return;
            if (!float.TryParse(value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float z)
                || !float.IsFinite(z)) throw new FormatException("Enter a finite distance.");
            scene.Translate(id,Vector3.UnitZ*z,scene.SelectedVertices.Count>0 ? scene.SelectedVertices : null);
        });
        commands.Menu("Mesh tools","Scene summary",scene=>
            scene.Ui.MessageAsync($"Started = {_started}, meshes = {scene.MeshCount}"));
        commands.Menu("Mesh tools","Export vertices CSV…",async scene=>{
            if (scene.MeshCount==0) { await scene.Ui.MessageAsync("Open an editable mesh first."); return; }
            var csv=new StringBuilder("mesh,vertex,x,y,z\n");
            for (int i=0;i<scene.MeshCount;i++)
            {
                var points=scene.ReadMesh(i).Positions;
                for (int j=0;j<points.Length;j++)
                {
                    var p=points[j];
                    csv.Append(CultureInfo.InvariantCulture,$"{i},{j},{p.X:R},{p.Y:R},{p.Z:R}\n");
                }
            }
            await scene.Ui.ExportAsync("Vertices.csv",Encoding.UTF8.GetBytes(csv.ToString()));
        });
    }
}
