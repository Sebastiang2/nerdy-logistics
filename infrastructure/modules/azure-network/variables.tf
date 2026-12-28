variable "name" {
  description = "Name suffix, for example nerdy-dev."
  type        = string
}

variable "resource_group_name" {
  type = string
}

variable "location" {
  type = string
}

variable "vnet_cidr" {
  description = "Must not overlap AWS (10.20.0.0/16) or the on-premises ranges."
  type        = string
}

variable "subnet_cidrs" {
  description = "One range per subnet, all inside vnet_cidr."
  type = object({
    aks      = string
    ingress  = string
    mysql    = string
    rabbitmq = string
    vpn      = string
  })
}

variable "tags" {
  type = map(string)
}
