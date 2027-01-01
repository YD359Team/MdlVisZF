#!/usr/bin/env bash
set -eu
xvfb-run -a bash -ec '
  ZF_LINUX_BACKEND=x11 "$1/MdlVisZF.Linux" GeometryDemo.mdx &
  pid=$!
  trap "kill $pid || true" EXIT
  timeout 40 xdotool search --sync --onlyvisible --name "GeometryDemo.mdx"
  sleep 2
  kill -0 $pid' bash "$1"
