output "client_ids" {
  description = "Client ID of each workload's identity. Not secret: Helm puts it on the service account."
  value       = { for workload, identity in azurerm_user_assigned_identity.this : workload => identity.client_id }
}

output "secret_reads" {
  description = "Which secrets each workload may read, as granted."
  value       = { for workload, w in var.workloads : workload => w.secrets }
}
