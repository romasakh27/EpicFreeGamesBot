#!/usr/bin/env bash
# Автообновление приложения на сервере — pull-модель CD (docs/kb/deployment.md).
#
# Запускается таймером systemd (deploy/systemd/epic-bot-update.timer) или вручную: ./update.sh
#  1. Скачивает образ APP_IMAGE из GHCR. Если он не изменился — выходит.
#  2. Делает бэкап базы (pg_dump в deploy/backups, файл *-predeploy-*.dump).
#  3. Пересоздаёт контейнер app и ждёт /health/ready.
#  4. Не поднялось — возвращает прежний образ и запоминает неудачный (state/failed-image),
#     чтобы не пробовать его снова; следующий новый образ из main поставится как обычно.
#
# Переменные: DOCKER — команда docker (по умолчанию docker), READY_TIMEOUT — секунд ждать готовности (120).

set -euo pipefail

cd "$(dirname "$(readlink -f "$0")")"

docker_bin="${DOCKER:-docker}"
ready_url="http://127.0.0.1:8080/health/ready"
ready_timeout="${READY_TIMEOUT:-120}"
state_dir="state"

log() { echo "[$(date -u +%Y-%m-%dT%H:%M:%SZ)] $*"; }
compose() { "$docker_bin" compose "$@"; }

wait_ready() {
  local deadline=$((SECONDS + ready_timeout))
  while ((SECONDS < deadline)); do
    if curl -fsS --max-time 5 "$ready_url" >/dev/null 2>&1; then
      return 0
    fi
    sleep 3
  done
  return 1
}

[[ -f .env ]] || { log "deploy/.env not found (copy .env.example and fill it in)"; exit 1; }
command -v curl >/dev/null || { log "curl is required"; exit 1; }

app_image="$(grep -E '^APP_IMAGE=' .env | tail -n 1 | cut -d= -f2- | tr -d '"'"'"' \r')"
[[ -n "$app_image" ]] || { log "APP_IMAGE is not set in deploy/.env"; exit 1; }

mkdir -p "$state_dir" backups

# Один запуск за раз (таймер и ручной запуск не пересекутся).
exec 9>"$state_dir/update.lock"
flock -n 9 || { log "another update is running"; exit 0; }

container="$(compose ps -q app 2>/dev/null || true)"
current=""
if [[ -n "$container" ]]; then
  current="$("$docker_bin" inspect --format '{{.Image}}' "$container")"
fi

compose pull --quiet app
latest="$("$docker_bin" image inspect --format '{{.Id}}' "$app_image")"

if [[ -n "$current" && "$current" == "$latest" ]]; then
  exit 0
fi

if [[ -f "$state_dir/failed-image" && "$(cat "$state_dir/failed-image")" == "$latest" ]]; then
  log "image $latest failed before, skipping (waiting for a newer one)"
  exit 0
fi

log "updating app: ${current:-none} -> $latest ($app_image)"

if [[ -n "$current" ]]; then
  log "backup before update"
  # Переменные раскрываются внутри контейнера backup — отсюда одинарные кавычки.
  # shellcheck disable=SC2016
  compose exec -T backup sh -c \
    'f="/backups/${PGDATABASE}-predeploy-$(date -u +%Y%m%d-%H%M%S).dump"; pg_dump --format=custom --file="$f.tmp" && mv "$f.tmp" "$f" && echo "$f"'
fi

compose up -d app

if wait_ready; then
  rm -f "$state_dir/failed-image"
  echo "$latest" >"$state_dir/current-image"
  # Старые образы без тега (прежние версии) старше недели — удалить.
  "$docker_bin" image prune -f --filter "until=168h" >/dev/null
  log "update finished: app is ready"
  exit 0
fi

log "app did not become ready in ${ready_timeout}s, last logs:"
compose logs --tail 80 app || true
echo "$latest" >"$state_dir/failed-image"

if [[ -n "$current" ]]; then
  log "rolling back to $current"
  "$docker_bin" tag "$current" "$app_image"
  compose up -d app
  if wait_ready; then
    log "rollback finished: previous version is running"
  else
    log "rollback failed: app is still not ready, manual action needed"
  fi
fi

exit 1
