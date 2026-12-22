#!/usr/bin/env bash
# Проверка защиты self-hosted runner: deploy/check-workflows.py на workflow репозитория и на примерах
# из deploy/tests/workflows (good*.yml должны проходить, bad-*.yml — падать). Нужны python3 и PyYAML.
# PYTHON — интерпретатор (по умолчанию python3).

set -euo pipefail

cd "$(dirname "$0")/../.."
python="${PYTHON:-python3}"
checker=deploy/check-workflows.py
failed=0

"$python" -c 'import yaml' || { echo "PyYAML is required (Ubuntu: sudo apt-get install python3-yaml)"; exit 1; }

echo "== workflows of the repository"
"$python" "$checker" || failed=1

for fixture in deploy/tests/workflows/*.yml; do
  if "$python" "$checker" "$fixture" >/dev/null; then result=pass; else result=fail; fi
  case "$(basename "$fixture")" in
    bad-*) expected=fail ;;
    *) expected=pass ;;
  esac
  if [[ "$result" == "$expected" ]]; then
    echo "ok: $fixture ($result)"
  else
    echo "FAIL: $fixture expected $expected, got $result"
    failed=1
  fi
done

exit "$failed"
