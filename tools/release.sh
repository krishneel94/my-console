#!/usr/bin/env bash
# Releases VERSION: tags origin/main, waits for the Release workflow's draft, checks the zip holds exactly the tagged
# files plus the three DLLs (rebuilt here, byte for byte), signs it with the release key and publishes it as a pre-release.
#   GITHUB_TOKEN=... tools/release.sh        (key: ~/.ssh/my-console-release, or RELEASE_KEY=path)
set -euo pipefail
cd "$(dirname "$0")/.."
ver=$(cat VERSION); tag=v$ver
repo=$(sed -nE "s/^ *repo *= *'([^']+)'.*/\1/p" defaults.psd1)
key=${RELEASE_KEY:-$HOME/.ssh/my-console-release}
auth=(-H "Authorization: Bearer $GITHUB_TOKEN")
api() { curl -fsS "${auth[@]}" -H 'Accept: application/vnd.github+json' "https://api.github.com/repos/$repo/$1" "${@:2}"; }

git fetch -q origin main
[ "$(git rev-parse HEAD)" = "$(git rev-parse origin/main)" ] || { echo "HEAD is not origin/main" >&2; exit 1; }
git ls-remote --exit-code -q origin "refs/tags/$tag" >/dev/null || { git tag "$tag" && git push -q origin "$tag"; }   # a rerun reuses the tag

echo "waiting for the Release workflow..."
for _ in $(seq 90); do
  rel=$(api "releases?per_page=10" | python3 -I -c "import json,sys; r=[x for x in json.load(sys.stdin) if x['tag_name']=='$tag' and x['assets']]; print(json.dumps(r[0]) if r else '')")
  [ -n "$rel" ] && break; sleep 10
done
[ -n "$rel" ] || { echo "no draft for $tag" >&2; exit 1; }
id=$(python3 -I -c 'import json,sys; print(json.loads(sys.argv[1])["id"])' "$rel")
asset=$(python3 -I -c 'import json,sys; print(json.loads(sys.argv[1])["assets"][0]["url"])' "$rel")

work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
zip=$work/my-console-$ver.zip
curl -fsSL "${auth[@]}" -H 'Accept: application/octet-stream' -o "$zip" "$asset"
git archive --format=zip -o "$work/tag.zip" "$tag"
tools/build-dlls.sh
python3 -I - "$zip" "$work/tag.zip" <<'PY'
import sys, zipfile
rel, tag = (zipfile.ZipFile(p) for p in sys.argv[1:3])
want = {n: tag.read(n) for n in tag.namelist()}
for d in ('mpv-passthrough', 'winmm', 'xinput1_4'):
    want[f'files/build/{d}.dll'] = open(f'files/build/{d}.dll', 'rb').read()
bad = sorted(n for n in set(want) | set(rel.namelist()) if n not in want or n not in rel.namelist() or rel.read(n) != want[n])
if bad: sys.exit(f'zip differs from the tag: {bad}')
PY
# the signature covers the zip's sha256 (Windows' ssh-keygen stalls reading a large file on stdin)
sha256sum "$zip" | cut -d' ' -f1 | tr -d '\n' > "$work/sha"
ssh-keygen -q -Y sign -f "$key" -n my-console "$work/sha" && mv "$work/sha.sig" "$zip.sig"
curl -fsS "${auth[@]}" -H 'Content-Type: application/octet-stream' --data-binary @"$zip.sig" \
  "https://uploads.github.com/repos/$repo/releases/$id/assets?name=$(basename "$zip").sig" >/dev/null
api "releases/$id" -X PATCH -d '{"draft":false,"prerelease":true}' >/dev/null
echo "published $tag: https://github.com/$repo/releases/tag/$tag"
