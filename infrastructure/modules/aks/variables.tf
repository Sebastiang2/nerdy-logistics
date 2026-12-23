variable "name" {
  description = "Name suffix, for example nerdy-dev."
  type        = string
}

variable "registry_name" {
  description = "Globally unique registry name, letters and digits only."
  type        = string
}

variable "resource_group_name" {
  type = string
}

variable "location" {
  type = string
}

variable "subnet_id" {
  type = string
}

variable "tenant_id" {
  type = string
}

variable "admin_object_id" {
  description = "Entra object ID that gets cluster admin."
  type        = string
}

variable "kubernetes_version" {
  type = string
}

variable "sku_tier" {
  description = "Free has no uptime SLA. Use Standard in production."
  type        = string
}

variable "node_vm_size" {
  type = string
}

variable "node_min_count" {
  type = number
}

variable "node_max_count" {
  type = number
}

variable "tags" {
  type = map(string)
}
