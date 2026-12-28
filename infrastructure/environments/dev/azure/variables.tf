variable "subscription_id" {
  description = "The only Azure subscription this may deploy to."
  type        = string
}

variable "location" {
  description = "Azure region."
  type        = string
  default     = "norwayeast"
}

variable "owner" {
  description = "Value of the owner tag on every resource."
  type        = string
}

variable "cost_centre" {
  description = "Value of the cost_centre tag, used for showback."
  type        = string
  default     = "nerdy-logistics-poc"
}

variable "node_vm_size" {
  description = "AKS node size. This is the only 2-core size Norway East offers the project subscription."
  type        = string
  default     = "Standard_L2s_v4"
}

variable "admin_ips" {
  description = "Public IPv4 addresses that may reach Key Vault. Empty means any network, with Entra ID and roles as the only barrier."
  type        = list(string)
  default     = []
}
