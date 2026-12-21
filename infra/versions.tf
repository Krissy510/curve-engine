terraform {
  required_version = ">= 1.9"

  required_providers {
    google = {
      source  = "hashicorp/google"
      version = "~> 6.0"
    }
  }

  # The bucket is made by hand once. See docs/deploy/setup.md.
  backend "gcs" {
    bucket = "curve-engine-tfstate"
    prefix = "curve-engine"
  }
}

provider "google" {
  project = var.project_id
  region  = var.region

  # The budget API needs a quota project.
  user_project_override = true
  billing_project       = var.project_id
}
