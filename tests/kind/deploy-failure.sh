#!/usr/bin/env bash
# Checks that a broken deploy stops within minutes and shows why (docs/17, D-33). It runs
# helm/aks-install.sh, the script that deploys inside AKS, against the kind cluster that
# tests/kind/kind-journey.sh left running, and breaks it on purpose: a service that crashes, an image
# that does not exist, a pod with no room on the node, a broker and a db-setup job that cannot start.
# Then a normal deploy must repair everything. Free, and nothing in Azure.
#
# CLUSTER=name uses another cluster than nerdy-logistics.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
CLUSTER=${CLUSTER:-nerdy-logistics}; NS=nerdy-logistics
CURL_IMAGE=$(sed -n 's/^CURL_IMAGE=//p' "$ROOT/tests/kind/kind-journey.sh")
WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
(umask 077; kind get kubeconfig --name "$CLUSTER" > "$WORK/kubeconfig"); export KUBECONFIG="$WORK/kubeconfig"
TAG=$(kubectl -n "$NS" get deploy payment -o jsonpath='{.spec.template.spec.containers[0].image}'); TAG=${TAG##*:}

# The same flat folder that helm/deploy-azure-dev.sh sends to AKS, with the kind values.
for chart in rabbitmq nerdy-logistics; do
  helm package "$ROOT/helm/$chart" -d "$WORK/pkg" >/dev/null; mv "$WORK/pkg/$chart-"*.tgz "$WORK/$chart.tgz"
done
echo "{}" > "$WORK/rabbitmq.values.yaml"
cp "$ROOT/tests/kind/nerdy-logistics.values.yaml" "$WORK/nerdy-logistics.values.yaml"
cp "$ROOT/helm/aks-install.sh" "$ROOT"/tests/smoke/*journey*.sh "$WORK/"

pass=0; fail=0
report() { if [ "$2" -eq 0 ]; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }
# deploy LIMIT VALUES: runs the script with these extra values, and RABBITMQ for the broker's chart.
# Sets rc and seconds; rc 124 means that it still ran after LIMIT seconds and was stopped here.
deploy() {
  printf '%s\n' "$2" > "$WORK/nerdy-logistics.generated.yaml"
  printf '%s\n' "${RABBITMQ:-}" > "$WORK/rabbitmq.generated.yaml"
  local start=$SECONDS pid
  (cd "$WORK" && exec bash aks-install.sh deploy "$NS" "$CURL_IMAGE") > "$WORK/out.log" 2>&1 & pid=$!
  while kill -0 "$pid" 2>/dev/null; do
    if [ $((SECONDS-start)) -ge "$1" ]; then pkill -P "$pid" || true; kill "$pid" 2>/dev/null || true; wait "$pid" 2>/dev/null || true; rc=124; seconds=$((SECONDS-start)); return; fi
    sleep 1
  done
  rc=0; wait "$pid" || rc=$?; seconds=$((SECONDS-start))
}
# broken NAME LIMIT VALUES TEXT...: the deploy must fail by itself within LIMIT seconds, and its output must hold every TEXT.
broken() {
  local name=$1 limit=$2 values=$3 text missing="" ok=0; shift 3
  deploy "$limit" "$values"
  for text in "$@"; do grep -qF -- "$text" "$WORK/out.log" || missing="$missing \"$text\""; done
  if [ "$rc" -eq 0 ] || [ "$rc" -eq 124 ] || [ -n "$missing" ]; then ok=1; fi
  report "$name: stopped after $seconds s and showed why" "$ok"
  [ "$ok" -eq 0 ] || { echo "      exit code $rc, missing:${missing:- nothing}. Last lines:"; tail -n 25 "$WORK/out.log" | cut -c1-200 | sed 's/^/      /'; }
}

echo "== Broken deploys"
CRASH="image: { tag: $TAG }
services: { tracking: { database: missing } }"
broken "A service that crashes at startup" 120 "$CRASH" "FAIL  tracking-" "Unknown database 'missing'"
broken "The same broken deploy again" 120 "$CRASH" "FAIL  tracking-" "Unknown database 'missing'"
broken "An image that does not exist" 60 "image: { tag: no-such-tag }" "FAIL  " "payment-" ": ErrImageNeverPull"
DEPLOY_SECONDS=45 broken "A pod with no room on the node" 75 "image: { tag: $TAG }
services: { booking: { resources: { requests: { memory: 900Gi }, limits: { memory: 900Gi } } } }" \
  "FAIL  booking" "Insufficient memory"
RABBITMQ="image: { repository: registry.invalid/rabbitmq }" \
  broken "A broker that cannot start" 90 "image: { tag: $TAG }" "FAIL  rabbitmq-0: "
DEPLOY_SECONDS=30 broken "A db-setup job that cannot start" 60 "image: { tag: $TAG }
dbSetup: { image: registry.invalid/mysql }" "FAIL  nerdy-logistics: helm could not install the chart" "registry.invalid/mysql"

echo "== A normal deploy afterwards"
deploy 240 "image: { tag: $TAG }"
rolled_out=$(grep -c '^PASS  .* is rolled out and ready$' "$WORK/out.log" || true)
# The script itself ends with an error here, because kind has no Azure identities or Key Vault.
journeys=$(grep -cE '^PASS  .* (reaches tracking|is refunded|all through the page)$' "$WORK/out.log" || true)
ok=0; [ "$rolled_out" -eq 6 ] && [ "$journeys" -eq 5 ] || ok=1
report "The next deploy works again, and the page and all parcels work, in $seconds s" "$ok"
[ "$ok" -eq 0 ] || tail -n 40 "$WORK/out.log" | cut -c1-200 | sed 's/^/      /'

echo "== $pass passed, $fail failed"
[ "$fail" -eq 0 ]
