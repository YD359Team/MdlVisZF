# Building a portable library

Use a ZIP with paths relative to the Warcraft art root, without a wrapper
directory. Attach it once per editor session on any host. A different ZIP
replaces it. No files are extracted to disk by the resolver. Both ZIP size
and total uncompressed texture bytes are limited to 32 MiB, with at most
8192 entries. Unsupported or missing images retain solid shading. A manual
override always wins. Opening a new model clears manual overrides.

## Optional .NET 10 importer

The standalone tool accepts explicit paths to native readers. Supply a trusted library matching
your OS and architecture and a local archive or CASC storage root. Examples
from the repository root (replace paths with your own):

```sh
dotnet run --project tools/TexturePack -c Release -- mpq /libs/libstorm.so /games/War3.mpq classic.zip unit.mdx building.mdx
dotnet run --project tools/TexturePack -c Release -- casc-hd /libs/libcasc.so /games/WarcraftIII reforged.zip unit-hd.mdx
```

Use [StormLib](https://github.com/ladislav-zezula/StormLib) for MPQ or
[CascLib](https://github.com/ladislav-zezula/CascLib) for CASC. On Windows
use Unicode StormLib and narrow-path CascLib DLLs. Use ASCII storage paths
with narrow builds. No libraries, archives, credentials or game files ship
with the tool. It reads one source per run. MPQ patch chains and online
downloads are unsupported. Use `casc` for SD or `casc-hd` to try
`war3.w3mod/_hd.w3mod` before `war3.w3mod` and the storage root.
For each input model, only named BLP/DDS references in TEXS are requested.
The tool preserves compressed texture formats, so a match may still use an
unsupported codec. Output must be new. Exit 3 means partial success with
missing paths on stderr. Exit 1 means failure, 2 means usage error.
Native compatibility with actual game installations is experimental.

## Self-contained browser build

Follow the [browser build steps](platforms.md) and add
`-p:MdlVisTexturePack=/absolute/path/to/art.zip` to the browser publish command.
This embeds the pack in the app and makes it available at startup without
additional requests. Anyone who can access the site can obtain its contents.
Only publish assets you have permission to distribute. The public demo uses
synthetic artwork. Do not commit local texture packs or game archives.

## Desktop installation folders

Open **Game files** next to Outliner. Select either or both folders. **Clear**
forgets only the selected path. Settings live in `MdlVisZF/folders.json` under
the current user's LocalApplicationData directory. **Refresh textures** retries
the current model without reopening it. The browser has no game folder controls.

1. Manual overrides and embedded demo images win, then the session ZIP.
2. For MDX 800 search Classic then Reforged SD. For newer MDX versions search
   Reforged (including the HD root) then Classic. For models opened from CASC, the selected SD or HD mount takes priority over this heuristic.
3. Inside each selected root check loose files first by full game-relative
   path. Skip linked components. Classic checks War3Patch.mpq, War3xLocal.mpq,
   War3x.mpq and War3.mpq in that order, then other top-level MPQs alphabetically, as independent archives. Choose the
   Reforged root containing .build.info or Data. CASC patching, locale-specific
   overrides and online retrieval are outside the editor's scope.
4. Missing diffuse maps are requested before normal, ORM and emissive maps. Unsupported images use
   the next available source or solid shading. Properties shows the source.
   The 64 MiB decoded preview limit still applies.

Desktop CI builds ship native readers. Local source builds can use loose files
alone. For archive support use the pinned versions in the archive-readers
action. Put StormLib.dll and CascLib.dll (both Unicode) or libstorm.so and
libcasc.so beside the desktop executable. On macOS put universal libstorm.dylib
and libcasc.dylib in Contents/Frameworks before signing. Readers are loaded
only from the application, never from a selected game folder.

## Browsing game models

**Game files → Browse game models** shows named MDX entries in local MPQs and
CASC. **Rescan** refreshes the catalog after updates. The editor reads names
and unit metadata in the background, then reads the chosen MDX on demand
(up to 128 MiB). No model is extracted to disk. Save an edited copy separately.

**Units only** includes paths under Units and references from Units/UnitUI.slk
and Units/UnitSkin.txt when available. Missing MPQ listfile names can sometimes
be recovered by probing these references. Unnamed entries without a known
path may be absent. An indexed CASC file may lack local data. An open error
leaves the existing document in place if archive reading or MDX indexing fails.

For recent Reforged files the reader accepts the subtexture layout from 1100
onward and wide SKIN entries from 1400. See the [MDX format notes](https://github.com/FernandoS27/WhiteoutLib/blob/master/docs/MDX_FILE_FORMAT_SPECIFICATION.md).
The DDS preview accepts RGB/BGR24, RGBA/BGRA32, DX10 BC1/2/3 and BC7, with BC7 decoded by
[BCnEncoder.Net](https://github.com/Nominom/BCnEncoder.NET). Large compressed
textures can use a smaller stored mip within the existing preview budget.
Game folders divide remaining memory among pending maps when choosing compressed DDS mips.
Game files distinguishes missing paths from decode errors and memory limits.
A TGA or extensionless texture reference can resolve to BLP or DDS by stem.

Reforged model references ending in .tif or .tiff identify source artwork.
The editor and importer try the same path with .dds and then .blp. This does
not require a TIFF decoder. An SD asset opened from CASC searches SD first,
then the HD mount for unresolved textures. Game files reports the matched
filename and source. ZIP packs should contain the compiled DDS or BLP files.

On desktop a failed direct CASC lookup triggers a cached inventory of DDS and
BLP names. The editor checks mount-relative paths, then distinct filenames,
preferring the selected edition at each stage. Ambiguous names within one
edition are skipped. Rescan rebuilds the inventory on the next miss. Hover
the asset preview footer for resolved entries and remaining errors.
The synthetic FleshGolem test uses a relocated file and an ambiguous sample
name. It cannot establish what a particular Warcraft build stores locally.
