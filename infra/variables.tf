variable "project_id" {
  type    = string
  default = "curve-engine"
}

variable "region" {
  type    = string
  default = "europe-west2"
}

variable "image" {
  type        = string
  description = "Full image path with tag. Only used when the service is first created, later applies ignore it."
}

variable "billing_account_id" {
  type        = string
  description = "From: gcloud billing accounts list"
}

variable "budget_amount" {
  type        = number
  default     = 5
  description = "Whole number, in the currency of the billing account."
}

variable "github_repo" {
  type        = string
  default     = "Krissy510/curve-engine"
  description = "owner/name. Only this repo can use the deploy service account."
}
