# AWS Secrets Manager holding the same generated passwords as the Azure Key Vault module.
# Skeleton: no resources yet.

terraform {
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = ">= 6.75, < 7.0"
    }
  }
}
