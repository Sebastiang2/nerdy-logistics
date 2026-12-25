# One Azure identity per workload in the cluster, trusted only by that workload's Kubernetes
# service account, and allowed to read only its own secrets in Key Vault (D-25).
# The Key Vault CSI driver signs in as the identity, so the pod holds no Azure credential.

terraform {
  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = ">= 5.16, < 6.0"
    }
  }
}

locals {
  # One role assignment per workload and secret, such as "payment/mysql-payment-password".
  secret_reads = merge([
    for workload, w in var.workloads : {
      for secret in w.secrets : "${workload}/${secret}" => { workload = workload, secret = secret }
    }
  ]...)
}

resource "azurerm_user_assigned_identity" "this" {
  for_each = var.workloads

  name                = "id-${var.name}-${each.key}"
  resource_group_name = var.resource_group_name
  location            = var.location
  tags                = var.tags
}

# Azure accepts a token from the cluster's OIDC issuer only for this namespace and service account.
resource "azurerm_federated_identity_credential" "this" {
  for_each = var.workloads

  name                      = "aks-${var.namespace}-${each.value.service_account}"
  user_assigned_identity_id = azurerm_user_assigned_identity.this[each.key].id
  issuer                    = var.oidc_issuer_url
  subject                   = "system:serviceaccount:${var.namespace}:${each.value.service_account}"
  audience                  = ["api://AzureADTokenExchange"]
}

# Scoped to the single secret, not the vault, so a workload cannot read another one's password.
resource "azurerm_role_assignment" "read_secret" {
  for_each = local.secret_reads

  scope                = var.secret_ids[each.value.secret]
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.this[each.value.workload].principal_id
  principal_type       = "ServicePrincipal"
}
