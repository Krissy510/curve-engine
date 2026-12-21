# Deploy to Cloud Run

One container on Google Cloud Run. The ASP.NET Core app serves the built page and the API from the same origin. All quotes are synthetic.

Terraform in [`infra/`](../infra) builds everything around the image: the enabled APIs, the Artifact Registry repo, the Cloud Run service, public access, a budget alert, and a deploy service account for GitHub (Workload Identity Federation, no key files).

You run Terraform by hand. CI never applies it.

## Settings and why

| Setting | Value | Why |
|---|---|---|
| Project, region | `curve-engine`, `europe-west2` (London) | Close to the visitor. One region for every resource. |
| CPU, memory | 1 vCPU, 512 MiB | The app is small. The book is a few curves in memory. |
| `max-instances` | 2 | The real cost cap, for one revision. A budget only sends an email. It is set per revision, not for the whole service. If a rollback splits traffic between two revisions, each can run 2 instances (4 in total). |
| `concurrency` | 20 | Requests one instance handles at once. |
| `timeout` | 10 seconds | A valuation takes milliseconds. The app's own upload timeout is 5 seconds. |
| `min-instances` | 0 | Scale to zero, so it costs nothing when idle. The first visit after a pause is slower. See "Keep one instance warm". |
| Access | Unauthenticated | A public demo page. |
| Startup probe | `GET /api/health` | The instance gets traffic only after it answers. Without it, Cloud Run only waits for the port to open. |

## Deploy a new version

Open the repository on GitHub, then Actions, Deploy, Run workflow, and keep the branch on `main`.

The workflow:

1. Stops unless it runs on `main` and the two repo variables are set.
2. Stops unless CI passed for that commit. If CI is still running, run Deploy again when it finishes.
3. Builds the image, tags it with the commit, and pushes it to Artifact Registry.
4. Deploys it to Cloud Run. A revision that fails the startup probe gets no traffic, and the run fails.

Only someone with write access to the repository can run it. Google accepts the login only from this workflow, run by hand on `main`.

To check the result:

```powershell
gcloud run services describe curve-engine --region europe-west2 --format "value(spec.template.spec.containers[0].image,status.url)"
```

If you rolled back earlier, traffic is still pinned to the old revision. After the deploy works, send traffic to the latest revision again:

```powershell
gcloud run services update-traffic curve-engine --region europe-west2 --to-latest
```

### Deploy by hand instead

Use this if the workflow is not available. It needs Docker running and `gcloud` signed in.

```powershell
$Region = "europe-west2"
$Repo = terraform -chdir=infra output -raw image_repo
$Image = "$Repo/curve-engine:" + (git rev-parse --short HEAD)
```

```powershell
gcloud auth configure-docker "$Region-docker.pkg.dev"
docker build -t $Image .
docker push $Image
gcloud run deploy curve-engine --region $Region --image $Image
```

Terraform ignores the image (`ignore_changes`), so an apply never rolls a deploy back.

## One time: GitHub setup for the Deploy workflow

After `terraform apply`, give the workflow two repo variables. They are names, not secrets.

```powershell
gh variable set GCP_WIF_PROVIDER --body "$(terraform -chdir=infra output -raw workload_identity_provider)"
```

```powershell
gh variable set GCP_DEPLOY_SA --body "$(terraform -chdir=infra output -raw deploy_service_account)"
```

The login rule is in `infra/main.tf`. It needs this repository's numeric ids, the `deploy.yml` workflow, and a manual run on `main`. If you fork the repo or rename the workflow, change the ids (`github_repo_id`, `github_owner_id`) and the rule.

Registry cleanup is in `infra/main.tf` too: it keeps the 5 newest images and deletes older ones after 30 days.

## One time: the state bucket

Terraform keeps its state in a bucket. Terraform cannot make this bucket itself, so make it once by hand. You need the `gcloud` and `terraform` CLIs, signed in, and a project with billing on.

Terraform enables the other APIs, but it needs Resource Manager and Service Usage on first. A new project does not have them, so enable them once:

```powershell
gcloud config set project curve-engine
gcloud services enable cloudresourcemanager.googleapis.com serviceusage.googleapis.com
gcloud storage buckets create gs://curve-engine-tfstate --location europe-west2 --uniform-bucket-level-access
gcloud storage buckets update gs://curve-engine-tfstate --versioning
gcloud auth application-default login
```

