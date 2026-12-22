#!/usr/bin/env bash
# Дополнительные независимые сценарии тестировщика (AC-1…AC-12); заголовок и помощники — как в run.sh.
# Запуск: bash deploy/tests/extra-run.sh — в CI (задача lint) и локально (Git Bash: flock эмулируется заглушкой).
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
# shellcheck disable=SC2034 # общий заголовок с run.sh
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


SECRET_MARK=SECRETMARK-do-not-print

# --- AC-8: откат на прежнюю Config.Image (не тег sha), без docker tag ----------------------------------------------
new_case "AC-8 rollback to a non-sha reference"
add_image "$BASE:latest" "$ID_OLD"
set_app "$BASE:latest" "$ID_OLD"
echo "$NEW" >"$STUB_DIR/unhealthy"
rm -f "$deploy_dir/state/current-image"
run_deploy
ok "AC-8 code 1" rc_is 1
ok "AC-8 app back on :latest" test "$(app_ref)" == "$BASE:latest"
ok "AC-8 rollback uses prev Config.Image" calls_have "--force-recreate app | APP_IMAGE=$BASE:latest"
ok "AC-8 no docker tag" test "$(calls_count 'docker tag')" == 0

# --- AC-7: тот же ref, другой ID (тег переехал) — пересоздать ---------------------------------------------------
new_case "AC-7 same reference, other ID"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_OLD"
run_deploy
ok "AC-7 code 0" rc_is 0
ok "AC-7 recreated" calls_have "--force-recreate app | APP_IMAGE=$NEW"
ok "AC-7 current-image has new id" test "$(cat "$deploy_dir/state/current-image")" == "$NEW $ID_NEW"

# --- AC-7: Config.Image после up не равен ссылке выкладки — не успех ------------------------------------------
new_case "AC-7 Config.Image mismatch after up"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
mkdir -p "$root/wrap"
cat >"$root/wrap/docker" <<WRAP
#!/usr/bin/env bash
bash "$tests_dir/stub.sh" docker "\$@" || exit \$?
if [[ " \$* " == *" up "* && "\${APP_IMAGE:-}" == "$NEW" ]]; then echo "$OLD $ID_NEW" >"\$STUB_DIR/app"; fi
WRAP
chmod +x "$root/wrap/docker"
DOCKER="$root/wrap/docker" run_deploy
ok "AC-7 mismatch is failure code 1" rc_is 1
ok "AC-7 reported" has "$out" "instead of $NEW"
ok "AC-7 current-image not rewritten to new" test ! -s "$deploy_dir/state/current-image"

# --- AC-4: содержимое .env не попадает в лог и итог ------------------------------------------------------------
new_case "AC-4 .env content not printed (success)"
echo "POSTGRES_PASSWORD=$SECRET_MARK" >>"$deploy_dir/.env"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
run_deploy
ok "AC-4 code 0" rc_is 0
ok "AC-4 no secret in log" lacks "$out" "$SECRET_MARK"
ok "AC-4 no secret in summary" lacks "$summary" "$SECRET_MARK"
ok "AC-4 no secret in last-run.log" lacks "$deploy_dir/state/last-run.log" "$SECRET_MARK"

new_case "AC-4 .env content not printed (failure)"
echo "POSTGRES_PASSWORD=$SECRET_MARK" >>"$deploy_dir/.env"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
echo "$NEW" >"$STUB_DIR/unhealthy"
run_deploy
ok "AC-4 code 1" rc_is 1
ok "AC-4 no secret in log" lacks "$out" "$SECRET_MARK"
ok "AC-4 no secret in summary" lacks "$summary" "$SECRET_MARK"
ok "AC-4 no app logs in log" lacks "$out" "APP-LOG-LINE"

ok "AC-4 no set -x in scripts" test "$(grep -cE '^\s*set .*-[a-z]*x|bash -x|xtrace' "$deploy_src/update.sh" "$deploy_src/runner-deploy.sh" | grep -vc ':0$' || true)" == 0
ok "AC-4 no compose config without --quiet" test "$(grep -hE 'compose.* config' "$deploy_src/update.sh" "$deploy_src/runner-deploy.sh" "$deploy_src/../.github/workflows/ci.yml" | grep -vc -- '--quiet' || true)" == 0
ok "AC-4 deploy job has no secrets" test "$(sed -n '/^  deploy:/,$p' "$deploy_src/../.github/workflows/ci.yml" | grep -c 'secrets\.' || true)" == 0

