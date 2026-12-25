# EKS Pod Identity or IRSA roles, one per workload, allowed to read only its own secrets.
# Skeleton: no resources yet. Mirrors modules/workload-identity/azure.

terraform {
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = ">= 6.75, < 7.0"
    }
  }
}
