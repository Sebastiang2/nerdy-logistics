variable "name" {
  description = "Name part shared by the identities, such as nerdy-dev. Each gets id-<name>-<workload>."
  type        = string
}

variable "resource_group_name" {
  type = string
}

variable "location" {
  type = string
}

variable "oidc_issuer_url" {
  description = "The AKS cluster's OIDC issuer, which signs the service account tokens."
  type        = string
}

variable "namespace" {
  description = "Kubernetes namespace the workloads run in."
  type        = string
}

variable "workloads" {
  description = "Per workload: its Kubernetes service account, and the names of the Key Vault secrets it may read."
  type = map(object({
    service_account = string
    secrets         = list(string)
  }))
}

variable "secret_ids" {
  description = "Azure resource ID of each Key Vault secret, by name. Every secret a workload lists must be here."
  type        = map(string)

  validation {
    condition = alltrue(flatten([
      for w in var.workloads : [for s in w.secrets : contains(keys(var.secret_ids), s)]
    ]))
    error_message = "A workload lists a secret that is not in secret_ids."
  }
}

variable "tags" {
  type    = map(string)
  default = {}
}
