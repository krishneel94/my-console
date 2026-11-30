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
#   ./rollout.sh targets x            # everything under [targets] in private/inventory.ini
#   ./rollout.sh --configure          # (re)answer the personal questions (name, greeting, intro, boot logo, album)
#
# Personal answers live in private/settings.yml (git-ignored; keep private/ in its own private repo).
set -euo pipefail
cd "$(dirname "$0")"
settings=private/settings.yml
configure() {
  mkdir -p private
  ask() {
    local cur v; cur=$(sed -nE "s/^$1: *'(.*)'$/\1/p" "$settings" 2>/dev/null | sed "s/''/'/g")
    read -rp "$2 [${cur:-blank}]: " v; v=${v:-$cur}
    [ "$v" = - ] && v=
    printf "%s: '%s'\n" "$1" "${v//\'/\'\'}"
  }
  echo "Personal settings (Enter keeps the value in brackets, - clears it):"
  { ask console_name "Name on the Playnite profile, e.g. Krish & Vee"
    ask console_welcome "Lock-screen greeting, e.g. Welcome back"
    ask album_link "Google Photos shared album link for the screensaver"
    ask intro_frames "Boot intro frames file, e.g. private/assets/intro.frames"
    ask boot_logo_image "Boot logo PNG, e.g. private/assets/bootlogo.png"
  } > "$settings.new" && mv "$settings.new" "$settings"
  echo "Saved $settings"
}
if [ "${1:-}" = --configure ]; then configure; exit 0; fi
if [ $# -lt 2 ]; then sed -n '2,19p' "$0"; exit 1; fi
[ -f "$settings" ] || configure
[ -x .venv/bin/ansible-playbook ] || ./setup.sh
[ -f files/captured.tgz ] || { echo "No capture yet: run ./capture.sh first (source PC must be on)." >&2; exit 1; }
if [ "$1" = targets ]; then shift 2; exec .venv/bin/ansible-playbook site.yml -l targets "$@"; fi
host=$1 ssh_user=$2 desktop_user=${3:-$2}
shift $(( $# >= 3 ? 3 : 2 ))
exec .venv/bin/ansible-playbook site.yml -i "$host," -e "ansible_user=$ssh_user" -e "target_user=$desktop_user" "$@"
