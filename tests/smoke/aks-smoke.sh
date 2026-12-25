#!/usr/bin/env bash
# Checks that a freshly created dev AKS cluster works. Run after terraform apply in
# infrastructure/environments/dev/azure. Creates a test namespace and removes it again.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
TF="$ROOT/infrastructure/environments/dev/azure"
RG=$(terraform -chdir="$TF" output -raw resource_group_name)
AKS=$(terraform -chdir="$TF" output -raw aks_cluster_name)
REGISTRY=$(terraform -chdir="$TF" output -raw registry_login_server)
pass=0; fail=0
check() { if eval "$2" >/dev/null 2>&1; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }

echo "== Cluster, from outside"
az aks show -g "$RG" -n "$AKS" --query '{state:provisioningState,power:powerState.code,version:currentKubernetesVersion,nodeSize:agentPoolProfiles[0].vmSize,nodes:agentPoolProfiles[0].count}' -o json
PRIVATE_FQDN=$(az aks show -g "$RG" -n "$AKS" --query privateFqdn -o tsv)
check "API has no public address" "[ -z \"\$(az aks show -g $RG -n $AKS --query fqdn -o tsv)\" ]"
check "API name does not resolve on the internet" "[ -z \"\$(dig +short $PRIVATE_FQDN)\" ]"
check "Admin login without Entra ID is refused" "! az aks get-credentials -g $RG -n $AKS --admin --file /dev/null"
check "Registry has no admin password" "[ \"\$(az acr show -n ${REGISTRY%%.*} --query adminUserEnabled -o tsv)\" = false ]"

echo "== Copying two public test images into the registry"
az acr import -n "${REGISTRY%%.*}" --source mcr.microsoft.com/dotnet/samples:aspnetapp --image samples:aspnetapp --force -o none
az acr import -n "${REGISTRY%%.*}" --source docker.io/curlimages/curl:latest --image curl:latest --force -o none
echo "done"

echo "== Inside the cluster (through az aks command invoke)"
WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
sed "s#REGISTRY#$REGISTRY#g" "$(dirname "$0")/aks-smoke.yaml" > "$WORK/smoke.yaml"
# shellcheck disable=SC2016 # the command is expanded inside the cluster, not here
OUT=$(az aks command invoke -g "$RG" -n "$AKS" --file "$WORK/smoke.yaml" -o json --command '
  echo "--- nodes"; kubectl get nodes -o wide
  echo "--- system pods not running"; kubectl get pods -A --field-selector=status.phase!=Running,status.phase!=Succeeded --no-headers | grep -v "^aks-command" || echo none
  kubectl apply -f smoke.yaml -l "smoke-step!=call" >/dev/null
  kubectl -n smoke rollout status deploy/hello --timeout=180s && echo "SMOKE: app ready"
  kubectl apply -f smoke.yaml -l smoke-step=call >/dev/null
  kubectl -n smoke wait --for=condition=complete job/call-hello --timeout=180s >/dev/null \
    && echo "SMOKE: call $(kubectl -n smoke logs $(kubectl -n smoke get pods -l job-name=call-hello --field-selector=status.phase=Succeeded -o name | head -1))"
  kubectl -n smoke get pods -o wide
  kubectl delete namespace smoke --wait=false >/dev/null && echo "test namespace removed"')
echo "$OUT" | python3 -I -c 'import json,sys; d=json.load(sys.stdin); print(d.get("logs","")); sys.exit(d.get("exitCode",1))' || true
check "Pod started from an image in the private registry" "grep -q 'SMOKE: app ready' <<< \"\$OUT\""
check "Pod reached another pod through a service name" "grep -q 'SMOKE: call HTTP 200' <<< \"\$OUT\""

echo "== $pass passed, $fail failed"
[ "$fail" -eq 0 ]
