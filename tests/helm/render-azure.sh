#!/usr/bin/env bash
# Renders both charts the way helm/deploy-azure-dev.sh installs them in AKS, with made-up values in
# place of terraform output (tests/helm/*.azure-placeholders.yaml), and checks that every password
# comes from Key Vault through each workload's own identity. Needs no Azure.
#
# With KUBE_CONTEXT set (such as kind-nerdy-logistics), that cluster's API server also validates
# every manifest against the restricted Pod Security Standard (server-side dry run). The
# SecretProviderClass CRD is installed for that if missing, and removed again afterwards.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
CRD=secretproviderclasses.secrets-store.csi.x-k8s.io
CRD_URL=https://raw.githubusercontent.com/kubernetes-sigs/secrets-store-csi-driver/v1.6.2/deploy/secrets-store.csi.x-k8s.io_secretproviderclasses.yaml
CRD_SHA256=452b61776bb26a61da4bfd03ec34a660fe2ba9c1d3ab7e5d199ba42e9f735718
NS=azure-render-check
WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
ALL="$WORK/all.yaml"
pass=0; fail=0
check() { if "${@:2}" >/dev/null 2>&1; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }
has() { [ "$(grep -cE -- "$2" "$ALL")" -eq "$1" ]; }   # has N REGEX: exactly N matching lines

echo "== Render"
lint_and_render() {
  local chart=$1 values=("$ROOT/helm/values/dev-azure/$1.yaml" "$ROOT/tests/helm/$1.azure-placeholders.yaml")
  helm lint "$ROOT/helm/$chart" -f "${values[0]}" -f "${values[1]}" >/dev/null &&
    helm template "$chart" "$ROOT/helm/$chart" --namespace "$NS" -f "${values[0]}" -f "${values[1]}" >> "$ALL"
}
check "The rabbitmq chart lints and renders with the Azure values" lint_and_render rabbitmq
check "The nerdy-logistics chart lints and renders with the Azure values" lint_and_render nerdy-logistics

echo "== Checks"
# Seven workloads: four services, the customer page, the db-setup Job and RabbitMQ.
spc_v1() { has 7 '^kind: SecretProviderClass$' && has 7 '^apiVersion: secrets-store.csi.x-k8s.io/v1$'; }
check "One SecretProviderClass per workload (7), all on the v1 API" spc_v1
csi_only() { has 7 'driver: secrets-store.csi.k8s.io$' && has 0 'secretName:'; }
check "Every pod mounts its passwords through the Key Vault driver, none from a Kubernetes Secret" csi_only
check "Every pod uses workload identity" has 7 'azure.workload.identity/use: "true"$'

# Pairs each service account and SecretProviderClass with the client ID it names.
identities() {
  awk '
    $0 == "---"               { if (id != "") print kind, name, id; kind = name = id = ""; meta = 0; next }
    /^kind: /                 { kind = $2 }
    /^metadata:/              { meta = 1 }
    meta && /^  name: /       { name = $2; meta = 0 }
    /(clientID|client-id): /  { id = $2; gsub(/"/, "", id) }
    END                       { if (id != "") print kind, name, id }' "$ALL"
}
same_identity() {
  identities | awk '
    $1 == "ServiceAccount"      { sa[$2] = $3 }
    $1 == "SecretProviderClass" { spc[$2] = $3 }
    END { n = 0; for (w in sa) { if (spc[w] != sa[w]) exit 1; n++; seen[sa[w]] = 1 }
          m = 0; for (i in seen) m++; exit !(n == 7 && m == 7) }'
}
check "Each workload's service account and SecretProviderClass name the same identity, seven different ones" same_identity
# The certificate and host name are checked; only the online revocation check is off (D-27).
check "The services verify the MySQL certificate and host name, with no online revocation check" \
  has 5 'SslMode=VerifyFull;Skip Certificate Revocation Check=true"$'
check "db-setup verifies the MySQL certificate and host name" has 1 'name: DB_SSL_MODE, value: "VERIFY_IDENTITY"'
# The page logs in as web to the database customer, and has neither the broker's address nor its password.
page() { awk '/^# Source: /{ n = 0 } /^kind: /{ kind = $2 } /^  name: web$/ && (kind == "Deployment" || kind == "SecretProviderClass"){ n = 1 } /^---$/{ n = 0 } n' "$ALL"; }
page_without_broker() {
  local page; page=$(page)
  grep -q 'Database=customer;User ID=web;' <<< "$page" && grep -q 'objectName: mysql-web-password$' <<< "$page" &&
    [ "$(grep -c 'objectName: ' <<< "$page")" -eq 1 ] && ! grep -q 'Messaging__' <<< "$page"
}
check "The customer page has its own database and password, and nothing for the broker" page_without_broker
# A value after "password=" fails; the db-setup script's "password=$(cat <file>)" reads a file and passes.
no_password() { ! grep -qiE '(password|pwd)=[^$]' "$ALL"; }
check "No password in the rendered manifests" no_password
from_registry() {
  local images; images=$(grep -E '^ +image: ' "$ALL")
  ! grep -vq 'acrexample.azurecr.io/' <<< "$images" &&
    [ "$(grep -cE '/(rabbitmq|mysql):[^@]+@sha256:' <<< "$images")" -eq 2 ]
}
check "Every image comes from the registry, third-party ones pinned by digest" from_registry
check "MySQL is reachable only in its subnet (4 services, the page and db-setup)" has 6 'cidr: 10.10.8.0/24$'

if [ -n "${KUBE_CONTEXT:-}" ]; then
  echo "== Server-side dry run in $KUBE_CONTEXT"
  k() { kubectl --context "$KUBE_CONTEXT" "$@"; }
  sha256() { if command -v sha256sum >/dev/null; then sha256sum "$1"; else shasum -a 256 "$1"; fi | cut -d' ' -f1; }
  added_crd=false
  if ! k get crd "$CRD" >/dev/null 2>&1; then
    curl -fsSL -o "$WORK/crd.yaml" "$CRD_URL"
    [ "$(sha256 "$WORK/crd.yaml")" = "$CRD_SHA256" ] || { echo "FAIL  the downloaded CRD does not match its checksum"; exit 1; }
    k apply -f "$WORK/crd.yaml" >/dev/null && added_crd=true
    k wait --for=condition=established "crd/$CRD" --timeout=60s >/dev/null
  fi
  k create namespace "$NS" --dry-run=client -o yaml | k apply -f - >/dev/null
  k label namespace "$NS" pod-security.kubernetes.io/enforce=restricted --overwrite >/dev/null
  dry_run() { k -n "$NS" apply --dry-run=server -f "$ALL" > "$WORK/dry-run.log" 2>&1; }
  check "The API server accepts every manifest" dry_run
  no_warning() { ! grep -qi warning "$WORK/dry-run.log"; }
  check "No Pod Security warning" no_warning
  grep -i -e error -e warning "$WORK/dry-run.log" | sed 's/^/      /' || true
  k delete namespace "$NS" --wait=false >/dev/null
  if $added_crd; then k delete crd "$CRD" --wait=false >/dev/null; fi
fi

echo "== $pass passed, $fail failed"
[ "$fail" -eq 0 ]
