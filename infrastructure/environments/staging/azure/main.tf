terraform {
  required_version = "~> 1.14.3"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
  }
}

# Set ARM_SUBSCRIPTION_ID in the shell. Do not commit it.
provider "azurerm" {
  features {}
}

# azurerm has no provider-level default tags, so modules receive these.
locals {
  common_tags = {
    environment = "staging"
    owner       = var.owner
    cost_centre = var.cost_centre
    managed_by  = "terraform"
  }
}
