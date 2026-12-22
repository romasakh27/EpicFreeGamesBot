#!/usr/bin/env bash
# Тесты выкладки: deploy/runner-deploy.sh и deploy/update.sh с заглушками docker, curl, git (deploy/tests/stub.sh).
# Запуск: bash deploy/tests/run.sh — в CI (задача lint) и локально (Git Bash: flock эмулируется заглушкой).
# Настоящий docker, сеть и сервер не нужны. Код выхода 0 — все проверки прошли.

set -euo pipefail

tests_dir="$(cd "$(dirname "$0")" && pwd)"
deploy_src="$(dirname "$tests_dir")"
root="$(mktemp -d)"
trap '[[ -n "${KEEP_TEST_DIR:-}" ]] || rm -rf "$root"' EXIT

mkdir -p "$root/bin"
make_stub() {
  printf '#!/usr/bin/env bash\nexec bash "%s" %s "$@"\n' "$tests_dir/stub.sh" "$1" >"$root/bin/$1"
  chmod +x "$root/bin/$1"
}
make_stub docker
make_stub curl
make_stub git
if ! command -v flock >/dev/null 2>&1; then
  make_stub flock
  echo "note: flock not found, using the emulation from stub.sh"
fi
export PATH="$root/bin:$PATH"

BASE=ghcr.io/example/epic-free-games-bot
SHA_NEW=2222222abcdefabcdefabcdefabcdefabcdefabc
SHA_OLD=1111111abcdefabcdefabcdefabcdefabcdefabc
NEW="$BASE:sha-2222222"
OLD="$BASE:sha-1111111"
fake_id() { echo "sha256:$(printf '%064d' 0 | tr 0 "$1")"; }
ID_NEW="$(fake_id 2)"
ID_OLD="$(fake_id 1)"
export READY_TIMEOUT=1 READY_INTERVAL=0.1 LOCK_TIMEOUT=2
unset KEEP_IMAGES APP_IMAGE UPDATE_LOCK_FD DOCKER

passed=0
failed=0
case_name=""
rc=0

ok() {
  local name="$1"
  shift
  if "$@"; then
    passed=$((passed + 1))
  else
    failed=$((failed + 1))
    echo "FAIL [$case_name] $name"
  fi
}

new_case() {
  case_name="$1"
  case_dir="$root/cases/$((passed + failed))-${1//[^a-z0-9]/-}"
  export STUB_DIR="$case_dir/stub"
  deploy_dir="$case_dir/srv/epic"
  work_dir="$case_dir/runner/_work/EpicFreeGamesBot"
  mkdir -p "$STUB_DIR" "$deploy_dir" "$work_dir/EpicFreeGamesBot"
  : >"$STUB_DIR/images"
  : >"$STUB_DIR/calls"
  echo "$SHA_NEW" >"$STUB_DIR/main-sha"
  printf 'APP_IMAGE=%s:latest\nPOSTGRES_DB=test\n' "$BASE" >"$deploy_dir/.env"
  cp "$deploy_src/compose.yaml" "$deploy_dir/compose.yaml"
  summary="$case_dir/summary.md"
  : >"$summary"
  out="$case_dir/out"
}

add_image() { printf '%s\t%s\t%s\n' "$1" "$2" "${3:-2026-12-01 10:00:00 +0000 UTC}" >>"$STUB_DIR/images"; }
set_app() { echo "$1 $2" >"$STUB_DIR/app"; }
app_ref() { [[ -f "$STUB_DIR/app" ]] && cut -d' ' -f1 "$STUB_DIR/app"; }
snapshot() { (cd "$case_dir" && find srv runner -type f -print0 | sort -z | xargs -0 -r sha256sum); }