You need the Owner role on the project, and Billing Account Administrator on the billing account (the budget needs it; Owner is not enough).

The state file can hold sensitive values. Never commit state or variable files with real values (`.gitignore` blocks `*.tfstate*` and `*.tfvars`). This setup uses Workload Identity Federation, so it needs no service-account key files. Never create or commit one.

## First apply (two steps)

The service needs a real image to start, and the registry must exist before the image can be pushed. So the first apply has two steps. Run it from the repo root.

```powershell
$Region = "europe-west2"
$Repo = "$Region-docker.pkg.dev/curve-engine/curve-engine"
$Image = "$Repo/curve-engine:first"
gcloud billing accounts list
```

`BILLING_ACCOUNT_ID` is from the last command. Put it in `infra/terraform.tfvars` (ignored by git):

```hcl
billing_account_id = "BILLING_ACCOUNT_ID"
image              = "europe-west2-docker.pkg.dev/curve-engine/curve-engine/curve-engine:first"
```

Step 1: the APIs and the registry only.

```powershell
terraform -chdir=infra init
terraform -chdir=infra apply "-target=google_project_service.apis" "-target=google_artifact_registry_repository.images"
```

Step 2: build and push the image (Docker must be running), then apply everything.

```powershell
gcloud auth configure-docker "$Region-docker.pkg.dev"
docker build -t $Image .
docker push $Image
terraform -chdir=infra plan
terraform -chdir=infra apply
```

If step 2 fails with "service account does not exist", run `apply` again. The account was created a moment earlier. A second `plan` right after should say no changes.

`plan` may also show a change to a `scaling` block on the Cloud Run service (`0 -> null`). It does nothing, and it can appear on every plan.

Check the service:

```powershell
$Url = terraform -chdir=infra output -raw service_url
curl.exe "$Url/api/health"
curl.exe -X POST "$Url/api/valuations" -H "Content-Type: application/json" --data-binary "@tests/CurveEngine.Api.Tests/golden/request-success.json"
```

Then open `$Url` in a browser and press Calculate.

## What is checked and what is not

The container runs locally and its tests pass. CI builds the image and runs the C# and web tests. It does not run Terraform, so these are checked only by you:

| Item | Still for you |
|---|---|
| Terraform | `plan` and `apply` succeed in your project. |
| Startup probe | The new revision becomes ready. If it never does, look at the revision logs. |
| Budget alert | The budget exists: Billing, Budgets and alerts. You need billing permissions. |
| Limits | `gcloud run services describe curve-engine --region $Region` shows 2 max instances, 20 concurrency and a 10 s timeout. After any rollback or traffic split, look again: the cap is per revision. |

## Keep one instance warm

The first visit after a pause is slow, because the page and the API both start from nothing. To avoid it, change `min_instance_count` to `1` in `infra/main.tf` and apply. Set it back to `0` when you no longer need it. One idle instance costs a few dollars a month.

## Roll back, destroy, recreate

```powershell
$Region = "europe-west2"
gcloud run revisions list --service curve-engine --region $Region
gcloud run services update-traffic curve-engine --region $Region --to-revisions REVISION_NAME=100
```

A rollback pins all traffic to that revision. New deploys get no traffic until you run `update-traffic --to-latest` (see "Deploy a new version").

To remove the service and its public access only:

```powershell
terraform -chdir=infra destroy "-target=google_cloud_run_v2_service.app"
```

The registry (and its images), the service accounts and the budget stay. To recreate the service, run `terraform -chdir=infra apply`. Do not destroy the whole module: Google keeps a deleted Workload Identity pool for 30 days, so recreating it with the same name fails.

## Notes

- **Nothing is saved.** The container disk is wiped when an instance stops. The book is seeded at start and no request changes it.
- **Budget:** `budget_amount` (default 5, in the billing account's own currency) with alerts at 50%, 90% and 100%. It warns by email and does not stop spending.
- **Out of scope:** dev and prod environments, child modules, a custom domain, deploying the image from Terraform, `apply` from CI, the rate limiter and `X-Forwarded-For` (triggers in [decisions](decisions/)).
