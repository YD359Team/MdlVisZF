# Model editing roadmap

Each stage should leave a usable workflow and an exported file that can be
opened again. Keep the desktop game library optional. Shared document tools
must also work in the browser.

## 0.4.0 in development

| Area | Available on the development branch | Next milestone |
| --- | --- | --- |
| Mesh editing | Linked selection, face splits, edge loops and rings, grow and shrink, transform pivots and edge slide | Optional UV correction during slides |
| UV editing | Island selection, seam paths, projection, packing, overlap and collapse checks, stretch overlay and UV corner picking | Box selection and UV alignment |
| Export checks | Binding selection, texture sources, unordered and repeated key detection, reports with sampled bounds | Inspect material dependencies and unsupported animation tracks |
| Weight painting | Selection mask, X-ray, visible-only, soft strokes, HD smoothing and normalization | Preview bone remapping across scenes |
| Animation | Timeline, key sheet, multi-key curves, stable playback and undoable sorting of unordered bone keys | Compare conflicting values at one timestamp and edit spline tangents |
| Effects | Textured particle heads and tails, timed bursts, eight PRE2 key channels and animated ribbon playback | Emitter node transforms, ribbon key editing and event markers |
| MDL | Binary MDX remains the editable source | Text parser and diagnostics, then loss-aware export and round trips |

## Priorities from modelling practice

Use the [workflow scenarios and acceptance tests](modelling-workflows.md)
to plan the next increments. Start with export diagnostics, then transfer
equipment with its dependencies and synchronize effect and event tracks.
Keep texture and rig edits reversible throughout.

## 1. Find and compare assets

Current desktop builds preview the selected result on demand, resolve game
textures, compare same-path variants and keep local favorites and history.
The virtualized list caches up to 192 solid thumbnails. Next add grid layout and explicit filters
for source, faction and type. Validate localized names and missing CASC entries
on real installations before promising complete coverage.

## 2. Understand motion

Current builds read BONE and HELP parents, pivots, sequences, global durations
and translation, rotation and scale tracks. Preview uses Classic groups up to
32 influences or four HD weights. The skeleton overlay and motion controls
work in the editor and desktop asset preview. Asset preview remains read-only.
Missing node types, inheritance flags, billboard behavior, geoset visibility,
material tracks, full effect simulation and exact in-game spline behavior require more work.
Compare against reference captures before relying on animation fidelity.

The clip list and draggable timeline show local transform keys. The editor supports bone picking, direct weight display and rigid binding. Pose offers previous/next key per channel. Next add loop ranges. Keep rest pose, posed preview and saved data separate.
Keep byte preservation tests for every supported track edit.

## 3. Create and change geometry

New model starts empty. Add inserts a cube, sphere, plane or cylinder. More includes an animated sample.
Geosets and vertices support interactive translation, rotation and scaling,
axis constraints, numeric entry, undo, redo and copy export. Edge and face
selection, triangle creation, merge, duplicate and face extrusion are available.
Transform pivots can be pinned per view. Next add more primitives. Update extents, normals and skin bindings when
geometry changes. The UV dock edits the first channel and Properties assigns existing materials.
The UV editor can pick indexed islands and isolate faces on projection.
UV corners and stretch shading help inspect stacked or distorted faces. Validate exports in an independent
reader and in game. Preserve unknown chunks and warn before lossy changes.

## 4. Author rigs and animation

The editor supports bone creation, pivot edits, safe reparenting and normalized
weights on selected vertices. Local step and linear keys support insertion, replacement, deletion and retiming. Pose gizmos and a single-bone dope sheet support direct edits. Clip management, multi-key edits and named transfer of poses and local bone clips are available. Weight painting, explicit retarget links and indexed bind matrix overrides are available. Next add multibone selection, tangent editing and bind pose evaluation. Extend [Export checks](interaction.md#export-checks) with unsupported animation tracks.

## Initial review of rel1.40

| Location | Observation | Design response |
| --- | --- | --- |
| mdlwork.pas 8106, 10314–10326 | MDL and MDX writers emit version 800. | Keep the source version. Require an explicit conversion with a loss report for a downgrade. |
| mdlwork.pas 10321–10326 | The MDX writer truncates its target before writing the model. | Write to a sibling temporary file, flush, reopen and validate before replacement. Test interrupted writes. |
| frmmain.pas 1100–1102, 1330–1337, 1560–1564 | Form code resets multiple undo structures, updates buttons and restores coordinates. | Give each document one command history and a saved revision. Group a drag into one command. |
| mdlwork.pas 272 | A packing buffer has a fixed upper index of 20000. | Check actual ranges and use bounded buffers. The declaration alone does not establish a crash. |

These are static observations. The original executable has not been tested.

## Compatibility and extensions
Follow the [interaction design guide](interaction.md) when evaluating editor workflows.
1. **Formats**. Add MDL parsing and version-specific readers for skin weights, tangents, materials and bind poses. Track import, display, editing and export separately per version. Check repeated TEXS chunks and duplicate names.
2. **Animation and UVs**. Compare workflows with objedut.pas, unTex.pas and mdlDraw.pas. Use Blender as a reference for selection and transforms. Evaluate shortcuts against animation and UV editing tasks.
3. **C# extensions**. The [0.2.0 API](plugins.md) covers startup, toolbar buttons, dropdown menus, forms, mesh and UV updates, and exporters. Next add per-plugin management and typed rig and effect commands.
4. **Topology and curves**. Extend planar cuts to curved strips with interpolated attributes. Add spline tangents and key alignment to Graph.
5. **Animated layers**. Follow TXAN and opacity preview with keyed bitmap swaps, per-layer compositing and authoring of material tracks.

Format references for future verification include [war3-model](https://classic.yarnpkg.com/en/package/war3-model) and the [MDX layout notes](https://github.com/Lyraedan/openwarcraft3/blob/main/games/warcraft-3/docs/file-formats/mdx.md).

## Retargeting

Split View supports local clip preview and import with editable one-to-one
bone links. Next steps include reusable mappings, rest-axis compensation
and validation on rigs with helper chains and Reforged bind poses.

## Unit effects and texture authoring

- Evaluate emitter node transforms and sample parent poses at birth. Add RIBB key editing, EVTS markers and legacy PREM and Reforged CORN diagnostics.
- Transfer an effect between scenes with explicit parent bone, texture remapping, clip matching, conflict preview and a single undo step. Keep missing dependencies visible.
- Pair UV paint with a surface brush using the frontmost triangle and perspective-correct UVs. Preview mirrored UV overlap, bridge seams and keep colour and mask layers separate. Support full-resolution sources before production texture export.