run_deploy() {
  local sha="${1:-$SHA_NEW}"
  set +e
  GITHUB_SHA="$sha" GITHUB_REPOSITORY=example/EpicFreeGamesBot GITHUB_SERVER_URL=https://github.invalid \
    RUNNER_WORKSPACE="$work_dir" GITHUB_WORKSPACE="$work_dir/EpicFreeGamesBot" GITHUB_STEP_SUMMARY="$summary" \
    DEPLOY_DIR="${DEPLOY_DIR_UNDER_TEST-$deploy_dir}" bash "$deploy_src/runner-deploy.sh" >"$out" 2>&1
  rc=$?
  set -e
  ok "output has only script lines" only_script_lines
}

run_update() {
  cp "$deploy_src/update.sh" "$deploy_dir/update.sh"
  set +e
  bash "$deploy_dir/update.sh" "$@" >"$out" 2>&1
  rc=$?
  set -e
  ok "output has only script lines" only_script_lines
}

# Лог задачи публичный: только строки скриптов («[время] …» и аннотация ::error), без вывода docker и логов app.
only_script_lines() {
  ! grep -qvE '^(\[[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z\] |::error title=Deploy::)' "$out" &&
    ! grep -qE 'STUB-NOISE|APP-LOG-LINE' "$out"
}
rc_is() { [[ "$rc" == "$1" ]] || { echo "  expected code $1, got $rc; output:"; sed 's/^/    /' "$out"; false; }; }
no_docker_calls() { ! grep -q '^docker' "$STUB_DIR/calls"; }
calls_have() { grep -qF -- "$1" "$STUB_DIR/calls"; }
calls_count() { grep -cF -- "$1" "$STUB_DIR/calls" || true; }
has() { grep -qF -- "$2" "$1"; }
lacks() { ! grep -qF -- "$2" "$1"; }
same_file() { cmp -s "$1" "$2"; }
# Первый вызов docker с $1 раньше первого вызова с $2 (оба есть).
calls_before() {
  local first second
  first="$(grep -nF -- "$1" "$STUB_DIR/calls" | head -n 1 | cut -d: -f1)"
  second="$(grep -nF -- "$2" "$STUB_DIR/calls" | head -n 1 | cut -d: -f1)"
  [[ -n "$first" && -n "$second" && "$first" -lt "$second" ]]
}

# --- update.sh: неверный тег — 64 без вызовов docker -----------------------------------------------------------

for bad_tag in "" "sha-ABCDEF0" "SHA-abcdef0" "sha-abcdef" "sha-abcdef01" "sha-abcdef0; id" "sha-abcdef0 " \
  $'sha-abcdef0\nx' "latest" "../sha-abcdef0"; do
  new_case "bad tag '${bad_tag//$'\n'/\\n}'"
  run_update "$bad_tag"
  ok "code 64" rc_is 64
  ok "docker is not called" no_docker_calls
  ok "state/ is not created" test ! -e "$deploy_dir/state"
done

new_case "no tag"
run_update
ok "code 64" rc_is 64
ok "docker is not called" no_docker_calls

new_case "extra argument"
run_update sha-2222222 extra
ok "code 64" rc_is 64
ok "docker is not called" no_docker_calls

new_case "update.sh without .env"
rm "$deploy_dir/.env"
run_update sha-2222222
ok "code 64" rc_is 64
ok "docker is not called" no_docker_calls

# --- runner-deploy.sh: не последний коммит, каталог выкладки — 64 без изменений -------------------------------

new_case "not the latest commit of main"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
before="$(snapshot)"
run_deploy "$SHA_OLD"
ok "code 64" rc_is 64
ok "docker is not called" no_docker_calls
ok "server files unchanged" test "$before" == "$(snapshot)"
ok "reason in the log" has "$out" "is not the latest commit of main"
ok "summary has the code" has "$summary" "код 64"
ok "summary explains the code" has "$summary" "не последний коммит main"

new_case "GITHUB_SHA is not a full SHA"
run_deploy "2222222"
ok "code 64" rc_is 64
ok "docker is not called" no_docker_calls

