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
    time = {
      source  = "hashicorp/time"
      version = "~> 0.13"
    }
  }
}

provider "azurerm" {
  # Set in terraform.tfvars, so the active az login cannot redirect a deployment.
  subscription_id = var.subscription_id

  # Planning must never change the subscription. Providers are registered by hand instead.
  resource_provider_registrations = "none"
  features {
    key_vault {
      # Dev is rebuilt every session, so destroy removes the vault for good instead of keeping it for 7 days.
      # Purging the vault also removes its secrets.
      purge_soft_delete_on_destroy          = true
      purge_soft_deleted_secrets_on_destroy = false
    }
  }
}

data "azurerm_client_config" "current" {}

locals {
  name     = "nerdy-dev"
  services = ["payment", "booking", "shipment", "tracking"]

  # Each MySQL user and the database it owns. The customer page, web, owns customer (D-32).
  databases = merge({ for service in local.services : service => service }, { web = "customer" })

  # Must match the namespace the Helm charts are installed in, or the identities will not be trusted.
  namespace = "nerdy-logistics"

  # Which Key Vault secrets each workload's identity may read (D-25). The service accounts are
  # created by the Helm charts in helm/.
  workloads = merge(
    { for service in local.services : service => {
      service_account = service
      secrets         = ["mysql-${service}-password", "rabbitmq-password"]
    } },
    {
      # The page never uses the broker, so it may not read that password (D-30).
      web = {
        service_account = "web"
        secrets         = ["mysql-web-password"]
      }
      db-setup = {
        service_account = "db-setup"
        secrets         = concat(["mysql-admin-password"], [for user in keys(local.databases) : "mysql-${user}-password"])
      }
      rabbitmq = {
        service_account = "rabbitmq"
        secrets         = ["rabbitmq-password"]
      }
    }
  )

  # Increase by one to generate new passwords and send the new admin password to MySQL.
  secret_rotation = 1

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

module "secrets" {
  source = "../../../modules/secrets/azure"

  name                     = "kv-nerdy-dev-${random_string.suffix.result}"
  resource_group_name      = azurerm_resource_group.this.name
  location                 = azurerm_resource_group.this.location
  tenant_id                = data.azurerm_client_config.current.tenant_id
  admin_object_id          = data.azurerm_client_config.current.object_id
  admin_ips                = var.admin_ips
  allowed_subnet_ids       = [module.network.subnet_ids["aks"]]
  generated_secrets        = concat(["mysql-admin-password", "rabbitmq-password"], [for user in keys(local.databases) : "mysql-${user}-password"])
  rotation                 = local.secret_rotation
  purge_protection_enabled = false # Dev only, so destroy can remove the vault. Keep it on in staging and prod.
  tags                     = merge(local.common_tags, { workload = "secrets" })
}

# The admin password is read back from Key Vault rather than taken from the generator, so the server
# and the vault always hold the same value, even if an apply stops between the two.
ephemeral "azurerm_key_vault_secret" "mysql_admin" {
  name         = "mysql-admin-password"
  key_vault_id = module.secrets.key_vault_id
  version      = module.secrets.secret_versions["mysql-admin-password"]
}

module "mysql" {
  source = "../../../modules/mysql/azure"

  server_name                    = "mysql-nerdy-dev-${random_string.suffix.result}"
  resource_group_name            = azurerm_resource_group.this.name
  location                       = azurerm_resource_group.this.location
  subnet_id                      = module.network.subnet_ids["mysql"]
  private_dns_zone_id            = module.network.mysql_private_dns_zone_id
  mysql_version                  = "8.4"             # Same as the local tests. RDS offers 8.4 too.
  sku_name                       = "B_Standard_B1ms" # 1 core and 2 GB, the smallest size with a price in Norway East.
  backup_retention_days          = 7                 # The minimum Azure allows.
  databases                      = values(local.databases)
  administrator_password         = ephemeral.azurerm_key_vault_secret.mysql_admin.value
  administrator_password_version = local.secret_rotation
  tags                           = merge(local.common_tags, { workload = "database" })
}

module "workload_identity" {
  source = "../../../modules/workload-identity/azure"

  name                = local.name
  resource_group_name = azurerm_resource_group.this.name
  location            = azurerm_resource_group.this.location
  oidc_issuer_url     = module.aks.oidc_issuer_url
  namespace           = local.namespace
  workloads           = local.workloads
  secret_ids          = module.secrets.secret_ids
  tags                = merge(local.common_tags, { workload = "identity" })
}
