output "storage_account_name" {
  description = "Put this in every backend.hcl."
  value       = azurerm_storage_account.state.name
}

output "container_names" {
  description = "State container per environment."
  value       = { for key, container in azurerm_storage_container.state : key => container.name }
}
