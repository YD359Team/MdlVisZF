#!/usr/bin/env bash
set -eu
version=$(sed -n 's|.*<ZeppelinFormsVersion>\([^<]*\)</ZeppelinFormsVersion>.*|\1|p' Directory.Build.props)
if [[ -z "$version" ]] || ! grep -Fq "<Version>$version</Version>" .zf/Directory.Build.props; then
    echo "Expected ZeppelinForms $version in .zf. See docs/platforms.md." >&2
    exit 1
fi
grep -Fq 'export function presentTile(' .zf/src/ZeppelinForms.Browser/zf.js
root=src/MdlVisZF.Browser/wwwroot
grep -Fq "./zf.js?v=$version" "$root/main.js" || {
    echo "Update the zf.js cache key in main.js to $version." >&2
    exit 1
}
cp .zf/src/ZeppelinForms.Browser/zf.js "$root/"
cp ".zf/examples/ZF Wasm/wwwroot/fonts/Inter-Regular.ttf" "$root/"
cp ".zf/examples/ZF Wasm/zf_webgl.cpp" src/MdlVisZF.Browser/
