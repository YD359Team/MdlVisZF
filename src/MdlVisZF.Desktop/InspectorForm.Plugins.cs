// Static hosts omit both startup scanning and the DLL commands.
#if !MDLVIS_NATIVEAOT && !BROWSER
using MdlVisZF.Core;
using ZeppelinForms.Drawing.Primitives;
using ZeppelinForms.Forms;
using ZeppelinForms.Forms.Controls;
using ZeppelinForms.Forms.Controls.Text;
using ZeppelinForms.Forms.Dialogs;
using ZeppelinForms.Forms.Enums;
using System.Security.Cryptography;

namespace MdlVisZF.Desktop;

internal sealed partial class InspectorForm
{
    internal List<EditorPluginHost> Plugins { get; }=[];
    internal event Action<EditorPluginHost>? PluginLoaded;
    private static string StartupFolder
    {
        get
        {
            string root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!Path.IsPathFullyQualified(root)) throw new IOException("Missing user data directory.");
            return Path.Combine(root,"MdlVisZF","Plugins");
        }
    }

    partial void SetupPlugins(Func<string,string?>? picker)
    {
        var ui = new SceneEditor.PluginUi(this,picker);
        Shown+=async (_,_)=>{
            if (Environment.GetEnvironmentVariable("MDLVIS_NO_PLUGINS")=="1") return;
            try
            {
                if (!Directory.Exists(StartupFolder)) return;
                foreach (string file in Directory.GetFiles(StartupFolder,"*.enabled"))
                {
                    try
                    {
                        var bytes=File.ReadAllBytes(file);
                        if (Convert.ToHexString(SHA256.HashData(bytes))!=Path.GetFileNameWithoutExtension(file))
                            throw new InvalidDataException("Startup DLL changed. Load it again manually.");
                        await Activate(bytes,ui);
                    }
                    catch (Exception ex) { await ui.MessageAsync($"Plugin skipped · {Path.GetFileName(file)}\n{ex.GetBaseException().Message}"); }
                }
            }
            catch (Exception ex) { await ui.MessageAsync(ex.Message); }
        };
        Closed+=(_,_)=>{
            foreach (var plugin in Plugins)
                try { plugin.Dispose(); } catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
        };
    }

    private async Task<EditorPluginHost> Activate(byte[] bytes,IPluginUi ui)
    {
        var plugin=new EditorPluginHost(bytes);
        try
        {
            if (Plugins.Any(p=>p.Name==plugin.Name)) throw new InvalidOperationException($"{plugin.Name} is already loaded.");
            await plugin.StartAsync(ui);
        }
        catch { plugin.Dispose(); throw; }
        Plugins.Add(plugin);
        PluginLoaded?.Invoke(plugin);
        return plugin;
    }

    internal async Task InstallPlugin(string path,IPluginUi ui)
    {
        if (!await MessageBox.ConfirmAsync(this,$"Run {path} with your full permissions? Only load trusted code.")) return;
        var bytes=File.ReadAllBytes(path);
        var plugin=await Activate(bytes,ui);
        if (!await MessageBox.ConfirmAsync(this,$"Load this copy of {plugin.Name} automatically on future launches? Choose No for this session only.")) return;
        Directory.CreateDirectory(StartupFolder);
        File.WriteAllBytes(Path.Combine(StartupFolder,Convert.ToHexString(SHA256.HashData(bytes))+".enabled"),bytes);
    }

    internal async Task ResetPlugins()
    {
        if (!await MessageBox.ConfirmAsync(this,"Disable all startup plugins? Loaded commands stay until restart.")) return;
        if (Directory.Exists(StartupFolder))
            foreach (string file in Directory.GetFiles(StartupFolder,"*.enabled")) File.Delete(file);
    }
}

internal sealed partial class SceneEditor
{
    internal sealed class PluginUi(InspectorForm owner,Func<string,string?>? picker) : IPluginUi
    {
        public Task MessageAsync(string message)=>MessageBox.ShowAsync(owner,message);

        public async Task<bool> ShowDialogAsync<T>(T dialog) where T:class
        {
            if (dialog is not Form form) throw new ArgumentException("Expected a ZeppelinForms Form.");
            var result=await form.ShowDialogAsync<bool>(owner);
            return result.IsAccepted && result.Value;
        }

        public async Task<string?> PromptAsync(string title,string initialValue)
        {
            var text=new TextBox { Text=initialValue,AccessibleName=title };
            var ok=new PrimaryButton { Text="OK" };
            var cancel=new Button { Text="Cancel" };
            var dialog=new Form
            {
                Title=title,Size=new Size(420,180),WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Content=new StackPanel { Padding=new(14),Spacing=10,Children={
                    text,new StackPanel { Orientation=Orientation.Horizontal,Spacing=6,Children={ok,cancel} }
                }}
            };
            ok.Click+=(_,_)=>dialog.Accept(true);
            cancel.Click+=(_,_)=>dialog.Accept(false);
            return await ShowDialogAsync(dialog) ? text.Text : null;
        }

