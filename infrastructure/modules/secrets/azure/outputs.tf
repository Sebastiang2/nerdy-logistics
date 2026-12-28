output "key_vault_id" {
  value = azurerm_key_vault.this.id
}

output "key_vault_name" {
  value = azurerm_key_vault.this.name
}

output "key_vault_uri" {
  value = azurerm_key_vault.this.vault_uri
}

output "secret_ids" {
  description = "Azure resource ID of each secret, without its version. Role assignments can be scoped to it."
  value       = { for name, secret in azurerm_key_vault_secret.this : name => secret.resource_versionless_id }
}

output "secret_versions" {
  description = "Current version of each generated secret. Not secret: reading a value still needs access to the vault."
  value       = { for name, secret in azurerm_key_vault_secret.this : name => secret.version }
}
