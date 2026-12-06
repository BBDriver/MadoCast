#!/usr/bin/env bash
# 使い方: collect-engine.sh <uxplay.exe> <出力先>
# uxplay.exe・全 GStreamer プラグイン・gst-plugin-scanner と、それらが使う
# UCRT64 の DLL をすべて集める（検証用。製品版は実測一覧で絞る）
set -euo pipefail

UXPLAY="$1"
OUT="$2"
PREFIX="${MINGW_PREFIX:-/ucrt64}"

mkdir -p "$OUT/bin" "$OUT/lib/gstreamer-1.0" "$OUT/libexec/gstreamer-1.0"

cp "$UXPLAY" "$OUT/bin/"
cp "$PREFIX"/lib/gstreamer-1.0/*.dll "$OUT/lib/gstreamer-1.0/"
cp "$PREFIX"/libexec/gstreamer-1.0/gst-plugin-scanner.exe "$OUT/libexec/gstreamer-1.0/"

# 依存 DLL を、増えなくなるまで繰り返したどる
declare -A seen=()
queue=("$OUT/bin/uxplay.exe" "$OUT/libexec/gstreamer-1.0/gst-plugin-scanner.exe" "$OUT"/lib/gstreamer-1.0/*.dll)
while ((${#queue[@]})); do
  f="${queue[0]}"; queue=("${queue[@]:1}")
  # ldd の出力のうち UCRT64 配下のものだけを拾う（Windows のシステム DLL は除外）
  while read -r dep; do
    name="$(basename "$dep")"
    [[ -n "${seen[$name]:-}" ]] && continue
    seen[$name]=1
    cp "$dep" "$OUT/bin/"
    queue+=("$OUT/bin/$name")
  done < <(ldd "$f" | awk '{print $3}' | grep -i "^$PREFIX/bin/" || true)
done

echo "plugins: $(ls "$OUT/lib/gstreamer-1.0" | wc -l)"
echo "dlls in bin: $(ls "$OUT/bin" | wc -l)"
