#!/usr/bin/env bash
# Установка версии приложения на сервере (docs/kb/deployment.md): ./update.sh sha-<7 символов коммита>
#
# Запускает задача «Выкладка на сервер» (deploy/runner-deploy.sh на self-hosted runner) или человек вручную —
# всегда копия из каталога выкладки, рядом с compose.yaml и .env.
#  1. Тег — только sha-<7 строчных hex>. Образ: <APP_IMAGE из .env без тега>:<тег>; передаётся через окружение,
#     .env не меняется.
#  2. Замок state/update.lock (ждёт до LOCK_TIMEOUT секунд), pull образа, сравнение с текущим контейнером app.
#  3. Уже стоит (та же ссылка Config.Image, тот же ID образа, compose.yaml не менялся, /health/ready отвечает) —
#     выход 0 без пересоздания. Не отвечает — обычный путь с пересозданием.
#  4. Бэкап базы (pg_dump, если работает db — даже без app), приём incoming/compose.yaml (прежний → compose.yaml.prev),
#     ожидание db, пересоздание только app (--no-deps), подъём остального стека, ожидание /health/ready
#     и проверка, что app запущен именно с этой ссылкой.
#  5. Сбой — логи app в state/last-failure.log и откат на прежнюю ссылку образа и прежний compose.yaml
#     (без docker tag). Прежнего контейнера не было (первая выкладка) или он был
#     с той же ссылкой и тем же compose.yaml (стоял, но не был готов) — откатывать некуда, код 1.
#  6. Успех — state/current-image «<ссылка> <ID>», удаление старых образов только этого репозитория
#     (остаются KEEP_IMAGES новейших, текущий и прежний).
#
# Коды выхода: 0 — успех или версия уже стоит; 1 — сбой (откат выполнен или откатывать некуда);
# 2 — откат не удался; 64 — неверный вход; 75 — замок не взят за LOCK_TIMEOUT секунд.
# Лог задачи в Actions публичный: в stdout — только строки этого скрипта, вывод docker — в state/last-run.log.
#
# Переменные: DOCKER (docker), READY_URL (http://127.0.0.1:8080/health/ready), READY_TIMEOUT (120),
# READY_INTERVAL (3), LOCK_TIMEOUT (600), KEEP_IMAGES (5),
# UPDATE_LOCK_FD=9 — замок уже взят вызывающим на дескрипторе 9 (так делает runner-deploy.sh).

set -euo pipefail
umask 077

readonly EX_FAIL=1 EX_ROLLBACK_FAILED=2 EX_USAGE=64 EX_LOCKED=75

log() { echo "[$(date -u +%Y-%m-%dT%H:%M:%SZ)] $*"; }
die() { log "$2"; exit "$1"; }

