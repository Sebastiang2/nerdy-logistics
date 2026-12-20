# Creates the Azure storage account and containers that hold all Terraform state.
# Runs once with local state, then migrates to the remote backend (docs/05).
# Skeleton: no resources yet.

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