# --- AC-6: APP_IMAGE с портом реестра и дайджестом --------------------------------------------------------------
new_case "AC-6 registry with port and digest in APP_IMAGE"
printf 'APP_IMAGE=localhost:5000/team/app:latest\n' >"$deploy_dir/.env"
run_update sha-2222222
ok "AC-6 code 0" rc_is 0
ok "AC-6 pulled by base with registry port" calls_have "docker pull --quiet localhost:5000/team/app:sha-2222222"

new_case "AC-6 digest in APP_IMAGE"
printf 'APP_IMAGE=ghcr.io/example/app@sha256:%064d\n' 0 >"$deploy_dir/.env"
run_update sha-2222222
ok "AC-6 code 0" rc_is 0
ok "AC-6 digest dropped" calls_have "docker pull --quiet ghcr.io/example/app:sha-2222222"

new_case "AC-6 APP_IMAGE missing in .env"
echo "POSTGRES_DB=x" >"$deploy_dir/.env"
run_update sha-2222222
ok "AC-6 code 64" rc_is 64
ok "AC-6 docker not called" no_docker_calls

# --- AC-9: update.sh сам: замок занят — 75 ---------------------------------------------------------------------
new_case "AC-9 update.sh lock busy"
mkdir -p "$deploy_dir/state"
flock -o "$deploy_dir/state/update.lock" sleep 5 >/dev/null 2>&1 &
holder=$!
for _ in $(seq 1 50); do if ! flock -n "$deploy_dir/state/update.lock" true; then break; fi; sleep 0.1; done
LOCK_TIMEOUT=1 run_update sha-2222222
kill "$holder" 2>/dev/null || true
wait "$holder" 2>/dev/null || true
ok "AC-9 code 75" rc_is 75
ok "AC-9 docker not called" no_docker_calls

# --- AC-5: каталог выкладки через symlink внутрь рабочей папки runner и через .. -------------------------------------
new_case "AC-5 DEPLOY_DIR symlink into runner work folder"
mkdir -p "$work_dir/EpicFreeGamesBot/inner"
echo "APP_IMAGE=$BASE:latest" >"$work_dir/EpicFreeGamesBot/inner/.env"
ln -s "$work_dir/EpicFreeGamesBot/inner" "$case_dir/srv/link" 2>/dev/null || cp -r "$work_dir/EpicFreeGamesBot/inner" "$case_dir/srv/link"
if [[ -L "$case_dir/srv/link" ]]; then
  before="$(snapshot)"
  DEPLOY_DIR_UNDER_TEST="$case_dir/srv/link" run_deploy
  ok "AC-5 symlink: code 64" rc_is 64
  ok "AC-5 symlink: unchanged" test "$before" == "$(snapshot)"
else
  echo "note: symlinks unavailable, symlink case skipped"
fi

new_case "AC-5 DEPLOY_DIR with .. into runner"
mkdir -p "$work_dir/EpicFreeGamesBot/inner"
echo "APP_IMAGE=$BASE:latest" >"$work_dir/EpicFreeGamesBot/inner/.env"
before="$(snapshot)"
DEPLOY_DIR_UNDER_TEST="$case_dir/srv/epic/../../runner/_work/EpicFreeGamesBot/EpicFreeGamesBot/inner" run_deploy
ok "AC-5 dotdot: code 64" rc_is 64
ok "AC-5 dotdot: unchanged" test "$before" == "$(snapshot)"

new_case "AC-5 data in state/backups/.env preserved"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
mkdir -p "$deploy_dir/state" "$deploy_dir/backups"
echo keep >"$deploy_dir/state/other"; echo keep >"$deploy_dir/backups/a.dump"
cp "$deploy_dir/.env" "$case_dir/env-before"
run_deploy
ok "AC-5 code 0" rc_is 0
ok "AC-5 state/other kept" test "$(cat "$deploy_dir/state/other")" == keep
ok "AC-5 backup kept" test "$(cat "$deploy_dir/backups/a.dump")" == keep
ok "AC-5 .env kept" same_file "$deploy_dir/.env" "$case_dir/env-before"
ok "AC-5 no temp files left" test -z "$(find "$deploy_dir" -maxdepth 2 -name '.install.*' -o -name '*.tmp' | head -1)"

