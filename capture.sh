#!/usr/bin/env bash
# Pulls the current controller setup off the source PC into files/captured.tgz.
set -euo pipefail
cd "$(dirname "$0")"
[ -x .venv/bin/ansible-playbook ] || ./setup.sh
exec .venv/bin/ansible-playbook capture.yml -l source "$@"
