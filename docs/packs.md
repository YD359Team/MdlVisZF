# Building a portable library

Use a ZIP with paths relative to the Warcraft art root, without a wrapper
directory. Attach it once per editor session on any host. A different ZIP
replaces it. No files are extracted to disk by the resolver. Both ZIP size
and total uncompressed texture bytes are limited to 32 MiB, with at most
8192 entries. Unsupported or missing images retain solid shading. A manual
override always wins. Opening a new model clears manual overrides.

## Optional .NET 10 importer

Only the standalone tool loads native code. Supply a trusted library matching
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
