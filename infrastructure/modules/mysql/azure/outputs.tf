output "server_name" {
  value = azurerm_mysql_flexible_server.this.name
}

output "host" {
  description = "Resolves to a private address, and only inside the linked VNet."
  value       = azurerm_mysql_flexible_server.this.fqdn
}

output "administrator_login" {
  value = azurerm_mysql_flexible_server.this.administrator_login
}

output "database_names" {
  value = [for database in azurerm_mysql_flexible_database.this : database.name]
}
