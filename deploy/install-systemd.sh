#!/usr/bin/env bash
# Ставит таймер автообновления (systemd) для этого каталога репозитория. Запуск: sudo ./install-systemd.sh
set -euo pipefail

deploy_dir="$(dirname "$(readlink -f "$0")")"
repo_dir="$(dirname "$deploy_dir")"
units=/etc/systemd/system

[[ $EUID -eq 0 ]] || { echo "run with sudo" >&2; exit 1; }
[[ -f "$deploy_dir/.env" ]] || { echo "create $deploy_dir/.env first (see .env.example)" >&2; exit 1; }

chmod +x "$deploy_dir/update.sh"
for unit in epic-bot-update.service epic-bot-update.timer; do
  sed "s|/opt/epic-free-games-bot|$repo_dir|g" "$deploy_dir/systemd/$unit" >"$units/$unit"
done

systemctl daemon-reload
systemctl enable --now epic-bot-update.timer
systemctl list-timers epic-bot-update.timer --no-pager
echo "Installed. Logs: journalctl -u epic-bot-update.service -f"
