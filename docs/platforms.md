# Running the preview

Install the .NET 10 SDK. Run commands from the repository root. The main solution
builds the Windows host, core, example and checks. Other hosts have their own project
files so Windows contributors can build without Apple and WebAssembly workloads.
SharedUI.props links the same editor files into the other hosts.

## Windows and Linux

```sh
dotnet run --project src/MdlVisZF.Desktop -c Release
# On Linux instead
dotnet run --project src/MdlVisZF.Linux -c Release
```

Either executable accepts a local MDX path. The Linux host selects X11 or Wayland.
Set ZF_LINUX_BACKEND=x11 to force X11. CI exercises X11 with Xvfb.

### NativeAOT previews

The standard desktop builds support loading plugin and analyzer DLLs. The
additional **MdlVisZF-win-x64-nativeaot** and **MdlVisZF-linux-x64-nativeaot**
builds omit the DLL loader. Both use the same editor and game file settings.
Run the matching command on each OS with the .NET NativeAOT toolchain installed.

```sh
dotnet publish src/MdlVisZF.Desktop -c Release -r win-x64 -p:PublishAot=true -o native
dotnet publish src/MdlVisZF.Linux -c Release -r linux-x64 -p:PublishAot=true -o native
```

## Apple and browser build inputs

Use the pinned ZeppelinForms 0.23.0 source for the experimental Apple project, browser
interop module and Inter font. The clone is a local build dependency.

```sh
git clone https://github.com/YD359Team/ZeppelinForms-solution.git .zf
git -C .zf checkout --detach 9fb4db39323ad2dbfd70a495bd91eda5ec529e0a
```

## Browser

