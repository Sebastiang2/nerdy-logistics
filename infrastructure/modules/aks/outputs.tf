output "cluster_name" {
  value = azurerm_kubernetes_cluster.this.name
}

output "registry_login_server" {
  value = azurerm_container_registry.this.login_server
}

output "oidc_issuer_url" {
  description = "Needed to link Kubernetes service accounts to Azure identities."
  value       = azurerm_kubernetes_cluster.this.oidc_issuer_url
}
