{{/* Labels for one component. Call with (dict "root" $ "name" "payment"). */}}
{{- define "nerdy.labels" -}}
{{ include "nerdy.selectorLabels" . }}
app.kubernetes.io/part-of: nerdy-logistics
app.kubernetes.io/version: {{ .root.Chart.AppVersion | quote }}
app.kubernetes.io/managed-by: {{ .root.Release.Service }}
helm.sh/chart: {{ .root.Chart.Name }}-{{ .root.Chart.Version }}
{{- end }}

{{- define "nerdy.selectorLabels" -}}
app.kubernetes.io/name: {{ .name }}
app.kubernetes.io/instance: {{ .root.Release.Name }}
{{- end }}

{{/* Pod and container security that the "restricted" Pod Security Standard requires. */}}
{{- define "nerdy.podSecurity" -}}
runAsNonRoot: true
runAsUser: {{ .uid }}
runAsGroup: {{ .uid }}
fsGroup: {{ .uid }}
seccompProfile:
  type: RuntimeDefault
{{- end }}

{{- define "nerdy.containerSecurity" -}}
allowPrivilegeEscalation: false
readOnlyRootFilesystem: true
capabilities:
  drop: ["ALL"]
{{- end }}

{{/* Lets pods look up names through the cluster DNS. */}}
{{- define "nerdy.dnsEgress" -}}
- to:
    - namespaceSelector:
        matchLabels:
          kubernetes.io/metadata.name: kube-system
      podSelector:
        matchLabels:
          k8s-app: kube-dns
  ports:
    - { protocol: UDP, port: 53 }
    - { protocol: TCP, port: 53 }
{{- end }}

{{/* Fails unless the secrets settings are complete for the chosen provider. Call with $. */}}
{{- define "nerdy.checkSecrets" -}}
{{- $s := .Values.secrets }}
{{- if eq $s.provider "azureKeyVault" }}
{{- $_ := required "secrets.azureKeyVault.name is required" $s.azureKeyVault.name }}
{{- $_ := required "secrets.azureKeyVault.tenantId is required" $s.azureKeyVault.tenantId }}
{{- else if ne $s.provider "kubernetes" }}
{{- fail (printf "secrets.provider must be kubernetes or azureKeyVault, not %q" $s.provider) }}
{{- end }}
{{- end }}

{{/* The pod's secrets volume. Call with (dict "root" $ "name" "payment"). */}}
{{- define "nerdy.secretsVolume" -}}
- name: secrets
{{- if eq .root.Values.secrets.provider "azureKeyVault" }}
  csi:
    driver: secrets-store.csi.k8s.io
    readOnly: true
    volumeAttributes:
      secretProviderClass: {{ .name }}
{{- else }}
  secret:
    secretName: {{ .name }}-secrets
    defaultMode: 0440
{{- end }}
{{- end }}

{{/* Service account annotation and pod label for workload identity. Call with (dict "root" $ "name" "payment"). */}}
{{- define "nerdy.identityAnnotations" -}}
{{- if eq .root.Values.secrets.provider "azureKeyVault" -}}
azure.workload.identity/client-id: {{ required (printf "secrets.azureKeyVault.clientIds.%s is required" .name) (index .root.Values.secrets.azureKeyVault.clientIds .name) | quote }}
{{- end }}
{{- end }}

{{- define "nerdy.identityLabels" -}}
{{- if eq .root.Values.secrets.provider "azureKeyVault" -}}
azure.workload.identity/use: "true"
{{- end }}
{{- end }}

{{/*
Tells the Key Vault CSI driver which secrets to fetch for one workload, signed in as its identity,
and the file name for each. Call with (dict "root" $ "name" "payment" "files" (dict "<file>" "<secret>")).
*/}}
{{- define "nerdy.secretProviderClass" -}}
{{- $kv := .root.Values.secrets.azureKeyVault }}
apiVersion: secrets-store.csi.x-k8s.io/v1
kind: SecretProviderClass
metadata:
  name: {{ .name }}
  labels:
    {{- include "nerdy.labels" (dict "root" .root "name" .name) | nindent 4 }}
spec:
  provider: azure
  parameters:
    usePodIdentity: "false"
    clientID: {{ required (printf "secrets.azureKeyVault.clientIds.%s is required" .name) (index $kv.clientIds .name) | quote }}
    keyvaultName: {{ $kv.name | quote }}
    tenantId: {{ $kv.tenantId | quote }}
    objects: |
      array:
      {{- range $file, $secret := .files }}
        - |
          objectName: {{ $secret }}
          objectType: secret
          objectAlias: {{ $file }}
      {{- end }}
{{- end }}
