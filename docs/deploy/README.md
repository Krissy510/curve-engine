# Deploy to Cloud Run

One container on Google Cloud Run. The ASP.NET Core app serves the built page and the API from the same origin. All quotes are synthetic.

Terraform in [`infra/`](../../infra) builds everything around the image: the enabled APIs, the Artifact Registry repo, the Cloud Run service, public access, a budget alert, and a deploy service account for GitHub (Workload Identity Federation, no key files).

You run Terraform by hand. CI never applies it.

This page is for every deploy after the project is set up. A new Google Cloud project, a fork or a new repo needs the [one-time setup](setup.md) first. A new laptop does not.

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

1. Stops unless it runs on `main` and the two repo variables are set (see [setup step 3](setup.md#3-github-setup-for-the-deploy-workflow)).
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

Use this if the workflow is not available. It needs Docker running and `gcloud` signed in. Cloud Run needs `linux/amd64` images, so keep the `--platform` flag. It matters on ARM machines such as Apple Silicon, where a plain build pushes fine but fails at deploy.

```powershell
$Region = "europe-west2"
$Repo = terraform -chdir=infra output -raw image_repo
$Image = "$Repo/curve-engine:" + (git rev-parse --short HEAD)
```

```powershell
gcloud auth configure-docker "$Region-docker.pkg.dev"
docker build --platform linux/amd64 -t $Image .
docker push $Image
gcloud run deploy curve-engine --region $Region --image $Image
```

Terraform ignores the image (`ignore_changes`), so an apply never rolls a deploy back.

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

The registry (and its images), the service accounts and the budget stay. To recreate the service, pick an image that still exists, then apply. Terraform uses the `image` variable when it creates the service, and the registry cleanup deletes old images (the `:first` image from the first apply is usually gone by now).

```powershell
gcloud artifacts docker images list europe-west2-docker.pkg.dev/curve-engine/curve-engine --include-tags
```

```powershell
terraform -chdir=infra apply -var "image=europe-west2-docker.pkg.dev/curve-engine/curve-engine/curve-engine:TAG"
```

If you set `image` in `infra/terraform.tfvars`, update it there instead.

Do not destroy the whole module: Google keeps a deleted Workload Identity pool for 30 days, so recreating it with the same name fails.

## What is checked and what is not

The container runs locally and its tests pass. CI builds the image and runs the C# and web tests. It does not run Terraform, so these are checked only by you:

| Item | Still for you |
|---|---|
| Terraform | `plan` and `apply` succeed in your project. |
| Startup probe | The new revision becomes ready. If it never does, look at the revision logs. |
| Budget alert | The budget exists: Billing, Budgets and alerts. You need billing permissions. |
| Limits | `gcloud run services describe curve-engine --region europe-west2` shows 2 max instances, 20 concurrency and a 10 s timeout. After any rollback or traffic split, look again: the cap is per revision. |

## Notes

- **Nothing is saved.** The container disk is wiped when an instance stops. The book is seeded at start and no request changes it.
- **Budget:** `budget_amount` (default 5, in the billing account's own currency) with alerts at 50%, 90% and 100%. It warns by email and does not stop spending.
- **Out of scope:** dev and prod environments, child modules, a custom domain, deploying the image from Terraform, `apply` from CI, the rate limiter and `X-Forwarded-For` (triggers in [decisions](../decisions/)).
