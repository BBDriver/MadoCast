#!/usr/bin/env bash
# 使い方: collect-engine.sh <uxplay.exe> <runtime-files.txt> <出力先 engine フォルダ>
# 実測一覧（runtime-files.txt）に載ったファイルだけを MSYS2 UCRT64 から集める（内部設計 9 章 手順 4・5）。
#  - 一覧にあるのに見つからないファイルがあれば失敗する（MSYS2 の更新で DLL 名が変わったときなど）
#  - 集めたファイルが使う DLL のうち、一覧に漏れたものがあれば失敗する（一覧の書き忘れを防ぐ）
set -euo pipefail

UXPLAY="$1"
LIST="$2"
OUT="$3"
PREFIX="${MINGW_PREFIX:-/ucrt64}"

mkdir -p "$OUT"

missing=()
count=0
# Windows で checkout すると CRLF になることがあるので \r を落とす
while IFS= read -r rel; do
  rel="${rel%$'\r'}"
  [[ -z "$rel" || "$rel" == \#* ]] && continue
  if [[ "$rel" == "bin/uxplay.exe" ]]; then
    src="$UXPLAY"
  else
    src="$PREFIX/$rel"
  fi
  if [[ ! -f "$src" ]]; then
    missing+=("$rel")
    continue
  fi
  mkdir -p "$OUT/$(dirname "$rel")"
  cp "$src" "$OUT/$rel"
  count=$((count + 1))
done < "$LIST"

if ((${#missing[@]})); then
  echo "::error::runtime-files.txt にあるのに見つからないファイルが ${#missing[@]} 件あります"
  printf '  %s\n' "${missing[@]}"
  exit 1
fi
echo "collected: $count files"

# 漏れの検査: 集めた exe・DLL のインポート表に載った DLL のうち、UCRT64 のもの（$PREFIX/bin にあるもの）が
# すべて engine/bin にそろっているか。ldd は DLL を実際に読み込むため PATH の状態で結果が変わるので、
# 読み込まずに PE のインポート表を読む objdump -p を使う（集めた全ファイルを見るので直接の依存だけで足りる）
OBJDUMP="${OBJDUMP:-objdump}"
leaks=()
declare -A seen=()
while IFS= read -r -d '' f; do
  while read -r name; do
    key="${name,,}"
    [[ -n "${seen[$key]:-}" ]] && continue
    seen[$key]=1
    [[ -f "$PREFIX/bin/$name" ]] || continue   # Windows のシステム DLL など
    [[ -f "$OUT/bin/$name" ]] || leaks+=("bin/$name  (needed by ${f#$OUT/})")
  done < <("$OBJDUMP" -p "$f" | sed -n 's/^[[:space:]]*DLL Name: //p' | tr -d '\r')
done < <(find "$OUT" -type f \( -iname '*.exe' -o -iname '*.dll' \) -print0)

if ((${#leaks[@]})); then
  echo "::error::runtime-files.txt に漏れている DLL が ${#leaks[@]} 件あります（一覧に足すこと）"
  printf '  %s\n' "${leaks[@]}"
  exit 1
fi
echo "dependency check: OK"