new_case "main cannot be read"
touch "$STUB_DIR/ls-remote-fail"
before="$(snapshot)"
run_deploy
ok "code 1" rc_is 1
ok "docker is not called" no_docker_calls
ok "server files unchanged" test "$before" == "$(snapshot)"

for bad_dir in "" "relative/epic" "/nonexistent-deploy-dir-for-tests" "INSIDE_RUNNER" "NO_ENV" \
  "ANCESTOR_RUNNER" "ANCESTOR_ALL" "/"; do
  new_case "bad DEPLOY_DIR '$bad_dir'"
  reason=""
  case "$bad_dir" in
    INSIDE_RUNNER)
      bad_dir="$work_dir/../deploy"
      mkdir -p "$bad_dir"
      echo "APP_IMAGE=$BASE:latest" >"$bad_dir/.env"
      ;;
    NO_ENV) rm "$deploy_dir/.env"; bad_dir="$deploy_dir" ;;
    # Предок рабочей папки runner (и каталога сервера) — с .env, чтобы отказ был именно из-за положения каталога.
    ANCESTOR_RUNNER) bad_dir="$case_dir/runner"; reason="contains the runner work folder" ;;
    ANCESTOR_ALL) bad_dir="$case_dir"; reason="contains the runner work folder" ;;
    /) reason="contains the runner work folder" ;;
  esac
  if [[ "$bad_dir" == "$case_dir" || "$bad_dir" == "$case_dir/runner" ]]; then
    echo "APP_IMAGE=$BASE:latest" >"$bad_dir/.env"
  fi
  before="$(snapshot)"
  DEPLOY_DIR_UNDER_TEST="$bad_dir" run_deploy
  ok "code 64" rc_is 64
  ok "docker is not called" no_docker_calls
  ok "server files unchanged" test "$before" == "$(snapshot)"
  ok "summary has the code" has "$summary" "код 64"
  if [[ -n "$reason" ]]; then
    ok "reason in the log" has "$out" "$reason"
    ok "state/ is not created" test ! -e "$bad_dir/state"
  fi
done

# --- Успешная выкладка ------------------------------------------------------------------------------------------

new_case "success"
add_image "$OLD" "$ID_OLD"
add_image "$NEW" "$ID_NEW"
set_app "$OLD" "$ID_OLD"
mkdir -p "$deploy_dir/state"
echo "$ID_OLD" >"$deploy_dir/state/current-image" # старый формат: только ID
echo "$ID_NEW" >"$deploy_dir/state/failed-image"  # больше не мешает явному тегу
echo "# previous version" >>"$deploy_dir/compose.yaml"
cp "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
cp "$deploy_dir/.env" "$case_dir/env-before"
run_deploy
ok "code 0" rc_is 0
ok "app runs the new image" test "$(app_ref)" == "$NEW"
ok "image is set via the environment" calls_have "up -d --no-build --no-deps --force-recreate app | APP_IMAGE=$NEW"
ok "backup before the switch" calls_before "run --rm --no-deps -T --entrypoint sh backup" "--force-recreate app"
ok "db is waited for, not recreated" calls_have "up -d --no-build --no-recreate --wait --wait-timeout 1 db |"
ok "only app is recreated" test "$(calls_count '--force-recreate')" == "$(calls_count '--no-deps --force-recreate app |')"
ok "rest of the stack after app" calls_before "--force-recreate app" "compose -f compose.yaml up -d --no-build | APP_IMAGE=$NEW"
ok "only the backup path in the log" has "$out" "database backup: /backups/epic_free_games_bot-predeploy-"
ok "no docker tag" test "$(calls_count 'docker tag')" == 0
ok ".env unchanged" same_file "$deploy_dir/.env" "$case_dir/env-before"
ok "update.sh copied" same_file "$deploy_dir/update.sh" "$deploy_src/update.sh"
ok "new compose.yaml accepted" same_file "$deploy_dir/compose.yaml" "$deploy_src/compose.yaml"
ok "previous compose.yaml kept" same_file "$deploy_dir/compose.yaml.prev" "$case_dir/old-compose.yaml"
ok "incoming/ is empty" test ! -e "$deploy_dir/incoming/compose.yaml"
ok "current-image in the new format" test "$(cat "$deploy_dir/state/current-image")" == "$NEW $ID_NEW"
ok "summary has the code" has "$summary" "код 0"

