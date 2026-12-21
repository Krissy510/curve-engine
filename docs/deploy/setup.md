# One-time setup

Do this once for each Google Cloud project and each GitHub repo. It is not once per machine.

## Do you need this page?

| Your situation | Need it? |
|---|---|
| The service is already running and the repo variables are set (this project today) | No. Use [How to deploy](README.md). |
| A new Google Cloud project, a fork, or a new repo | Yes. First change the names in [Using a different project or fork](#using-a-different-project-or-fork), then do all three steps below, in order. |
| A new laptop or a fresh clone of a project that is already set up | No. Only [the machine checklist](#on-each-machine) below. |

Each step starts with a check. If the check passes, that step is already done, so skip it.

## On each machine

Only needed to run Terraform or to deploy by hand. The Deploy workflow on GitHub needs none of this.

- Install `gcloud`, `terraform`, `docker` and `gh`.
- Sign in to Google: `gcloud auth login`, then `gcloud auth application-default login`.
- Sign in to GitHub: `gh auth login`, then check it with `gh auth status`.
- Pick the project: `gcloud config set project curve-engine`.
- In a fresh clone of a project that is already set up, run `terraform -chdir=infra init` once. It needs the state bucket to exist and your `application-default` login. On a new project, skip this: step 2 runs it after step 1 creates the bucket.

## 1. The state bucket

Already done? This prints the bucket name:

```powershell
gcloud storage buckets describe gs://curve-engine-tfstate --format "value(name)"
```

Terraform keeps its state in a bucket. Terraform cannot make this bucket itself, so make it once by hand.

Terraform enables the other APIs, but it needs Resource Manager and Service Usage on first. A new project does not have them, so enable them once:

```powershell
gcloud config set project curve-engine
gcloud services enable cloudresourcemanager.googleapis.com serviceusage.googleapis.com
gcloud storage buckets create gs://curve-engine-tfstate --location europe-west2 --uniform-bucket-level-access
gcloud storage buckets update gs://curve-engine-tfstate --versioning
gcloud auth application-default login
```

You need the Owner role on the project, and Billing Account Administrator on the billing account (the budget needs it; Owner is not enough).

The state file can hold sensitive values. Never commit state or variable files with real values (`.gitignore` blocks `*.tfstate*`, `*.tfvars` and `*.tfvars.json`). This setup uses Workload Identity Federation, so it needs no service-account key files. Never create or commit one.

## 2. First apply (two steps)

Already done? This prints the service URL:

```powershell
gcloud run services describe curve-engine --region europe-west2 --format "value(status.url)"
```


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

Step 2: build and push the image (Docker must be running), then apply everything. The `--platform` flag matters on ARM machines such as Apple Silicon: Cloud Run needs `linux/amd64`.

```powershell
gcloud auth configure-docker "$Region-docker.pkg.dev"
docker build --platform linux/amd64 -t $Image .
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

## 3. GitHub setup for the Deploy workflow

Already done? This lists `GCP_WIF_PROVIDER` and `GCP_DEPLOY_SA`:

```powershell
gh variable list
```

After `terraform apply`, give the workflow two repo variables. They are names, not secrets. Run the commands from inside the clone, or add `-R OWNER/NAME`. You need admin rights on the repository (a fine-grained token needs "Variables: read and write").

```powershell
gh variable set GCP_WIF_PROVIDER --body "$(terraform -chdir=infra output -raw workload_identity_provider)"
```

```powershell
gh variable set GCP_DEPLOY_SA --body "$(terraform -chdir=infra output -raw deploy_service_account)"
```

The login rule is in `infra/main.tf`. It needs this repository's numeric ids, the `deploy.yml` workflow, and a manual run on `main`. If you rename the workflow, change the rule and run `terraform apply`. For a fork, see [Using a different project or fork](#using-a-different-project-or-fork).

Registry cleanup is in `infra/main.tf` too: it keeps the 5 newest images and deletes older ones after 30 days.

## Using a different project or fork

The files and commands here use this project's names. For another project or a fork, change these first. Then run `terraform apply` (step 2), because the login rule and its IAM binding come from them.

- **State bucket:** bucket names are global, so pick your own. Change it in `infra/versions.tf` and in step 1.
- **Terraform variables** (`infra/variables.tf`, or `terraform.tfvars`): `project_id`, `region`, `github_repo` (`owner/name`), `github_repo_id` and `github_owner_id`. Get the ids with `gh api repos/OWNER/NAME --jq '.id, .owner.id'`.
- **Image paths:** change only the project part and the region, as in `REGION-docker.pkg.dev/PROJECT/curve-engine/curve-engine`. The registry repository and the Cloud Run service are both named `curve-engine` in `infra/main.tf` (`repository_id` and the service `name`), and the deploy account is allowed to update only that service. Keep those two names unless you change them in `infra/main.tf` too.
- **Deploy workflow:** change `CLOUDSDK_CORE_PROJECT`, `REGION` and the project part of `IMAGE` in `.github/workflows/deploy.yml`. Change `SERVICE` and the rest of `IMAGE` only if you renamed them in `infra/main.tf`.
