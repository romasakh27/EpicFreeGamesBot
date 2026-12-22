#!/usr/bin/env python3
"""Защита self-hosted runner в публичном репозитории (docs/kb/deployment.md, «Защита runner»).

Запуск: python3 deploy/check-workflows.py [файлы] — без аргументов проверяются .github/workflows/*.yml и *.yaml.
Код 1 и список нарушений, если в каком-либо workflow:
  - есть триггер pull_request_target или workflow_run (код чужой ветки с правами основного репозитория);
  - job вызывает reusable workflow (jobs.<id>.uses) — куда он попадёт, отсюда не проверить;
  - runs-on задан выражением ${{ }} (в том числе через matrix) — метку нельзя проверить статически;
  - job может попасть на self-hosted runner (метка self-hosted, любая метка не машины GitHub или группа runner),
    а его if не требует одновременно github.event_name == 'push' и github.ref == 'refs/heads/main'.
PyYAML читает YAML 1.1, где ключ on становится True, — это учитывается.
"""

import glob
import re
import sys

import yaml

FORBIDDEN_TRIGGERS = {"pull_request_target", "workflow_run"}
REQUIRED_CONDITIONS = ("github.event_name == 'push'", "github.ref == 'refs/heads/main'")
GITHUB_HOSTED_LABEL = re.compile(r"^(ubuntu|windows|macos)-[0-9a-z.-]+$")


def triggers(workflow):
    on = workflow.get("on", workflow.get(True))
    if isinstance(on, str):
        return {on}
    if isinstance(on, list):
        return {str(item) for item in on}
    if isinstance(on, dict):
        return {str(key) for key in on}
    return set()


def has_expression(value):
    if isinstance(value, str):
        return "${{" in value
    if isinstance(value, list):
        return any(has_expression(item) for item in value)
    if isinstance(value, dict):
        return any(has_expression(item) for item in value.values())
    return False


def runner_problem(runs_on):
    """Возвращает (может ли job попасть на self-hosted runner, нарушение или None)."""
    if runs_on is None:
        return False, "runs-on is missing"
    if has_expression(runs_on):
        return False, "runs-on uses an expression (${{ }} or matrix): the runner label cannot be checked"
    if isinstance(runs_on, str):
        labels = [runs_on]
    elif isinstance(runs_on, list):
        labels = runs_on
    elif isinstance(runs_on, dict):
        if "group" in runs_on:
            return True, None
        labels = runs_on.get("labels", [])
        labels = [labels] if isinstance(labels, str) else labels
    else:
        return False, "runs-on has an unknown form"
    if not labels or not all(isinstance(label, str) for label in labels):
        return False, "runs-on has an unknown form"
    self_hosted = any(label == "self-hosted" or not GITHUB_HOSTED_LABEL.match(label) for label in labels)
    return self_hosted, None


def push_to_main_only(condition):
    """if должен быть конъюнкцией (&&) и содержать оба условия; || и отрицание ! не допускаются."""
    if not isinstance(condition, str):
        return False
    expression = condition.strip()
    if expression.startswith("${{") and expression.endswith("}}"):
        expression = expression[3:-2]
    expression = re.sub(r"\s+", " ", expression).strip()
    if "||" in expression or re.search(r"!(?!=)", expression):
        return False
    parts = [part.strip() for part in expression.split("&&")]
    return all(required in parts for required in REQUIRED_CONDITIONS)


def check(path):
    problems = []
    with open(path, encoding="utf-8") as stream:
        workflow = yaml.safe_load(stream)
    if not isinstance(workflow, dict):
        return [f"{path}: not a workflow"]
    for trigger in sorted(triggers(workflow) & FORBIDDEN_TRIGGERS):
        problems.append(f"{path}: trigger {trigger} is not allowed")
    jobs = workflow.get("jobs")
    if not isinstance(jobs, dict):
        return problems + [f"{path}: no jobs"]
    for name, job in jobs.items():
        if not isinstance(job, dict):
            problems.append(f"{path}: job {name}: unknown form")
            continue
        if "uses" in job:
            problems.append(f"{path}: job {name}: reusable workflows (uses:) are not allowed")
            continue
        self_hosted, problem = runner_problem(job.get("runs-on"))
        if problem:
            problems.append(f"{path}: job {name}: {problem}")
        elif self_hosted and not push_to_main_only(job.get("if")):
            problems.append(
                f"{path}: job {name}: self-hosted job needs "
                "if: github.event_name == 'push' && github.ref == 'refs/heads/main'"
            )
    return problems


def main(paths):
    if not paths:
        paths = sorted(glob.glob(".github/workflows/*.yml") + glob.glob(".github/workflows/*.yaml"))
    if not paths:
        print("no workflow files found")
        return 1
    problems = [problem for path in paths for problem in check(path)]
    for problem in problems:
        print(f"::error::{problem}")
    if problems:
        return 1
    print(f"self-hosted runner protection: {len(paths)} workflow file(s) OK")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
