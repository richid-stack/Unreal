# Unreal

Experiment: building and running Unreal Engine without a local PC, using free GitHub Actions runners.

## Setup (one time)

1. Link your Epic Games account to GitHub and join the EpicGames org (done).
2. Create a classic personal access token with the `read:packages` scope: GitHub, Settings, Developer settings, Personal access tokens (classic).
3. Add it to this repo as an Actions secret named `GHCR_PAT`: Settings, Secrets and variables, Actions, New repository secret.

## Run the smoke test

Actions tab, "Unreal smoke test", Run workflow. It frees disk space, pulls Epic's Unreal container image, and tries to launch a tiny project with software rendering and capture a screenshot. Check the "Probe tags" step to see which image tags exist, then rerun with another tag if needed. Results (log and screenshot, if any) are uploaded as the `unreal-smoke-results` artifact.
