#!/usr/bin/env bash
# Runs tests/smoke/journeys.sh inside the cluster, as a Job whose pod carries the API client label,
# so the requests go through the Services and the network policies like a real client's would.
# Used by tests/kind/kind-journey.sh, and in AKS through az aks command invoke (helm/deploy-azure-dev.sh).
#
#   cluster-journey.sh [all|quick]   against the four APIs, as a listed API client
#   cluster-journey.sh page          through the customer page, from a pod that may reach only the page
#
# Environment: NAMESPACE (default nerdy-logistics), KUBE_CONTEXT (optional),
# CURL_IMAGE (default: curl from Docker Hub, pinned; AKS passes its copy in ACR).
set -euo pipefail
DIR=$(cd "$(dirname "$0")" && pwd)
NS=${NAMESPACE:-nerdy-logistics}
IMAGE=${CURL_IMAGE:-curlimages/curl:8.17.0@sha256:935d9100e9ba842cdb060de42472c7ca90cfe9a7c96e4dacb55e79e560b3ff40}
CASES=${1:-all}
CLIENT=api-client; [ "$CASES" != page ] || CLIENT=page-client
k() { kubectl ${KUBE_CONTEXT:+--context "$KUBE_CONTEXT"} -n "$NS" "$@"; }

k create configmap journey-scripts --from-file="$DIR/local-journey.sh" --from-file="$DIR/journeys.sh" \
  --from-file="$DIR/customer-journey.sh" \
  --dry-run=client -o yaml | k apply -f - >/dev/null
k delete job journey --ignore-not-found --wait=true >/dev/null
k apply -f - >/dev/null <<YAML
apiVersion: batch/v1
kind: Job
metadata:
  name: journey
spec:
  backoffLimit: 0
  activeDeadlineSeconds: 600
  ttlSecondsAfterFinished: 3600
  template:
    metadata:
      labels:
        nerdy-logistics.io/$CLIENT: "true"
    spec:
      restartPolicy: Never
      automountServiceAccountToken: false
      enableServiceLinks: false
      securityContext:
        runAsNonRoot: true
        runAsUser: 100
        runAsGroup: 101
        seccompProfile: { type: RuntimeDefault }
      containers:
        - name: journey
          image: $IMAGE
          command: ["sh", "/scripts/journeys.sh", "$CASES"]
          env:
            - { name: PAYMENT_URL, value: "http://payment:8080" }
            - { name: BOOKING_URL, value: "http://booking:8080" }
            - { name: SHIPMENT_URL, value: "http://shipment:8080" }
            - { name: TRACKING_URL, value: "http://tracking:8080" }
            - { name: WEB_URL, value: "http://web:8080" }
          resources:
            requests: { cpu: 10m, memory: 16Mi }
            limits: { cpu: 200m, memory: 64Mi }
          securityContext:
            allowPrivilegeEscalation: false
            readOnlyRootFilesystem: true
            capabilities: { drop: ["ALL"] }
          volumeMounts:
            - { name: scripts, mountPath: /scripts, readOnly: true }
            - { name: tmp, mountPath: /tmp }
      volumes:
        - name: scripts
          configMap: { name: journey-scripts }
        - name: tmp
          emptyDir: {}
YAML

rc=1
for _ in $(seq 1 300); do
  state=$(k get job journey -o jsonpath='{.status.succeeded}/{.status.failed}')
  case "$state" in 1/*) rc=0; break ;; */1) break ;; esac
  sleep 2
done
k logs job/journey 2>/dev/null || echo "FAIL  the journey pod did not start or left no log"
exit "$rc"
