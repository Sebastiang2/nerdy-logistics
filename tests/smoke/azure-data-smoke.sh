#!/usr/bin/env bash
# Checks Key Vault and MySQL in the dev environment. Run after terraform apply in
# infrastructure/environments/dev/azure. Prints no secret values. Creates a test namespace
# in AKS and removes it again.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
TF="$ROOT/infrastructure/environments/dev/azure"
out() { terraform -chdir="$TF" output -raw "$1"; }
RG=$(out resource_group_name); AKS=$(out aks_cluster_name); REGISTRY=$(out registry_login_server)
KV=$(out key_vault_name); SERVER=$(out mysql_server_name); HOST=$(out mysql_host)
SERVICES="payment booking shipment tracking web"  # the MySQL users; web owns the database customer
pass=0; fail=0
check() { if eval "$2" >/dev/null 2>&1; then echo "PASS  $1"; pass=$((pass+1)); else echo "FAIL  $1"; fail=$((fail+1)); fi; }

echo "== MySQL, from outside"
az mysql flexible-server show -g "$RG" -n "$SERVER" \
  --query '{state:state,version:version,sku:sku.name,storageGb:storage.storageSizeGb,backupDays:backup.backupRetentionDays,publicAccess:network.publicNetworkAccess}' -o json
check "Public network access is disabled" "[ \"\$(az mysql flexible-server show -g $RG -n $SERVER --query network.publicNetworkAccess -o tsv)\" = Disabled ]"
check "TLS is required" "[ \"\$(az mysql flexible-server parameter show -g $RG -s $SERVER -n require_secure_transport --query value -o tsv)\" = ON ]"
# shellcheck disable=SC2034 # read by the eval inside check
DBS=$(az mysql flexible-server db list -g "$RG" -s "$SERVER" --query '[].name' -o tsv)
for s in payment booking shipment tracking customer; do check "Database $s exists" "grep -qx $s <<< \"\$DBS\""; done
check "Host has no public IP address" "ips=\$(dig +short $HOST) && ! grep -qE '^[0-9.]+\$' <<< \"\$ips\""
check "Port 3306 cannot be reached from this computer" "! nc -z -G 5 $HOST 3306"

echo "== Key Vault, from this computer"
echo "Network rule: $(az keyvault show -n "$KV" --query properties.networkAcls.defaultAction -o tsv) (Allow when terraform.tfvars lists no admin_ips, docs/17 D-19)"
check "Vault refuses a request without an Entra ID login" "[ \"\$(curl -s -o /dev/null -w '%{http_code}' 'https://$KV.vault.azure.net/secrets?api-version=7.4')\" = 401 ]"
check "Vault uses Azure roles, not access policies" "[ \"\$(az keyvault show -n $KV --query properties.enableRbacAuthorization -o tsv)\" = true ]"
SECRETS="mysql-admin-password"; for s in $SERVICES; do SECRETS="$SECRETS mysql-$s-password"; done
# Values stay in shell variables. They are compared, never printed.
STATE=$(terraform -chdir="$TF" state pull); present=0; strong=0; leaked=0
for s in $SECRETS; do
  value=$(az keyvault secret show --vault-name "$KV" -n "$s" --query value -o tsv 2>/dev/null || true)
  [ -n "$value" ] && present=$((present+1))
  [ "${#value}" -eq 32 ] && strong=$((strong+1))
  [ -n "$value" ] && case "$STATE" in *"$value"*) leaked=$((leaked+1)) ;; esac
done
unset value STATE
check "All 6 passwords are in the vault" "[ $present -eq 6 ]"
check "All 6 passwords are 32 characters" "[ $strong -eq 6 ]"
check "No password is in the Terraform state" "[ $present -eq 6 ] && [ $leaked -eq 0 ]"

echo "== Copying the MySQL client image into the registry"
az acr import -n "${REGISTRY%%.*}" --source docker.io/library/mysql:8.4.13 --image mysql:8.4.13 --force -o none
echo "done"

echo "== MySQL, from inside the cluster (through az aks command invoke)"
# A login with a made-up user. "Access denied" (1045) proves the server was reached over TLS,
# without handing a real password to the test.
WORK=$(mktemp -d); trap 'rm -rf "$WORK"' EXIT
cat > "$WORK/data-smoke.yaml" <<EOF
apiVersion: v1
kind: Namespace
metadata:
  name: smoke-data
---
apiVersion: batch/v1
kind: Job
metadata:
  name: reach-mysql
  namespace: smoke-data
spec:
  backoffLimit: 0
  template:
    spec:
      restartPolicy: Never
      containers:
        - name: client
          image: $REGISTRY/mysql:8.4.13
          command: ["sh", "-c"]
          args:
            - |
              echo "SMOKE: resolves to \$(getent hosts $HOST | awk '{print \$1}')"
              for mode in REQUIRED VERIFY_IDENTITY; do
                err=\$(mysql -h $HOST -u smoke_nobody -pnot-a-password --connect-timeout=10 \
                  --ssl-mode=\$mode --ssl-ca=/etc/pki/tls/certs/ca-bundle.crt -e 'SELECT 1' 2>&1 || true)
                echo "SMOKE: tls-\$mode \$(echo "\$err" | grep -oE 'ERROR [0-9]+' | head -1)"
                echo "\$err" | tail -1
              done
EOF
OUT=$(az aks command invoke -g "$RG" -n "$AKS" --file "$WORK/data-smoke.yaml" -o json --command '
  kubectl apply -f data-smoke.yaml >/dev/null
  kubectl -n smoke-data wait --for=condition=complete job/reach-mysql --timeout=240s >/dev/null || true
  kubectl -n smoke-data logs job/reach-mysql
  kubectl delete namespace smoke-data --wait=false >/dev/null && echo "test namespace removed"')
LOGS=$(echo "$OUT" | python3 -I -c 'import json,sys; print(json.load(sys.stdin).get("logs",""))')
echo "$LOGS"
check "Host resolves to a private address in the MySQL subnet" "grep -qE 'SMOKE: resolves to 10\\.10\\.8\\.' <<< \"\$LOGS\""
check "Server answers over TLS" "grep -q 'SMOKE: tls-REQUIRED ERROR 1045' <<< \"\$LOGS\""
check "Server certificate and name are valid" "grep -q 'SMOKE: tls-VERIFY_IDENTITY ERROR 1045' <<< \"\$LOGS\""

echo "== $pass passed, $fail failed"
[ "$fail" -eq 0 ]
