# MdlVisZF

**[Open the interactive demo](https://yd359team.github.io/MdlVisZF/)** · [Development branch](https://github.com/YD359Team/MdlVisZF/tree/DEV_0.1.0) · [Preview downloads](https://github.com/YD359Team/MdlVisZF/actions/workflows/ci.yml)

MdlVisZF is an independent Warcraft III model editor in development using C#, .NET 10 and ZeppelinForms 0.22.
The current preview inspects binary MDX files and displays textured, solid or wireframe geometry. You can move a geoset, edit its vertices, undo or redo changes, and export a separate MDX geometry copy.

**New model** opens an empty Classic document. Use **+ Add**, **Shift+A** in the viewport or right-click to insert a cube, sphere, cylinder or plane at the origin. Press **G** to move the selected mesh. Each addition has its own undo step.

Try **More → Animated cube sample → Bones → Play** to explore a generated Classic model. Select **Stand Spin** in the left **Animations** list to switch without interrupting playback. Double-click an animation row to play from the beginning. Drag the timeline to inspect a pose. Gold marks show transform keys. Use **Clips** to hide or restore the list. **Rest** clears the preview pose. Export a copy and reopen it with **Open MDX**. Animation and skeleton data are currently read-only. See the [roadmap](https://github.com/YD359Team/MdlVisZF/blob/DEV_0.1.0/docs/roadmap.md).

The grid uses model Z = 0. Cycle **Grid** to place it at the lowest original vertex or hide it.

The demo opens with two synthetic crystals. Cycle **View: Textured → Solid → Wire**. Meshes without images use flat shading. Click a crystal to see its material and texture references.
Try **Next LOD** to compare detail levels. Choose **Open MDX** to inspect a local model and **More → Reload demo** to return.
For a quick test, select the left crystal, set X to 0.25 in **Properties** and click **Move**. Try **Undo**, **Redo** and **Export MDX copy**.

For a local MDX, select a geoset and choose **Load texture…** to preview a paletted or four-channel single-scan JPEG BLP1 or DDS (RGB/BGR24, RGBA/BGRA32, DXT1/3/5 or DX10 BC1/2/3/7). The preview uses UV0 and the first valid static base texture. For Classic materials with a team-color base it prefers the second layer’s ordinary bitmap. Overrides are temporary.

On desktop, open **Game files** beside Outliner. Pick a Classic folder with War3.mpq, a Reforged installation root, or both. The editor remembers your choices locally and looks up textures in the background. **Clear** forgets a folder. [Folder setup and search order](https://github.com/YD359Team/MdlVisZF/blob/DEV_0.1.0/docs/packs.md#desktop-installation-folders)

Choosing a game folder opens **Models**. Return via **Game files → Browse game models**. Search by filename, path or unit rawcode (try `hfoo`), toggle **Units only**, and double-click a result to open it. Classic, Reforged SD and HD are listed separately. The catalog depends on locally available archive names and unit metadata. [Catalog details](https://github.com/YD359Team/MdlVisZF/blob/DEV_0.1.0/docs/packs.md#browsing-game-models)

Choose **Categories** in Models to browse archive folders by race and unit, or **List** for thumbnails. Single-click a catalog item for an independent 3D preview. The scrollable list loads thumbnails beside each model name. Reforged .tif references resolve to compiled DDS or BLP files. Check the preview footer for the MDX revision, triangle count and texture lookup results. Use **Variant** to compare matching relative paths, **Favorite** to bookmark a model and **Library**, **Favorites** or **Recent** to choose a collection. **Show all** resets the collection, search and unit filter together. Missing CASC paths trigger a cached search for the exact relative path or a unique filename in each edition.

**More → Textures ZIP…** attaches a local texture library for this session. It checks game-relative paths automatically when you open a model. **Detach** removes the pack. No installed game is required. The demo contains only synthetic artwork.

[Preparing packs from MPQ or CASC and hosting a preloaded browser build](https://github.com/YD359Team/MdlVisZF/blob/DEV_0.1.0/docs/packs.md) · [Download the optional .NET importer](https://github.com/YD359Team/MdlVisZF/actions/workflows/archives.yml)

### Edit vertices

Choose **New model → + Add → Cube → Vertices**. Click a corner, Shift-click another, or drag a box through the mesh. Use **All** (A), **Copy** (Ctrl+C), then **Paste** (Ctrl+V). The duplicate starts selected at its original position. Enter 40 for X in Properties and choose **Move**. **Object** returns to whole-mesh selection.

**Delete** removes vertices and touching triangles. **Cut** (Ctrl+X) copies before deleting. Only fully selected triangles go to the clipboard. Paste stays within the source geoset. Use **Undo** to restore boundary triangles. Keyboard shortcuts work in the viewport.

### Components and topology

**Ortho ›** cycles Front, Right, Top and the default oblique view. Numpad 1/3/7
jump to the three standard views without resetting zoom or pan.
In **Vertices**, use the digit row or buttons to switch selection type.

| Mode | Selection | Delete |
| --- | --- | --- |
| 1 Vertex | Coincident corners | Vertices and touching triangles |
| 2 Edge | Indexed edge | Adjacent triangles, keeping vertices |
| 3 Face | Triangle | Selected triangles, keeping vertices |

Shift-click toggles. A box selects through the mesh using edge midpoints or
triangle centers. Transform tools operate on the selected vertex records.

- **Shift+D** duplicates vertices or selected faces in place. Press **G** to move the copy.
- **F** builds one triangle from three distinct corners in vertex mode.
- **M** merges selected rows at their bounding center. The lowest index supplies
  UV, normal and skin attributes. This can collapse seams. Undo restores them.
- **E** extrudes selected faces by the Properties X/Y/Z vector. With all three
  zero, the default is 25% of the shortest selected edge along the area-weighted
  normal. New cap vertices stay selected. Indexed seams act as boundaries.

New walls inherit the original vertex attributes. UVs can stretch or collapse
and normals are not regenerated. Check exports in a separate viewer before use.

### Transform a geoset or selected vertices

Choose **Grab G**, **Rotate R** or **Scale S** in Properties, then drag an arrow,
ring or square. Red, green and blue correspond to X, Y and Z. Release to apply.
The pivot is the center of the selected bounds in the rest pose.

With the viewport focused, press **G**, **R** or **S** and move the mouse.
Press **X**, **Y** or **Z** to lock a model axis. Repeat to unlock. Enter or
left-click applies once. Esc, right-click or changing focus cancels the preview.
Try **G X 3 Enter**, **R Z 90 Enter** or **S Z 2 Enter**. Rotation uses degrees
and scale uses a factor. Use Backspace to correct a number.

**Experimental export** remaps the affected triangles and vertex attributes. Normals and tangents are preserved without recalculation. Bounds, skeletons, animation, collisions and other detail levels stay unchanged. Editing is limited to 64 MiB per file. Export before closing or refreshing the page.

Files stay in your browser. The web version does not load external DLLs.

The development branch contains the editor, tests and [build instructions](https://github.com/YD359Team/MdlVisZF/blob/DEV_0.1.0/docs/platforms.md).
This branch hosts the [Pages deployment workflow](https://github.com/YD359Team/MdlVisZF/actions/workflows/demo.yml).

[MIT license](LICENSE)