new_case "first deployment"
rm "$deploy_dir/compose.yaml"
run_deploy
ok "code 0" rc_is 0
ok "app runs the new image" test "$(app_ref)" == "$NEW"
ok "compose.yaml placed" same_file "$deploy_dir/compose.yaml" "$deploy_src/compose.yaml"
ok "whole stack started" calls_have "compose -f compose.yaml up -d --no-build | APP_IMAGE=$NEW"
ok "no backup without a previous version" test "$(calls_count 'run --rm --no-deps -T --entrypoint sh backup')" == 0

new_case "already running"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_NEW"
run_deploy
ok "code 0" rc_is 0
ok "not recreated" test "$(calls_count ' up ')" == 0
ok "no backup" test "$(calls_count 'run --rm --no-deps -T --entrypoint sh backup')" == 0
ok "reported" has "$out" "is already running"
ok "incoming/ is empty" test ! -e "$deploy_dir/incoming/compose.yaml"
ok "current-image written" test "$(cat "$deploy_dir/state/current-image")" == "$NEW $ID_NEW"

new_case "same image, new compose.yaml"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_NEW"
echo "# previous version" >>"$deploy_dir/compose.yaml"
run_deploy
ok "code 0" rc_is 0
ok "recreated" calls_have "--force-recreate app | APP_IMAGE=$NEW"
ok "new compose.yaml accepted" same_file "$deploy_dir/compose.yaml" "$deploy_src/compose.yaml"

new_case "same image ID, other reference"
add_image "$BASE:latest" "$ID_NEW"
add_image "$NEW" "$ID_NEW"
set_app "$BASE:latest" "$ID_NEW"
run_deploy
ok "code 0" rc_is 0
ok "recreated" calls_have "--force-recreate app | APP_IMAGE=$NEW"
ok "Config.Image is the deployed reference" test "$(app_ref)" == "$NEW"

new_case "already set, but not ready"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_NEW"
touch "$STUB_DIR/not-ready"
run_deploy
ok "code 0" rc_is 0
ok "reported" has "$out" "is already set but the app is not ready"
ok "not reported as running" lacks "$out" "is already running"
ok "backup made" calls_have "run --rm --no-deps -T --entrypoint sh backup"
ok "recreated" calls_have "--no-deps --force-recreate app | APP_IMAGE=$NEW"
ok "ready afterwards" test ! -e "$STUB_DIR/not-ready"
ok "current-image written" test "$(cat "$deploy_dir/state/current-image")" == "$NEW $ID_NEW"

new_case "db runs without app"
add_image "$NEW" "$ID_NEW"
touch "$STUB_DIR/db-running"
run_deploy
ok "code 0" rc_is 0
ok "backup made" calls_before "run --rm --no-deps -T --entrypoint sh backup" "--force-recreate app"
ok "only the backup path in the log" has "$out" "database backup: /backups/epic_free_games_bot-predeploy-"
ok "app runs the new image" test "$(app_ref)" == "$NEW"

new_case "stack stopped, compose.yaml present"
add_image "$NEW" "$ID_NEW"
touch "$STUB_DIR/db-stopped"
run_deploy
ok "code 0" rc_is 0
ok "no backup without a running db" test "$(calls_count 'run --rm --no-deps -T --entrypoint sh backup')" == 0
ok "app runs the new image" test "$(app_ref)" == "$NEW"

