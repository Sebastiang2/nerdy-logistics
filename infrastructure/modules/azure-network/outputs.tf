# The dependencies make sure firewall rules and DNS exist before anything uses a subnet.
output "subnet_ids" {
  value      = { for key, subnet in azurerm_subnet.this : key => subnet.id }
  depends_on = [azurerm_subnet_network_security_group_association.this, azurerm_network_security_rule.this]
}

output "mysql_private_dns_zone_id" {
  value      = azurerm_private_dns_zone.mysql.id
  depends_on = [azurerm_private_dns_zone_virtual_network_link.mysql]
}