The [live demo](https://yd359team.github.io/MdlVisZF/) updates after a successful Browser preview run on main, independently of the desktop builds. The Demo workflow in main promotes the browser artifact after checking its commit against the current branch head. The verify job checks version.txt and exercises the same Chromium flow on the deployed site. To retry deployment, run Demo from main after a successful browser build. Pull requests cannot deploy.

```sh
dotnet workload install wasm-tools
bash tools/browser-assets.sh
dotnet publish src/MdlVisZF.Browser -c Release -o preview
dotnet build samples/ChunkStats -c Release
dotnet run --project tests/Checks -c Release -- samples/ChunkStats/bin/Release/net10.0/ChunkStats.dll preview/wwwroot/GeometryDemo.mdx
python3 -m http.server 8080 --bind 127.0.0.1 --directory preview/wwwroot
```

Release publishes use WebAssembly AOT. The SkiaSharp and HarfBuzzSharp
wrappers use the interpreter as in the ZF sample. The Skia backend runs with
them to support large wireframes and curve plots. The editor, model code
and WebGL renderer still use AOT. For faster local builds, add
`-p:RunAOTCompilation=false` to the publish command.

For a downloaded browser artifact, run the server in the folder containing index.html
without the --directory argument. Visit http://127.0.0.1:8080/ in Chromium.
The app reads files into browser memory. It does not upload models or run external DLLs.
Large files can exhaust browser memory. A static host must serve .wasm as application/wasm.

## macOS

Use macOS 15+, Xcode and the .NET 10 Apple workloads. The referenced framework
project targets both macOS and iOS. The editor targets macOS only.

```sh
dotnet workload install macos ios
dotnet build src/MdlVisZF.Mac -c Release -t:Run
# Optional NativeAOT preview on Apple silicon. Use x64 on Intel.
dotnet publish src/MdlVisZF.Mac -c Release -p:MacAotArchitecture=arm64
```

Use the Pointer button to navigate with a trackpad. ZeppelinForms creates and
manages AppKit windows via `ApplePlatform.CreateDesktop()`. The universal
preview keeps the managed runtime and supports external plugins.
This development build has no Developer ID signing or notarization. If your Mac blocks
the downloaded app, build it from source. CI checks both binary architectures and launches the app on the selected runner.

### macOS preview builds

[macOS preview](https://github.com/YD359Team/MdlVisZF/actions/workflows/mac-preview.yml)
runs separately from Windows and Linux CI. A push that changes the Mac host,
shared project settings, archive build or macOS workflow requests a fresh build.
Pull requests also cover shared application code. Routine development pushes
leave the current macOS job alone. For a particular revision, choose **Run workflow**,
select the branch and pick macos-15 or macos-26. GitHub shows this button once
the workflow is on the default branch. The artifact is **MdlVisZF-mac-universal**.
After uploading that archive, preview jobs build a separate NativeAOT app for
the runner's architecture and repeat the window and frame checks. This second
build skips the DLL loader. The 30-minute job limit applies to runner execution. Queue time depends on
GitHub-hosted capacity.

## Rendering checks for ZeppelinForms 0.23.0

Each viewport reuses its own WritableBitmap, depth buffer, projected points
and optional outline mask. Desktop and default Canvas rasterize on the CPU. Resize
both split panes, switch between wire and textured modes, and scrub a clip
to check for stale pixels. Compare allocation rates after warm-up at fixed
viewport size. Both the 3D viewport and UV editor pass projected points and MDX indices
to DrawWireframe. UV markers use FillRectangles and reuse the projection buffer.
UV coverage draws indexed triangles via DrawTexturedTriangles16. The 3D viewport
keeps its own depth test and perspective-correct interpolation. UV and paint
use Camera2D for rendering and hit testing.

The paint dialog and UV editor share one WritableBitmap. A stroke and its undo
refresh only the affected rectangle when the source matches. Model pixels
keep straight alpha for sampling and file export. The display copy uses
premultiplied RGBA. Try a short stroke on a transparent texture, undo it,
then reopen Paint. A right press during a left drag or a browser blur should
discard the unfinished stroke. Releasing middle drag over a toolbar should
end panning.

Keep the browser package and the source of zf.js at the same release.
The asset script checks the ZF version, presentTile export and import cache
key. CI builds the Canvas-only NuGet path and publishes the WebGL-capable
source build with the same JavaScript bridge. To check upstream pointer
and partial repaint behavior locally, run the following from the root.

```sh
(cd .zf && node --test tests/browser/pointer.test.mjs tests/browser/present.test.mjs)
```

For the experimental ZeppelinForms GLES backend append `?webgl2` to the
demo URL. The pinned ZF checkout supplies the native bridge via
`tools/browser-assets.sh`. Canvas remains the default and the fallback
when context creation fails. WebGL2 draws indexed MDX triangles in a separate context with depth testing,
perspective-correct UVs and per-fragment lighting. It reads back RGBA for
the ZF viewport, selection outline and contact shadow. Animation and skinning
still run on the CPU. Weight Paint uses the CPU depth buffer. The editor
falls back to CPU rendering on a context or shader failure. A 32 MiB cache holds index and UV buffers for up to 1024 geosets.
Positions still stream on each rendered frame. Changed texture rectangles
use texSubImage2D. Skipping one or more revisions triggers a complete texture
refresh. Readback cost still depends on viewport size and hardware.
Use `-p:UseZfWebGl=false` for a Canvas-only browser build.

## Measuring paint overhead

Run `dotnet run --project tests/PaintBench -c Release` on .NET 10. The Linux
CI job runs the same check. Each case stamps a radius-8 brush twelve times at
the center of an opaque 2048 × 2048 texture, alternating two colors. The
baseline simulates the 0.2.0 full undo snapshots and two full display copies
with the same brush algorithm. The second case uses patch history and a shared
WritableBitmap with an independent texture per stroke. The third uses the
modal editor's private working image, copied once on first edit. Allocations
after the first stroke are measured separately. The benchmark reports the median of three warmed
runs, managed allocations per stamp on the current thread and retained pixel
payloads. It excludes drawing, renderer uploads, input events and file I/O.
Timing is informational. Pixel equality, undo and patch sizes are assertions.

## Application artwork

The repository logo is the original transparent WebP in `assets`. Run
`node tools/icons.mjs` with ImageMagick 7 to regenerate ICO, ICNS and PNG sizes.
All generated files are checked in, so builds need no image tools.

On Linux the desktop shell looks up the app ID in the installed desktop entries.
If the extracted application directory is on PATH, run these commands there
to register the launcher for your account.

```sh
data="${XDG_DATA_HOME:-$HOME/.local/share}"
install -Dm644 MdlVisZF.Linux.png "$data/icons/hicolor/512x512/apps/MdlVisZF.Linux.png"
install -Dm644 MdlVisZF.Linux.desktop "$data/applications/MdlVisZF.Linux.desktop"
```

## Publishing or repairing a macOS release

The release job publishes Windows, Linux and web independently. **Publish macOS**
then checks for a tested universal ZIP from a successful macOS preview (push or
manual) or an older CI push on the tag commit or the merged second parent. The latter must have identical files apart
from CI orchestration and the same Mac build steps. The runner label may differ.
When no eligible archive remains, automatic publication uses macos-26 for the
tag build so it can run separately from macos-15 previews. The workflow builds the exact tag commit,
checks both architectures, verifies the signature and launches the native app.

For an existing release, open [Publish macOS](https://github.com/YD359Team/MdlVisZF/actions/workflows/mac-release.yml)
and choose **Run workflow** on **main**. Enter the existing tag (e.g. v0.3.0).
Use **rebuild** to bypass a missing or damaged CI artifact. Select macos-26
if macos-15 has a long queue, or vice versa. A main push with the exact commit
subject and message `Recover macOS v0.3.0` also starts recovery for that tag.
The uploader never replaces existing release files. If the ZIP is already
published it verifies its structure and checksum and uploads only a missing
checksum. Inspect any mismatched file before taking further action.

## Animation and scene lifetime checks

The Release checks compare playback matrices and deformed vertices with
independent pose snapshots for Classic and HD meshes, including MDX 1800.
The playback benchmark samples 128 nodes and repeats six HD vertices 4,000
times per frame. It measures managed allocations after warmup and reports
median batch times. It excludes drawing, texture uploads and the UI.

After generating GeometryDemo.mdx with the checks, run the Linux scene test
from the repository root with Xvfb installed.

```sh
ZF_LINUX_BACKEND=x11 xvfb-run -a dotnet run --project tests/SceneChecks -c Release -- GeometryDemo.mdx
```

The test alternates the textured demo and an animated cube in one window,
then opens an empty document. Weak references detect retained documents,
rigs, assets, meshes and textures after collection. This does not measure
native GPU memory or the game archive cache.
