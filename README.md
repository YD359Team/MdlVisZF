# MdlVisZF

**[Open the interactive demo](https://yd359team.github.io/MdlVisZF/)** · [Development branch](https://github.com/YD359Team/MdlVisZF/tree/DEV_0.1.0) · [Preview downloads](https://github.com/YD359Team/MdlVisZF/actions/workflows/ci.yml)

MdlVisZF is an independent Warcraft III model editor in development using C#, .NET 10 and ZeppelinForms 0.22.
The current preview inspects binary MDX files and displays static wireframes. You can move a geoset, undo or redo the move, and export a separate MDX geometry copy.

The demo opens with two synthetic crystals. Click a crystal to see its material and texture references.
Try **Next LOD** to compare detail levels. Choose **Open MDX** to inspect a local model and **Reload demo** to return.
For a quick test, select the left crystal, set X to 0.25 and click **Move**. Try **Undo**, **Redo** and **Export MDX copy**.

**Experimental export** changes vertex positions only. Bounds, skeletons, animation, collisions and other detail levels stay unchanged. Editing is limited to 64 MiB per file. Export before closing or refreshing the page.

Files stay in your browser. The web version does not load external DLLs.

The development branch contains the editor, tests and [build instructions](https://github.com/YD359Team/MdlVisZF/blob/DEV_0.1.0/docs/platforms.md).
This branch hosts the [Pages deployment workflow](https://github.com/YD359Team/MdlVisZF/actions/workflows/demo.yml).

[MIT license](LICENSE)
