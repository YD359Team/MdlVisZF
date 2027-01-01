# Interaction design

## How we decide

Start with the task a model author is trying to complete. Check how Blender handles the general 3D operation and what MDLvis users need from the Warcraft format. Keep familiar gestures when they work. Prefer a domain-specific interaction when it prevents mistakes or removes repeated steps. Test both a first-time user path and a keyboard-driven path.

## Viewport today

- Drag the middle mouse button to orbit. Shift + middle drag pans. The gesture is fixed on press and ends on release or capture cancellation. Use Pointer to switch the primary button between selection, orbit and pan on a trackpad. In Select mode, left click selects the closest triangle’s geoset. Empty space clears selection.
- The wheel keeps the point under the cursor fixed. Fit view restores the full document framing and default orientation.
- Next LOD keeps the camera and the same reference bounds, including geometry on hidden levels. This makes a misplaced shoulder pad visible even when it changes the silhouette. A remote outlier can make the initial framing loose.
- Manual check with GeometryDemo.mdx — zoom toward the right octahedron, pan, rotate, cycle twice. The octahedron should return to the same screen location. Release outside the viewport and return to check for stuck drags.

## Transparent screenshots

The camera button belongs to its own viewport. Capture from scene B or from
the game preview without replacing scene A. Pick the format and framing at
the moment to capture. Pause or scrub first for exact timing. The renderer
freezes the image before the save dialog opens. Cancel or save should preserve
the playhead, selection and history.

Try the same frame with a mesh selected and then deselected. The silhouette
and colors should match. Trimmed bounds include visible effects. Full view
retains transparent padding for comparing poses. In Wire mode, capture the
textured surfaces so the editing wire overlay stays out of the image.

## Selection checks

1. Open GeometryDemo.mdx and click a crystal after zooming and panning. Check the gold outline, selected tree node and eight triangles in Properties.
2. Move through geosets with the tree arrow keys. G2 should switch to LOD 1 and show four triangles. Return to G0 and confirm the view has stayed in place.
3. Choose M1, then click empty space. Both crystals should be visible at LOD 0. Open an invalid file and verify that the tree, properties and viewport are cleared.

## Proposed interaction contracts

| Task | Visible path | Expert path | Recovery |
| --- | --- | --- | --- |
| Select geometry | Click or drag a rectangle, show type and count | Shift to extend, frame selection with Numpad . | Preserve selection while orbiting, provide a visible frame button for laptops |
| Transform | Gizmo and numeric fields with live preview | G, R, S then X, Y or Z and a value | Esc restores the snapshot, confirm records one undo entry |
| Find a command | Searchable menu with shortcut hints and disabled reasons | F3 in the viewport | Leave text input and plugin editors in control while typing |
| Inspect a warning | Click the affected mesh, bone or material in a report | Step through issues | Return to the previous view and selection |
| Compare detail levels | Pin a reference LOD as a translucent overlay | Hold to blink between levels | Release restores the active level, camera and selection |
| Convert Reforged to Classic | Preview affected objects and unsupported attributes before export | Reuse a named export profile | Write a separate copy and preserve the source document |

## Warcraft workflow to prototype first

For a missing texture, show the affected faces, material layer, unresolved path and searched locations together. Let the user preview a replacement across every referencing geoset, choose the intended scope and apply once. Keep path changes separate from copying files. Test with two materials sharing one texture and with an unapplied preview canceled halfway through. No path or file should change on cancel.

These contracts are proposals. The README tracks implemented behavior.

## Texture inspection

