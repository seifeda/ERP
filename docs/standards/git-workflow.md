# Git Workflow & Branching Strategy

We use **trunk-based development with short-lived branches** (GitHub Flow + release tags), which fits the
CI/CD runbook: every merge to `main` builds an image tagged with the Git SHA and promotes it via ArgoCD.

## Branches
| Branch | Purpose | Rules |
|---|---|---|
| `main` | Always releasable. Deployed to Staging automatically. | Protected: PR required, 1 approval, CI green, linear history (squash merge), no force push. |
| `develop` | Integration branch for the current phase while modules are being built in parallel. | Protected: PR + CI green. Merged into `main` at the end of each phase increment. |
| `feature/<module>-<short-desc>` | New work, e.g. `feature/finance-journal-posting` | Branch from `develop`, live < 3 days. |
| `fix/<module>-<short-desc>` | Non-urgent bug fixes | From `develop`. |
| `hotfix/<short-desc>` | Production fixes | From `main`, merged back into `main` **and** `develop`. |
| `release/<x.y>` | Optional stabilisation before a Production promotion | Only fixes allowed. |

Production releases are Git tags `vMAJOR.MINOR.PATCH` on `main` (SemVer). Each phase completes a minor version (`v0.1.0` = Phase 0, `v0.2.0` = Phase 1 …).

## Commits — Conventional Commits
```
<type>(<scope>): <subject>

feat(finance): post journal entries with balance validation
fix(buildingblocks): skip locked rows in outbox relay
docs(adr): add ADR-0007 audit capture
```
Types: `feat`, `fix`, `refactor`, `perf`, `test`, `docs`, `build`, `ci`, `chore`. Scope = module name or `host`, `ui`, `shared`, `buildingblocks`, `infra`.

## Pull requests
- Small (< 400 changed lines when possible), one concern, linked issue.
- Template checklist: tests, migration safety, permissions, docs, screenshots for UI.
- CODEOWNERS assigns module owners.

## Setting up the remote
```powershell
# once the repository exists on GitHub
git remote add origin https://github.com/<org>/erp.git
git push -u origin main
git push -u origin develop
```
Then in GitHub → Settings → Branches add protection rules for `main` and `develop` as listed above,
enable "Require status checks: build-test", and enable Dependabot security updates.
