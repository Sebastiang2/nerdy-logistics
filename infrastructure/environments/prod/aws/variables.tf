variable "region" {
  description = "AWS region."
  type        = string
  default     = "eu-north-1"
}

variable "owner" {
  description = "Value of the owner tag on every resource."
  type        = string
}

variable "cost_centre" {
  description = "Value of the cost_centre tag, used for showback."
  type        = string
  default     = "nerdy-logistics-poc"
}
