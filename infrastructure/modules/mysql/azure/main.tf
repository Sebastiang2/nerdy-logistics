# Azure Database for MySQL Flexible Server, reachable only from inside the VNet.

terraform {
  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = ">= 5.16, < 6.0"
    }
  }
}

resource "azurerm_mysql_flexible_server" "this" {
  name                = var.server_name
  resource_group_name = var.resource_group_name
  location            = var.location
  version             = var.mysql_version
  sku_name            = var.sku_name
  tags                = var.tags

  delegated_subnet_id = var.subnet_id
  private_dns_zone_id = var.private_dns_zone_id

  administrator_login               = "nerdyadmin"
  administrator_password_wo         = var.administrator_password
  administrator_password_wo_version = var.administrator_password_version

  backup_retention_days        = var.backup_retention_days
  geo_redundant_backup_enabled = false

  storage {
    size_gb           = 20
    auto_grow_enabled = false
  }

  lifecycle {
    # Azure picks the zone when none is given.
    ignore_changes = [zone]
  }
}

# Each service owns one database.
resource "azurerm_mysql_flexible_database" "this" {
  for_each            = toset(var.databases)
  name                = each.key
  resource_group_name = var.resource_group_name
  server_name         = azurerm_mysql_flexible_server.this.name
  charset             = "utf8mb4"
  collation           = "utf8mb4_0900_ai_ci"
}
