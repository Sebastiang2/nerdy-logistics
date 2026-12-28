# Key Vault holding generated passwords. Terraform writes them write-only,
# so no password is ever stored in the Terraform state or shown in a plan.

terraform {
  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = ">= 5.16, < 6.0"
    }
    random = {
      source  = "hashicorp/random"
      version = ">= 3.7, < 4.0"
    }
    time = {
      source  = "hashicorp/time"
      version = ">= 0.13, < 1.0"
    }
  }
}

resource "azurerm_key_vault" "this" {
  name                = var.name
  resource_group_name = var.resource_group_name
  location            = var.location
  tenant_id           = var.tenant_id
  sku_name            = "standard"
  tags                = var.tags

  # Azure roles decide access, so each workload can be limited to its own secrets.
  rbac_authorization_enabled = true
  purge_protection_enabled   = var.purge_protection_enabled
  soft_delete_retention_days = 7

  # With admin IPs listed: only those and the listed subnets (through their service endpoint) get through.
  # With none: any network may try, but every request still needs an Entra ID login with a role (docs/17, D-19).
  # The block is left out in that case, as Azure reports "allow all" as no rules.
  public_network_access_enabled = true
  dynamic "network_acls" {
    for_each = length(var.admin_ips) > 0 ? [var.admin_ips] : []
    content {
      default_action             = "Deny"
      bypass                     = "None"
      ip_rules                   = network_acls.value
      virtual_network_subnet_ids = var.allowed_subnet_ids
    }
  }
}

# Lets the person running Terraform write the secrets.
resource "azurerm_role_assignment" "secrets_officer" {
  scope                = azurerm_key_vault.this.id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = var.admin_object_id
}

# A new role assignment can take a minute to reach Key Vault.
resource "time_sleep" "role_propagation" {
  create_duration = "60s"
  depends_on      = [azurerm_role_assignment.secrets_officer]
}

ephemeral "random_password" "this" {
  for_each = toset(var.generated_secrets)

  length      = 32
  special     = false # Letters and digits only, so the value needs no escaping in connection strings.
  min_upper   = 2
  min_lower   = 2
  min_numeric = 2
}

resource "azurerm_key_vault_secret" "this" {
  for_each = toset(var.generated_secrets)

  name         = each.key
  key_vault_id = azurerm_key_vault.this.id
  content_type = "generated password"
  tags         = var.tags

  value_wo         = ephemeral.random_password.this[each.key].result
  value_wo_version = var.rotation # Increase to write new passwords.

  depends_on = [time_sleep.role_propagation]
}
