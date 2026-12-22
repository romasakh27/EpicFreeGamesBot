#!/usr/bin/env bash
# Заглушки docker, curl, git (и flock, если его нет — Git Bash на Windows) для deploy/tests/run.sh.
# Вызов: stub.sh <docker|curl|git|flock> <аргументы>. Состояние — файлы в STUB_DIR:
#   images      — «ссылка<TAB>ID<TAB>CreatedAt» образов, которые есть локально;
#   app         — «ссылка ID» текущего контейнера app (нет файла — контейнера нет);
#   unhealthy   — ссылки, с которыми /health/ready не отвечает;
#   main-sha    — последний коммит main для git ls-remote;
#   pull-fail, backup-fail, ps-fail — сделать pull, бэкап или compose ps неудачным;
#   db-running  — db запущена (без файла — запущена, только если есть контейнер app); db-stopped — не запущена;
#   not-ready   — /health/ready не отвечает, пока app не пересоздан (up снимает файл);
#   calls       — журнал вызовов docker (с APP_IMAGE из окружения), его проверяют тесты.
# Команды docker с «прогрессом» (pull, up, rm) пишут «STUB-NOISE» в stdout, все — в stderr: тест проверяет,
# что это не попадает в лог задачи. Данные (inspect, ls, ps, exec) — в stdout, как у настоящего docker.

set -euo pipefail

stub="${STUB_DIR:?STUB_DIR is not set}"
tool="$1"
shift

image_id() { awk -F'\t' -v ref="$1" '$1 == ref { print $2; exit }' "$stub/images"; }

docker_stub() {
  echo "docker $* | APP_IMAGE=${APP_IMAGE:-}" >>"$stub/calls"
  echo "STUB-NOISE docker $1 (stderr)" >&2
  if [[ "$1" == compose ]]; then
    shift
    while [[ "${1:-}" == -f || "${1:-}" == --project-directory || "${1:-}" == --env-file ]]; do shift 2; done
    compose_stub "$@"
    return
  fi
  case "$1" in
    pull)
      [[ ! -f "$stub/pull-fail" ]] || exit 1
      echo "STUB-NOISE pulling"
      local ref="${*: -1}"
      if [[ -z "$(image_id "$ref")" ]]; then
        printf '%s\tsha256:%s\t%s\n' "$ref" "$(printf '%s' "$ref" | sha256sum | cut -c1-64)" \
          "2026-12-19 12:00:00 +0000 UTC" >>"$stub/images"
      fi
      ;;
    image)
      case "$2" in
        inspect)
          local id
          id="$(image_id "${*: -1}")"
          [[ -n "$id" ]] || exit 1
          echo "$id"
          ;;
        ls)
          local pattern="" previous=""
          for arg in "$@"; do
            if [[ "$previous" == --filter ]]; then pattern="${arg#reference=}"; fi
            previous="$arg"
          done
          local ref id created
          while IFS=$'\t' read -r ref id created; do
            # shellcheck disable=SC2053 # pattern — шаблон фильтра reference, как у docker
            if [[ "$ref" == $pattern ]]; then printf '%s\t%s\t%s\n' "$created" "$id" "$ref"; fi
          done <"$stub/images"
          ;;
        rm)
          echo "STUB-NOISE untagged"
          local ref="${*: -1}"
          awk -F'\t' -v ref="$ref" '$1 != ref' "$stub/images" >"$stub/images.new"
          mv "$stub/images.new" "$stub/images"
          ;;
      esac
      ;;
    inspect)
      [[ -f "$stub/app" ]] || exit 1
      cat "$stub/app"
      ;;
  esac
}

compose_stub() {
  case "$1" in
    ps)
      [[ ! -f "$stub/ps-fail" ]] || exit 1
      if [[ "${*: -1}" == db ]]; then
        if [[ ! -f "$stub/db-stopped" && (-f "$stub/db-running" || -f "$stub/app") ]]; then echo "stub-db-container"; fi
      elif [[ -f "$stub/app" ]]; then
        echo "stub-app-container"
      fi
      ;;
    up)
      echo "STUB-NOISE container recreated"
      # up … db не трогает app; up … app и up всего стека пересоздают app с APP_IMAGE.
      if [[ -n "${APP_IMAGE:-}" && "${*: -1}" != db ]]; then
        rm -f "$stub/not-ready"
        local id
        id="$(image_id "$APP_IMAGE")"
        [[ -n "$id" ]] || exit 1
        echo "$APP_IMAGE $id" >"$stub/app"
      fi
      ;;
    exec | run)
      [[ ! -f "$stub/backup-fail" ]] || exit 1
      echo "pg_dump: STUB-NOISE from backup container" >&2
      echo "/backups/epic_free_games_bot-predeploy-20261219-120000.dump"
      ;;
    logs)
      echo "APP-LOG-LINE-STUB"
      ;;
  esac
}

# Эмуляция flock(1) для Git Bash: замок — файл «<путь>.stub-holder» с PID держателя.
# Замок свободен, если держатель умер или является предком вызывающего (дескриптор унаследован — как у flock).
flock_stub() {
  local wait=0 target holder_file holder caller pid
  while [[ "$1" == -* ]]; do
    case "$1" in
      -w) wait="$2"; shift 2 ;;
      -n) wait=0; shift ;;
      *) shift ;; # -o: дескриптор замка команде не передаётся — для эмуляции не важно
    esac
  done
  if [[ "$1" =~ ^[0-9]+$ ]]; then
    target="$(readlink "/proc/self/fd/$1")"
    shift
    caller="$PPID"
  else
    target="$1"
    shift
    caller="$$"
  fi
  holder_file="$target.stub-holder"
  local deadline=$((SECONDS + wait))
  while true; do
    holder="$(cat "$holder_file" 2>/dev/null || true)"
    if [[ -z "$holder" ]] || ! kill -0 "$holder" 2>/dev/null; then break; fi
    pid="$caller"
    while [[ -n "$pid" && "$pid" != 1 && "$pid" != 0 ]]; do
      [[ "$pid" != "$holder" ]] || exit 0
      pid="$(cat "/proc/$pid/ppid" 2>/dev/null || true)"
    done
    ((SECONDS < deadline)) || exit 1
    sleep 0.2
  done
  echo "$caller" >"$holder_file"
  if [[ $# -gt 0 ]]; then exec "$@"; fi
}

case "$tool" in
  docker)
    docker_stub "$@"
    ;;
  curl)
    [[ -f "$stub/app" ]] || exit 7
    read -r ref _ <"$stub/app"
    [[ ! -f "$stub/not-ready" ]] || exit 22
    if [[ -f "$stub/unhealthy" ]] && grep -qxF "$ref" "$stub/unhealthy"; then exit 22; fi
    echo "curl $ref" >>"$stub/calls"
    echo "Healthy STUB-NOISE"
    ;;
  git)
    [[ "$1" == ls-remote ]] || exit 2
    [[ ! -f "$stub/ls-remote-fail" ]] || exit 2
    printf '%s\trefs/heads/main\n' "$(cat "$stub/main-sha")"
    ;;
  flock) flock_stub "$@" ;;
  *) exit 2 ;;
esac
