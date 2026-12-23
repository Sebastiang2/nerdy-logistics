output "resource_group_name" {
  value = azurerm_resource_group.this.name
}

output "subnet_ids" {
  value = module.network.subnet_ids
}

output "aks_cluster_name" {
  value = module.aks.cluster_name
}

output "registry_login_server" {
  value = module.aks.registry_login_server
}
