#!/usr/bin/env bash
# Runs inside AKS through az aks command invoke, started by helm/deploy-azure-dev.sh; not by hand.
# The files beside it: the packaged charts, their values and the journey scripts.
#
#   aks-install.sh deploy|test NAMESPACE CURL_IMAGE
#
# deploy installs or upgrades both charts and then checks; test only checks. A deploy that cannot
# succeed stops within DEPLOY_SECONDS (300) and prints pod status, events and logs.
# tests/kind/deploy-failure.sh breaks a deploy on purpose and checks that.
set -uo pipefail
MODE=$1; NS=$2; CURL_IMAGE=$3
SERVICES="payment booking shipment tracking web"
WORKLOADS="$SERVICES db-setup rabbitmq"
pass=0; fail=0
check() { if "${@:2}" >/dev/null 2>&1; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }
k() { kubectl -n "$NS" "$@"; }
# Output is captured before grep reads it. "cmd | grep -q" is unsafe with pipefail: grep stops at the
# first match, cmd may die of SIGPIPE, and a negated check then passes. A failed cmd must fail too.
# One line per pod: name version ready restarts reason. "-" stands for a value that is not set.
# The version is the hash that Kubernetes gives each pod template; a Job's pod has none. The reason
# is Terminating for a pod that is on its way out.
pods() {
  # shellcheck disable=SC2016 # $pod belongs to the template, not to bash
  k get pods "$@" -o go-template='{{range $pod := .items}}{{.metadata.name}} {{or (index .metadata.labels "pod-template-hash") (index .metadata.labels "controller-revision-hash") "-"}} {{with .status.containerStatuses}}{{with index . 0}}{{.ready}} {{.restartCount}} {{if $pod.metadata.deletionTimestamp}}Terminating{{else}}{{with .state.waiting}}{{.reason}}{{else}}-{{end}}{{end}}{{end}}{{else}}false 0 -{{end}}{{"\n"}}{{end}}'
}
# Three tries, so that one API call that fails for a moment does not stop a healthy deploy.
retry() { "$@" || { sleep 2; "$@"; } || { sleep 2; "$@"; }; }
# The versions this deploy wants running: the newest one of each Deployment and StatefulSet in the release.
wanted_versions() {
  local label=$1 newest key hash
  newest=$(k get deployments -l "$label" -o go-template='{{range .items}}{{.metadata.name}}/{{index .metadata.annotations "deployment.kubernetes.io/revision"}} {{end}}')
  while read -r key hash; do
    case " $newest" in *" $key "*) echo -n "$hash " ;; esac
  done < <(k get replicasets -l "$label" -o go-template='{{range .items}}{{(index .metadata.ownerReferences 0).name}}/{{index .metadata.annotations "deployment.kubernetes.io/revision"}} {{index .metadata.labels "pod-template-hash"}}{{"\n"}}{{end}}')
  k get statefulsets -l "$label" -o go-template='{{range .items}}{{.status.updateRevision}} {{end}}'
}
diagnose() {  # diagnose [broken]: "broken" leaves out the logs of the pods that are ready
  local name version ready restarts reason lines
  echo "--- pods"; k get pods -o wide
  echo "--- recent events"; k get events --sort-by=.lastTimestamp | tail -30
  # The pods that are not ready come with more of their log, and with the log from before the last restart.
  while read -r name version ready restarts reason; do
    case "$name" in journey-*) continue ;; esac
    if [ "$ready" = true ]; then [ "${1:-}" != broken ] || continue; lines=10; else lines=40; fi
    echo "--- log of $name (ready: $ready, restarts: $restarts, waiting: $reason)"
    # Its own warnings, such as no room on the node or a password that cannot be mounted. The list above
    # holds the newest events of all pods, so they can be missing there.
    [ "$ready" = true ] || k get events --field-selector "involvedObject.name=$name,type=Warning" --no-headers 2>&1 | tail -5
    k logs "$name" --tail="$lines" 2>&1 || true
    if [ "$ready" != true ] && [ "$restarts" -gt 0 ]; then
      echo "--- log of $name before its last restart"; k logs "$name" --previous --tail="$lines" 2>&1 || true
    fi
  done < <(pods)
}

