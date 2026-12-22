#!/usr/bin/env bash
# Шаг задачи «Выкладка на сервер» (.github/workflows/ci.yml, self-hosted runner с меткой epic-free-games-bot).
# Подробно — docs/kb/deployment.md. Запускается из чекаута коммита GITHUB_SHA в рабочей папке runner:
#  1. GITHUB_SHA должен быть последним коммитом main (git ls-remote), иначе 64: re-run старого прогона
#     не откатывает сервер на старую версию.
#  2. Каталог выкладки DEPLOY_DIR: непустой, абсолютный, существует, не внутри рабочей папки runner, в нём есть .env —
#     иначе 64. До этого места на сервере ничего не меняется.
#  3. Под замком DEPLOY_DIR/state/update.lock (ждёт до LOCK_TIMEOUT секунд, иначе 75) кладёт в каталог выкладки
#     update.sh (через временный файл + mv) и incoming/compose.yaml; .env, state/, backups/ не перезаписываются.
#  4. Запускает копию DEPLOY_DIR/update.sh sha-<7> (замок передаётся ей) и пишет итог в GITHUB_STEP_SUMMARY.
# Коды — как у update.sh: 0, 1, 2, 64, 75. Секреты GitHub не нужны: репозиторий и образ публичные.
# Лог Actions публичный: здесь только строки скриптов, без set -x и без содержимого .env.

set -euo pipefail

log() { echo "[$(date -u +%Y-%m-%dT%H:%M:%SZ)] $*"; }

script_dir="$(cd "$(dirname "$0")" && pwd)"
lock_timeout="${LOCK_TIMEOUT:-600}"
sha="${GITHUB_SHA:-}"
tag="sha-${sha:0:7}"

code_meaning() {
  case "$1" in
    0) echo "Выкладка выполнена (или эта версия уже стоит)." ;;
    1) echo "Сбой выкладки. Прежняя версия возвращена, а при первой выкладке откатывать было некуда. Логи app — state/last-failure.log в каталоге выкладки." ;;
    2) echo "Сбой выкладки, и откат не удался: нужна ручная проверка сервера (docs/kb/deployment.md, «Откат»)." ;;
    64) echo "Неверный вход или не последний коммит main. На сервере ничего не менялось." ;;
    75) echo "Замок выкладки не взят за ${lock_timeout} с: идёт другое обновление. На сервере ничего не менялось." ;;
    *) echo "Неожиданный код (прерывание или ошибка скрипта): проверьте сервер и state/ в каталоге выкладки." ;;
  esac
}

finish() {
  local code="$1" reason="${2:-}"
  if [[ -n "$reason" ]]; then log "$reason"; fi
  if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
    {
      echo "### Выкладка на сервер: код $code"
      echo
      code_meaning "$code"
      echo
      echo "- Коммит: \`${sha:0:7}\`, образ: \`$tag\`"
      if [[ -n "$reason" ]]; then echo "- Причина: $reason"; fi
    } >>"$GITHUB_STEP_SUMMARY"
  fi
  if [[ "$code" != 0 ]]; then echo "::error title=Deploy::code $code: $(code_meaning "$code")"; fi
  exit "$code"
}

# --- 1. Только последний коммит main ----------------------------------------------------------------------------

