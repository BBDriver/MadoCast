#!/usr/bin/env bash
# 使い方: list-packages.sh <runtime-files.txt>
# 同梱したファイル（実測一覧）の持ち主の MSYS2 パッケージを調べ、名前・版・ライセンスを Markdown の表で標準出力に書く。
# build.yml が THIRD-PARTY-NOTICES.md の末尾に足す（内部設計 10 章「公開物」、GPL-3.0）。
set -euo pipefail

LIST="$1"
PREFIX="${MINGW_PREFIX:-/ucrt64}"

declare -A pkgs=()
unowned=()
while IFS= read -r rel; do
  rel="${rel%$'\r'}"
  [[ -z "$rel" || "$rel" == \#* || "$rel" == "bin/uxplay.exe" ]] && continue
  if owner="$(pacman -Qqo "$PREFIX/$rel" 2>/dev/null)"; then
    pkgs["$owner"]=1
  else
    unowned+=("$rel")
  fi
done < "$LIST"

echo "| パッケージ | 版 | ライセンス |"
echo "| --- | --- | --- |"
for p in $(printf '%s\n' "${!pkgs[@]}" | sort); do
  version="$(pacman -Q "$p" | awk '{print $2}')"
  license="$(LC_ALL=C pacman -Qi "$p" | sed -n 's/^Licenses *: *//p' | sed 's/  */ /g')"
  echo "| $p | $version | $license |"
done

if ((${#unowned[@]})); then
  echo
  echo "持ち主のパッケージが分からなかったファイル: ${unowned[*]}"
fi