        public async Task<bool> ExportAsync(string fileName,ReadOnlyMemory<byte> bytes)
        {
            string ext=Path.GetExtension(fileName);
            if (Path.GetFileName(fileName)!=fileName || ext.Length<2 || !ext[1..].All(char.IsAsciiLetterOrDigit))
                throw new ArgumentException("Choose a file name with a simple extension.");
            string? path=picker!=null ? picker("plugin-save:"+fileName) :
                await FileDialog.SaveFileAsync(owner,new FileDialogOptions
                {
                    Title="Export a new file",FileName=fileName,Filters=[new FileFilter(ext[1..],ext[1..])]
                });
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (!path.EndsWith(ext,StringComparison.OrdinalIgnoreCase)) path+=ext;
            string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using (var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write))
                    stream.Write(bytes.Span);
                File.Move(temporary,path);
            }
            finally { File.Delete(temporary); }
            return true;
        }
    }

    partial void AddPluginTools(List<MenuItem> options,Func<string,string?>? picker)
    {
        var analyze = new MenuItem { Text = "Analyzer DLL…" };
        analyze.Click += async (_, _) =>
        {
            if (_index is not { } model)
            {
                await MessageBox.ShowAsync(_owner, "Open an MDX file first.");
                return;
            }

            string? dll = picker != null ? picker("dll") : FileDialog.OpenFile(_owner, new FileDialogOptions
            {
                Title = "Select only a trusted DLL. It will run with your permissions.",
                Filters = [new FileFilter("C# analyzer", "dll")]
            });
            if (string.IsNullOrEmpty(dll)) return;
            string report;
            try
            {
                report = AnalyzerHost.RunTrusted(dll, model);
            }
            catch (Exception ex)
            {
                report = $"Analyzer failed: {ex.GetBaseException().Message}";
            }
            await MessageBox.ShowAsync(_owner, report);
        };
        options.Add(analyze);

        var ui=new PluginUi(_owner,picker);
        var load=new MenuItem { Text="Load plugin DLL…" };
        var reset=new MenuItem { Text="Disable startup plugins…" };
        load.Click+=async (_,_)=>{
            try
            {
                string? path=picker!=null ? picker("dll") : FileDialog.OpenFile(_owner,new FileDialogOptions
                {
                    Title="Load a trusted C# plugin",Filters=[new FileFilter("C# plugin","dll")]
                });
                if (!string.IsNullOrEmpty(path)) await _owner.InstallPlugin(path,ui);
            }
            catch (Exception ex) { await ui.MessageAsync(ex.GetBaseException().Message); }
        };
        reset.Click+=async (_,_)=>{
            try { await _owner.ResetPlugins(); }
            catch (Exception ex) { await ui.MessageAsync(ex.Message); }
        };
        options.Add(load);
        options.Add(reset);
        void Attach(EditorPluginHost plugin)
        {
            async Task Run(PluginCommand command)
            {
                try
                {
                    int? selected=_tree.SelectedNode?.Content is Entry { Kind:Kind.Mesh } entry ? entry.Id : null;
                    int? moved=await PluginScene.RunAsync(command,ui,()=>_document,selected,
                        _view.VertexMode && selected==_activeMesh ? _view.Vertices : Array.Empty<int>());
                    if (moved.HasValue) RevealMove(moved);
                }
                catch (Exception ex) { await ui.MessageAsync($"{plugin.Name} · {ex.GetBaseException().Message}"); }
            }
            foreach (var group in plugin.Commands.GroupBy(c=>c.Menu))
            {
                var items=new List<MenuItem>();
                foreach (var command in group)
                {
                    if (group.Key==null)
                    {
                        var button=new Button { Text=command.Label,ToolTip=plugin.Name };
                        button.Click+=async (_,_)=>await Run(command);
                        _actions.Children.Add(button);
                    }
                    var item=new MenuItem { Text=command.Label };
                    item.Click+=async (_,_)=>await Run(command);
                    items.Add(item);
                }
                if (group.Key==null) options.AddRange(items);
                else
                {
                    var menu=new Button { Text=group.Key+" ›",ToolTip=plugin.Name };
                    menu.Click+=(_,_)=>Popup(menu,items);
                    _actions.Children.Add(menu);
                }
            }
        }
        _owner.PluginLoaded+=Attach;
        foreach (var plugin in _owner.Plugins) Attach(plugin);
    }
}
#endif
