locals {
  apis = [
    "run.googleapis.com",
    "artifactregistry.googleapis.com",
    "iam.googleapis.com",
    "iamcredentials.googleapis.com",
    "sts.googleapis.com",
    "cloudresourcemanager.googleapis.com",
    "billingbudgets.googleapis.com",
  ]
}

resource "google_project_service" "apis" {
  for_each           = toset(local.apis)
  service            = each.value
  disable_on_destroy = false
}

resource "google_artifact_registry_repository" "images" {
  repository_id = "curve-engine"
  location      = var.region
  format        = "DOCKER"

  # Every deploy pushes an image. Keep the 5 newest and delete the rest once they are 30 days old.
  cleanup_policies {
    id     = "delete-old"
    action = "DELETE"
    condition {
      tag_state  = "ANY"
      older_than = "2592000s"
    }
  }
  cleanup_policies {
    id     = "keep-recent"
    action = "KEEP"
    most_recent_versions {
      keep_count = 5
    }
  }

  depends_on = [google_project_service.apis]
}

# The identity the container runs as. It has no roles, because the app calls no Google API.
resource "google_service_account" "runtime" {
  account_id   = "curve-engine-runtime"
  display_name = "curve-engine Cloud Run runtime"

  depends_on = [google_project_service.apis]
}

resource "google_cloud_run_v2_service" "app" {
  name     = "curve-engine"
  location = var.region
  ingress  = "INGRESS_TRAFFIC_ALL"

  # Lets terraform destroy remove the service.
  deletion_protection = false

  template {
    service_account                  = google_service_account.runtime.email
    timeout                          = "10s"
    max_instance_request_concurrency = 20

    scaling {
      min_instance_count = 0
      max_instance_count = 2 # The real cost cap. A budget only sends an email.
    }

    containers {
      image = var.image

      ports {
        container_port = 8080
      }

      resources {
        limits = {
          cpu    = "1"
          memory = "512Mi"
        }
        # Setting `resources` without this keeps CPU allocated all the time (instance-based billing), so an idle
        # instance still costs money until it scales down. `true` bills only while a request runs.
        cpu_idle = true
      }

      startup_probe {
        period_seconds    = 2
        timeout_seconds   = 2
        failure_threshold = 10

        http_get {
          path = "/api/health"
          port = 8080
        }
      }
    }
  }

  # A deploy changes the image. Terraform must not roll it back.
  lifecycle {
    ignore_changes = [client, client_version, template[0].containers[0].image]
  }

  depends_on = [google_project_service.apis]
}

# Public demo page.
resource "google_cloud_run_v2_service_iam_member" "public" {
  name     = google_cloud_run_v2_service.app.name
  location = google_cloud_run_v2_service.app.location
  role     = "roles/run.invoker"
  member   = "allUsers"
}

# A budget only warns by email. It does not stop spending.
resource "google_billing_budget" "app" {
  billing_account = var.billing_account_id
  display_name    = "curve-engine"

  budget_filter {
    projects = ["projects/${data.google_project.this.number}"]
  }

  amount {
    specified_amount {
      units = tostring(var.budget_amount)
    }
  }

  dynamic "threshold_rules" {
    for_each = [0.5, 0.9, 1.0]
    content {
      threshold_percent = threshold_rules.value
    }
  }

  depends_on = [google_project_service.apis]
}

data "google_project" "this" {
  project_id = var.project_id
}

# Deploy identity for GitHub Actions. Workload Identity Federation, so there is no key file.
resource "google_service_account" "deploy" {
  account_id   = "curve-engine-deploy"
  display_name = "curve-engine deploy from GitHub"

  depends_on = [google_project_service.apis]
}

resource "google_iam_workload_identity_pool" "github" {
  workload_identity_pool_id = "github"

  depends_on = [google_project_service.apis]
}

resource "google_iam_workload_identity_pool_provider" "github" {
  workload_identity_pool_id          = google_iam_workload_identity_pool.github.workload_identity_pool_id
  workload_identity_pool_provider_id = "github"

  attribute_mapping = {
    "google.subject"       = "assertion.sub"
    "attribute.repository" = "assertion.repository"
  }

  # Only the deploy workflow, started by hand on main, in this repository. The numeric ids stay tied to the
  # account and repo even if they are renamed or deleted and the name is taken by someone else.
  attribute_condition = join(" && ", [
    "assertion.repository_id == \"${var.github_repo_id}\"",
    "assertion.repository_owner_id == \"${var.github_owner_id}\"",
    "assertion.workflow_ref == \"${var.github_repo}/.github/workflows/deploy.yml@refs/heads/main\"",
    "assertion.event_name == \"workflow_dispatch\"",
  ])

  oidc {
    issuer_uri = "https://token.actions.githubusercontent.com"
  }
}

resource "google_service_account_iam_member" "github_can_use_deploy" {
  service_account_id = google_service_account.deploy.name
  role               = "roles/iam.workloadIdentityUser"
  member             = "principalSet://iam.googleapis.com/${google_iam_workload_identity_pool.github.name}/attribute.repository/${var.github_repo}"
}

# What a deploy needs: push an image, update the service, run it as the runtime account.
resource "google_artifact_registry_repository_iam_member" "deploy_push" {
  repository = google_artifact_registry_repository.images.name
  location   = google_artifact_registry_repository.images.location
  role       = "roles/artifactregistry.writer"
  member     = google_service_account.deploy.member
}

resource "google_cloud_run_v2_service_iam_member" "deploy_update" {
  name     = google_cloud_run_v2_service.app.name
  location = google_cloud_run_v2_service.app.location
  role     = "roles/run.developer"
  member   = google_service_account.deploy.member
}

resource "google_service_account_iam_member" "deploy_acts_as_runtime" {
  service_account_id = google_service_account.runtime.name
  role               = "roles/iam.serviceAccountUser"
  member             = google_service_account.deploy.member
}
