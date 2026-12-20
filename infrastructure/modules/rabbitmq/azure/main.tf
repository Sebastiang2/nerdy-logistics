# Self-managed RabbitMQ on private Azure VMs.
# Skeleton: no resources yet.

terraform {
  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = ">= 5.16, < 6.0"
    }
  }
}
