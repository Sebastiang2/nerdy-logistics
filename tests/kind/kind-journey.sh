#!/usr/bin/env bash
# Installs the Helm charts on a local kind cluster and checks them against docs/06:
# pods become ready, parcels flow end to end, also through the customer page, pods recover after a restart, a failed readiness
# check takes a pod out of its Service, and network policies refuse unlisted pods.
# Free: everything runs in Docker Desktop.
#
#   tests/kind/kind-journey.sh          create the cluster if needed, deploy, test
#   tests/kind/kind-journey.sh delete   delete the cluster
#
# CLUSTER=name uses another cluster than nerdy-logistics.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
CLUSTER=${CLUSTER:-nerdy-logistics}; CTX=kind-$CLUSTER; NS=nerdy-logistics
SERVICES="payment booking shipment tracking web"
CURL_IMAGE=curlimages/curl:8.17.0@sha256:935d9100e9ba842cdb060de42472c7ca90cfe9a7c96e4dacb55e79e560b3ff40

if [ "${1:-}" = delete ]; then kind delete cluster --name "$CLUSTER"; exit 0; fi

k() { kubectl --context "$CTX" -n "$NS" "$@"; }
pass=0; fail=0
check() { if eval "$2" >/dev/null 2>&1; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }
# Output is captured before grep reads it. "cmd | grep -q" is unsafe with pipefail: grep stops at the
# first match, cmd may die of SIGPIPE, and a negated check then passes. A failed cmd must fail too.

echo "== Cluster"
grep -qx "$CLUSTER" <<< "$(kind get clusters 2>/dev/null)" \
  || kind create cluster --name "$CLUSTER" --config "$ROOT/tests/kind/cluster.yaml" --wait 180s
kubectl --context "$CTX" create namespace "$NS" --dry-run=client -o yaml | kubectl --context "$CTX" apply -f - >/dev/null
# The namespace refuses any pod that breaks the "restricted" Pod Security Standard.
kubectl --context "$CTX" label namespace "$NS" pod-security.kubernetes.io/enforce=restricted --overwrite >/dev/null

echo "== Images"
TAG=local-$(date +%Y%m%d%H%M%S)  # a new tag each run, so the pods pick up the new build
for s in $SERVICES; do
  docker build -q -f "$ROOT/services/Dockerfile" --target "$s" -t "nerdy-logistics/$s:$TAG" "$ROOT" >/dev/null
  kind load docker-image --name "$CLUSTER" "nerdy-logistics/$s:$TAG" >/dev/null
  echo "built and loaded nerdy-logistics/$s:$TAG"
done

echo "== Passwords (generated once, kept only in Kubernetes Secrets, never printed)"
if ! k get secret db-setup-secrets >/dev/null 2>&1; then
  dir=$(mktemp -d); trap 'rm -rf "$dir"' EXIT; (umask 077
    for name in admin rabbitmq $SERVICES; do openssl rand -hex 16 | tr -d '\n' > "$dir/$name"; done)
  k create secret generic mysql-admin --from-file=admin-password="$dir/admin" >/dev/null
  k create secret generic rabbitmq-secrets --from-file=password="$dir/rabbitmq" >/dev/null
  args=(--from-file=admin-password="$dir/admin")
  for s in $SERVICES; do
    args+=(--from-file="$s-password=$dir/$s")
    own=(--from-file=Database__Password="$dir/$s")
    [ "$s" = web ] || own+=(--from-file=Messaging__Password="$dir/rabbitmq")  # the customer page has no broker access
    k create secret generic "$s-secrets" "${own[@]}" >/dev/null
  done
  k create secret generic db-setup-secrets "${args[@]}" >/dev/null
  rm -rf "$dir"; echo "created"
elif ! k get secret web-secrets >/dev/null 2>&1; then
  echo "This cluster is from before the customer page, so it lacks the customer database and password." >&2
  echo "Delete it and run again: CLUSTER=$CLUSTER tests/kind/kind-journey.sh delete" >&2; exit 1
else
  echo "already there"
fi

echo "== Install"
k apply -f "$ROOT/tests/kind/mysql.yaml" >/dev/null
k rollout status statefulset/mysql --timeout=240s >/dev/null
helm upgrade --install rabbitmq "$ROOT/helm/rabbitmq" --kube-context "$CTX" -n "$NS" --wait --timeout 5m >/dev/null
helm upgrade --install nerdy-logistics "$ROOT/helm/nerdy-logistics" --kube-context "$CTX" -n "$NS" \
  -f "$ROOT/tests/kind/nerdy-logistics.values.yaml" --set image.tag="$TAG" --wait --timeout 6m >/dev/null
