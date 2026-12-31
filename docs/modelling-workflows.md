# Warcraft III modelling workflows

Design and acceptance scenarios for the [roadmap](roadmap.md). The baseline is
[67f8bca](https://github.com/YD359Team/MdlVisZF/commit/67f8bca). Everything
under “Proposed” is future work. The articles describe author experience across
several versions of Warcraft and its tools. Treat each workaround as a test
case to reproduce before turning it into a warning or a format constraint.

## 1. Will my edited model work in a map?

The [XGM modelling FAQ](https://xgm.guru/p/wc3/mfaq) describes models missing
textures, disappearing near screen edges and failing to respond to targeting.
These symptoms need different investigations. Reopening an MDX alone cannot
verify them.

**Today.** ExportGeometry in ModelDocument.cs reparses the copy. Existing
bounds and collision shapes can remain stale. GameTextures.Resolve can find
art on the author's machine that a recipient will lack.

**Proposed first release.** Add a non-mutating export report. Each row has
a severity, affected object, evidence, a “show in scene” action and an optional
repair with preview and undo. Distinguish invalid data, missing local resources,
unverified behaviour and purely stylistic advice. Only proven unsafe writes
should block export. Give each check an explicit scope.

| Symptom | Evidence to show | Acceptance test |
| --- | --- | --- |
| Disappears at screen edge | Stored model, geoset and sequence extents overlaid on observed geometry. Report the first offending mesh, clip, time and axis. | Move a vertex outside the box. Animate a second mesh beyond the box only mid-clip. Report both. Mark sampled motion as approximate. |
| Cannot target a unit | Draw CLID shapes and pivots, list missing or displaced shapes separately from extents. | Compare a selectable unit and a standalone spell. Avoid a blanket requirement for collision on effects. Verify targeting in game. |
| Looks correct locally, blank on another machine | Show recorded path, resource type, actual source, preview override, and intended map import path. Distinguish replaceable textures from files. | Resolve one texture from a pack, one from game data and one from a local substitute. Reopen offline and list unresolved paths without rewriting the model. |
| Wrong animation or variant | Suggest clip names and loop settings by selected role (unit, hero, building, item, effect, portrait). Leave custom names intact. | Compare a looping Stand, a one-shot Death and a custom clip. Changing profile must never rename or delete anything. |

Keep automatic repair separate. First offer **expand only** for supported
geometry. Preserve larger authored bounds, include the old radius and flag
unmodelled deformations, procedural effects and unsupported tracks. A fit to
the rest pose alone must never replace every sequence bound. Test a clean
round trip, repair, undo, redo, independent reader and actual map import.

## 2. Equip a unit and borrow an attack

The [Retera walkthrough](https://xgm.guru/p/wc3/retera-model-studio-basics)
combines motion transfer, isolation of a single LOD, weapon replacement and
checking alignment from several views. A successful paste can still leave
the blade behind when the hand moves.

**Today.** Split View copies geometry and UV0. A unique rigid bone match
can follow the mesh. Otherwise geometry defaults to node 0. Source material
dependencies and weights are excluded. Retarget maps local bone tracks, with
editable links and movement scaling. It assumes compatible local axes.

**Proposed.** Keep quick geometry paste. Add “Transfer with dependencies”
with a source selection and destination preview. List required materials,
texture slots, UV sets, team masks, parent, weights, bind pose and LODs.
Resolve identical content once. When paths match but bytes differ, show both
images and require a choice. Offer rigid attachment to a chosen hand with
a grip pivot, or explicit skin remapping. Show unmatched helpers and
incompatible rest axes. No silent root fallback in this workflow.

**Acceptance.** Use two synthetic rigs with different wrist names, duplicate
bone names and different proportions. Preview Stand, Attack and Death side
by side at matching normalized times. Track grip drift, show missing lower
LODs and flag excluded animation channels. Cancel leaves both documents
unchanged. Apply and undo affect only the destination, including added
dependencies. Reopen the result with only the declared resources available.

## 3. Trigger a flash and sound once

The [XGM Particle Emitter 1 guide](https://xgm.guru/p/wc3/w3me_emitters_1)
combines an external model, a short visibility interval and timed events.
Keep distinct concepts in one timeline.

| Object | Proposed authoring operation |
| --- | --- |
| PREM | Resolve and preview a spawned model. List missing or cyclic dependencies and cap nesting. |
| PRE2 | Edit emission, visibility and lifetime independently. Show when particles spawn and when the last one expires. |
| RIBB | Preview a trail on a moving weapon. Reset its history when seeking to another clip. |
| EVTS | Place markers for sound, footprints or splats. Inspect event IDs without requiring game audio. |
| GEOA and material alpha | Animate mesh and layer visibility separately from emitter activity and editor-only hide/solo. |

**Today.** PRE2 heads and tails use separate texture intervals. FX keys edits
eight local scalar channels and shows the clip time and absolute MDX time.
Burst preview reconstructs recent events from the current clip, sampling
visibility and speed at birth. Play FX isolates the base settings. Continuous
emission still uses the current rate and visibility. Both approximations use
the current parent pose. RIBB trails sample earlier poses and six animated
channels. Timing edits are guarded while effect tracks are present.

**Proposed acceptance.** Author one flash and one sound in a non-looping
Death clip starting at a nonzero MDX time. Show local milliseconds alongside
absolute time. Test before, at and after each boundary. Count an event once
even when playback skips past the marker. Scrubbing must be silent by default.
Seek backwards, start again, switch clips and repeat with a looping sequence.
Keep global sequences independent. Verify spawn, visibility and lifetime rules
against the game before adding a one-shot preset. Do not copy timing constants
from a single model. Retime all supported dependent local tracks together
or identify the precise unsupported dependency before changing anything.

## 4. Repair a seam or a joint without damaging neighbouring work

The [Hive MDLvis tutorial](https://www.hiveworkshop.com/threads/mdlvis-model-edition-creation-animation-and-uv-mapping.179193/)
highlights selection isolation, UV corrections, pivot placement, binding
and the risk of unexpected changes during optimization.

**Today.** UV0 transforms, the paint window and Weight Paint have different
targets. Texture paint edits shared RGB pixels with locked alpha. Mesh edits
can preserve old normals and tangents even after the geometry changes.

**Proposed acceptance.** Select a shoulder in the viewport and highlight its
UV island, seam twins, overlapping faces and all other meshes sharing the same
texture slot. Offer a linked edit or a private copy with a new material path.
Sample a transparent pixel and verify its original RGB. Compare team colors,
alpha and diffuse separately. Paint across a seam, then undo one stroke.
For a collapsing elbow, inspect weights, parent transforms, pivots and bind
matrices at the failing frame. Multiple influences alone are not a defect.
Preview displaced vertices before welding. Never silently merge a UV seam,
hard edge or distinct skin assignment.

## 5. Trust the saved result

The [original author's retrospective](https://habr.com/ru/articles/147754/)
describes interoperability costs of aggressive optimization and difficulty
reproducing failures. Keep a plain export path and test optimization separately.

**Proposed acceptance.** Compare current preview, committed keys and reopened
output at the same camera, LOD and clip time. Identify pending pose edits,
external paint and unsupported blocks. Report changes to counts, bounds,
paths, keys, skin and unknown chunks. For lossy operations show size savings
and maximum measured deviation before accepting. Keep synthetic regression
fixtures and a small opt-in diagnostic report with editor version, MDX version,
chunk layout and reproduction steps. Exclude local paths and assets by default.

Run the shared tests without a game install, then verify archive resolution
and map behaviour separately on Classic, Reforged SD and HD. Record game
build, reader and observed result. A synthetic pass alone is not game validation.
