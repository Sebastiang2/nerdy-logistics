variable "name" {
  description = "Key Vault name, 3 to 24 characters and unique across Azure."
  type        = string
}

variable "resource_group_name" {
  type = string
}

variable "location" {
  type = string
}

variable "tenant_id" {
  type = string
}

variable "admin_object_id" {
  description = "Entra ID object that runs Terraform and may manage the secrets."
  type        = string
}

variable "admin_ips" {
  description = "Public IPv4 addresses or ranges that may reach the vault, such as the address Terraform runs from. Empty means any network, with Entra ID and roles as the only barrier."
  type        = list(string)
  default     = []
}

variable "allowed_subnet_ids" {
  description = "Subnets that may reach the vault. Each needs the Microsoft.KeyVault service endpoint."
  type        = list(string)
}

variable "generated_secrets" {
  description = "Names of the secrets to fill with a generated password."
  type        = list(string)
}

variable "rotation" {
  description = "Increase by one to replace every generated password."
  type        = number
  default     = 1
}

variable "purge_protection_enabled" {
  description = "Keep on outside dev. When on, a deleted vault cannot be removed for good before the retention period ends."
  type        = bool
}

variable "tags" {
  type = map(string)
}
