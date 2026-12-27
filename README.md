# MdlVisZF

**[Open the interactive demo](https://yd359team.github.io/MdlVisZF/)** · [Development branch](https://github.com/YD359Team/MdlVisZF/tree/DEV_0.1.0) · [Preview downloads](https://github.com/YD359Team/MdlVisZF/actions/workflows/ci.yml)

MdlVisZF is an independent Warcraft III model editor in development using C#, .NET 10 and ZeppelinForms 0.22.
The current preview inspects binary MDX files and displays textured, solid or wireframe geometry. You can move a geoset, undo or redo the move, and export a separate MDX geometry copy.

The demo opens with two synthetic crystals. Cycle **View: Textured → Solid → Wire**. Meshes without images use flat shading. Click a crystal to see its material and texture references.
Try **Next LOD** to compare detail levels. Choose **Open MDX** to inspect a local model and **Reload demo** to return.
For a quick test, select the left crystal, set X to 0.25 in **Properties** and click **Move**. Try **Undo**, **Redo** and **Export MDX copy**.

For a local MDX, select a geoset and choose **Load texture…** to preview a paletted BLP1 or DXT1/3/5 DDS. The preview uses UV0 and the first static layer’s base texture. For Classic materials with a team-color base it prefers the second layer’s ordinary bitmap. Overrides are temporary. JPEG BLPs and automatic game archive lookup are still pending.

**Experimental export** changes vertex positions only. Bounds, skeletons, animation, collisions and other detail levels stay unchanged. Editing is limited to 64 MiB per file. Export before closing or refreshing the page.

Files stay in your browser. The web version does not load external DLLs.

The development branch contains the editor, tests and [build instructions](https://github.com/YD359Team/MdlVisZF/blob/DEV_0.1.0/docs/platforms.md).
This branch hosts the [Pages deployment workflow](https://github.com/YD359Team/MdlVisZF/actions/workflows/demo.yml).

[MIT license](LICENSE)