[[ "$sha" =~ ^[0-9a-f]{40}$ ]] || finish 64 "GITHUB_SHA is not a full commit SHA"
[[ "${GITHUB_REPOSITORY:-}" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || finish 64 "GITHUB_REPOSITORY is not set"
repo_url="${GITHUB_SERVER_URL:-https://github.com}/$GITHUB_REPOSITORY.git"

main_sha="$(GIT_TERMINAL_PROMPT=0 git ls-remote --exit-code "$repo_url" refs/heads/main 2>/dev/null | cut -f1)" ||
  finish 1 "cannot read the main branch from $repo_url, nothing changed"
[[ "$main_sha" == "$sha" ]] ||
  finish 64 "commit ${sha:0:7} is not the latest commit of main (${main_sha:0:7}): only the latest one is deployed"

# --- 2. Каталог выкладки ----------------------------------------------------------------------------------------

raw_dir="${DEPLOY_DIR:-}"
[[ -n "$raw_dir" ]] || finish 64 "DEPLOY_DIR is empty"
[[ "$raw_dir" == /* ]] || finish 64 "DEPLOY_DIR must be an absolute path"
[[ -d "$raw_dir" ]] || finish 64 "DEPLOY_DIR $raw_dir does not exist (create it, see docs/kb/deployment.md)"
deploy_dir="$(realpath -e "$raw_dir")"

# Рабочая папка runner (_work), чекаут и этот скрипт: каталог выкладки не должен быть ни внутри них (следующий
# checkout сотрёт .env и данные), ни их предком (например «/»: state/, backups/ легли бы рядом с чужими файлами,
# а .env и бэкапы — в дерево, которое читают задачи runner).
runner_dirs=("$(cd "$script_dir/.." && pwd)")
if [[ -n "${RUNNER_WORKSPACE:-}" ]]; then runner_dirs+=("$(dirname "$RUNNER_WORKSPACE")"); fi
if [[ -n "${GITHUB_WORKSPACE:-}" ]]; then runner_dirs+=("$GITHUB_WORKSPACE"); fi
for dir in "${runner_dirs[@]}"; do
  dir="$(realpath -m "$dir")"
  if [[ "$deploy_dir/" == "${dir%/}/"* ]]; then
    finish 64 "DEPLOY_DIR $deploy_dir is inside the runner work folder $dir"
  fi
  if [[ "${dir%/}/" == "${deploy_dir%/}/"* ]]; then
    finish 64 "DEPLOY_DIR $deploy_dir contains the runner work folder $dir"
  fi
done

[[ -f "$deploy_dir/.env" ]] || finish 64 "$deploy_dir/.env not found (create it from deploy/.env.example, chmod 600)"

# --- 3. Файлы выкладки под замком -------------------------------------------------------------------------------

command -v flock >/dev/null || finish 1 "flock is required on the server (util-linux), nothing changed"
# state/ (логи сбоев) и backups/ (дампы базы) — только владельцу, как и .env.
umask 077
mkdir -p "$deploy_dir/state" "$deploy_dir/incoming" "$deploy_dir/backups"
chmod 700 "$deploy_dir/state" "$deploy_dir/incoming" "$deploy_dir/backups" ||
  finish 1 "cannot set mode 700 on state/, incoming/, backups/ in $deploy_dir: check their owner, nothing changed"
exec 9>>"$deploy_dir/state/update.lock"
flock -w "$lock_timeout" 9 ||
  finish 75 "lock $deploy_dir/state/update.lock not acquired in ${lock_timeout}s: another update is running"

# Копия через временный файл в том же каталоге + mv: запущенный в этот момент update.sh не увидит полфайла.
install_file() {
  local source="$1" destination="$2" mode="$3" temp
  temp="$(mktemp "$(dirname "$destination")/.install.XXXXXX")"
  cp "$source" "$temp"
  chmod "$mode" "$temp"
  mv -f "$temp" "$destination"
}
install_file "$script_dir/update.sh" "$deploy_dir/update.sh" 755
install_file "$script_dir/compose.yaml" "$deploy_dir/incoming/compose.yaml" 644
log "update.sh and incoming/compose.yaml from ${sha:0:7} placed into $deploy_dir"

# --- 4. Установка -----------------------------------------------------------------------------------------------

# Отмена задачи или таймаут: сигнал получает и update.sh (он откатывает сам); здесь дожидаемся его кода.
interrupted=""
trap 'interrupted=1' INT TERM
set +e
UPDATE_LOCK_FD=9 bash "$deploy_dir/update.sh" "$tag"
code=$?
set -e
if [[ -n "$interrupted" ]]; then
  finish "$code" "the job was cancelled or timed out, update.sh exited with code $code"
fi
finish "$code"