# Installs both charts within DEPLOY_SECONDS in all (D-33). A normal deploy takes a minute or two.
# Helm does not wait for the pods here, because it would wait out its whole timeout for a pod that
# can never start. It still waits for the db-setup job, which runs before the services: if that job
# cannot start, the deploy stops when the time is up.
DEADLINE=${DEPLOY_SECONDS:-300}
stop_deploy() { echo "FAIL  $1 (after $SECONDS s)"; diagnose broken; echo "== the deploy stopped"; exit 1; }
seconds_left() { echo $((DEADLINE > SECONDS ? DEADLINE - SECONDS : 1)); }
install() {  # install RELEASE
  local before name version ready restarts reason
  before=$(retry pods -l "app.kubernetes.io/instance=$1") || stop_deploy "could not list the pods"
  # --reset-values: with empty value files, helm would otherwise use the values of the last release again.
  helm upgrade --install "$1" "$1.tgz" -n "$NS" -f "$1.values.yaml" -f "$1.generated.yaml" \
    --reset-values --timeout "$(seconds_left)s" || stop_deploy "$1: helm could not install the chart"
  # A pod that was broken before this deploy gets a fresh start, since its cause may be repaired. A
  # StatefulSet would otherwise wait for its broken pod for ever, also when the new version is fine.
  # This comes after helm: a pod replaced earlier would come back in the old version.
  while read -r name version ready restarts reason; do
    [ -n "$name" ] && [ "$version" != - ] && [ "$ready" != true ] || continue
    echo "$name was not ready before this deploy, so it is replaced"
    k delete pod "$name" --ignore-not-found --wait=false >/dev/null
  done <<< "$before"
  wait_until_ready "$1"
}
# Returns when every workload in the release is rolled out. Stops the deploy when the time is up, or
# when a pod has been unable to start for three looks in a row. Pods of an older version do not
# count, so a broken deploy does not block the one that repairs it.
wait_until_ready() {
  local release=$1 workloads w waiting broken wanted strikes=0 name version ready restarts reason
  workloads=$(retry k get deployments,statefulsets -l "app.kubernetes.io/instance=$release" -o name)
  [ -n "$workloads" ] || stop_deploy "$release: found nothing to wait for"
  while :; do
    waiting=""
    for w in $workloads; do k rollout status "$w" --timeout=1s >/dev/null 2>&1 || waiting="$waiting ${w##*/}"; done
    [ -n "$waiting" ] || { echo "$release: rolled out after $SECONDS s"; return 0; }
    broken=""; wanted=$(wanted_versions "app.kubernetes.io/instance=$release")
    while read -r name version ready restarts reason; do
      [ "$ready" != true ] || continue
      case " $wanted" in *" $version "*) ;; *) continue ;; esac
      case "$reason" in
        ImagePullBackOff|ErrImagePull|ErrImageNeverPull|InvalidImageName|CreateContainerError|CreateContainerConfigError|RunContainerError)
          broken="${broken:+$broken, }$name: $reason" ;;
        Terminating) ;;
        *) [ "$restarts" -lt 2 ] || broken="${broken:+$broken, }$name: crashed $restarts times" ;;
      esac
    done < <(pods -l "app.kubernetes.io/instance=$release")
    if [ -n "$broken" ]; then strikes=$((strikes+1)); else strikes=0; fi
    [ "$strikes" -lt 3 ] || stop_deploy "$broken"
    [ "$SECONDS" -lt "$DEADLINE" ] || stop_deploy "${waiting# } not ready in time"
    sleep 3
  done
}
echo "--- tools in the command pod: helm $(helm version --short), $(kubectl version --client 2>/dev/null | head -1)"

if [ "$MODE" = deploy ]; then
  echo "== Install"
  kubectl create namespace "$NS" --dry-run=client -o yaml | kubectl apply -f - >/dev/null
  kubectl label namespace "$NS" pod-security.kubernetes.io/enforce=restricted --overwrite >/dev/null
  install rabbitmq
  install nerdy-logistics
  # The command pod has no sed or python3, and its working folder is read-only.
  while IFS= read -r line; do echo "db-setup: $line"; done < <(k logs job/db-setup)
fi

echo "== Checks"
check "db-setup job completed" k wait --for=condition=complete job/db-setup --timeout=10s
for s in $SERVICES; do check "$s is rolled out and ready" k rollout status "deploy/$s" --timeout=10s; done
check "rabbitmq is rolled out and ready" k rollout status statefulset/rabbitmq --timeout=10s
# The journeys would only wait for a service that is not running.
[ "$fail" -eq 0 ] || { diagnose; echo "== $pass passed, $fail failed. The other checks did not run"; exit 1; }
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
  [ "$(printf '%s' "$ids" | sort -u | wc -l)" -eq 7 ]
}
check "Each of the seven workloads has its own Azure identity" identities
mounted() { [ "$(k get secretproviderclasspodstatuses --no-headers -o custom-columns=M:.status.mounted | grep -cx true)" -ge 6 ]; }
check "The Key Vault driver mounted the passwords in the six running pods" mounted
echo "--- Key Vault mounts (pod, SecretProviderClass)"
k get secretproviderclasspodstatuses -o custom-columns=POD:.status.podName,CLASS:.status.secretProviderClassName,MOUNTED:.status.mounted --no-headers

echo "== Journeys, from a pod inside the cluster"
out=""; got=0
for cases in all page; do out+=$(NAMESPACE="$NS" CURL_IMAGE="$CURL_IMAGE" bash ./cluster-journey.sh "$cases" 2>&1)$'\n' || true; done
while IFS= read -r line; do
  case "$line" in
    "PASS  "*) echo "$line"; pass=$((pass+1)); got=$((got+1)) ;;
    "FAIL  "*) echo "$line"; fail=$((fail+1)); got=$((got+1)) ;;
    "      "*) echo "$line" ;;
  esac
done <<< "$out"
if [ "$got" -lt 5 ]; then echo "FAIL  expected 5 journey results, got $got:"; echo "      ${out//$'\n'/$'\n'      }"; fail=$((fail+1)); fi

if [ "$fail" -eq 0 ]; then echo "--- pods"; k get pods -o wide; else diagnose; fi
echo "== $pass passed, $fail failed"
[ "$fail" -eq 0 ]