# Тег проверяется до всего остального: при неверном входе docker не вызывается вовсе.
tag="${1:-}"
[[ "$tag" =~ ^sha-[0-9a-f]{7}$ ]] || die "$EX_USAGE" "usage: update.sh sha-<first 7 lowercase hex chars of the commit>"
[[ $# -eq 1 ]] || die "$EX_USAGE" "usage: update.sh sha-<first 7 lowercase hex chars of the commit>"

cd "$(dirname "$(readlink -f "$0")")"

docker_bin="${DOCKER:-docker}"
ready_url="${READY_URL:-http://127.0.0.1:8080/health/ready}"
ready_timeout="${READY_TIMEOUT:-120}"
ready_interval="${READY_INTERVAL:-3}"
lock_timeout="${LOCK_TIMEOUT:-600}"
keep_images="${KEEP_IMAGES:-5}"

[[ -f .env ]] || die "$EX_USAGE" ".env not found in $(pwd) (see .env.example)"

# Значение переменной из .env (без кавычек и пробелов); сам файл в лог не выводится.
env_value() { { grep -E "^$1=" .env || true; } | tail -n 1 | cut -d= -f2- | tr -d '"'"'"' \r'; }

# Ссылка без тега и дайджеста: ghcr.io/owner/name:latest → ghcr.io/owner/name (порт реестра не трогаем).
image_base() {
  local ref="${1%%@*}"
  if [[ "${ref##*/}" == *:* ]]; then ref="${ref%:*}"; fi
  echo "$ref"
}

base="$(image_base "$(env_value APP_IMAGE)")"
[[ "$base" =~ ^[a-z0-9]([a-z0-9._/:-]*[a-z0-9])?$ ]] || die "$EX_USAGE" "APP_IMAGE in .env is empty or invalid"
target="$base:$tag"

for tool in flock curl; do
  command -v "$tool" >/dev/null || die "$EX_FAIL" "$tool is required on the server (see docs/kb/deployment.md)"
done

mkdir -p state backups incoming

# Замок: либо уже взят вызывающим (дескриптор 9 унаследован), либо берём сами.
if [[ "${UPDATE_LOCK_FD:-}" != 9 ]] || ! { true >&9; } 2>/dev/null; then
  exec 9>>state/update.lock
fi
flock -w "$lock_timeout" 9 || die "$EX_LOCKED" "lock state/update.lock not acquired in ${lock_timeout}s: another update is running"

run_log=state/last-run.log
: >"$run_log"

# dk — вызов docker, весь вывод в state/last-run.log; dq — то же, но stdout нужен скрипту.
dk() { "$docker_bin" "$@" >>"$run_log" 2>&1; }
dq() { "$docker_bin" "$@" 2>>"$run_log"; }
compose() { "$docker_bin" compose -f compose.yaml "$@"; }

phase=prepare
prev_container=""
prev_ref=""
prev_id=""
compose_replaced=0

# Ссылка (Config.Image) и ID образа контейнера app → app_ref, app_id. Код 1 — не удалось выполнить compose ps.
inspect_app() {
  local container
  app_ref=""
  app_id=""
  container="$(compose ps -a -q app 2>>"$run_log")" || return 1
  container="${container%%$'
'*}"
  [[ -n "$container" ]] || return 0
  read -r app_ref app_id < <(dq inspect --format '{{.Config.Image}} {{.Image}}' "$container") || true
}

wait_ready() {
  local deadline=$((SECONDS + ready_timeout))
  while true; do
    if curl -fsS --max-time 5 "$ready_url" >/dev/null 2>&1; then
      return 0
    fi
    ((SECONDS < deadline)) || return 1
    sleep "$ready_interval"
  done
}

# Поднять db (если ещё не запущена; работающую не пересоздавать) и дождаться её готовности, пересоздать только app
# (--no-deps: без пересоздания зависимостей), затем поднять остальной стек: при первой выкладке или новом
# compose.yaml это запустит backup и ngrok и применит изменения; в обычной выкладке для них ничего не меняется.
start_app() {
  APP_IMAGE="$1" dk compose -f compose.yaml up -d --no-build --no-recreate --wait --wait-timeout "$ready_timeout" db || return 1
  APP_IMAGE="$1" dk compose -f compose.yaml up -d --no-build --no-deps --force-recreate app || return 1
  APP_IMAGE="$1" dk compose -f compose.yaml up -d --no-build || return 1
}

write_current() {
  printf '%s %s\n' "$1" "$2" >state/current-image.tmp
  mv -f state/current-image.tmp state/current-image
}

rollback() {
  if [[ "$compose_replaced" == 1 ]]; then
    cp -f compose.yaml state/compose.yaml.failed
    cp -f compose.yaml.prev compose.yaml.tmp
    mv -f compose.yaml.tmp compose.yaml
    log "compose.yaml restored from compose.yaml.prev"
  fi
  if [[ -z "$prev_ref" ]]; then
    log "previous image reference is unknown"
    return 1
  fi
  log "rolling back to $prev_ref"
  start_app "$prev_ref" || return 1
  wait_ready || return 1
  inspect_app
  [[ "$app_ref" == "$prev_ref" ]]
}

fail_deploy() {
  trap '' INT TERM
  phase=failed
  log "$1"
  {
    echo "# $(date -u +%Y-%m-%dT%H:%M:%SZ) deploy of $target failed: $1"
    compose logs --no-color --tail 200 app
  } >state/last-failure.log 2>&1 || true
  log "app logs saved to $(pwd)/state/last-failure.log"
  if [[ -z "$prev_container" ]]; then
    log "first deployment: there is no previous version to roll back to"
    exit "$EX_FAIL"
  fi
  # Прежняя версия — та же ссылка, compose.yaml не менялся (версия стояла, но не была готова): «откат» поднял бы
  # то же самое — откатывать некуда.
  if [[ "$prev_ref" == "$target" && "$compose_replaced" == 0 ]]; then
    log "$target is still not ready; no previous version to roll back to (app logs: $(pwd)/state/last-failure.log)"
    exit "$EX_FAIL"
  fi
  if rollback; then
    log "rollback finished: $prev_ref is running"
    exit "$EX_FAIL"
  fi
  log "rollback failed: the app is not running a ready previous version, manual action needed"
  exit "$EX_ROLLBACK_FAILED"
}

# shellcheck disable=SC2329 # вызывается из trap ниже
on_signal() {
  trap '' INT TERM
  printf '%s phase=%s target=%s previous=%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$phase" "$target" "${prev_ref:-none}" \
    >state/interrupted
  log "interrupted (phase: $phase), state saved to $(pwd)/state/interrupted"
  case "$phase" in
    switching) fail_deploy "interrupted while switching versions" ;;
    finished) exit 0 ;;
    *) exit "$EX_FAIL" ;;
  esac
}
trap on_signal INT TERM

