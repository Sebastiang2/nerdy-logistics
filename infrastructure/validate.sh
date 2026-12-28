#!/usr/bin/env bash
# Checks the formatting of all Terraform code, then validates every root and module.
# It never reads a backend or calls a cloud API, so it needs no login and costs nothing.
# Usage: infrastructure/validate.sh            (the CI workflow runs the same script)
set -euo pipefail
cd "$(dirname "$0")"

echo "== terraform fmt"
terraform fmt -check -recursive .
echo "PASS  formatting"

# Providers are downloaded once per run. A module's lock file is throwaway, so the cache may fill it.
export TF_PLUGIN_CACHE_DIR="${TF_PLUGIN_CACHE_DIR:-$(mktemp -d)}"
export TF_PLUGIN_CACHE_MAY_BREAK_DEPENDENCY_LOCK_FILE=true
export TF_IN_AUTOMATION=1
log=$(mktemp); trap 'rm -f "$log"' EXIT

echo "== terraform validate"
pass=0; fail=0
for dir in $(find . -name '*.tf' -not -path '*/.terraform/*' -exec dirname {} \; | sort -u); do
  dir=${dir#./}
  # Roots must match their committed lock file. Modules have none.
  case "$dir" in
    modules/*) lock=() ;;
    *) lock=(-lockfile=readonly) ;;
  esac
  # ${lock[@]+...} keeps an empty array safe under set -u in the bash 3.2 that macOS ships.
  if terraform -chdir="$dir" init -backend=false -input=false ${lock[@]+"${lock[@]}"} >"$log" 2>&1 \
     && terraform -chdir="$dir" validate -no-color >>"$log" 2>&1; then
    echo "PASS  $dir"; pass=$((pass+1))
  else
    echo "FAIL  $dir"; sed 's/^/      /' "$log"; fail=$((fail+1))
  fi
done

echo "== $pass passed, $fail failed"
[ "$fail" -eq 0 ]
