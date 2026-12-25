variable "server_name" {
  description = "Globally unique server name."
  type        = string
}

variable "resource_group_name" {
  type = string
}

variable "location" {
  type = string
}

variable "subnet_id" {
  description = "Subnet delegated to MySQL Flexible Server."
  type        = string
}

variable "private_dns_zone_id" {
  type = string
}

variable "mysql_version" {
  type = string
}

variable "sku_name" {
  type = string
}

variable "backup_retention_days" {
  type = number
}

variable "databases" {
  type = list(string)
}

variable "administrator_password" {
  description = "Sent to Azure but never written to state or plans."
  type        = string
  sensitive   = true
  ephemeral   = true
}

variable "administrator_password_version" {
  description = "Increase to send a new password. Keep it equal to the rotation number of the secret the password comes from."
  type        = number
}

variable "tags" {
  type = map(string)
}