# PID родителя: в Linux — поле PPid в /proc/PID/status, в Git Bash — файл /proc/PID/ppid.
# Процесс мог уже завершиться — тогда вывод пустой и код 0.
parent_pid() {
  if [[ -r "/proc/$1/ppid" ]]; then
    cat "/proc/$1/ppid" 2>/dev/null || true
  else
    awk '$1 == "PPid:" { print $2 }' "/proc/$1/status" 2>/dev/null || true
  fi
}

# --- AC-8/AC-9: TERM на runner-deploy во время переключения ----------------------------------------------------------
new_case "AC-8 TERM to runner-deploy while switching"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
echo "$NEW" >"$STUB_DIR/unhealthy"
set +e
GITHUB_SHA="$SHA_NEW" GITHUB_REPOSITORY=example/EpicFreeGamesBot GITHUB_SERVER_URL=https://github.invalid \
  RUNNER_WORKSPACE="$work_dir" GITHUB_WORKSPACE="$work_dir/EpicFreeGamesBot" GITHUB_STEP_SUMMARY="$summary" \
  DEPLOY_DIR="$deploy_dir" READY_TIMEOUT=30 bash "$deploy_src/runner-deploy.sh" >"$out" 2>&1 &
pid=$!
for _ in $(seq 1 100); do if calls_have "--force-recreate app | APP_IMAGE=$NEW"; then break; fi; sleep 0.1; done
children=()
for d in /proc/[0-9]*; do
  if [[ "$(parent_pid "${d#/proc/}")" == "$pid" ]]; then children+=("${d#/proc/}"); fi
done
ok "AC-8 TERM: update.sh child found" test "${#children[@]}" -gt 0
kill -TERM "$pid" "${children[@]}" 2>/dev/null
wait "$pid"
rc=$?
set -e
ok "AC-8 TERM: code 1" rc_is 1
ok "AC-8 TERM: rolled back" test "$(app_ref)" == "$OLD"
ok "AC-8 TERM: state/interrupted" test -s "$deploy_dir/state/interrupted"
ok "AC-8 TERM: summary code 1" has "$summary" "код 1"
ok "AC-8 TERM: only script lines" only_script_lines

# --- AC-10: очистка не трогает образы с тем же ID под чужим именем и не падает на пустом списке --------------------
new_case "AC-10 cleanup with foreign image sharing no name"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
add_image "docker.io/library/${BASE##*/}:sha-1" "$(fake_id d)" "2020-01-01 00:00:00 +0000 UTC"
add_image "$BASE-extra:sha-1" "$(fake_id c)" "2020-01-01 00:00:00 +0000 UTC"
run_deploy
ok "AC-10 code 0" rc_is 0
ok "AC-10 foreign-name image kept" grep -q "^docker.io/library/${BASE##*/}:sha-1" "$STUB_DIR/images"
ok "AC-10 base-extra image kept" grep -q "^$BASE-extra:sha-1" "$STUB_DIR/images"
ok "AC-10 nothing removed" test "$(calls_count 'docker image rm')" == 0

# --- Раунд 1: «уже стоит» только при /health/ready ---------------------------------------------------------------
new_case "AC-7 already set but not ready"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_NEW"
touch "$STUB_DIR/not-ready"
cp "$deploy_src/compose.yaml" "$deploy_dir/compose.yaml"
run_deploy
ok "AC-7 not-ready: code 0" rc_is 0
ok "AC-7 not-ready: recreated" test "$(calls_count ' up ')" -ge 1
ok "AC-7 not-ready: reported" has "$out" "not ready"
ok "AC-7 not-ready: no 'nothing to do'" lacks "$out" "nothing to do"

new_case "AC-7 already set and ready"
add_image "$NEW" "$ID_NEW"
set_app "$NEW" "$ID_NEW"
run_deploy
ok "AC-7 ready: code 0" rc_is 0
ok "AC-7 ready: nothing to do" has "$out" "nothing to do"
ok "AC-7 ready: not recreated" test "$(calls_count ' up ')" == 0

# --- Бэкап при запущенной db без app ---------------------------------------------------------------------------
new_case "AC-6 backup with db running and no app"
touch "$STUB_DIR/db-running"
run_deploy
ok "AC-6 db-only: code 0" rc_is 0
ok "AC-6 db-only: backup made" has "$out" "database backup: /backups/"
ok "AC-6 db-only: app runs the new image" test "$(app_ref)" == "$NEW"

new_case "AC-6 no backup when db is not running and no app"
run_deploy
ok "AC-6 no-db: code 0" rc_is 0
ok "AC-6 no-db: no backup" lacks "$out" "database backup"

new_case "AC-6 backup fails with db only"
touch "$STUB_DIR/db-running" "$STUB_DIR/backup-fail"
run_deploy
ok "AC-6 db-only backup fail: code 1" rc_is 1
ok "AC-6 db-only backup fail: not recreated" test "$(calls_count 'force-recreate')" == 0
ok "AC-6 db-only backup fail: no app" test ! -f "$STUB_DIR/app"

# --- compose ps упал — 1 без изменений -------------------------------------------------------------------------
new_case "AC-9 compose ps fails"
add_image "$OLD" "$ID_OLD"
set_app "$OLD" "$ID_OLD"
touch "$STUB_DIR/ps-fail"
cp "$deploy_dir/compose.yaml" "$case_dir/compose-before"
run_deploy
ok "AC-9 ps-fail: code 1" rc_is 1
ok "AC-9 ps-fail: no up" test "$(calls_count ' up ')" == 0
ok "AC-9 ps-fail: no backup" test "$(calls_count 'backup')" == 0
ok "AC-9 ps-fail: no pull" test "$(calls_count 'docker pull')" == 0
ok "AC-9 ps-fail: app unchanged" test "$(app_ref)" == "$OLD"
ok "AC-9 ps-fail: compose.yaml unchanged" same_file "$deploy_dir/compose.yaml" "$case_dir/compose-before"
ok "AC-9 ps-fail: no prev compose" test ! -e "$deploy_dir/compose.yaml.prev"
ok "AC-9 ps-fail: reported" has "$out" "nothing changed"

# --- DEPLOY_DIR = предок рабочей папки runner -------------------------------------------------------------------
new_case "AC-5 DEPLOY_DIR is an ancestor of the runner work folder"
echo "APP_IMAGE=$BASE:latest" >"$case_dir/runner/.env"
before="$(snapshot)"
DEPLOY_DIR_UNDER_TEST="$case_dir/runner" run_deploy
ok "AC-5 ancestor: code 64" rc_is 64
ok "AC-5 ancestor: unchanged" test "$before" == "$(snapshot)"
ok "AC-5 ancestor: reason" has "$out" "contains the runner work folder"
ok "AC-5 ancestor: docker not called" no_docker_calls

new_case "AC-5 DEPLOY_DIR is /"
before="$(snapshot)"
DEPLOY_DIR_UNDER_TEST="/" run_deploy
ok "AC-5 root: code 64" rc_is 64
ok "AC-5 root: unchanged" test "$before" == "$(snapshot)"

# --- Права 700 на state/, backups/, incoming/ ---------------------------------------------------------------------
new_case "AC-5 modes of state, backups, incoming"
rmdir "$deploy_dir/state" "$deploy_dir/backups" "$deploy_dir/incoming" 2>/dev/null || true
run_deploy
ok "AC-5 modes: code 0" rc_is 0
# Пропуск — только если сама файловая система не хранит права (NTFS в Git Bash), а не по результату выкладки.
mkdir "$case_dir/mode-probe"
chmod 700 "$case_dir/mode-probe"
if [[ "$(stat -c %a "$case_dir/mode-probe")" == 700 ]]; then
  for d in state backups incoming; do ok "AC-5 mode 700 on $d" test "$(stat -c %a "$deploy_dir/$d")" == 700; done
else
  echo "note: filesystem does not keep POSIX modes, mode 700 not verified"
fi
ok "AC-5 chmod 700 in runner-deploy.sh" grep -q 'chmod 700 .*state.*incoming.*backups' "$deploy_src/runner-deploy.sh"

echo "extra tests: $passed passed, $failed failed"
[[ "$failed" == 0 ]]
