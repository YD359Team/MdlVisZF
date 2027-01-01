# Desktop C# plugins

Use the standard Windows, Linux or macOS build. NativeAOT previews and
the browser do not load external DLLs.

Build the [sample](../samples/ChunkStats/MeshTools.cs) with `dotnet build samples/ChunkStats -c Release`.
In the desktop editor choose **More → Load plugin DLL…** and select
`samples/ChunkStats/bin/Release/net10.0/ChunkStats.dll` or the copy included with the editor.

Only run trusted code. A DLL runs inside the editor with the user's permissions.
The first confirmation runs the plugin immediately. The second enables startup
for this exact copy. Select No to keep it for the current session only.
A copied DLL lives in `LocalApplicationData/MdlVisZF/Plugins/<SHA256>.enabled`.
The editor checks the file against its name before loading. This detects changes
but does not authenticate the author. Never share write access to that folder.
Use **More → Disable startup plugins…** and restart to remove startup copies.
If a plugin prevents startup, set the environment variable `MDLVIS_NO_PLUGINS=1`
before launching the editor, then disable startup plugins. To replace just one,
delete its saved copy with the application closed. The browser never loads DLLs.

## Smoke test

1. Open the animated cube example and select a mesh. Load ChunkStats.
2. **Lift** prompts for a signed Z distance. Try 10, inspect the center, then undo.
   In vertex mode select two rows and repeat to move only those vertices.
3. Choose **Mesh tools → Scene summary** to check initialization. Open split view
   and use the menu on the second side to check that it sees its own mesh count.
4. **Mesh tools → Export vertices CSV…** uses current rest coordinates including
   translations. Pick a new file. Cancelling leaves the scene unchanged.
5. The same DLL still implements the standalone **More → Analyzer DLL…** command.

## API

Target net10.0. Reference the editor version of MdlVisZF.Core. Ship one assembly
with one public, non-abstract `IEditorPlugin` and a public default constructor.
The host calls `Register` then awaits `OnStartAsync` once per activation.
An optional IDisposable is disposed on closing. Commands run on the editor UI
thread. Await dialogs, keep work bounded and return to this thread before using
the scene. The host handles exceptions from awaited commands. It cannot recover
from process termination, hangs or exceptions on independent threads.

- `PluginCommands.Button(label, handler)` adds a toolbar button.
- `PluginCommands.Menu(menu, label, handler)` groups commands in a dropdown.
  Both panes share the plugin instance and each command gets its invoking scene.
- `PluginScene.SelectedMesh` is nullable. `SelectedVertices` contains local row
  numbers. Check `CanEdit` before working with a model. ReadMesh returns detached
  positions, indices and UV0. ExportMdx returns a serialized copy of current edits.
- `Translate` moves a mesh or a row subset. `UpdateMesh` submits edited positions
  and UV0 for one mesh with unchanged triangle indices and row counts.
  For example, multiply the X component of every position by 2 and submit the copy.
  Recompute normals separately if the deformation changes surface orientation.
  A command can stage one edit. The host applies it as one undo step only on
  successful return with the same document and unchanged geometry. An export in
  that command sees the pre-commit geometry. Files written by a plugin are external
  side effects and cannot be undone by editor history.
- `scene.Ui` provides MessageAsync, PromptAsync and ExportAsync. Supply a leaf file
  name with an alphanumeric extension and a byte buffer. The host prompts for a
  new path, never overwrites files and returns false on cancellation.
- For a custom modal form reference the same ZeppelinForms 0.23.0 assembly as
  the editor. Call `await scene.Ui.ShowDialogAsync(myForm)` with a ZeppelinForms
  Form. Call `Accept(true)` in the form to confirm. Closing or `Accept(false)`
  cancels. Core has no UI assembly dependency.

This API is experimental. Rebuild plugins for each release. Sidecar dependencies,
live unload, arbitrary changes to topology and browser DLLs are outside this version.
