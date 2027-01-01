<p align="center"><img src="assets/MdlVisZF.webp" alt="MdlVisZF" width="160" height="160"></p>

# MdlVisZF

An independent Warcraft III model editor in development, written in C# on .NET 10.
The editor shares one ZeppelinForms 0.23.0 UI across Windows, Linux, macOS and WebAssembly.

## [Try MdlVisZF in your browser](https://yd359team.github.io/MdlVisZF/)

The demo opens a synthetic crystal model.
Click a crystal to inspect its material, try **Next LOD**, or choose **Open MDX** for a local file.
**More → Reload demo** brings back the example. Browser files stay local and the browser host does not load DLLs.

### In development · 0.4.0

Zoom around the pointer and pan in the UV editor. **UV coverage** shows the part
of the texture used by selected faces. On the animation timeline, use Ctrl and
the arrow keys to jump between bone and effect keys.

[Preview builds](docs/platforms.md) include separate NativeAOT binaries for Windows,
Linux and macOS. Choose the standard desktop build for external C# plugins.
Browser Release builds use WebAssembly AOT.

Open **More → Export checks** in the active scene to find unweighted vertices,
inspect broken bone references and see where preview textures came from.
Select a finding to jump to the affected vertices, including hidden LODs.
Older files with unordered bone keys can now play. **Keys** lists the affected
tracks and lets you jump to repeated times within clips. **Sort keys** keeps
every key and can be undone in one step.
**Save report…** writes a UTF-8 text file with weights, key timing, texture paths,
sampled bounds and collision information. See the [walkthrough](docs/interaction.md#export-checks).

The public demo and stable downloads are on 0.3.0.

### What’s new in 0.3.0

Grow or shrink a selection with **]** or **[**. Use **Shift+L** for an edge loop
and **Shift+R** for a ring. Press **G** twice to slide an edge path.
**Y** cuts a seam in Edge mode or splits a patch
in Face mode. [UV layout](#assign-materials-and-edit-uvs) can find overlapping
or collapsed faces before painting. In Weight Paint, **Shift+drag** smooths
HD weights. In **Pose → Graph**, Shift+click to select multiple keys and
drag them vertically. **Offset** adds a value and **Set value** replaces it.
Rotate uses local XYZ degrees, with quaternion interpolation during playback.
Use intermediate keys less than 180° apart for a full turn. Edits across X, Y
and Z stay in the preview until **Apply keys**, with one undo for the entire edit.

**Transform pivot** next to Position controls rotation and scale. Use the
selection center, mesh center or model origin. Pin a vertex or edge center,
then select the moving part to rotate around the hinge. **Set coordinates…**
accepts a point in model units.

Use the **camera** in either viewport or the desktop asset preview to save
a [transparent PNG or lossless WebP](#model-screenshots).

In [Effects](#effects-and-paint), add a particle tail or trigger a burst at the
moment a weapon connects. **FX keys** puts the selected channel above the
timeline. Weapon trails also follow animated width, opacity, color and atlas tiles.

## [Download 0.3.0](https://github.com/YD359Team/MdlVisZF/releases/tag/v0.3.0)

For development snapshots see [Windows and Linux CI](https://github.com/YD359Team/MdlVisZF/actions/workflows/ci.yml), [macOS preview](https://github.com/YD359Team/MdlVisZF/actions/workflows/mac-preview.yml) or [Browser preview](https://github.com/YD359Team/MdlVisZF/actions/workflows/browser.yml).
Each build includes GeometryDemo.mdx. See [Build and run](docs/platforms.md) for dependencies and limitations.

| Host | Launch |
| --- | --- |
| Windows x64 | Extract the ZIP and start MdlVisZF.Desktop.exe |
| Linux x64 | Extract the tar.gz and run `./MdlVisZF.Linux` |
| macOS 15+ (Intel and Apple Silicon, experimental) | Unpack the separately published universal ZIP and open MdlVisZF.app |
| Browser (WebAssembly) | Serve the extracted files over HTTP and open index.html |

See [0.3.0 changes](docs/releases/0.3.0.md) and the [interaction guide](docs/interaction.md).

## Start a model

**New model** opens an empty Classic MDX 800 document with a root, default
material and no meshes or sequences. Use **+ Add**, **Shift+A** in the viewport
or the viewport context menu. Each cube, UV sphere, cylinder or plane becomes
a new geoset. The first shape starts at the origin. Later shapes appear just
outside the visible LOD along +X, centered on its Y and Z range. Their width
is one third of the largest model span, capped at 32 units. Press **G** to move it. Undo removes the addition.
In an existing model the new geoset uses the active material (otherwise M0),
shared LOD and a basic binding to node 0. Verify the binding before use in game.

## Try the animated example

Choose **More → Animated cube sample** on any platform. The editor generates a Classic MDX 800 with
a UV-mapped mesh, two bones and two example clips. Toggle **Bones**, press
**Play**, then select **Stand Spin** under **Outliner → Animations** to switch
without interrupting playback. Double-click a row in **Animations** to play it from the start. **Clips** collapses or restores
the list. Drag the timeline below the viewport to pause and inspect a pose.
Gold ticks mark local transform keys. **Rest** returns to the original pose. **+40 ms** steps forward.
Export a copy immediately or select the cube and move the geoset first.
Playback never bakes the current pose into the exported mesh.

See the [development roadmap](docs/roadmap.md) for editing plans and limitations.

## Inspect an MDX file

On desktop open **Game files** beside Outliner to choose Classic and/or Reforged folders. The editor remembers both, reads local MPQ/CASC resources in the background and still works without either game. Choosing a folder opens **Models**. Filter by name, path or unit rawcode (e.g. `hfoo`), then press Enter or double-click a row. Classic, Reforged SD and HD entries open directly from local archives. [Search order and setup](docs/packs.md#desktop-installation-folders).

Use **Categories** for archive folders or **List** for thumbnails.
Single-click a catalog result to orbit and play it in the amber **Preview · read only** tab.
**Open in scene** opens the model for editing. **Back to scene** returns to your document.
**Variant** switches between matching game-relative paths. **Favorite** saves
a bookmark. Choose **Library**, **Favorites** or **Recent** directly. **Show all** in Models clears the search, unit filter and collection together. Search also
matches available unit names and inferred categories such as Heroes or Doodads.

Choose **Open MDX** and select a binary model. The inspector shows the raw format version,
the number of top-level chunks and their payload offsets and sizes in **Chunks**. Use Previous and Next
to move through sets of ten. Opening a file never writes to disk.

### 3D preview

Try **Open MDX → GeometryDemo.mdx** from the preview ZIP. Click **Select** to cycle through Orbit, Pan and Select. Drag with the primary
button in Orbit or Pan mode. Use + and − for centered zoom. Alternatively drag with the middle mouse
button to orbit and hold Shift while starting a drag to pan. Scroll to zoom toward the pointer. **Fit view** resets the camera.
**Next LOD** changes detail while preserving the camera and shared model bounds. Unassigned geosets remain visible. You can
also pass an MDX path as the first command-line argument.

The synthetic demo contains two octahedra at LOD 0 and a tetrahedron at LOD 1.
It contains synthetic materials and no skeleton or image files.

### Exchange meshes with Blender

Use **More → Import FBX → Static meshes…** to create an editable model from a binary FBX 7.x file (64 MiB maximum).
For Blender, use the default -Z forward / Y up axes. One Blender unit maps to one editor unit with standard metric settings.
Apply complex transforms and triangulate concave polygons first. Import handles XYZ transforms, parent transforms, triangle fans,
split normals and the first UV set. Split large objects before export (65,536 vertices per mesh including UV and normal seams).

**More → Export FBX → Static meshes…** writes binary FBX 7.4 with one object per nonempty geoset in rest pose, including all LODs.
Keep the original MDX for material layers, collision shapes and effects.

### Embedded textures in FBX

In **More → Export FBX**, turn on **Embed diffuse PNG** and reopen the menu to choose a mode.
All three export modes can include the loaded base image at preview resolution, including paint edits.
The option starts off. Check which images you can redistribute before sharing an FBX.
UV0 is used. Layer blending, shader settings, normal maps and team-color semantics stay in the MDX.

In Blender, use one material per mesh, connect an image directly to Base Color, choose **Path Mode → Copy**
and enable **Embed Textures**. Import reads embedded PNG, TGA, BLP1 or DDS images linked to DiffuseColor or Diffuse.
External paths are ignored. Unsupported images and multi-material meshes use the placeholder.
The limits are 256 decoded maps and 64 MiB total decoded image data.
To keep images after reopening the MDX, export each imported texture as BLP into the **Textures** folder
beside your model. T1 uses `Textures\Texture-T1.blp` and so on. MDX stores references only.

### FBX skeleton exchange

Choose **More → Export FBX → Skeleton and weights…** to send the rest meshes, UV0, normals,
bone hierarchy and skin weights to Blender. Classic matrix groups use equal weights.
Reforged SKIN uses normalized influences including wide bone IDs. Helpers become bones.
The exporter builds a neutral bind pose from MDX pivots. Custom BPOS orientations,
animation clips, effects and materials remain in the MDX.
For incomplete bindings use the static export or repair the affected vertices first.

For the return trip, export the armature and its skinned meshes from Blender using binary FBX,
-Z forward and Y up. Use **More → Import FBX → Skeleton and weights…**.
This creates an editable MDX 1100 model with rest pivots, parent links, UV0 and SKIN.
Save as a new MDX and keep the original FBX. Unmapped meshes use a placeholder. Animation, bone roll
and custom bind orientations are excluded. You can create new clips on the imported skeleton.

Use 1–256 uniquely named bones (79 UTF-8 bytes per name), one skin per mesh and
1–4 influences per used vertex. In Blender, use **Weights → Limit Total** and
**Normalize All** before export. The importer splits UV and normal seams, copies
weights to each split vertex and quantizes each set to a total of 255.
For a mix of skinned and static objects, export them separately.

To reproduce the Blender deformation check from the repository root, set
`MDLVIS_RIG_FIXTURE` to a new absolute .fbx path for one run of
`dotnet run --project tests/Checks -c Release`. Then use
`blender -b --factory-startup --python-exit-code 1 --python tools/check-fbx-rig.py -- /path/to/Rig.fbx`.
The script checks the two rest pivots and compares every vertex after rotating the child bone.

### FBX animation exchange

To add one action to an open rig, use **More → Import FBX → Clip onto current rig…**.
Pick an action in the FBX dropdown, check bone matches, preview it and choose **Import clip**.
An existing clip with the same name is kept and the new name gets a numeric suffix.
Undo removes the imported clip. This mode skips meshes, skin weights and embedded images.
Armature-only exports without a bind pose use the default local transforms as the rest frame.
Check the preview if your exporter uses a posed frame as its default.

Use **More → Import FBX → Rig and clips…** with an armature and its skinned meshes.
In Blender enable Bake Animation and All Actions, with sampling step 1 and Simplify 0.
Each FBX stack becomes a separate editable MDX sequence. The importer reads one baked layer per
stack, linear samples of XYZ local translation, rotation and scale, and converts times to milliseconds.
It preserves movement of the root, offsets relative to the bind pose and weights on UV seams.
Use the separate rest-pose command for a file without animation.

To animate an existing character, import the FBX in A, open the destination MDX in B and choose
a source clip. In B open **Retarget…**, review bone mappings, preview and use **Import clip**.
Undo removes the transfer. Keep the original file for materials, custom bind frames and effects.

**More → Export FBX → Rig and clips…** writes all sequences as actions with baked samples at
30 fps plus local key times. Check the actions in Blender's Action Editor. The two directions
exchange sampled poses. Curve handles, constraints, IK controls and independent global clocks
are outside this workflow. Use a single compatible XYZ rig, with no pre/post rotations or shear.
Animation-only files without mesh bindings are unsupported.

To reproduce the two-action test, set `MDLVIS_ACTION_FIXTURE` to an unused absolute .fbx path
for one run of `dotnet run --project tests/Checks -c Release`. Then run
`blender -b --factory-startup --python-exit-code 1 --python tools/check-fbx-actions.py -- /path/to/Actions.fbx`.

### Inspect the model

Hover over a toolbar icon to see its action and shortcut. The names in this
guide are also available to screen readers. Mint marks the active transform
tool. Editing, rigging and camera controls share a row and wrap in narrow
panes. Animation commands retain their text labels.

Solid and textured views outline the visible portion of the selected object
in amber. Enter vertex mode or choose Wire to inspect triangle edges. The
grid changes spacing with zoom and tilt. Red and green mark the world axes.

The docked workspace has a **3D View**, an **Outliner**, **Properties**
and a **Chunks** tab. Drag a splitter to resize a panel or move a tab to rearrange it.

- Right-click a mesh to select it and open its object or vertex commands. Right-click empty space or press Shift+A to add a primitive.
- Left-click inside a projected triangle to pick the nearest visible geoset, including back faces.
  The matching row appears in the Outliner and the selected mesh turns gold.
- Choose G2 in the demo tree to switch to LOD 1. Choose G0 to return to LOD 0.
  Navigation preserves the camera. Changing LOD manually clears a geoset selection.
- Expand **Materials** and choose M1 to isolate its users on the current level.
  Click empty space or **Show all** to clear the selection and filter.

### Edit vertices

Select a mesh and choose **Vertices**. **More → Animated cube sample** selects its only mesh on entry.
Use **Select**. Click a corner, Shift-click to toggle it, or drag a box
through the mesh. Shift-drag adds to the selection. Coincident seam vertices
are selected together. **All** (A) selects the mesh, Esc clears the selection.
The counter shows MDX vertex records, including UV and normal splits.

- Use X/Y/Z and **Move** for the selected vertices. **Object** returns to whole-mesh edits.
- **Copy** (Ctrl+C) stores the selected vertices and fully selected triangles within the current geoset.
- **Paste** (Ctrl+V) inserts at the copied coordinates. Use **Move** to separate the selected copy.
- **Delete** removes vertices and every touching triangle. **Cut** (Ctrl+X) copies then deletes.
  Pasting a partial cut cannot recreate triangles crossing the selection boundary. Use Undo for that.
- Shortcuts apply in the viewport. Ctrl+Z undoes and Ctrl+Y redoes. History is memory bounded.

### Two scenes and the compass

**Split** opens scene B with an empty model. Drag the divider to resize.
Open or create a model on either side. Each side has its own camera, selection,
timeline, history and export. **Single** hides B and pauses it. Press **Split**
again to restore it. Export both documents separately before quitting.

1. Select a geoset in A. Use **Copy mesh** or press Ctrl+C in the viewport.
   In vertex or face mode the selection determines what gets copied.
2. Select a target geoset in B to use its material, or leave the selection empty
   to use M0. **Paste mesh** or Ctrl+V in B creates a separate shared-LOD
   geoset at the original model coordinates. Use G to move it. Undo in B leaves A intact.
3. The same workflow works from B to A. In the same document, the vertex
   clipboard still supports pasting back into its original geoset.

This is a geometry transfer. It carries rest positions including edits, complete
selected triangles, normals and UV0. Missing UVs default to zero and missing
normals to +Z. Rigid geometry follows a same-name bone when that name is unique in both
skeletons. Otherwise the new geoset defaults to node 0. Check the paste status
and use **Bind bone** to choose a different target. Source
materials, textures, rig, weights, animations, extra UV layers and tangents
are excluded. Check target bindings and bounds before using an export in game.

For an equipped item, **Copy mesh** in A, select a bone in B and use **Paste at bone**.
This aligns the bounding box center to the pivot and binds all vertices to the bone.
Use G and R for grip alignment, then play an attack. **More → Paste mesh with material**
without a bone selection keeps the original coordinates. Both commands create a new
material, remap texture IDs and carry available preview images. Undo removes the entire insertion.
Use compatible static UV0 layers (same MDX version or both 1100+).
Animated layers and texture transforms require ordinary geometry paste.
Save custom image files separately at their referenced paths.

Click X, Y, Z or their negative ends on the upper-right compass to look from
that side. Each camera keeps its own pan and zoom. **Fit view** resets framing.

### Components and topology

Free orbit starts above the grid in perspective. Toggle projection using
the icon beside the view name or Numpad 5. **Persp ›** or **Ortho ›**
cycles Front, Right, Top and the default oblique view. Axis views snap to
orthographic. Orbit again to restore the preferred free projection. Numpad 1/3/7
jump to the three standard views without resetting zoom or pan.
In **Vertices**, use the digit row or buttons to switch selection type.
Choose **Mirror ›** in Properties to reflect G/R/S edits across X, Y or Z
at the model origin. Select one side. Only exact existing counterparts
within the active mesh follow, including duplicate UV seams. Explicitly
selected vertices always follow the direct transform.

| Mode | Selection | Delete |
| --- | --- | --- |
| 1 Vertex | Coincident corners | Vertices and touching triangles |
| 2 Edge | Indexed edge | Adjacent triangles, keeping vertices |
| 3 Face | Triangle | Selected triangles, keeping vertices |

Shift-click toggles. A box selects through the mesh using edge midpoints or
triangle centers. Transform tools operate on the selected vertex records.

- **Grow selection** (` ] `) and **Shrink selection** (` [ `) move one step per press.
  Ctrl + Numpad +/− also works. Vertices share an edge, edges meet at a vertex,
  and faces share a consistently wound edge. Open space outside a border does
  not count as a neighbor.
- **Edge loop** (Shift+L) follows the boundary or crosses regular four-quad vertices.
  **Edge ring** (Shift+R) walks across opposite sides. Select one edge first.
  MDX only stores triangles. The editor infers a quad when two triangles
  agree on a clear longest side and form a convex, gently folded pair.
  Ambiguous paths stop. Inspect the orange selection before editing.
- **Edge slide** (**G** twice in edge mode) moves one edge or a continuous
  path along neighboring sides of inferred quads. Move the pointer horizontally
  or type a percentage such as 25. Negative values choose the other side when
  available. At a border, slide inward with a positive value. Stay below 100%
  to preserve the faces. Enter or left click confirms and Esc cancels.
  UVs, weights and normals stay attached to their original vertex records.
  Check the preview at seams since coincident unselected rows stay in place.
- **Cut seam** (**Y** in edge mode) separates a path by copying shared vertex
  records, retaining all original coordinates, weights and UV channels.
  Select a diagonal on a plane or a closed loop on a shell. Both sides stay
  selected. Choose Face mode and **L** to work on one disconnected patch.
  Undo rejoins the seam in one step.
- **Select linked** or **L** expands the current selection in vertex, edge or face mode.
  It follows shared MDX vertex indices. A coincident corner can seed several parts in
  vertex mode. Pick a triangle in face mode to stay on one side of a seam.
- **Split faces** or **Y** separates selected triangles from the rest of the geoset.
  Only shared rows are duplicated. The faces stay selected, so press **G** to move
  the patch. Positions, existing UVs and weights are unchanged until you edit them.
- **Shift+D** duplicates vertices or selected faces in place. Press **G** to move the copy.
- **F** builds one triangle from three distinct corners in vertex mode.
- **M** merges selected rows at their bounding center. The lowest index supplies
  UV, normal and skin attributes. This can collapse seams. Undo restores them.
- **Weld** or **W** joins selected rows within the distance beside the button.
  Zero matches exact positions. UV sets, normals, tangents, groups and skin weights must match.
  The nearest retained row wins, with ties resolved by the lowest index.
- **Inset** adds a border to a flat convex polygon. Select its triangles together, choose
  a percentage or press **I** to repeat the last amount (initially 20%). The inner faces
  remain selected for **E**. The percentage scales toward the vertex centroid, so the
  border width can vary. Interior vertices, holes and disconnected regions are unsupported.
- **Individual** extrudes each triangle along its own normal. The signed distance beside
  the button applies to all selected triangles. Zero uses 25% of each shortest edge.
- **E** extrudes selected faces by the Properties X/Y/Z vector. With all three
  zero, the default is 25% of the shortest selected edge along the area-weighted
  normal. New cap vertices stay selected. Indexed seams act as boundaries.

New walls inherit the original vertex attributes. UVs can stretch or collapse
and normals are not regenerated. Check exports in a separate viewer before use.

### Delete geometry and inspect bones

Select a geoset in the viewport or Outliner. In object mode **Delete** removes
the entire geoset, including its geoset animation records. Surviving geoset
and animation indices in BONE and GEOA are updated. Materials and joints remain
available for reuse. Undo restores the original geometry. In component mode
Delete applies only to selected vertices, edges or faces.

In **More → Animated cube sample**, enable **Bones** and click a joint in the
3D view or choose a node under **Skeleton**. Blue through orange marks show
increasing direct influence on visible vertices. Properties counts all LODs.
Select the mesh in object mode and choose **Bind bone → Root**. Play Stand Spin
to compare, then undo. This replaces all vertex weights of one geoset with a
100% binding to an existing bone. It does not move the rest pose or create
new animation tracks. Helpers remain read-only.

### Edit the skeleton

Choose **+ Bone** to place a joint at the selection center or at the origin
with no selection. Selecting a joint first creates a child at its pivot.
Set its name, parent and pivot XYZ in **Properties**, then click **Apply bone**.
The editor rejects cycles. Reparenting retains local animation keys, so check
the new motion in world space. Adding joints to models with nonempty BPOS
is disabled until bind matrices can be extended safely.
For advanced edits, **Bind matrix…** in bone Properties loads an existing
BPOS entry by explicit zero-based table index. Coefficients are displayed
in file order. Apply writes an undoable export override. The viewport does
not interpret these matrices. Invalid or repeated tables remain read-only.

In bone Properties, **Chain** places successive children in the view plane
through the last joint. Orbit between clicks to change depth. **Set pivot**
moves a single rest pivot. Esc or right-click finishes the tool. Each click
is undoable. Adding joints to models with BPOS remains disabled.

Select a mesh and use **Weight Paint** in Properties to choose a bone.
**X-ray** paints through the selected mesh. **Visible** compares against
the scene depth buffer in Solid or Textured mode. SKIN meshes also offer
**Soft** falloff based on the closest approach of the brush during a stroke.
Wheel changes radius. Mint marks pending changes, blue to orange shows
existing influence. In component mode, enable **Selection mask** beside **X-ray**
to paint only the selected vertex records. This also protects coincident corners on
other UV islands. With the mask on, an empty selection disables painting.
Returning to object mode turns the mask off. Release to commit one stroke or press Esc to cancel.
Object mode assigns 100%. Choose a percentage in Vertices for blending.

For HD meshes, hold **Shift** when starting a stroke or toggle **Smooth**
for several strokes. The amber ring means smoothing is active. The chosen bone
controls the color display. Smoothing blends all influences using each vertex
and its direct neighbors from the start of the stroke. It respects visibility,
falloff and the selection mask. Neighbors outside the mask can contribute
without being edited. Separate indices on opposite sides of a seam stay separate.

**Normalize** fixes weight totals on the selected vertices or the whole mesh
in Object mode. Both tools keep up to four influences per vertex with a total
of 255. Bind any unweighted vertices and fix missing bones first. One undo
restores the original weights for the entire operation.

In **Vertices**, select points, choose a percentage and use **Bind vertices**
to pick the target bone. Classic supports 100% and a 50/50 split with one
other bone. On SKIN meshes the menu offers 0–100% in 25% steps. Remaining
influences share the balance proportionally, up to four bones per vertex.
Zero removes an influence only when another remains. Undo restores the previous
weights.

**Bind nearest** assigns each vertex fully to the nearest bone pivot in
rest coordinates. Vertex mode restricts the operation to selected rows.
This is a starting point for painting. Inspect the result during playback.
The faceted skeleton overlay highlights the active bone in mint.

### Create and transfer animation clips

Open **Clip…** above the viewport or select an animation in the Outliner.
For a first animation on a new model, enter a name and a duration in
milliseconds and choose **New clip**. Toggle Loop or Once. Apply changes the
selected clip. Duplicate uses the displayed settings, copying local bone and
helper keys and scaling their times to the new duration. Delete clip removes
its local keys. Undo restores the whole operation.

For visual retargeting, select a clip in scene A and click **Retarget…**
in B. Review the links, use **Skip** to release an occupied bone, then
choose a new destination. **Preview** plays both rigs together. **Import clip**
adds a uniquely named clip in B with one undo step. Swap A and B to reverse
the direction. **Scale moves** adjusts local translation keys and tangents
by the ratio of matched parent distances. Root motion stays at original scale.
The tool assumes compatible local axes and does not solve IK or bind poses.

In Split View, use **Copy clip** in A and **Clip… → Paste clip** in B. This
creates a new animation from matching local bone tracks. To transfer a single
frame, enter **Pose** on a bone, pause and use **Copy pose**. Choose a clip
and time in either pane and use **Paste pose**. This keys all three local
channels on each matching bone in one undo step. Commit a preview before
copying. The two clipboards are independent.

Matching uses names unique in each skeleton, ignoring case. Unmatched and
ambiguous names are skipped. Check playback on the destination rig because
different pivots, parents or proportions can change the result. Transfer
excludes helpers, effects, material animation and global tracks. Incompatible
target tracks, timing collisions and overlaps are rejected. A conservative
signature check blocks structural timing edits when non-skeletal animation
may be present. Renaming and looping remain separate from timing edits.

### Animate a bone

Open **More → Animated cube sample**, select **Root** in Skeleton and click
**Pose** in Properties. Pause on Stand. Enter 800 in the time field and
click **Go**. Set Move Z to 16, click **Set key**, then play Stand. Undo
restores the original bounce. Return to **Edit bone** for rest pivot edits.

Choose Move, Rotate or Scale. Rotation takes a local axis XYZ and an angle
in degrees. The arrows visit keys on this bone and channel. Use the timeline
or **Go** to sample another time. **Set key** (I with viewport focus) writes
the fields at the playhead. To retime an existing key, enter a destination
in clip-relative milliseconds and click **Move key** without clicking Go.
**Delete key** affects only the current channel. Changing frame or channel
discards uncommitted fields. Export a copy to save.

In **Pose**, drag a colored axis or use G, R, S with optional X, Y, Z and
a numeric value. Move and Rotate use the parent's axes. Scale follows the
bone. Release a handle or press Enter to preview. **Auto Key** starts off.
Use **Set key** or I to keep the preview. Esc cancels an active drag or
clears the pending preview. Switching bones, channels or time clears it too.
With Auto Key on, confirming a viewport transform writes one key immediately.
Numeric fields in Properties still require Set key.

The three rows beneath the time ruler show keys for the selected bone.
Click a diamond to visit its channel and time, or drag it to retime it.
Use the numeric Move key field for millisecond precision. Occupied destinations
are protected. Shift-click diamonds to toggle a group across the three rows of one bone.
Drag a box from empty space to select a range across rows. Shift adds to the selection.
With the rows focused, **A** selects all editable keys on this bone in the current clip.
Drag a selected key to move the group or hold **Ctrl** when starting the drag to copy it.
Delete removes the selected keys.
One Undo restores the group. No partial move is made if a destination is
occupied or outside the clip.

Existing step and linear tracks retain interpolation. New tracks are linear.
Global sequences, splines, overlapping clips and ambiguous tracks are protected
from edits. The editor does not recalculate animation bounds.

### Transform a geoset or selected vertices

Choose **Move G**, **Rotate R** or **Scale S** above the 3D view, then drag an arrow,
ring or square. Red, green and blue correspond to X, Y and Z. Release to apply.
The pivot is the center of the selected bounds in the rest pose.

With the viewport focused, press **G**, **R** or **S** and move the mouse.
Press **X**, **Y** or **Z** to lock a model axis. Repeat to unlock. Enter or
left-click applies once. Esc, right-click or changing focus cancels the preview.
Try **G X 3 Enter**, **R Z 90 Enter** or **S Z 2 Enter**. Rotation uses degrees
and scale uses a factor. Use Backspace to correct a number.

### Move a geoset and export a copy

**Position** displays the center of the rest geometry bounds in model units.
It follows the selected vertices in edit mode. For example, G0 and G1 of
GeometryDemo have X centers of −1.3 and +1.3. Enter 0.25 in X and click **Move**
to place the center at X = 0.25. Click **Position** to switch to **Delta** for a
relative movement instead. Dots and decimal commas work. One move is one undo step.
**Undo** and **Redo** follow the affected mesh across detail levels. The camera
keeps the original framing, so large translations can move geometry off screen.

**Export MDX copy** creates a new file on desktop or a download in the browser.
Export before closing the window or refreshing the page. Reopening a file starts a
new history. Files larger than 64 MiB remain viewable without editing.

**Experimental geometry export** patches moved positions. Vertex count changes also
remap triangle indices, normals, tangents, bone bindings and UV sets. The editor
rejects topology changes on unrecognized attribute layouts. Normals and tangents
are preserved without recomputation. Use **More → Model diagnostics** for sampled bounds, opt-in expansion during export and separate collision box or sphere edits. Geometry edits alone leave bounds, collision and animation tracks unchanged.
This can cause culling or animation mismatches in game. The exported bytes are
reparsed before writing. Only synthetic files have been tested.

### Model screenshots

Choose the camera icon in **3D View** or **Preview**. Pick **PNG** or
**WebP** and one of two frames.

- **Trimmed** removes transparent margins, leaving up to two pixels around the model.
- **Full view** keeps the viewport aspect and framing for comparison or compositing.

The image uses the current pose, visible meshes, LOD, camera, team color and
visible particle and ribbon effects. Guides, selection, floor shadow and UI stay
out of the file. Solid mode keeps solid shading. Wire mode captures textured
surfaces. Use **Fit view** first if part of the model is outside the frame.

The software renderer caps the longer edge at 2,048 pixels and uses four samples
per pixel up to 1,048,576 output pixels. The browser downloads the image locally.
Desktop asks for a new file. Saving a screenshot leaves the document and undo
history untouched.

### Effects and paint

Use **More → Add particle emitter** to attach sparks to the selected bone.
Select an existing PRE2 under **Effects** to edit base parameters. **Play FX**
isolates the base emitter. Play a clip to see textured PRE2 particles and animated
parameters. Creation needs a texture slot and an empty or absent BPOS table.

To time a flash to a hit, choose **Both** for a sprite with a tail and switch
**Stream** to **Burst**. Set **Tail (s)** and a whole **Burst count**, then
choose **Apply FX**. Select the attack clip, open **FX keys** and choose
**Burst count**. Scrub or type a clip-relative time in milliseconds and click
**Go**. Enter a count and use **Set FX key**. Step between purple markers
with **‹** and **›**. **Delete key** removes the key under the playhead.
**Base fields** returns to the static settings.

The same panel edits visibility (0–1), speed, variation, latitude, gravity,
length and width. A new visibility or burst channel uses steps. Other new
channels use linear interpolation. Existing local step and linear channels
keep their interpolation. Global and spline channels are preview-only.
Unrecognized or ambiguous channel data disables key editing.

In a clip, a burst uses the parameters at its rate key. Without a rate track,
the preview fires once at clip start. With a rate track, a clip without rate
keys stays quiet. Preview resets at clip boundaries and limits live particles to
256 per emitter and 2,048 per view. The MDX retains the authored counts.

Choose **Style…** for birth, middle and end colors, alpha (0–255) and size.
Middle time is a fraction of lifetime. Try **Embers**, **Frost** or **Smoke**, then adjust
the colors with the pickers. **Original** resets the draft. **Apply style** records one
undo step and keeps the atlas intervals and animated tracks. Speed and emission fields
have their own **Apply FX** command.

For a weapon trail, select a moving bone in **Skeleton**, then choose **More → Add ribbon to bone**.
Open **Effects → RIBB** to change the material ID, upper and lower heights, tint, alpha,
lifetime, gravity, emission rate and atlas grid or tile. **Apply ribbon** commits one undo step.
Creation requires a material and no populated BPOS table. Play or scrub a clip with motion
across the ribbon width. A stationary pivot or movement parallel to the width can produce no visible area.
The editor approximates trails from parent transforms and the diffuse map in the software renderer.
Animated visibility, upper and lower height, opacity, color and texture slot
are sampled along the trail. The inspector changes the base values. Emitter
node transforms are preserved without playback. Sampling is bounded and resets at clip start.
Verify timing, orientation, color and blend behavior in game.

Open **UV → Paint** on a textured mesh for a dedicated painting window.
Choose a swatch, click the color chip for the spectrum or type a HEX value.
Right-click the texture to sample RGB, or use **Eyedropper**. Alpha stays locked.
Zoom with the wheel, pan with middle drag and use **Fit** to recenter.
**Undo paint** and **Redo paint** affect only the active texture. Use Ctrl+Z and Ctrl+Y
or Ctrl+Shift+Z outside a text field. Each scene keeps up to 64 brush strokes
within 32 MiB of RGB changes, including redo. Export **PNG**, **TGA** or **BLP** separately for each
texture before switching models. Output uses the decoded preview dimensions,
which may be smaller than the original. MDX export does not embed these pixels.

### Assign materials and edit UVs

Select a geoset and open **M0 ›** in **Properties** (the number is its current
material). Pick another existing material by ID and preview texture name.
This changes the whole geoset at its own LOD. Other users of the old material
keep their assignment. A material without a preview may render solid.

Open **M0 › → Material layers…** for a static UV0 copy. Use **Add layer** to duplicate the current
layer above it with Blend mode. Choose a bitmap path, team color or glow, set opacity and filter,
and toggle wrapping or shading flags. **Apply to mesh** creates a material for the selected geoset.
Undo restores the old binding and removes the added records. An unsupported shader or animated
material starts a fresh draft and leaves the original intact. Move up brings a layer toward the top, Move down toward the base.

Open **UV** to see UV0 over the preview image or grid. In object mode, drag
to move the whole layout. In component mode, drag to move the selected rows.
Click a UV triangle to select its connected island in both views. Click again to cycle
overlapping islands, or Shift-click to toggle an island. Orange marks the selection.
An island consists of triangles linked by shared vertex records, even if they
touch at just one row. Matching coordinates alone do not link separate records.

**UV corners** switches from island selection to individual UV0 records.
Click again to cycle through stacked corners. Shift-click toggles a corner.
Drag a selected corner to move the group. To move a corner shared by two
faces independently, cut a seam first.

**UV stretch** compares maximum and minimum texel density within each
triangle. Green means a ratio below 1.25, amber below 2 and red 2 or above.
The overlay accounts for texture width and height when loaded and assumes
a square texture otherwise. A mirrored island can still be green. Use
**Select collapsed faces** for zero-area UVs. Shading updates on release.

Use **UV layout** next to **Paint** for these operations.

- **Select overlapping faces** finds triangles that share positive area on UV0
  within the geoset, including intentionally stacked or mirrored parts.
  Touching edges and corners are allowed. **Select collapsed faces** finds
  triangles with zero UV area. Both commands keep the current selection on
  a clean result. The overlap check stops after eight million candidate pairs
  and reports an incomplete inspection without applying partial results.
- **Planar unwrap** (**U** in face mode) projects a patch along its average
  normal, separating its boundary in the same undo step. Folded selections can
  be rejected. Use a smaller patch or box projection instead.
- **Box unwrap** projects by the dominant signed axis of each face and splits
  rows where directions change. It works on selected faces or an entire object.
- **Pack islands** in object mode moves existing islands into the unit tile with
  1% spacing. It uses bounding rectangles and one common scale. It leaves
  loose vertices unchanged and does not resolve overlaps within an island.

Unwrap fits the selected islands to the tile. Other faces retain their UVs and
can overlap the new patch. Pack the whole mesh afterward if needed. These tools
require UV0. They do not repaint textures or regenerate tangents. Use Undo
to check the original appearance.

Right-click during a drag to cancel.
**Flip U**, **Flip V**, **90°**, **½** and **2×** operate around the center of
the unit tile. Values outside 0–1 are allowed. **Done** returns to Properties.
Each operation is one undo step. **Export MDX copy** saves assignments and UVs.
Loading a local replacement image still changes only the preview.

### Inspect texture references

Expand **Textures** in the Outliner and choose **T0** to isolate the left crystal at LOD 0.
Choose **T1** to see the right crystal using team color. **Show all** clears
the filter. **Chunks** returns to the structural index. The camera stays in place.
Properties lists up to four static links and reports how many more exist.

T, M, L and S identify the texture, material, layer and slot (zero-based).
The inspector uses static references only. Animation keys can change a texture
during playback. An entry without static links may still be used. Select a geoset, material or texture and use **Load texture…** to preview a local
PNG, true-color TGA (24/32 bit, raw or RLE), BLP1 (paletted or single-scan four-channel JPEG) or DDS (RGB/BGR24, RGBA/BGRA32, DXT1/3/5, DX10 BC1/2/3/7) on all geosets sharing that texture. Files are limited
to 32 MiB, 4096 per side and 4 megapixels, with 64 MiB decoded per document.
**Save texture…** exports the decoded RGBA pixels as PNG, 32-bit TGA or paletted BLP1 with eight-bit alpha and mipmaps.
BLP1 quantizes images with more than 256 colors. Use PNG or TGA to preserve decoded colors.
Use **More → Layers** to switch team colors or compare against **Base only**.
Both preview renderers combine static UV0 layers in file order with nearest sampling,
layer opacity and seven blend modes. The final image uses alpha cutout. Lighting is applied
after compositing. Blending against other meshes, team glow and animated layers remain approximate.
Missing images, different wrap modes on nonconstant images, HD shader layouts and stacks
above the preview budget use the original single-map path. Each view allows 16 million
layer samples per texture bind. Changing preview team color leaves MDX and FBX data untouched.
The demo includes synthetic BLPs in private ZFTX chunks for offline testing.
Use [WebGL2 preview](https://yd359team.github.io/MdlVisZF/?webgl2) to try
indexed GPU triangle rendering in the browser. The standard demo and desktop
use the software renderer. Both paths use studio lighting by default.
**More → Disable studio lighting** shows original diffuse colors without the
contact shadow. Grid Off hides only the floor and shadow. Contact shadows
approximate the current pose using geometry, ignoring texture cutouts.

The preview combines diffuse, tangent-space normal (RG), occlusion/roughness/
metallic (ORM) and emissive maps from the active layer. It also recognizes
older Shader_HD_Default layer stacks. It estimates the tangent basis from
deformed triangles and UV0. Team masks, reflection probes and animated
material blending remain unsupported.

Cycle **View: Textured → Solid → Wire**. Missing images or UVs use flat shading
with a camera-relative light. Excessive overdraw falls back to wireframe. Reload to discard image overrides. Export never
writes preview overrides or changes texture paths.

The preview reads static triangle lists in GEOS for revisions 800 through 1800 in steps of 100. Newer layouts are experimental.
It uses Classic matrix groups and four-weight HD SKIN records for playback. The grid starts at model Z = 0. Cycle **Grid** to place it at the lowest original vertex or hide it. Colors distinguish successive geosets. The preview is limited
to 4096 geosets, one million positions and three million indices per file.
Files beyond these limits or with unsupported geometry remain available in index mode.
Only synthetic files have been tested so far.

The inspector checks the MDLX signature, chunk boundaries and a single four-byte VERS.
It accepts unknown version numbers and repeated opaque chunks. A successful scan says
nothing about the validity of geometry, animation or materials. MDL text import
and material creation are pending.

## Checks

```sh
dotnet run --project tests/Checks -c Release
```

The checks use synthetic containers. Game files and the Delphi sources are excluded.
To check particle controls, rendered atlas pixels, depth, reverse scrubbing and
scene replacement without a display server, run these commands from the repository root.

```sh
dotnet build samples/ChunkStats -c Release
dotnet run --project tests/Checks -c Release -- samples/ChunkStats/bin/Release/net10.0/ChunkStats.dll GeometryDemo.mdx
dotnet run --project tests/SceneChecks -c Release -- GeometryDemo.mdx --headless
```

[Interaction design](docs/interaction.md) · [Design notes and roadmap](docs/roadmap.md) · [MIT](LICENSE)

## Desktop C# plugins

Choose **More → Load plugin DLL…** and open the bundled **ChunkStats.dll**.
Select a mesh and click **Lift** to move it or selected vertices. Try **Mesh tools → Export vertices CSV…**.
Only enable startup for trusted code. See the [plugin guide](docs/plugins.md) and [C# sample](samples/ChunkStats/MeshTools.cs).

## Try the sample C# analyzer

On desktop only, after building Release, open an MDX and click **More → Analyzer DLL…**.
Select `samples/ChunkStats/bin/Release/net10.0/ChunkStats.dll` to see tag counts and the eight
largest groups by total payload size. Only select DLLs you trust. They run synchronously
with your permissions and can freeze or terminate the application.

To write a single-assembly plugin, reference MdlVisZF.Core, implement IMdxAnalyzer in one
public concrete class with a public parameterless constructor and return a short text report.
The contract is experimental. Sidecar dependencies and background tasks are unsupported.

Run the integration checks after building the solution.

```sh
dotnet run --project tests/Checks -c Release --no-build -- samples/ChunkStats/bin/Release/net10.0/ChunkStats.dll
```

### Portable texture packs

**More → Textures ZIP…** attaches a session library, even before opening a model.
Keep game-relative paths inside the ZIP, e.g. `Textures/Crystal.blp`. Match full
paths case-insensitively with either slash. If absent, try the same path with
the other extension (BLP/DDS), then PNG and TGA. Duplicate keys are rejected. The counter shows
matched/requested static preview textures, excluding manual overrides,
embedded demo images and replaceable IDs. **Detach** keeps manual choices.
No game installation is required. See [MPQ, CASC and offline hosting](docs/packs.md).
