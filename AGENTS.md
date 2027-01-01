# MdlVisZF

- Use .NET 10, nullable reference types and file-scoped namespaces.
- Keep parsing and document operations independent of ZeppelinForms, Windows and graphics APIs.
- Use ZeppelinForms 0.23 for the shared UI. Keep form code focused on interaction. Check Windows, Linux, macOS and browser builds for shared changes. Keep local paths and external DLLs optional.
- Preserve chunk order, repeated tags and unknown data. Report invalid ranges before allocating payloads.
- Keep the original Delphi archive and game assets outside the repository. Use synthetic fixtures.
- Run the checks and Release build from README.md. Document any untested UI or format behavior.

## Interaction design

- Read docs/interaction.md before changing user workflows. Use Blender as the starting point for familiar 3D tasks. Treat Delphi MDLvis as evidence of user needs and file behavior.
- Compare alternatives by task completion, discoverability, reversibility and preservation of context. Document deliberate differences and the user benefit.
- Keep obvious actions visible and offer shortcuts for frequent tasks. Preserve camera and selection across inspection changes wherever meaningful.
