terraform {
  required_version = "~> 1.14.3"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.7"
    }
  }
}

provider "azurerm" {
  # Set in terraform.tfvars, so the active az login cannot redirect a deployment.
  subscription_id = var.subscription_id

  # Planning must never change the subscription. Providers are registered by hand instead.
  resource_provider_registrations = "none"
  features {}
}

data "azurerm_client_config" "current" {}

locals {
  name = "nerdy-dev"

  # azurerm has no provider-level default tags, so modules receive these.
  common_tags = {
    environment = "dev"
    owner       = var.owner
    cost_centre = var.cost_centre
    managed_by  = "terraform"
  }
}

resource "azurerm_resource_group" "this" {
  name     = "rg-${local.name}"
  location = var.location
  tags     = merge(local.common_tags, { workload = "platform" })
}

module "network" {
  source = "../../../modules/azure-network"

  name                = local.name
  resource_group_name = azurerm_resource_group.this.name
  location            = azurerm_resource_group.this.location
  vnet_cidr           = "10.10.0.0/16"
  subnet_cidrs = {
    aks      = "10.10.0.0/22"
    ingress  = "10.10.4.0/24"
    mysql    = "10.10.8.0/24"
    rabbitmq = "10.10.9.0/24"
    vpn      = "10.10.255.0/27"
  }
  tags = merge(local.common_tags, { workload = "network" })
}

# The registry name must be unique across all of Azure.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

module "aks" {
  source = "../../../modules/aks"

  name                = local.name
  registry_name       = "acrnerdydev${random_string.suffix.result}"
  resource_group_name = azurerm_resource_group.this.name
  location            = azurerm_resource_group.this.location
  subnet_id           = module.network.subnet_ids["aks"]
  tenant_id           = data.azurerm_client_config.current.tenant_id
  admin_object_id     = data.azurerm_client_config.current.object_id
  kubernetes_version  = "1.36"
  sku_tier            = "Free"
  node_vm_size        = var.node_vm_size
  node_min_count      = 1
  node_max_count      = 1 # Cost guard. Raise it to test cluster autoscaling.
  tags                = merge(local.common_tags, { workload = "kubernetes" })
}
