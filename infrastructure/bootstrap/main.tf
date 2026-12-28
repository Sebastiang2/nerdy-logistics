# Creates the Azure storage that holds all Terraform state, plus a spending alert.
# Runs once with local state, then migrates to the remote backend (docs/05).

terraform {
  required_version = "~> 1.14.3"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
  }
}

provider "azurerm" {
  # Set in terraform.tfvars, so the active az login cannot redirect a deployment.
  subscription_id = var.subscription_id

  # Planning must never change the subscription. Providers are registered by hand instead.
  resource_provider_registrations = "none"
  storage_use_azuread             = true
  features {}
}

data "azurerm_client_config" "current" {}

locals {
  tags = {
    workload    = "terraform-state"
    environment = "shared"
    owner       = var.owner
    cost_centre = "nerdy-logistics-poc"
    managed_by  = "terraform"
  }
}

resource "azurerm_resource_group" "state" {
  name     = "rg-nerdy-tfstate"
  location = var.location
  tags     = local.tags
}

resource "azurerm_storage_account" "state" {
  name                     = var.storage_account_name
  resource_group_name      = azurerm_resource_group.state.name
  location                 = azurerm_resource_group.state.location
  account_tier             = "Standard"
  account_replication_type = "LRS"
  min_tls_version          = "TLS1_2"
  tags                     = local.tags

  # State can contain secrets: Entra ID only, no account keys, no anonymous access.
  shared_access_key_enabled       = false
  default_to_oauth_authentication = true
  allow_nested_items_to_be_public = false

  # With no admin IPs listed, any network may try, but only an Entra ID login with a role gets in (docs/17, D-19).
  # The block is left out in that case: Azure reports "allow all" as no rules, which would otherwise show as a change in every plan.
  dynamic "network_rules" {
    for_each = length(var.admin_ips) > 0 ? [var.admin_ips] : []
    content {
      default_action = "Deny"
      bypass         = ["AzureServices"]
      ip_rules       = network_rules.value
    }
  }

  blob_properties {
    versioning_enabled = true

    delete_retention_policy {
      days = 30
    }

    container_delete_retention_policy {
      days = 30
    }
  }

  lifecycle {
    prevent_destroy = true
  }
}

# One container per environment, so access can be granted separately.
resource "azurerm_storage_container" "state" {
  for_each           = toset(["bootstrap", "dev", "staging", "prod"])
  name               = "tfstate-${each.key}"
  storage_account_id = azurerm_storage_account.state.id
}

resource "azurerm_role_assignment" "state_admin" {
  scope                = azurerm_storage_account.state.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = data.azurerm_client_config.current.object_id
}

# Covers the whole subscription, because AKS puts its nodes in a resource group of its own.
# This sends email to subscription owners. It does not stop spending.
resource "azurerm_consumption_budget_subscription" "monthly" {
  name            = "nerdy-logistics-monthly"
  subscription_id = "/subscriptions/${data.azurerm_client_config.current.subscription_id}"
  amount          = var.monthly_budget
  time_grain      = "Monthly"

  time_period {
    start_date = var.budget_start_date
  }

  dynamic "notification" {
    for_each = [50, 80, 100]
    content {
      operator      = "GreaterThanOrEqualTo"
      threshold     = notification.value
      contact_roles = ["Owner"]
    }
  }
}
