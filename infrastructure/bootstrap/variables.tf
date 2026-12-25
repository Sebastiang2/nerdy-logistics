variable "subscription_id" {
  description = "The only Azure subscription this may deploy to."
  type        = string
}

variable "location" {
  description = "Azure region for the state storage account."
  type        = string
  default     = "norwayeast"
}

variable "owner" {
  description = "Value of the owner tag on every resource."
  type        = string
}

variable "storage_account_name" {
  description = "Globally unique name, 3-24 lowercase letters and digits."
  type        = string

  validation {
    condition     = can(regex("^[a-z0-9]{3,24}$", var.storage_account_name))
    error_message = "Use 3-24 lowercase letters and digits."
  }
}

variable "admin_ips" {
  description = <<-EOT
    Public IPv4 addresses that may reach the state, as plain addresses without /32.
    Empty means any network: an Entra ID login with a role on the account is then the only barrier.
  EOT
  type        = list(string)
  default     = []

  validation {
    condition     = alltrue([for ip in var.admin_ips : can(cidrhost("${ip}/32", 0))])
    error_message = "Use plain IPv4 addresses."
  }
}

variable "monthly_budget" {
  description = "Budget that triggers alerts, in the subscription's billing currency."
  type        = number
}

variable "budget_start_date" {
  description = "First day of the current month, for example 2026-12-01T00:00:00Z."
  type        = string
}
