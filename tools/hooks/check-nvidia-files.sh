#!/bin/bash
# Refuses NVIDIA SDK files: the DLSS SDK and its model libraries are licensed for the player's own machine and are never
# committed (docs/dlss-ray-reconstruction.md; the setup script fetches them there). Fails on any path whose file name is
# nvsdk_ngx*, libnvsdk_ngx*, libnvidia-ngx* or nvngx_* (any case).
#   check-nvidia-files.sh            checks the staged files (pre-commit)
#   check-nvidia-files.sh --tracked  checks every tracked file (CI)
if [ "$1" = "--tracked" ]; then list() { git ls-files -z; }
else list() { git diff --cached --name-only --diff-filter=ACMR -z; }; fi
bad=0
list | {
  while IFS= read -r -d '' f; do
    case "$(basename -- "$f" | tr 'A-Z' 'a-z')" in
      nvsdk_ngx*|libnvsdk_ngx*|libnvidia-ngx*|nvngx_*) echo "NVIDIA SDK files must not be committed: $f"; bad=1 ;;
    esac
  done
  exit $bad
}
