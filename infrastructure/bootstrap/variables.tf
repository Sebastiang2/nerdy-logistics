variable "location" {
  description = "Azure region for the state storage account."
  type        = string
  default     = "norwayeast"
}

variable "owner" {
  description = "Value of the owner tag on every resource."
  type        = string
}
