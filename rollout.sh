#!/usr/bin/env bash
# One-command rollout of the controller stack to a new Windows PC.
#
#   ./rollout.sh <pc-ip-or-name> <ssh-admin-user> [desktop-user] [extra ansible-playbook args]
#
#   pc-ip-or-name   new PC (must have run files/bootstrap-newpc.ps1 once)
#   ssh-admin-user  admin account to SSH in as
#   desktop-user    account that signs in and uses the controller (default: same as ssh user)
#                   must have signed in on that PC at least once
#
# Examples:
#   ./rollout.sh 192.168.1.80 admin player
#   ./rollout.sh 192.168.1.80 admin player -e force_settings=true
#   ./rollout.sh targets x            # everything under [targets] in inventory.ini
set -euo pipefail
cd "$(dirname "$0")"
if [ $# -lt 2 ]; then sed -n '2,15p' "$0"; exit 1; fi
[ -x .venv/bin/ansible-playbook ] || ./setup.sh
[ -f files/captured.tgz ] || { echo "No capture yet: run ./capture.sh first (source PC must be on)." >&2; exit 1; }
if [ "$1" = targets ]; then shift 2; exec .venv/bin/ansible-playbook site.yml -l targets "$@"; fi
host=$1 ssh_user=$2 desktop_user=${3:-$2}
shift $(( $# >= 3 ? 3 : 2 ))
exec .venv/bin/ansible-playbook site.yml -i "$host," -e "ansible_user=$ssh_user" -e "target_user=$desktop_user" "$@"