[War3 Model Editor](https://www.hiveworkshop.com/threads/war3-model-editor.62876/) inspired the texture and material workflow. Keep both in the same viewport. A texture entry filters geosets by static material links. Preserve the current camera and detail level. Let users return to all geosets in one action. Verify this with the demo, including a switch to a level without a matching mesh.

## Geometry editing preview

Delta mode applies a relative translation to one geoset. Preserve original
document bounds during moves, picking and undo so the camera stays stable. An
export is a separate geometry copy. Keep original bytes and the history intact.
Test a decimal comma, a rejected invalid input, a move followed by undo and redo,
then export and reopen. Explicitly check the other geosets have not moved.

## Texture preview

Switch between textured and wire views without resetting camera, LOD, selection
or history. Select G0 and load a local DDS to replace the displayed T0 across
both LODs. G1 should keep its amber color. Cancel another file picker and check
the override survives. Reload to restore the demo. Keep external files opt-in
so a model path never grants access to the local filesystem.

## Compact workspace

Keep file actions and history in the header and statistics in the footer.
Selecting a mesh reveals relative X/Y/Z and Move in Properties, keeping the
viewport and projection fixed. Load texture appears with eligible selections.
Check the three shading modes without losing selection. Open a file without
embedded images and confirm its silhouette is visible before loading textures.

## Session library

Attach a ZIP before opening an MDX, then open two models with the same paths.
Check the matched/requested count, switch LOD and select a mesh. Override one
image manually, detach the pack, and verify only the manual choice survives.
Cancelling a new picker or rejecting an ambiguous ZIP keeps the previous pack.

## Desktop game folders

Keep discovery off the main toolbar. In **Game files** select Classic, Reforged
or both. Switching the source or refreshing must preserve the document, camera,
selection and edit history. Open a second model during a lookup and check that
old results never replace its materials. Clear each path and restart. The ZIP
library and individual overrides should keep working without an installation.

## Desktop model browser

Selecting a game directory reveals a docked catalog. Keep it visible alongside
the viewport so comparing variants does not require reopening a modal dialog.
Show the source and path for the selection. Search terms combine with AND.
Enter in search opens the first result. Enter in the list opens the selected row.

Manual check with local game files: choose both roots, search for a unit such
as Footman, compare SD and HD, toggle Units only, then clear one root during a
scan. Check that the other root remains and that cancelling an unsaved-change
prompt retains the current model. CI uses synthetic MPQ entries and a CascLib
test double for SD/HD selection. Actual game builds need manual verification.

## Asset preview

Single-click to orbit a candidate in Preview · read only. Back to scene retains the
document, selection and undo stack. Double-click commits to opening a model
after the usual discard prompt. Compare matching relative paths with Variant.
Choose Library, Favorites or Recent to narrow the results. Only successful opens
enter the local history (32 unique entries). Metadata uses available faction
UnitStrings files. Race and category are path hints. Rapidly change selections
and verify the last item wins even during a texture read. Check the preview on
actual installations manually, including non-English strings.

## Motion and creation

The cube provides a first action even without an installation. Show motion
controls only when the file contains animation data or a parsing warning.
The Outliner gives direct access to clips and the skeleton. Preserve zoom,
camera and mesh selection during playback. Rest clears the sampled pose.
Selecting a clip starts at its first frame and preserves playback state.

Manual check: play Stand, pause and step. Display bones, then choose Stand Spin.
The root stays still in the second clip. Return to rest and verify the same
geometry after export and reopen. Check both the editor and the independent
desktop asset preview. Native interaction and actual game animations still
require hands-on validation.

The catalog shows small, solid thumbnails for visible rows only. A 192-entry
cache is cleared on rescan. Each batch shares archive handles for up to six
entries. Models over 16 MiB skip this step and remain eligible for full preview.
Scroll through the game library and switch roots mid-scroll to verify that no
old thumbnail is attached to a different model.

## Reforged regression checks

The model list reserves a vertical scrollbar and clips overscan highlights.
Keep the path in Asset preview so selection never changes the list height.
Scroll by mouse and keyboard to the top and bottom and check the search area.
Search Abomination, select both SD and HD, and compare revision, triangle
count, resolved texture count and any warning in the preview footer.
The simulated CASC fixture uses synthetic geometry at these paths. No
installed game or real Abomination asset is included in CI.

## Clip selection and scrubbing

In the editor and Asset preview, use the left Animations list for direct clip
selection. Clips collapses the list to recover horizontal room. The Outliner
and next-clip button update the active row. The time ruler shows seconds and
the status shows milliseconds. Dragging pauses playback. The right edge shows
the last pose even on looping clips. Gold ticks represent local bone and helper
keys. Purple ticks mark particle keys. Independently timed global tracks are excluded.
Focus the ruler and press Left or Right to step 40 ms, Ctrl+Left or Ctrl+Right
to jump between keys, or Home and End to reach the ends of the clip.

Check that an asset without sequences hides the timeline. In the animated cube sample, drag
Stand to 0.8 seconds and switch to Stand Spin, which should reset to zero.
Scroll through a real desktop archive at several window widths. Each model
has its own thumbnail, left-aligned name and right-hand edition column.

## Archive categories, grid and playback

In Models, choose Categories to browse the original directory hierarchy.
Matching paths share one branch across Classic, SD and HD. Leaves still open
the exact version. List returns to thumbnails. Both modes use the same search,
favorites and recent filters. Check switching modes with a selected model,
then filter by rawcode and use Enter. The shelf stores the chosen mode locally.

Grid cycles between model Z = 0, the bottom of the unedited mesh bounds and
hidden. X is red and Y is green. The grid stays fixed during animation and
edits. Changing clips while playing immediately plays the new clip from its
start. Paused changes remain paused. Scrubbing still pauses playback.

## Vertex editing and animation rows

Double-click either clip row in the animated cube sample, including its top or bottom pixel.
Playback starts even for an already selected clip. Single-click still preserves
the play state. The asset preview uses the same list.

Choose Vertices on the animated cube sample. Entry returns to the rest pose. Click a corner to
select all three coincident records. Grouping by position avoids tearing seams
when moving flat-shaded corners. Box selection is always through the mesh.
Shift-click toggles and Shift-drag adds. Check orbit and pan retain selection.
Move the corner, then undo. Select all, copy and paste. The 24 pasted vertices
start selected. Move them along X, cut, paste again and verify the binding with
Stand Spin. Export and reopen. Check both cubes and the animation.

The clipboard is per geoset to preserve matrix group, material and LOD identity.
Deleting vertices removes incident triangles. Only complete triangles are copied.
Undo restores boundary faces, while paste creates independent geometry. Empty
geosets keep their IDs. Try these operations manually on local game models
before relying on the output in game.

## Interactive transforms

Choose a geoset or select vertices. The viewport toolbar offers Move, Rotate and Scale.
Drag the colored arrow, ring or square to apply the tool on one model axis.
The handles have a screen-space size to stay usable at different zoom levels.
A handle pointing directly into the screen may be hidden. Use its axis key.

With the viewport focused, press G, R or S and move the pointer. The default
move plane and rotation axis follow the camera. Scale is uniform. X, Y and Z
constrain the operation to one model axis. Press the same key to release it.
Enter an exact distance after choosing a move axis, degrees for rotation or a
factor for scale. Enter or left click confirms. Esc or right click cancels.
Changing focus also cancels a preview. Handle drags confirm on release.

The default rotation and scale pivot is the selection bounds center, which
stays stable across duplicated seams. **Transform pivot** beside Position
offers the whole mesh center and the model origin. To make a hinge, select a
vertex or an edge and choose **Pin selection center**. Then select the part to
rotate. **Set coordinates…** accepts a fixed point in model units. Check the
amber ring in Rotate or Scale. A pinned point stays fixed when the mesh moves.

Changing this tool setting leaves the Position fields, Move tool and bone
pivots alone. Each split pane has its own setting. Loading a model resets it.
Choose Selection center again to restore the default. Always sample from
rest geometry, so a displayed pose is never baked.
A committed transform is a single undo entry. Check G X 3, R Z 90 and S Z 2
on a cube and a subset. Repeat with zoom, orbit and pan. Verify that changing
focus while previewing leaves the export unchanged. Compare normals and
bounds independently in game before using an edited model.

## Components and standard views

Free orbit starts in perspective above the floor. Distant grid cells shrink
and fade. Keep the same projection for picking, depth painting, UVs and joints.
Numpad 5 or the projection icon switches without resetting yaw, pan or zoom.
Compass snaps start orthographic. Orbit restores the free-view preference.
Verify independent projections in Split View and check that grid segments
do not flip at the eye plane. The view button cycles through front, right,
top and the initial oblique angle without
resetting zoom or pan. Numpad 1, 3 and 7 jump directly. The top view looks
down the Z axis. Fit view still resets the camera.

Enter Vertices, then choose 1 Vertex, 2 Edge or 3 Face (digit row).
The active component type determines what Delete removes. Faces and edges
are indexed by MDX rows inside one geoset. Selection does not weld coincident
UV seams. Click selects the nearest projected triangle or edge. Shift toggles.
A box includes triangle centers or edge midpoints through the mesh. Switching
component type clears selection to avoid silently expanding the next edit.

Select one straight edge or a continuous loop beside a strip of inferred quads.
Use **Edge slide**, the context menu or **G G**. The second G switches from
free movement to sliding. Pointer travel controls a signed percentage of each
neighboring edge. A value of 25 moves the selection one quarter of the way
along those edges. Preview the direction before confirming. Positive goes
inward at a boundary. A negative value needs a second continuous strip.
The operation only changes positions on the chosen path. Mirror and the
transform pivot apply to ordinary G/R/S tools. A branch, isolated diagonal
or disconnected ring should be refused without changing history.

On the animated cube, slide a border by 25%. Check two moved endpoints and
a distance of 8. Undo once. Try both signs on a vertical cylinder edge.
Check for texture stretch and inspect separate seam rows on the actual model.

On the animated cube sample go to Top and choose Edge. Delete the diagonal. Only the two top
triangles disappear. Undo, choose Face and Shift-select both triangles. With
X/Y/Z zero, Extrude should produce 28 vertices and 20 triangles. Check the
sides by orbiting. Undo restores 24 vertices and 12 triangles. Duplicate a
single face and move its copy with G. Merge the three copied rows to one and
check only the isolated copy collapses. Compare an export before and after undo.

Use explicit X/Y/Z for directed extrusion or zero for a short normal offset.
One command creates the cap and boundary walls together, so no intermediate
zero-height extrusion is recorded. Duplicate is separate from movement so
a user can rotate, scale or move the copy. Edge deletion leaves the vertex
rows available for repair, since MDX cannot store an independent loose edge.

## Creation and catalog filters

New model starts without a sample mesh or playback controls. Add and the
viewport menu share one set of primitive commands. Compare Shift+A and the
button on an empty document. Insert two shapes, move one and undo three times.
The first shape should disappear last. Undoing a replacement is not supported,
so opening another model still prompts before discarding edits.

In Models switch to Recent and Categories. The counter must say Recent and
include the total library size. Add a query and enable Units only. Show all
must restore the unfiltered library without a rescan or changing the tree
layout. Compare the count in List. Check this manually with local archives.

## Materials and UV0

Use the wheel to zoom around the pointer and middle drag to pan. **Fit UV**
centers the base tile. **UV coverage** masks the texture to the selected faces
or, with no face selection, to the whole mesh. The overlay covers the base
tile only. These view changes leave UV coordinates and undo history intact.

The geoset material workflow from War3 Model Editor and the texture coordinate
tools in MDLvis (rel1.40/unTex.pas) share the active 3D selection here.
A dock beside the viewport keeps the model visible. Vertex mode with an empty
selection cannot transform the entire UV layout. Material assignment is always
per geoset. Load texture is a temporary image override shared by texture ID.

Manual check with GeometryDemo.mdx: select G0, assign M1, verify the Outliner
and preview, then undo. Open UV, drag the layout and cancel with right click.
Select vertices in 3D and flip U. Check the orange points, export, reopen and
compare with G1. Additional UV layers are preserved during UV0 edits. No
tangents are recalculated. Check shading in game after changing the mapping.

## Split workspace

Keep both documents alive when hiding the second view. Each pane owns its
commands and undo history. Click a viewport before using keyboard shortcuts.
The in-app clipboard snapshots geometry so later edits or reloading the source
cannot change the paste. Cross-document paste creates a geoset so Undo can
remove the entire import without changing the target topology. Desktop game
locations, favorites and recents belong to the window. Filters remain per pane.

Manual check: open two models, resize the divider and play different clips.
Copy faces from B into A, undo in A and verify B is unchanged. Hide B, restore
it, and export each side independently. In both panes check the six compass
endpoints after orbiting. Positive X is Right, negative Y Front and positive Z
Top. At exact alignment the two depth endpoints separate for picking.

## Position and displacement

Position uses the same axis-aligned bounds center as the transform gizmo,
including accumulated translation. It describes rest geometry, independent of
the current animation frame. Toggle to Delta for relative moves. Extrude uses
the difference between the entered target and selection center in Position
mode. Untouched fields give zero displacement, including when display rounding
hides significant digits. Adding beside existing geometry uses model +X to
keep the new object visible without intersecting the current LOD in rest pose.

## Selection scope and rigging

Delete acts only in the focused viewport or Outliner. The toolbar button
uses the same selection and never falls back to deleting an entire object
when component selection is empty. Deleting a geoset clears selection to
avoid accidentally deleting its neighbor on key repeat. Changing tools
returns the primary button to Select and the rig to its rest pose.

Inspect direct joint weights from the Skeleton tree or by clicking projected
joints in object mode. Check overlay points during playback. Rigid binding
replaces all influences on one geoset in one undo step. Cross-scene transfer
matches unique rigid joint names, never a foreign numeric ID. Verify target
motion before export because names alone do not ensure equivalent pivots.

### Check skeleton authoring

Open Animated cube, select Cube under Skeleton, then use **+ Bone**.
Rename the child, change its pivot and apply. Check that the parent menu
cannot create a cycle. Undo and redo, then export and reopen to verify the
hierarchy. Parent changes preserve local tracks without world-space compensation.

Select a few vertices on the cube, choose **50%** and **Bind vertices → Root**.
Inspect both bones and play Stand Spin. Only those points should blend.
Undo and compare with the original. On SKIN meshes also check 25%, 75%
and removal at 0%. A failed assignment must leave the entire selection intact.

### Pose and local keys

Use the selected bone's Properties to switch between rest edits and Pose.
Explicit Set key keeps inspection and playback safe from accidental writes.
The arrows follow only the current channel. Gold timeline ticks still summarize
all local tracks. Go uses milliseconds from clip start to reach exact MDX times
regardless of viewport size. Move key keeps the source at the playhead and
rejects occupied destinations. A successful move follows the key.

Check Stand on Root at 800 ms. Replace Z with 16 and verify Stand Spin stays
unchanged. Try moving to 0, then to 720. Delete, undo and redo with the same
clip selected. Verify a new rotation axis and angle on a child, including
the final frame. Native input and in-game playback require manual verification.

### Viewport pose editing and timing

Use the mesh toolbar and shortcuts for bones while Pose is active. The handle
origin follows the animated pivot. Translate in parent coordinates, rotate
about a parent axis, and scale before local rotation. The preview replaces
one sampled channel before descendant transforms are evaluated. Confirming
a drag never changes mesh positions in the source. Keep Auto Key off by
default so an exploratory drag cannot overwrite a key. Auto Key applies
only on confirmation, once per gesture. Each pane has its own setting.

Test a child on a moving parent. Preview G X 7, export and compare to the
untouched file, then use I and reopen. Cancel a rotation with Escape.
Turn Auto Key on and drag Z, undo once. Check that the selected bone stays
active. On the three timing rows, drag a diamond, undo, and try a collision.
Right-click or Escape during the drag cancels the retime. Empty space selects
a time without inserting a key. Test native pointer capture manually.

### Clip editing and transfer

Use Clip… to expose name, length and loop settings for the current animation
in Properties. Creating a clip also works on an empty document. A duplicate
starts in a free interval so existing keys never shift just to make space.
Duration uses integer milliseconds. Reject collisions after rounding.
Clip deletion is reversible in one step. Sequence bounds are copied by source
index, with overall bounds as a fallback. Motion bounds are not recomputed.

Test Stand on the animated cube. Duplicate with 800 ms and inspect the peak
at 400 ms. Rename and change playback to Once. Undo each step. Shift-click
several diamonds on one bone, move them and test a collision. Delete the
selection with the timing rows focused, then undo once.

Share immutable snapshots between scenes so source changes do not affect a
pending paste. Copy a pose from Stand at 800 ms to a new animation in B.
Check the destination count, then undo and compare the file bytes. Repeat
with Copy clip and a different numeric ID for Root. Confirm the result on
real game models manually before using it in a map.

### Compact tools and viewport contrast

File, transform, component and navigation commands use vector icons with
accessible names. Hover for the action and shortcut. Keep values such as
the current view and binding weight readable, and retain animation captions.
Group tools by task. In Split View, wrap groups to preserve pointer targets.
The active transform has a solid mint background. Delete uses a coral glyph.

Check Rotate with a pointer and a screen reader. Switching tools by key or
button should change the same active highlight. Select a textured object and
inspect its amber boundary. Occluded fragments and alpha holes do not count
as visible selection. In vertex mode check that topology returns. Orbit from
an oblique view to Front and check that grid lines do not pile up at the
horizon. The studio background and solid lighting never alter exported data.
Browser smoke tests sample rendered controls, hover text and the selection
boundary. Native tooltip placement and high DPI need manual inspection.

## Split View retargeting

Start in the destination so the source clip remains selected. Keep both
cameras visible above the shared mapping panel. Pause regular playback
during comparison and restore the original frames on Stop or Cancel.
Review exact and normalized names, then repeated names under matched parents.
Use Find and the page arrows on larger rigs. A destination can only appear
once. Different parents are flagged for review. Auto map discards manual
links, and closing the panel discards the mapping. The optional scaling
requires nonzero rest lengths on both sides. Check native layout and
real Warcraft rigs manually, especially helpers and dissimilar rest axes.

### Viewport rig tools

Use Chain on a selected bone to keep the last inserted joint selected.
Click to commit one child and orbit to place the next on a different plane.
Set pivot is a one-shot rest edit, preserving child pivots and local keys.
Choose Weight Paint on a mesh to paint by default through all layers
of that geoset. Testing the whole swept disk keeps fast strokes continuous
and catches duplicate seam rows. This intentional X-ray behavior matches
box selection. Escape cancels pending points. Releasing commits one edit.
Check brush placement on dense native SKIN meshes and high DPI manually.

Use the same stroke across the left edge of an axis-aligned cube. Expect
twelve rows in X-ray and six in Visible. Visible samples a 3×3 depth
neighborhood for boundary pixels, so tightly overlapping surfaces may
still blend. Use Solid or Textured. Wire has no depth buffer. Soft uses
the highest strength along a stroke so event frequency does not accumulate
weights. Classic supports hard strokes only. Bind nearest measures distance
to rest pivots, including mesh offsets, with ties going to the lowest bone ID.

### Symmetry and bind data

In component mode pick one side of the animated cube and enable Mirror X.
Drag or type a translation and check both halves, then undo once. Mirror
does not generate topology. Keep symmetry off when editing asymmetric details.
For a model containing BPOS, select an editable bone and use Bind matrix.
Choose an explicit index and load before editing. Check exported bytes and
undo. Verify matrix interpretation with the asset author before use in game.
The table index is independent of the selected bone ID.

### Studio and model rendering

Use More to disable studio lighting for color inspection, then re-enable
it without losing selection or camera framing. Grid Base should move the
receiver to the original lower bound. Play Stand on the animated cube and
check the shadow weakens as it rises. Check overlapping meshes and alpha
holes in both Canvas and WebGL2. Verify legacy HD shaders and animated
Reforged units on real game assets manually. GPU speed is hardware-dependent.

### Effects
Select a bone, mesh or texture and choose More → Add particle emitter. The selected bone becomes the parent. A mesh supplies its centre and preview texture. The fallback is origin and T0. Effects in Outline exposes PRE2 base fields. Apply FX commits one undoable edit. Play FX previews approximate trajectories for the selected emitter without starting the animation clip. Play or scrub a clip to see all emitters with visibility, rate, speed, variation, latitude, gravity and area tracks. Textured view samples separate head and tail atlas intervals. A tail follows the velocity including gravity. The bounded preview approximates blending and uses the current parent pose throughout a particle’s lifetime. Creation requires a texture slot and no populated bind table.

Switch Head to Tail or Both and Stream to Burst, then use Apply FX. The first
switch to tails suggests 0.12 s for a zero duration. Play FX repeats an isolated
base burst. Use an animation clip for timing. FX keys pauses at the playhead
or starts at frame zero from Rest. Purple marks above the playhead track belong
to the selected property. The amber bone marks below stay visible for alignment.
Go accepts local milliseconds. MDX shows the corresponding file time.

Set FX key inserts or updates one key. Delete key removes it, including the
track header if this was the last key in the file. Every action can be undone.
A rate key in Burst mode emits a count once. Hidden births are skipped and
older particles can finish their lifetime. Continuous preview uses the current
rate. Spline and global channels are preserved read-only. Overlapping clip
frames cannot be keyed. Emitter-local node transforms are still pending.

### Texture paint

Select a textured mesh and open **UV → Paint**. The separate resizable dialog
leaves the UV transform tools and mesh selection untouched. In a browser the
dialog is centered inside the canvas. Choose a swatch, open the brush color
for a spectrum and RGB controls, or enter six HEX digits. Radius is 1–64 source
pixels. Wheel zoom follows the cursor, middle drag pans and Fit resets the view.

Use Eyedropper and click once to return to the brush. Right-click or Alt+click
samples directly. Sampling reads raw RGB from the current texture copy, including
painted details and transparent pixels. It ignores the checkerboard and never
records a stroke. Esc cancels picking or a gesture. Right-click during a stroke
cancels it. Completed strokes keep the source alpha and update every mesh using
that texture slot in the scene.

Done painting and closing the window both retain completed strokes. Ctrl+Z
outside a text field or Undo paint restores the last stroke for this texture.
Ctrl+Y, Ctrl+Shift+Z and Redo paint reapply a stroke even after closing and reopening
the paint window. A new stroke that changes pixels clears redo for that texture only.
The history stores reversible RGB differences within the brush bounds. Alpha stays
locked, so a change can be applied in either direction without storing it.
Paint history stays separate from model undo because images and MDX are independent
outputs. The scene keeps up to 64 strokes within 32 MiB. Texture export writes the current
preview resolution. The source and game archives stay untouched.

### Export checks

Choose **More → Export checks** in either scene. This pauses playback and
shows a snapshot of the editable model across all LODs. A report never writes
to the model, changes the undo history or prevents MDX export.

1. Choose **Weights**. The count is the number of flagged vertices. Hover a
   group for its LOD, a sample vertex, the observed value and a suggested action.
   Click it to enter Vertex mode at rest with exactly those rows selected.
   The camera stays in place. A static mesh can be useful without a skeleton.
2. Use **Normalize** for HD totals other than 255 or repeated active bone
   slots. Check missing nodes and unweighted rows against the actual rig before
   using **Bind vertices**. A full 100% rebind can replace a missing Classic
   group index where the table is complete. If appending a group would also
   bind unselected vertices, include those rows or cancel. Undo restores the
   original binding bytes.
3. Choose **Textures**. The count covers unresolved file slots requested by
   preview. Replaceable team images and slots outside preview are separate.
   Click a row for its texture properties. A ZIP match, game archive, local
   preview override or painted image can make a model look complete on one
   machine. Supply custom images separately at the paths recorded in MDX.
   Use **Refresh** after a game folder lookup finishes.
4. **Keys** counts BONE and HELP tracks with out-of-order or repeated times.
   Hover a row for the channel and sequence. A clickable row seeks to the
   first repeated time in a local clip. The report uses absolute MDX times,
   the timeline shows time relative to the start of the clip. Global tracks
   have their own clock. A conflict means values or tangents differ.
5. Playback, bounds sampling and baked FBX poses use time order. At an exact
   tie the last key in file order wins. MDX keeps the original order until
   you choose **Sort keys**. This command sorts all unordered bone and helper
   tracks, preserves ties and tangents, and supports one-step Undo. Review
   conflicts separately. Timing edits and transfers that would rewrite an
   unordered track require sorting first. Global and spline channels keep
   their existing editing restrictions.
6. **Save report…** checks the live document again and writes every group,
   affected track and texture slot across all pages.
   Check recorded paths before sharing the text. Bounds sampling follows
   **Model diagnostics** below. Use that panel to inspect boxes or collision
   shapes. Reopen Export checks after a repair to verify the result.

The scan examines active SKIN slots and Classic matrix groups. Each vertex
appears once. A structural problem or unresolved node takes priority over
a bad total. Zero-weight slots are ignored. If the rig cannot be read, node
checks are marked unavailable. An HD slot pointing at a helper is flagged
because the weight tools require a bone. Game-specific behavior still needs
testing in Warcraft III.

### Model diagnostics

Open More → Model diagnostics in the active pane. The panel pauses playback and
shows all-LOD bounds in model space. Gold marks the stored model box, mint the
union of rest and sampled poses, blue the selected collision box or sphere at rest.
Close diagnostics or select an object to remove the overlay. Findings use zero-based
clip and geoset indices and local milliseconds. Sampling includes endpoints, uses
up to 17 evenly spaced times per clip and has a total work limit. Check coverage.
Particles, unsupported transforms and bind matrices can change actual game bounds.

Expand on export is a reversible document setting. On every export it repeats
the scan, enlarges undersized supported MODL, GEOS and SEQS boxes and retains
at least the original radius. It never shrinks authored boxes. Invalid records
are skipped. The overlay still shows the source for comparison until reopen.
This is a sampled approximation, not an engine visibility guarantee.

Create a first root box or sphere from all rest vertices on supported models.
Fit and numeric edits affect the selected CLID independently of extent repair.
Preserve existing parents and tracks. Plane and cylinder editing, adding more
shapes, and creation on complex node tables are pending. Test selection in game.

### Preview and object actions

The game browser opens a read-only viewport with amber framing. **Open in scene** commits the choice. **Back to scene** keeps the current document. Right-click a mesh for selection-specific tools, or empty space to insert a primitive. Shift+A always opens Add, including over dense meshes.

Load PNG or true-color TGA (24/32 bit, raw or RLE) alongside BLP1 and DDS. Save texture and the painting window export the loaded resolution, which can be a reduced mip. PNG and TGA preserve RGBA. BLP1 uses a shared palette (up to 256 colors), eight-bit alpha and mipmaps. Save the texture separately and check the texture path in the model.

### FBX rest rig

Use More → Export FBX → Skeleton and weights to preserve the pivot hierarchy for posing in Blender.
The separate static command still works when rig data is missing. The rigged command stops at the first
unresolved weight and identifies its geoset. It exports rest coordinates regardless of the current clip.

Use More → Import FBX → Skeleton and weights for a skinned model. This separate command
keeps static FBX import available for props and documents without valid bindings.
It verifies the skeleton and weights before replacing the scene. The resulting MDX 1100
has an editable rest skeleton. Choose a bone and create a clip to test a pose.
Manual check with Blender 4.3.2 and a translated two-bone armature should place the
pivots in model space and preserve weights across split normals. Check in-game separately.

### Animated FBX

Use More → Import FBX → Rig and clips to open a baked action set in a new MDX 1100 document.
Review clips in the Animations list. Use Split View with the destination model in the other
pane to preview bone mappings before importing one clip. Undo affects the destination only.
For export, choose rig and clips to write all actions, or skeleton and weights for the rest
pose independent of playback. Verify Walk and Strike in Blender using the README test.

### Material copies and FBX images

Choose a mesh and open the M-number menu in Properties and choose Material layers. Previous and Next keep the draft local
until Apply to mesh. Cancel discards it. Applying always creates a copy because a single
material can dress different parts and LODs. This avoids changing hidden meshes by accident.
The existing material selector is the way to share the result with another mesh.

Enable Embed diffuse PNG in Export FBX when sending a textured model to Blender.
The switch defaults off to keep locally resolved game files out of shared exports by default.
Import loads embedded base maps without accessing arbitrary file paths. Save BLP copies
in the Textures folder before closing the MDX. Only the references are stored in the model.

### Checking team masks and effects

Change the preview team in More → Layers. Compare with Base only to isolate the mask.
The selection belongs to the current view, so split views can show different teams.
Move up and Move down change blend order in the material draft. UV painting still targets
the source bitmap to keep the mask and the other layers independent.

Open Style on a PRE2 emitter for a three-stage lifetime ramp. Pick colors and set alpha
and size at birth, middle and end. Set the middle time as a fraction to keep the curve
when the lifetime changes. Apply style commits the ramp together with its blend mode.
Cancel keeps the previous style. Play FX shows the result in isolation.

### Import one action from an FBX

Clip onto current rig uses the same mapping and preview controls as split view.
It leaves both scenes open. Pick an action from the FBX button. Switching actions
stops preview and keeps the bone assignments. Cancel restores the current frame.
Import clip appends a sequence to the destination and records one undo step.

### Welding and individual extrusion

Duplicate a face, select all vertices and press W with distance zero.
The coincident copy should disappear while the original cube keeps its hard edges.
Undo, move the copy a small amount and try distances just below and above that offset.
Weld compares all UV sets, normals, tangents and bindings. Merge remains available
for an intentional collapse across a seam. The distance is measured in model units.

Select two adjacent triangles. Individual creates two independent caps with six walls.
Region extrusion creates a shared cap with four walls. A negative individual distance
pushes caps inward. Check for intersections and stretched wall UVs after either command.

### Copy a range of pose keys

Start a rectangle in empty space across Move and Rotate. Hold Ctrl while starting
a drag on a highlighted key. The originals stay visible during the drag.
Undo should remove only the copies. A collision in either channel cancels the whole copy.
Shift adds a second rectangle and A selects editable keys in all three rows.

### Ribbon emitters

Select a bone near the weapon tip and choose More → Add ribbon to bone.
The emitter starts at the bone pivot. The strip spans local Y. Choose a clip
that moves the pivot across the blade path. Scrub forward and back to compare
the same frame. The trail is reconstructed from earlier poses in the current clip.
Each sampled edge uses the visibility and heights at its birth. Hidden edges break
the strip. Color, opacity and atlas cells are evaluated per segment. Animated
channels remain read-only. Apply ribbon saves the static fields together.
Reset fields discards the current draft.
Ribbon creation and field changes are separate undo steps.

### Inset and extrude

Select both triangles on one side of the sample cube. Choose Inset 20%.
One perimeter should surround the two inner triangles. Check for 28 vertices and
20 triangles. Press E for a raised panel or use a negative displacement for a recess.
The inner faces stay selected so the next tool can operate without another pick.
Undo twice to recover the original model. UV0 follows the inset. Additional UV sets
and bone weights are inherited from the original corners.

### Loop Cut, Graph and animated materials

- On the animated cube select one outer edge in edge mode. Choose **Loop Cut → Cut 50%**
  or press **Ctrl+R** to repeat the last fraction. A plane perpendicular to the edge
  walks the connected triangle strip. MDX has no stored quads. The result includes
  diagonal intersections and separate UV seam rows. The sample should have 36 rows,
  28 triangles and 12 selected rows. Move those rows, then undo twice. Percentages
  count from the lower row index. Crossings through vertices, branching edges and
  mismatched normals, weights, tangents or extra UVs are rejected.
- Pause in Pose mode. Choose Move, Rotate or Scale, open **Graph** and pick X, Y or Z.
  Click in an empty time column to insert a key at that value. The other axes
  start with the interpolated values of the draft. The gray curve shows the
  original and the colored curve previews the draft. Switching axes keeps edits.
- Click a key to select it. Shift+click toggles other keys. **All keys** selects
  the current channel in this clip. Drag a selected key vertically. Every selected
  value should move by the same amount, preserving the timing and relative
  differences. Use the key sheet to move keys in time.
- **Reset** discards all three axes and keeps the dialog open. **Cancel** leaves
  the model unchanged. **Apply keys** commits the entire graph as one undo step.
  Check the neighboring clips after export. Global and spline tracks, duplicate
  channels and overlapping clips remain read-only here.
- Use **Offset** or Enter to add a signed value to the selected keys on one axis.
  **Set value** replaces that component on each selected key. Both commands keep
  the key times. Both decimal separators work. Verify Cancel after switching axes.
- For Rotate, the graph shows local XYZ angles in degrees. The inspector still
  uses axis and angle for posing. On the Cube bone in Stand Spin, check the Z
  curve from 0 to 360, including the passage through 180. Adjust one key by
  30 degrees. Undo should restore even the signs of the original quaternions.
  MDX stores orientations and uses the short arc between linear rotation keys.
  Add intermediate keys less than 180 degrees apart to author full turns.
  Equivalent XYZ readings can change after reopening, especially near ±90° Y.
- Scrub a textured clip with TXAN or a leading KMTA track. The selected diffuse
  layer previews translation, Z rotation, scale and opacity. Rest restores UV0.
  The browser uses software rendering for these animated frames. Blending between
  translucent surfaces, arbitrary layer stacks and keyed bitmap swaps remain limited.

## Linked selection, UV layout and the weight brush

Warcraft uses one index for all attributes of a corner. **L** starts at the
selection so a click on a toolbar or the UV tab cannot move the seed under
the mouse. Coincident positions can represent distinct normals or weights.
Choose face mode for a single surface. The face context menu and toolbar
provide the same split and planar projection commands as **Y** and **U**.

1. Open the animated cube, choose Top, then Face. Select one triangle and
   press L. Delete should remove only the two top triangles. Undo.
2. Select one triangle and split it. Check 26 rows and 12 triangles. Move
   it away, undo twice and confirm 24 rows. Planar unwrap of the same
   triangle should separate its diagonal and remap UV0 in one undo step.
3. In object mode open UV and click inside the stacked squares twice.
   Check the highlighted side changes in 3D. Drag and undo. Use UV layout
   to return to object mode and pack the islands. Expect six separate squares.
4. Select the top face pair. Enable Selection mask and paint across the left
   edge in X-ray. Only two of the twelve coincident projected rows should
   change. Undo and confirm that the empty mask cannot paint the whole mesh.

A split changes actual MDX vertex records and can affect later transforms.
Packing and projection edit the UV coordinates only on their declared scope.
Check shading separately on a real model with normal maps.

## Selection paths and UV checks

- Use the buttons, the viewport context menu, or brackets to grow and shrink.
  Each step reads the original selection, so one keystroke cannot cascade through a whole mesh.
- Select a side on the animated cube and compare **Edge ring** (two opposite sides)
  with **Edge loop** (the four border edges). Select the diagonal and use **Cut seam**.
  Check for 26 rows and 12 triangles. Undo should restore the original 24 rows.
- Open UV layout on the same cube and select overlapping faces. All six sides
  intentionally share the same texture square. Pack in object mode and repeat.
  A clean result leaves the previous selection in place. UV inspection works
  in raw coordinates without clipping, wrapping or texture sampling.
- A seam is an immediate, undoable MDX topology edit. Closed cuts isolate a patch.
  An open slit can share tips and remain part of the same island. A lone interior
  edge with both tips still connected cannot be separated this way.

## HD weight correction

1. Open a rigged MDX with SKIN, choose a mesh, then choose a bone with
   **Weight Paint**. Hold Shift as you begin to drag across a joint. Check the
   amber ring and release Shift mid-stroke. Only the next stroke should return
   to the regular brush. Toggle **Smooth** for repeated passes.
2. Select a few vertices, turn on **Selection mask** and repeat. Adjacent
   unselected vertices supply weights but must stay unchanged. Distinct indices
   on a UV seam prevent bleeding onto a coincident surface. Esc cancels a stroke.
3. **Normalize** acts on selected vertices in component mode even with the brush
   mask off. Switch to Object for the entire mesh. An empty selection or missing
   influence must leave the document intact. Check export and undo after each pass.

Smoothing reads one snapshot per stroke so the order of samples cannot feed
new weights back into the same pass. Each output keeps the four strongest
influences. The brush percentage only applies to ordinary painting.

## Inspect stretch and adjust a UV corner

Open the cube in UV and enable **UV stretch**. Its six square sides should
be green. **UV corners** switches click and drag from islands to indexed
corners. Click a cyan marker repeatedly and compare the selected vertex in
the viewport. Shift-click another marker to extend the selection. Drag the
group and release to recalculate stretch. Undo should restore UV0 for all
selected rows in one step. Unselected rows at the same spot stay in place.

Stretch measures distortion within the face. Uniformly scaling an island
keeps its color. A two-to-one texture changes the metric, so always load
the intended diffuse texture before comparing UV proportions. In overlapping
regions the most distorted faces draw last. Use the existing collapsed-face
selection to diagnose zero-area triangles that have no visible interior.