# Образы этого репозитория (reference=<база>:*): остаются keep_images новейших по CreatedAt, текущий и прежний.
# Удаляются только ссылки этого репозитория — чужие образы, контейнеры и тома не трогаются.
cleanup_images() {
  local line id ref kept=0 removed=0
  local -a lines=()
  local -A keep=() seen=()
  keep["$1"]=1
  if [[ -n "$2" ]]; then keep["$2"]=1; fi
  mapfile -t lines < <(dq image ls --no-trunc --filter "reference=$base:*" \
    --format '{{.CreatedAt}}\t{{.ID}}\t{{.Repository}}:{{.Tag}}' | sort -r) || true
  for line in "${lines[@]}"; do
    IFS=$'\t' read -r _ id _ <<<"$line"
    if [[ -n "$id" && -z "${seen[$id]:-}" ]]; then
      seen["$id"]=1
      if ((kept < keep_images)); then
        keep["$id"]=1
        kept=$((kept + 1))
      fi
    fi
  done
  for line in "${lines[@]}"; do
    IFS=$'\t' read -r _ id ref <<<"$line"
    [[ -n "$id" && -z "${keep[$id]:-}" ]] || continue
    [[ "$ref" == "$base:"* && "$ref" != *"<none>" ]] || continue
    if dk image rm "$ref"; then removed=$((removed + 1)); fi
  done
  log "old images of $base removed: $removed"
}

# --- Подготовка: ничего на сервере ещё не меняется -------------------------------------------------------------

compose_changed=0
if [[ -f incoming/compose.yaml ]]; then
  if [[ -f compose.yaml ]] && cmp -s incoming/compose.yaml compose.yaml; then
    rm -f incoming/compose.yaml
  else
    compose_changed=1
  fi
fi
[[ -f compose.yaml || "$compose_changed" == 1 ]] || die "$EX_USAGE" "compose.yaml not found in $(pwd)"

db_running=""
if [[ -f compose.yaml ]]; then
  inspect_app || die "$EX_FAIL" "docker compose ps failed, nothing changed (details: $(pwd)/$run_log)"
  db_running="$(compose ps -q --status running db 2>>"$run_log")" ||
    die "$EX_FAIL" "docker compose ps failed, nothing changed (details: $(pwd)/$run_log)"
  if [[ -n "$app_id" || -n "$app_ref" ]]; then
    prev_container=1
    prev_ref="$app_ref"
    prev_id="$app_id"
  fi
