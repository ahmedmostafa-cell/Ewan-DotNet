#!/usr/bin/env bash
# Copies the images from one folder to the paths the API reads.
# Usage: ./place-images.sh <folder-with-images> <StorageRoot> [images.csv]
set -euo pipefail
src=${1:?folder with images}
root=${2:?StorageRoot}
list=${3:-"$(dirname "$0")/images.csv"}
copied=0 missing=0
while IFS=, read -r name dest _; do
  if [[ -f "$src/$name" ]]; then
    mkdir -p "$root/public/$(dirname "$dest")"
    cp "$src/$name" "$root/public/$dest"
    copied=$((copied + 1))
  else
    missing=$((missing + 1))
  fi
done < <(tail -n +2 "$list")
echo "copied: $copied, missing: $missing"
