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

output "key_vault_name" {
  value = module.secrets.key_vault_name
}

output "mysql_server_name" {
  value = module.mysql.server_name
}

output "mysql_host" {
  value = module.mysql.host
}

# What the Helm install in Azure needs (D-25). None of these is a secret.

output "tenant_id" {
  value = data.azurerm_client_config.current.tenant_id
}

output "mysql_admin_login" {
  value = module.mysql.administrator_login
}

output "kubernetes_namespace" {
  value = local.namespace
}

output "workload_client_ids" {
  description = "Client ID of each workload's Azure identity, for its Kubernetes service account."
  value       = module.workload_identity.client_ids
}

output "workload_secret_reads" {
  description = "The Key Vault secrets each workload may read."
  value       = module.workload_identity.secret_reads
}