fi

# state/current-image: «<ссылка> <ID>»; старый формат — только ID.
state_ref=""
state_id=""
if [[ -s state/current-image ]]; then
  read -r field1 field2 _ <state/current-image || true
  if [[ -n "${field2:-}" ]]; then
    state_ref="$field1"
    state_id="$field2"
  else
    state_id="${field1:-}"
  fi
fi
if [[ -n "$prev_container" && -z "$prev_ref" ]]; then prev_ref="$state_ref"; fi
if [[ -n "$prev_container" && -z "$prev_id" ]]; then prev_id="$state_id"; fi

log "deploying $target (running now: ${prev_ref:-nothing})"
dk pull --quiet "$target" || die "$EX_FAIL" "docker pull $target failed, nothing changed (details: $(pwd)/$run_log)"
new_id="$(dq image inspect --format '{{.Id}}' "$target")" || die "$EX_FAIL" "image $target not found after pull"

# «Уже стоит» — та же ссылка, тот же ID, compose.yaml не менялся и app отвечает на /health/ready. Не отвечает
# (например, прошлая выкладка этой версии упала, а .env с тех пор исправили) — пересоздаём обычным путём.
if [[ -n "$prev_container" && "$prev_ref" == "$target" && "$prev_id" == "$new_id" && "$compose_changed" == 0 ]]; then
  if curl -fsS --max-time 5 "$ready_url" >/dev/null 2>&1; then
    write_current "$target" "$new_id"
    log "$target is already running, nothing to do"
    exit 0
  fi
  log "$target is already set but the app is not ready: recreating it"
fi

# Бэкап — всегда, когда работает db, даже если app ещё нет (например, перед первой выкладкой восстановили дамп).
# Разовый контейнер сервиса backup (его окружение и том backups/) — работает, даже если сам сервис остановлен.
if [[ -n "$db_running" ]]; then
  # Переменные раскрываются внутри контейнера — отсюда одинарные кавычки. В лог — только путь файла.
  # shellcheck disable=SC2016
  backup_file="$(compose run --rm --no-deps -T --entrypoint sh backup -c \
    'f="/backups/${PGDATABASE}-predeploy-$(date -u +%Y%m%d-%H%M%S).dump"; pg_dump --format=custom --file="$f.tmp" && mv "$f.tmp" "$f" && echo "$f"' \
    2>>"$run_log" | tail -n 1)" || backup_file=""
  [[ "$backup_file" =~ ^/backups/[A-Za-z0-9._-]+\.dump$ ]] ||
    die "$EX_FAIL" "database backup failed, nothing changed (details: $(pwd)/$run_log)"
  log "database backup: $backup_file (on the server: $(pwd)/backups/${backup_file#/backups/})"
fi

# --- Переключение: дальше при сбое или прерывании — откат ------------------------------------------------------

phase=switching
if [[ "$compose_changed" == 1 ]]; then
  if [[ -f compose.yaml ]]; then
    cp -f compose.yaml compose.yaml.prev.tmp
    mv -f compose.yaml.prev.tmp compose.yaml.prev
    compose_replaced=1
  fi
  mv -f incoming/compose.yaml compose.yaml
  if [[ "$compose_replaced" == 1 ]]; then
    log "compose.yaml updated (previous one: compose.yaml.prev)"
  else
    log "compose.yaml placed"
  fi
fi

start_app "$target" || fail_deploy "docker compose up failed (details: $(pwd)/$run_log)"
wait_ready || fail_deploy "app did not become ready in ${ready_timeout}s"
inspect_app || true
[[ "$app_ref" == "$target" ]] || fail_deploy "app runs '${app_ref:-nothing}' instead of $target"

phase=finished
write_current "$target" "${app_id:-$new_id}"
rm -f state/interrupted
log "deployed $target: app is ready"
cleanup_images "${app_id:-$new_id}" "$prev_id"
exit 0