new_case "app runs, db stopped"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
touch "$STUB_DIR/db-stopped"
run_deploy
ok "code 0" rc_is 0
ok "no backup without a running db" test "$(calls_count 'run --rm --no-deps -T --entrypoint sh backup')" == 0
ok "app runs the new image" test "$(app_ref)" == "$NEW"

# --- Сбои ----------------------------------------------------------------------------------------------------

new_case "failure with rollback"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
echo "$NEW" >"$STUB_DIR/unhealthy"
mkdir -p "$deploy_dir/state"
echo "$OLD $ID_OLD" >"$deploy_dir/state/current-image"
echo "# previous version" >>"$deploy_dir/compose.yaml"
cp "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
run_deploy
ok "code 1" rc_is 1
ok "previous image is back" test "$(app_ref)" == "$OLD"
ok "rollback by reference" calls_have "--force-recreate app | APP_IMAGE=$OLD"
ok "no docker tag" test "$(calls_count 'docker tag')" == 0
ok "previous compose.yaml is back" same_file "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
ok "app logs in state/last-failure.log" has "$deploy_dir/state/last-failure.log" "APP-LOG-LINE-STUB"
ok "log has the path to app logs" has "$out" "state/last-failure.log"
ok "current-image unchanged" test "$(cat "$deploy_dir/state/current-image")" == "$OLD $ID_OLD"
ok "summary has the code" has "$summary" "код 1"

new_case "rollback failed"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
printf '%s\n%s\n' "$NEW" "$OLD" >"$STUB_DIR/unhealthy"
run_deploy
ok "code 2" rc_is 2
ok "summary has the code" has "$summary" "код 2"

new_case "already set, still not ready after recreation"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_NEW"
echo "$NEW" >"$STUB_DIR/unhealthy"
run_deploy
ok "code 1" rc_is 1
ok "reported" has "$out" "sha-2222222 is still not ready; no previous version to roll back to"
ok "log has the path to app logs" has "$out" "state/last-failure.log"
ok "no rollback" lacks "$out" "rolling back"
ok "not reported as rollback failure" lacks "$out" "rollback failed"
ok "recreated once" test "$(calls_count '--force-recreate app')" == 1
ok "app logs in state/last-failure.log" has "$deploy_dir/state/last-failure.log" "APP-LOG-LINE-STUB"
ok "current-image not written" test ! -e "$deploy_dir/state/current-image"
ok "summary has the code" has "$summary" "код 1"

new_case "same reference, new compose.yaml, not ready"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_NEW"
echo "$NEW" >"$STUB_DIR/unhealthy"
echo "# previous version" >>"$deploy_dir/compose.yaml"
cp "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
run_deploy
ok "rollback to the previous compose.yaml is attempted" has "$out" "rolling back to $NEW"
ok "previous compose.yaml is back" same_file "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
ok "code 2 (previous one is not ready either)" rc_is 2

new_case "first deployment fails"
rm "$deploy_dir/compose.yaml"
echo "$NEW" >"$STUB_DIR/unhealthy"
run_deploy
ok "code 1" rc_is 1
ok "one attempt, no rollback" test "$(calls_count 'up -d --no-build --no-deps --force-recreate app')" == 1
ok "reported" has "$out" "first deployment"

new_case "pull fails"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
touch "$STUB_DIR/pull-fail"
run_deploy
ok "code 1" rc_is 1
ok "not recreated" test "$(calls_count ' up ')" == 0
ok "app unchanged" test "$(app_ref)" == "$OLD"

new_case "backup fails"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
touch "$STUB_DIR/backup-fail"
echo "# previous version" >>"$deploy_dir/compose.yaml"
cp "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
run_deploy
ok "code 1" rc_is 1
ok "not recreated" test "$(calls_count ' up ')" == 0
ok "compose.yaml unchanged" same_file "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"