k logs job/db-setup | sed 's/^/db-setup: /'

echo "== Checks"
check "db-setup job completed" "k wait --for=condition=complete job/db-setup --timeout=10s"
# Rollout status, not "wait for ready pods": after an upgrade the old pod may still be shutting down.
for s in $SERVICES; do check "$s is rolled out and ready" "k rollout status deploy/$s --timeout=120s"; done
check "rabbitmq is rolled out and ready" "k rollout status statefulset/rabbitmq --timeout=120s"
# The namespace admits only pods that meet the standard, so every running pod has passed it.
check "The namespace enforces the restricted Pod Security Standard" \
  "[ \"\$(kubectl --context $CTX get ns $NS -o jsonpath='{.metadata.labels.pod-security\.kubernetes\.io/enforce}')\" = restricted ]"
no_password_in_pods() { local pods; pods=$(k get pods -o yaml) && ! grep -qiE '(password|pwd)=[^$]' <<< "$pods"; }
check "No password in any pod spec" no_password_in_pods

# The journeys run as a pod inside the cluster (tests/smoke/cluster-journey.sh), the same way as in AKS.
# run_journeys prints their PASS and FAIL lines and adds them to the totals. Fewer results than
# expected is a failure too, so a journey that never ran cannot pass silently.
run_journeys() {  # run_journeys all|quick EXPECTED [PREFIX]
  local out line got=0
  out=$(KUBE_CONTEXT=$CTX CURL_IMAGE=$CURL_IMAGE bash "$ROOT/tests/smoke/cluster-journey.sh" "$1" 2>&1) || true
  while IFS= read -r line; do
    case "$line" in
      "PASS  "*) echo "PASS  ${3:-}${line#PASS  }"; pass=$((pass+1)); got=$((got+1)) ;;
      "FAIL  "*) echo "FAIL  ${3:-}${line#FAIL  }"; fail=$((fail+1)); got=$((got+1)) ;;
      "      "*) echo "$line" ;;
    esac
  done <<< "$out"
  if [ "$got" -lt "$2" ]; then
    echo "FAIL  ${3:-}expected $2 journey results, got $got:"; echo "      ${out//$'\n'/$'\n'      }"; fail=$((fail+1))
  fi
}
echo "== Journeys, from a pod inside the cluster"
run_journeys all 4
run_journeys page 1

echo "== Restart: Shipment is deleted and must come back and keep working"
old=$(k get pod -l app.kubernetes.io/name=shipment -o name)
k delete "$old" --wait=false >/dev/null || true
check "Shipment is replaced and ready again after its pod was deleted" \
  "k wait --for=delete $old --timeout=120s && k rollout status deploy/shipment --timeout=180s"
run_journeys quick 1 "After the restart: "

echo "== Restart: the customer page is replaced, and a new customer can use it"
old=$(k get pod -l app.kubernetes.io/name=web -o name)
k delete "$old" --wait=false >/dev/null || true
check "The customer page is replaced and ready again after its pod was deleted" \
  "k wait --for=delete $old --timeout=120s && k rollout status deploy/web --timeout=180s"
run_journeys page 1 "After the restart: "

echo "== Readiness: MySQL is stopped, so Booking must leave its Service, and return after"
ready_endpoints() {  # ready_endpoints SERVICE
  k get endpointslices -l "kubernetes.io/service-name=$1" \
    -o jsonpath='{range .items[*].endpoints[*]}{.conditions.ready}{"\n"}{end}' | grep -c true || true
}
until_ready_endpoints() {  # until_ready_endpoints SERVICE COUNT TRIES: wait 2 s between tries
  for _ in $(seq 1 "$3"); do [ "$(ready_endpoints "$1")" = "$2" ] && return 0; sleep 2; done; return 1
}
k scale statefulset/mysql --replicas=0 >/dev/null
check "Booking has no ready endpoint while MySQL is down" "until_ready_endpoints booking 0 30"
check "Booking stays alive (liveness ignores the database)" \
  "[ \"\$(k get pod -l app.kubernetes.io/name=booking -o jsonpath='{.items[0].status.containerStatuses[0].restartCount}')\" = 0 ]"
k scale statefulset/mysql --replicas=1 >/dev/null
# The customer page leaves its Service too. The network policy checks below need it back.
check "Booking and the customer page are ready again when MySQL is back" \
  "k rollout status statefulset/mysql --timeout=180s && until_ready_endpoints booking 1 60 && until_ready_endpoints web 1 60"

