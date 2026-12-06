#!/usr/bin/env bash
# Builds dist/my-console-<VERSION>.zip (the committed repo + the NuvioDeck keyboard-fix DLLs) and, with
# GITHUB_TOKEN set, publishes it as release v<VERSION>. Bump VERSION, commit and push first.
#   tools/release.sh            build only
#   GITHUB_TOKEN=... tools/release.sh            published as a pre-release while my-console is in beta (PRERELEASE=false: a full release)
# GATE_LOG=1 builds the DLLs with logging to C:\Users\Public\nuvio-gate.log.
set -euo pipefail
cd "$(dirname "$0")/.."
ver=$(cat VERSION)
repo=$(sed -nE "s/^ *repo *= *'([^']+)'.*/\1/p" defaults.psd1)
[ -z "$(git status --porcelain --untracked-files=no)" ] || echo "note: uncommitted changes are not in the zip" >&2

[ -x .venv/bin/python ] || python3 -m venv .venv
.venv/bin/pip -q install ziglang
src=files/apps/nuviodeck-gate
mkdir -p files/build dist
for dll in xinput1_4:xinput_gate winmm:winmm_gate; do
  .venv/bin/python -m ziglang cc -target x86_64-windows-gnu -shared -O2 ${GATE_LOG:+-DGATE_LOG} \
    -o "files/build/${dll%%:*}.dll" "$src/${dll##*:}.c" "$src/${dll%%:*}.def" -luser32 -lkernel32
done
.venv/bin/python -m ziglang cc -target x86_64-windows-gnu -shared -O2 -o files/build/mpv-passthrough.dll \
  files/apps/nuviodeck-passthrough/mpv_passthrough.c -lpsapi
rm -f files/build/*.lib files/build/*.pdb

zip=dist/my-console-$ver.zip
git archive --format=zip -o "$zip" HEAD
python3 -I -c "import sys,zipfile; z=zipfile.ZipFile(sys.argv[1],'a'); [z.write(f) for f in sys.argv[2:]]" "$zip" files/build/xinput1_4.dll files/build/winmm.dll files/build/mpv-passthrough.dll
echo "built $zip"

[ -n "${GITHUB_TOKEN:-}" ] || exit 0
api() { curl -fsS -H "Authorization: Bearer $GITHUB_TOKEN" -H 'Accept: application/vnd.github+json' "$@"; }
sha=$(git rev-parse HEAD)
rel=$(api -X POST "https://api.github.com/repos/$repo/releases" \
  -d "{\"tag_name\":\"v$ver\",\"target_commitish\":\"$sha\",\"name\":\"my-console $ver\",\"generate_release_notes\":true,\"prerelease\":${PRERELEASE:-true}}")
id=$(printf '%s' "$rel" | python3 -I -c 'import json,sys; print(json.load(sys.stdin)["id"])')
api -X POST -H 'Content-Type: application/zip' --data-binary @"$zip" \
  "https://uploads.github.com/repos/$repo/releases/$id/assets?name=$(basename "$zip")" >/dev/null
echo "published v$ver: https://github.com/$repo/releases/tag/v$ver"
