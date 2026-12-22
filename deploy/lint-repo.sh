#!/usr/bin/env bash
# Проверки репозитория для задачи lint в CI (docs/kb/deployment.md):
#  1. Все *.sh в git — с режимом 100755 (их запускают на сервере и в CI).
#  2. В docs/ и deploy/ нет строк, похожих на токены, ключи, пароли и email.
#     Лог Actions публичный, поэтому найденное печатается только как «файл:строка», без содержимого.
# Запуск из любого места рабочей копии: bash deploy/lint-repo.sh

set -euo pipefail

cd "$(git rev-parse --show-toplevel)"
status=0

while IFS=$'\t' read -r meta path; do
  mode="${meta%% *}"
  if [[ "$mode" != 100755 ]]; then
    echo "::error file=$path::mode $mode in git, expected 100755 (git update-index --chmod=+x $path)"
    status=1
  fi
done < <(git ls-files -s -- '*.sh')

patterns=(
  '[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}'  # email
  '(ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{36}'                             # токен GitHub
  'github_pat_[A-Za-z0-9_]{20,}'                                      # fine-grained токен GitHub
  '[0-9]{8,10}:[A-Za-z0-9_-]{35}'                                     # токен бота Telegram
  '[0-9][A-Za-z0-9]{24,27}_[A-Za-z0-9]{20,22}'                        # authtoken ngrok
  'AKIA[0-9A-Z]{16}'                                                  # ключ AWS
  '-----BEGIN [A-Z ]*PRIVATE KEY-----'                                # закрытый ключ
  '[Pp]assword=[^$<{;[:space:]]{6,}'                                  # пароль в строке подключения
  '(PASSWORD|TOKEN|SECRET)=[^$<{[:space:]]{6,}'                       # заполненная переменная .env
)
grep_args=()
for pattern in "${patterns[@]}"; do grep_args+=(-e "$pattern"); done

# Код git grep (pipefail): 0 — есть совпадения, 1 — нет, 2 и больше — ошибка (её нельзя считать «чисто»).
grep_status=0
matches="$(git grep -nIE "${grep_args[@]}" -- docs deploy | cut -d: -f1,2)" || grep_status=$?
case "$grep_status" in
  0)
    while IFS= read -r match; do
      echo "::error file=${match%%:*},line=${match##*:}::secret-like string (token, key, password or email)"
    done <<<"$matches"
    status=1
    ;;
  1) ;;
  *)
    echo "::error::git grep failed with code $grep_status: secret-like strings were not checked"
    status=1
    ;;
esac

if [[ "$status" == 0 ]]; then echo "script modes and secret-like strings: OK"; fi
exit "$status"
