# From MDLvis to MdlVisZF

## Initial review of rel1.40

| Location | Observation | Design response |
| --- | --- | --- |
| mdlwork.pas 8106, 10314–10326 | MDL and MDX writers emit version 800. | Keep the source version. Require an explicit conversion with a loss report for a downgrade. |
| mdlwork.pas 10321–10326 | The MDX writer truncates its target before writing the model. | Write to a sibling temporary file, flush, reopen and validate before replacement. Test interrupted writes. |
| frmmain.pas 1100–1102, 1330–1337, 1560–1564 | Form code resets multiple undo structures, updates buttons and restores coordinates. | Give each document one command history and a saved revision. Group a drag into one command. |
| mdlwork.pas 272 | A packing buffer has a fixed upper index of 20000. | Check actual ranges and use bounded buffers. The declaration alone does not establish a crash. |

These are static observations. The original executable has not been tested.

## Milestones

Follow the [interaction design guide](interaction.md) when evaluating editor workflows.

1. **0.1.0 inspector**. Index MDX blocks and show diagnostics. Static GEOS wireframes, picking, camera navigation and docked inspection of geosets, materials and textures are available. Next decode MODL and SEQS and test real Classic and Reforged files locally.
2. **Editing**. Document history, geoset translations and VRTX copy export are available. Next add vertex and face selection, rotation, scaling and bounds updates. Validate references before saving. Preserve unknown block payloads byte for byte or block the write.
3. **Formats**. Add MDL parsing and version-specific readers for skin weights, tangents, materials and bind poses. Track import, display, editing and export separately per version. Check repeated TEXS chunks and duplicate names.
4. **Animation and UVs**. Compare workflows with objedut.pas, unTex.pas and mdlDraw.pas. Use Blender as a reference for selection and transforms. Evaluate shortcuts against animation and UV editing tasks.
5. **C# extensions**. The prototype accepts a trusted analyzer DLL receiving a read-only chunk index. Extend the contract to typed model data. Keep UI types out of the contract. Route edits through the same command history as built-in tools. Loading a DLL executes code with the user's permissions.

Format references for future verification include [war3-model](https://classic.yarnpkg.com/en/package/war3-model) and the [MDX layout notes](https://github.com/Lyraedan/openwarcraft3/blob/main/games/warcraft-3/docs/file-formats/mdx.md).
