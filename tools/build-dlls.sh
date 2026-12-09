#!/usr/bin/env bash
# Builds files/build/{xinput1_4,winmm,mpv-passthrough}.dll for NuvioDeck with a pinned Zig. GATE_LOG=1 logs to
# C:\Users\Public\nuvio-gate.log.
set -euo pipefail
cd "$(dirname "$0")/.."
[ -x .venv/bin/python ] || python3 -m venv .venv
.venv/bin/pip -q install --require-hashes -r /dev/stdin <<'REQ'
ziglang==0.17.1 --hash=sha256:ea6cc5d87b033cf0aedfbc8f9549a908cae6c50ac31f1698188fa48a74524b54
REQ
cc() { .venv/bin/python -m ziglang cc -target x86_64-windows-gnu -shared -O2 -s "$@"; }   # -s: no debug info, which carries the build path
src=files/apps/nuviodeck-gate
mkdir -p files/build
for dll in xinput1_4:xinput_gate winmm:winmm_gate; do
  cc ${GATE_LOG:+-DGATE_LOG} -o "files/build/${dll%%:*}.dll" "$src/${dll##*:}.c" "$src/${dll%%:*}.def" -luser32 -lkernel32
done
cc -o files/build/mpv-passthrough.dll files/apps/nuviodeck-passthrough/mpv_passthrough.c -lpsapi
rm -f files/build/*.lib files/build/*.pdb
