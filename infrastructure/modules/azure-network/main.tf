# Azure VNet with one subnet per purpose, firewall rules and private DNS for MySQL.

terraform {
  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = ">= 5.16, < 6.0"
    }
  }
}

locals {
  # outbound: whether Azure gives the subnet an implicit route to the internet.
  subnets = {
    aks      = { name = "snet-aks", outbound = false, endpoints = ["Microsoft.KeyVault"], delegation = null }
    ingress  = { name = "snet-ingress", outbound = true, endpoints = [], delegation = null }
    mysql    = { name = "snet-mysql", outbound = false, endpoints = [], delegation = "Microsoft.DBforMySQL/flexibleServers" }
    rabbitmq = { name = "snet-rabbitmq", outbound = false, endpoints = [], delegation = null }
    vpn      = { name = "GatewaySubnet", outbound = true, endpoints = [], delegation = null } # Azure requires this exact name.
  }

  # Azure does not support a network security group on GatewaySubnet.
  protected_subnets = toset([for key in keys(local.subnets) : key if key != "vpn"])

  # On top of Azure's defaults, which block inbound internet traffic but allow everything inside the VNet.
  # Databases and the broker therefore get an explicit deny for the rest of the VNet.
  rules = {
    ingress-allow-web       = { subnet = "ingress", priority = 100, access = "Allow", protocol = "Tcp", ports = ["80", "443"], source = "Internet" }
    ingress-allow-manager   = { subnet = "ingress", priority = 110, access = "Allow", protocol = "Tcp", ports = ["65200-65535"], source = "GatewayManager" }
    mysql-allow-aks         = { subnet = "mysql", priority = 100, access = "Allow", protocol = "Tcp", ports = ["3306"], source = var.subnet_cidrs.aks }
    mysql-allow-internal    = { subnet = "mysql", priority = 110, access = "Allow", protocol = "*", ports = ["0-65535"], source = var.subnet_cidrs.mysql }
    mysql-deny-vnet         = { subnet = "mysql", priority = 4096, access = "Deny", protocol = "*", ports = ["0-65535"], source = "VirtualNetwork" }
    rabbitmq-allow-aks      = { subnet = "rabbitmq", priority = 100, access = "Allow", protocol = "Tcp", ports = ["5671"], source = var.subnet_cidrs.aks }
    rabbitmq-allow-internal = { subnet = "rabbitmq", priority = 110, access = "Allow", protocol = "*", ports = ["0-65535"], source = var.subnet_cidrs.rabbitmq }
    rabbitmq-deny-vnet      = { subnet = "rabbitmq", priority = 4096, access = "Deny", protocol = "*", ports = ["0-65535"], source = "VirtualNetwork" }
  }
}

resource "azurerm_virtual_network" "this" {
  name                = "vnet-${var.name}"
  resource_group_name = var.resource_group_name
  location            = var.location
  address_space       = [var.vnet_cidr]
  tags                = var.tags
}

resource "azurerm_subnet" "this" {
  for_each = local.subnets

  name                            = each.value.name
  resource_group_name             = var.resource_group_name
  virtual_network_name            = azurerm_virtual_network.this.name
  address_prefixes                = [var.subnet_cidrs[each.key]]
  default_outbound_access_enabled = each.value.outbound

  dynamic "service_endpoint" {
    for_each = each.value.endpoints
    content {
      service = service_endpoint.value
    }
  }

  dynamic "delegation" {
    for_each = each.value.delegation[*]
    content {
      name = each.key
      service_delegation {
        name    = delegation.value
        actions = ["Microsoft.Network/virtualNetworks/subnets/join/action"]
      }
    }
  }
}

resource "azurerm_network_security_group" "this" {
  for_each = local.protected_subnets

  name                = "nsg-${var.name}-${each.key}"
  resource_group_name = var.resource_group_name
  location            = var.location
  tags                = var.tags
}

resource "azurerm_network_security_rule" "this" {
  for_each = local.rules

  name                        = each.key
  resource_group_name         = var.resource_group_name
  network_security_group_name = azurerm_network_security_group.this[each.value.subnet].name
  direction                   = "Inbound"
  priority                    = each.value.priority
  access                      = each.value.access
  protocol                    = each.value.protocol
  source_address_prefix       = each.value.source
  source_port_range           = "*"
  destination_address_prefix  = var.subnet_cidrs[each.value.subnet]
  destination_port_ranges     = each.value.ports
}

resource "azurerm_subnet_network_security_group_association" "this" {
  for_each = local.protected_subnets

  subnet_id                 = azurerm_subnet.this[each.key].id
  network_security_group_id = azurerm_network_security_group.this[each.key].id
}

resource "azurerm_private_dns_zone" "mysql" {
  name                = "${var.name}.private.mysql.database.azure.com"
  resource_group_name = var.resource_group_name
  tags                = var.tags
}

resource "azurerm_private_dns_zone_virtual_network_link" "mysql" {
  name                = "vnet-${var.name}"
  private_dns_zone_id = azurerm_private_dns_zone.mysql.id
  virtual_network_id  = azurerm_virtual_network.this.id
  tags                = var.tags
}
