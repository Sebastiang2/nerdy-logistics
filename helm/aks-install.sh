#!/usr/bin/env bash
# Runs inside AKS through az aks command invoke, started by helm/deploy-azure-dev.sh; not by hand.
# The files beside it: the packaged charts, their values and the journey scripts.
#
#   aks-install.sh deploy|test NAMESPACE CURL_IMAGE
#
# deploy installs or upgrades both charts and then checks; test only checks.
set -uo pipefail
MODE=$1; NS=$2; CURL_IMAGE=$3
WORKLOADS="payment booking shipment tracking db-setup rabbitmq"
pass=0; fail=0
check() { if "${@:2}" >/dev/null 2>&1; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }
k() { kubectl -n "$NS" "$@"; }
# Output is captured before grep reads it. "cmd | grep -q" is unsafe with pipefail: grep stops at the
# first match, cmd may die of SIGPIPE, and a negated check then passes. A failed cmd must fail too.
diagnose() {
  echo "--- pods"; k get pods -o wide
  echo "--- recent events"; k get events --sort-by=.lastTimestamp | tail -40
  echo "--- db-setup log"; k logs job/db-setup --tail=50 2>&1 || true
}
echo "--- tools in the command pod: helm $(helm version --short), $(kubectl version --client 2>/dev/null | head -1)"

if [ "$MODE" = deploy ]; then
  echo "== Install"
  kubectl create namespace "$NS" --dry-run=client -o yaml | kubectl apply -f - >/dev/null
  kubectl label namespace "$NS" pod-security.kubernetes.io/enforce=restricted --overwrite >/dev/null
  if ! helm upgrade --install rabbitmq rabbitmq.tgz -n "$NS" \
         -f rabbitmq.values.yaml -f rabbitmq.generated.yaml --wait --timeout 10m ||
     ! helm upgrade --install nerdy-logistics nerdy-logistics.tgz -n "$NS" \
         -f nerdy-logistics.values.yaml -f nerdy-logistics.generated.yaml --wait --timeout 10m; then
    echo "FAIL  helm install"; diagnose; exit 1
  fi
  # The command pod has no sed or python3, and its working folder is read-only.
  while IFS= read -r line; do echo "db-setup: $line"; done < <(k logs job/db-setup)
fi

echo "== Checks"
check "db-setup job completed" k wait --for=condition=complete job/db-setup --timeout=10s
for s in payment booking shipment tracking; do check "$s is rolled out and ready" k rollout status "deploy/$s" --timeout=120s; done
check "rabbitmq is rolled out and ready" k rollout status statefulset/rabbitmq --timeout=120s
psa() { [ "$(kubectl get namespace "$NS" -o jsonpath='{.metadata.labels.pod-security\.kubernetes\.io/enforce}')" = restricted ]; }
check "The namespace enforces the restricted Pod Security Standard" psa
no_password_in_pods() { local pods; pods=$(k get pods -o yaml) && ! grep -qiE '(password|pwd)=[^$]' <<< "$pods"; }
check "No password in any pod spec" no_password_in_pods
# The Key Vault driver writes files only; Kubernetes stores no copy (no secretObjects in D-25).
only_release_secrets() {
  local types; types=$(k get secrets --no-headers -o custom-columns=TYPE:.type) && ! grep -qvx helm.sh/release.v1 <<< "$types"
}
check "No Kubernetes Secret in the namespace, apart from Helm's release records" only_release_secrets
identities() {
  local sa id ids=""
  for sa in $WORKLOADS; do
    id=$(k get serviceaccount "$sa" -o jsonpath='{.metadata.annotations.azure\.workload\.identity/client-id}')
    [ -n "$id" ] || return 1; ids="$ids$id"$'\n'
  done
  [ "$(printf '%s' "$ids" | sort -u | wc -l)" -eq 6 ]
}
check "Each of the six workloads has its own Azure identity" identities
mounted() { [ "$(k get secretproviderclasspodstatuses --no-headers -o custom-columns=M:.status.mounted | grep -cx true)" -ge 5 ]; }
check "The Key Vault driver mounted the passwords in the five running pods" mounted
echo "--- Key Vault mounts (pod, SecretProviderClass)"
k get secretproviderclasspodstatuses -o custom-columns=POD:.status.podName,CLASS:.status.secretProviderClassName,MOUNTED:.status.mounted --no-headers

echo "== Journeys, from a pod inside the cluster"
out=$(NAMESPACE="$NS" CURL_IMAGE="$CURL_IMAGE" bash ./cluster-journey.sh all 2>&1) || true
got=0
while IFS= read -r line; do
  case "$line" in
    "PASS  "*) echo "$line"; pass=$((pass+1)); got=$((got+1)) ;;
    "FAIL  "*) echo "$line"; fail=$((fail+1)); got=$((got+1)) ;;
    "      "*) echo "$line" ;;
  esac
done <<< "$out"
if [ "$got" -lt 4 ]; then echo "FAIL  expected 4 journey results, got $got:"; echo "      ${out//$'\n'/$'\n'      }"; fail=$((fail+1)); fi

if [ "$fail" -eq 0 ]; then echo "--- pods"; k get pods -o wide; else diagnose; fi
echo "== $pass passed, $fail failed"
[ "$fail" -eq 0 ]
