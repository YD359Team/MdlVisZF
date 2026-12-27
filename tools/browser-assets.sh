#!/usr/bin/env bash
set -eu
root=src/MdlVisZF.Browser/wwwroot
cp .zf/src/ZeppelinForms.Browser/zf.js "$root/"
cp ".zf/examples/ZF Wasm/wwwroot/fonts/Inter-Regular.ttf" "$root/"
cp ".zf/examples/ZF Wasm/wwwroot/fonts/OFL.txt" "$root/"
