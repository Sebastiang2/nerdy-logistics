# Terraform and state management

## Decision

Store all Terraform state in Azure Blob Storage as requested. Use separate state keys per environment, cloud and independently deployed root. Terraform modules inherit the calling root's state. A module does not create its own state automatically.

This creates an Azure dependency for Terraform operations in AWS. Running AWS applications can continue without Terraform. Keep encrypted, independently accessible recovery copies of state and document a tested backend recovery procedure. Never run two active backends for the same root. Consider independent S3 state if the production recovery requirement cannot tolerate the dependency.

## Repository layout

~~~text
infrastructure/
  bootstrap/                 # creates state storage and permissions
  modules/
    azure-network/
    aws-network/
    aks/
    eks/
    mysql-azure/
    mysql-aws/
    rabbitmq-azure/
    rabbitmq-aws/
    monitoring-azure/
    monitoring-aws/
  environments/
    dev/
      azure/platform/        # backend.tf, backend.hcl, main.tf, variables.tf
      aws/platform/
    staging/
      azure/platform/
      aws/platform/
    prod/
      azure/platform/
      aws/platform/
~~~

Split platform and workload roots further when independent lifecycle or blast radius warrants it. For example add prod/azure/data and prod/aws/data with distinct keys. Pin provider versions, commit .terraform.lock.hcl per root and review plans. Do not commit .terraform/, state, credentials or saved plans.

## Bootstrap

1. Run bootstrap initially with local state using an authorised identity.
2. Create a dedicated storage account, private blob containers and scoped RBAC. Use separate containers for dev, staging and prod. Enable versioning and soft delete. Restrict network access to authorised runners.
3. Add an azurerm backend to bootstrap after storage exists. Back up the local state securely and migrate it using terraform init -migrate-state. Verify the remote state and secure any remaining local copies.
4. Configure Entra ID federation for GitHub Actions. Grant Storage Blob Data Contributor on the relevant container to the appropriate identity. Keep bootstrap administration separate.

## Example backend

In each root, backend.tf can contain

~~~hcl
terraform {
  backend "azurerm" {
    use_azuread_auth = true
  }
}
~~~

In prod/aws/platform/backend.hcl use actual non-secret identifiers

~~~hcl
storage_account_name = "stnerdytfstate001"
container_name       = "tfstate-prod"
key                  = "aws/platform.tfstate"
~~~

In prod/azure/platform/backend.hcl use key = "azure/platform.tfstate". Use equivalent dev and staging containers. The example storage account name must be globally unique.

~~~bash
cd infrastructure/environments/prod/aws/platform
terraform init -backend-config=backend.hcl
terraform validate
terraform plan
~~~

For GitHub OIDC configure ARM_USE_OIDC=true, ARM_USE_AZUREAD=true, ARM_CLIENT_ID, ARM_TENANT_ID and ARM_SUBSCRIPTION_ID. Give the workflow id-token: write and contents: read. Configure the AWS provider separately using AWS OIDC role assumption. The Azure backend and AWS provider have independent authentication.

## Controls

- Azure Blob backend uses native locking. Serialise applies per root and do not bypass locks.
- State and plan files can contain secrets even when values are marked sensitive. Restrict access, encrypt backups and limit retention.
- Private storage endpoints require network reachability and DNS from the runner.
- Never use a single shared state for all environments. Never use force-unlock until the lock owner and failed operation are verified.
- Test restoration of a state copy in an isolated environment. Reconcile state with real resources before any recovery apply.
