#!/usr/bin/env bash
# One-time (and safe to re-run) local setup on the machine that runs Ansible:
#   - Python venv with ansible-core and the Windows collections
#   - zig (from PyPI) to cross-compile the NuvioDeck keyboard-fix DLLs into files/build/
#   - files/bootstrap-newpc.ps1 with your SSH public key baked in
set -euo pipefail
cd "$(dirname "$0")"

if [ ! -x .venv/bin/ansible-playbook ]; then
  python3 -m venv .venv
  .venv/bin/pip -q install --upgrade pip
fi
.venv/bin/pip -q install -r requirements.txt
.venv/bin/ansible-galaxy collection install -r requirements.yml -p collections >/dev/null

# NuvioDeck keyboard fix (stand-in xinput1_4.dll + winmm.dll). Set GATE_LOG=1 for a diagnostic build.
src=files/apps/nuviodeck-gate
mkdir -p files/build
log_flag=${GATE_LOG:+-DGATE_LOG}
zig() { .venv/bin/python -m ziglang "$@"; }
zig cc -target x86_64-windows-gnu -shared -O2 $log_flag -o files/build/xinput1_4.dll "$src/xinput_gate.c" "$src/xinput1_4.def" -luser32 -lkernel32
zig cc -target x86_64-windows-gnu -shared -O2 $log_flag -o files/build/winmm.dll "$src/winmm_gate.c" "$src/winmm.def" -luser32 -lkernel32
rm -f files/build/*.lib files/build/*.pdb

pub=${SSH_PUBKEY:-$HOME/.ssh/id_ed25519.pub}
[ -f "$pub" ] || pub=$HOME/.ssh/id_rsa.pub
[ -f "$pub" ] || { echo "No SSH public key found (set SSH_PUBKEY=path/to/key.pub)" >&2; exit 1; }
key=$(cat "$pub")
sed "s|__PUBKEY__|$key|" files/scripts/bootstrap-newpc.ps1.in > files/bootstrap-newpc.ps1

mkdir -p private
[ -f private/inventory.ini ] || { cp inventory.example.ini private/inventory.ini; echo "Created private/inventory.ini from the example - edit it for your source PC."; }
echo "Ready."
echo "  New-PC bootstrap script: $(pwd)/files/bootstrap-newpc.ps1"
echo "  Keyboard-fix DLLs:       $(pwd)/files/build/"
