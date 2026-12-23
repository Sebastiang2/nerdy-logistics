output "host" {
  value = azurerm_mysql_flexible_server.this.fqdn
}

output "database_names" {
  value = [for database in azurerm_mysql_flexible_database.this : database.name]
}
