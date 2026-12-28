# Model editing roadmap

Each stage should leave a usable workflow and an exported file that can be
opened again. Keep the desktop game library optional. Shared document tools
must also work in the browser.

## 1. Find and compare assets

Current desktop builds preview the selected result on demand, resolve game
textures, compare same-path variants and keep local favorites and history.
Next add a virtual thumbnail grid with a bounded cache and explicit filters
for source, faction and type. Validate localized names and missing CASC entries
on real installations before promising complete coverage.

## 2. Understand motion

Current builds read BONE and HELP parents, pivots, sequences, global durations
and translation, rotation and scale tracks. Preview uses Classic groups up to
32 influences or four HD weights. The skeleton overlay and motion controls
work in the editor and desktop asset preview. Motion data is read-only.
Missing node types, inheritance flags, billboard behavior, animated visibility,
material tracks, effects and exact in-game spline behavior require more work.
Compare against reference captures before relying on animation fidelity.

Next add a draggable timeline, previous/next key, loop range, bone picking
and a weight overlay. Keep rest pose, posed preview and saved data separate.
Allow key editing only after undo and byte preservation tests cover tracks.

## 3. Create and change geometry

New cube is an editable starter, with a basic rig to demonstrate motion.
Existing geoset translation supports undo, redo and copy export. Next add
static primitives, vertex/edge/face selection and constrained transforms with
a pivot and numeric entry. Update extents, normals and skin bindings when
geometry changes. Add UV editing and material assignment before topology
tools such as extrude, merge and split. Validate exports in an independent
reader and in game. Preserve unknown chunks and warn before lossy changes.

## 4. Author rigs and animation

Add bone creation and safe reparenting, weight painting with normalization,
then key insertion, retiming and curves. Provide a Warcraft-specific export
report for missing textures, unsupported tracks, invalid weights and bounds.