new_case "compose ps fails"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
touch "$STUB_DIR/ps-fail"
echo "# previous version" >>"$deploy_dir/compose.yaml"
cp "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
run_deploy
ok "code 1" rc_is 1
ok "reported" has "$out" "docker compose ps failed, nothing changed"
ok "no pull" test "$(calls_count 'docker pull')" == 0
ok "not recreated" test "$(calls_count ' up ')" == 0
ok "no backup" test "$(calls_count 'backup')" == 0
ok "compose.yaml unchanged" same_file "$deploy_dir/compose.yaml" "$case_dir/old-compose.yaml"
ok "app unchanged" test "$(app_ref)" == "$OLD"
ok "summary has the code" has "$summary" "код 1"

new_case "lock is busy"
mkdir -p "$deploy_dir/state"
flock -o "$deploy_dir/state/update.lock" sleep 5 >/dev/null 2>&1 &
holder=$!
for _ in $(seq 1 50); do
  if ! flock -n "$deploy_dir/state/update.lock" true; then break; fi
  sleep 0.1
done
LOCK_TIMEOUT=1 run_deploy
kill "$holder" 2>/dev/null || true
wait "$holder" 2>/dev/null || true
ok "code 75" rc_is 75
ok "docker is not called" no_docker_calls
ok "summary has the code" has "$summary" "код 75"

new_case "interrupted while switching"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
echo "$NEW" >"$STUB_DIR/unhealthy"
cp "$deploy_src/update.sh" "$deploy_dir/update.sh"
set +e
READY_TIMEOUT=30 bash "$deploy_dir/update.sh" sha-2222222 >"$out" 2>&1 &
pid=$!
for _ in $(seq 1 100); do
  if calls_have "--force-recreate app | APP_IMAGE=$NEW"; then break; fi
  sleep 0.1
done
kill -TERM "$pid"
wait "$pid"
rc=$?
set -e
ok "code 1" rc_is 1
ok "rolled back" test "$(app_ref)" == "$OLD"
ok "state saved" test -s "$deploy_dir/state/interrupted"
ok "output has only script lines" only_script_lines

# --- Чистка образов -------------------------------------------------------------------------------------------

new_case "image cleanup"
add_image "$OLD" "$ID_OLD" "2026-11-01 10:00:00 +0000 UTC"
for n in 1 2 3 4 5 6 7; do
  add_image "$BASE:sha-aaaaaa$n" "$(fake_id $((n + 2)))" "2026-12-1$n 10:00:00 +0000 UTC"
done
add_image "$BASE:latest" "$(fake_id 9)" "2026-12-17 10:00:00 +0000 UTC"
add_image "ghcr.io/example/other-app:sha-aaaaaa1" "$(fake_id f)" "2026-01-01 10:00:00 +0000 UTC"
add_image "postgres:18-alpine" "$(fake_id e)" "2026-01-01 10:00:00 +0000 UTC"
set_app "$OLD" "$ID_OLD"
run_deploy
ok "code 0" rc_is 0
ok "filter by this repository" calls_have "image ls --no-trunc --filter reference=$BASE:*"
for kept in "$NEW" "$OLD" "$BASE:sha-aaaaaa4" "$BASE:sha-aaaaaa5" "$BASE:sha-aaaaaa6" "$BASE:sha-aaaaaa7" \
  "$BASE:latest" "ghcr.io/example/other-app:sha-aaaaaa1" "postgres:18-alpine"; do
  ok "kept $kept" grep -q "^$kept"$'\t' "$STUB_DIR/images"
done
for removed in "$BASE:sha-aaaaaa1" "$BASE:sha-aaaaaa2" "$BASE:sha-aaaaaa3"; do
  ok "removed $removed" calls_have "docker image rm $removed |"
done
ok "only three removed" test "$(calls_count 'docker image rm')" == 3
ok "no global prune" test "$(calls_count 'prune')" == 0

echo "deploy tests: $passed passed, $failed failed"
[[ "$failed" == 0 ]]