echo "== Network policies"
probe() {  # probe NAME LABELS URL: curl's exit code, so 0 if the URL answered, or 99 if curl never finished
  local overrides
  overrides=$(cat <<JSON
{"metadata":{"labels":{$2}},"spec":{"automountServiceAccountToken":false,
 "securityContext":{"runAsNonRoot":true,"runAsUser":100,"seccompProfile":{"type":"RuntimeDefault"}},
 "containers":[{"name":"probe","image":"$CURL_IMAGE","args":["-fsS","--http0.9","-m","5","-o","/dev/null","$3"],
  "securityContext":{"allowPrivilegeEscalation":false,"capabilities":{"drop":["ALL"]}}}]}}
JSON
)
  k delete pod "$1" --ignore-not-found >/dev/null
  k run "$1" --image="$CURL_IMAGE" --restart=Never --overrides="$overrides" >/dev/null
  local rc=99 phase
  for _ in $(seq 1 60); do
    phase=$(k get pod "$1" -o jsonpath='{.status.phase}' 2>/dev/null || true)
    case "$phase" in
      Succeeded|Failed) rc=$(k get pod "$1" -o jsonpath='{.status.containerStatuses[0].state.terminated.exitCode}'); break ;;
    esac
    sleep 1
  done
  k delete pod "$1" --wait=false >/dev/null; return "${rc:-99}"
}
# A network policy drops the packets, so curl times out (28). Anything else, such as a name that does
# not exist or a probe that never ran, does not show that the policy works.
blocked() { local rc=0; probe "$@" || rc=$?; [ "$rc" -eq 28 ]; }
# The probes do not depend on each other, so they run at the same time. Each leaves its line in a file.
lines=$(mktemp -d); probes=0
probe_check() { probes=$((probes+1)); ( check "$@" > "$lines/$(printf %02d "$probes")" ) & }
probe_check "A listed API client can call Payment" "probe probe-allowed '\"nerdy-logistics.io/api-client\":\"true\"' http://payment:8080/health/live"
probe_check "An unlisted pod cannot call Payment" "blocked probe-denied '\"test\":\"denied\"' http://payment:8080/health/live"
probe_check "An unlisted pod cannot reach the RabbitMQ management API" "blocked probe-broker '\"test\":\"denied\"' http://rabbitmq:15672/"
probe_check "A listed API client cannot reach the RabbitMQ management API" "blocked probe-broker2 '\"nerdy-logistics.io/api-client\":\"true\"' http://rabbitmq:15672/"

# A probe with a workload's own labels gets that workload's network policy. RabbitMQ answers a plain
# request on 5672 with 8 bytes, its AMQP version, and hangs up: curl gives 56, or 0 if it closes nicely.
answers_amqp() { local rc=0; probe "$@" || rc=$?; [ "$rc" -eq 56 ] || [ "$rc" -eq 0 ]; }
own_labels() { echo "\"app.kubernetes.io/name\":\"$1\",\"app.kubernetes.io/instance\":\"nerdy-logistics\",\"app.kubernetes.io/part-of\":\"nerdy-logistics\""; }
PAGE_CLIENT='"nerdy-logistics.io/page-client":"true"'
probe_check "A listed page client can open the customer page" "probe probe-page '$PAGE_CLIENT' http://web:8080/health/live"
probe_check "An unlisted pod cannot open the customer page" "blocked probe-page2 '\"test\":\"denied\"' http://web:8080/health/live"
probe_check "A page client cannot go around the page to Payment" "blocked probe-page3 '$PAGE_CLIENT' http://payment:8080/health/live"
probe_check "The customer page can call Payment" "probe probe-web '$(own_labels web)' http://payment:8080/health/live"
probe_check "Payment can reach the broker" "answers_amqp probe-amqp '$(own_labels payment)' http://rabbitmq:5672/"
probe_check "The customer page cannot reach the broker" "blocked probe-amqp2 '$(own_labels web)' http://rabbitmq:5672/"
probe_check "Payment cannot call Booking: services talk only through events" "blocked probe-api '$(own_labels payment)' http://booking:8080/health/live"
wait
for line in "$lines"/*; do
  cat "$line"; if grep -q '^PASS' "$line"; then pass=$((pass+1)); else fail=$((fail+1)); fi
done
rm -rf "$lines"

echo "== $pass passed, $fail failed. Delete the cluster with: CLUSTER=$CLUSTER tests/kind/kind-journey.sh delete"
[ "$fail" -eq 0 ]
