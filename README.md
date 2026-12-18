# Unreal

Experiment: building and running Unreal Engine without a local PC, using free GitHub Actions runners.

## Setup (one time)

1. Link your Epic Games account to GitHub and join the EpicGames org (done).
2. Create a classic personal access token with the `read:packages` scope: GitHub, Settings, Developer settings, Personal access tokens (classic).
3. Add it to this repo as an Actions secret named `GHCR_PAT`: Settings, Secrets and variables, Actions, New repository secret.

## Run the smoke test

Actions tab, "Unreal smoke test", Run workflow. It frees disk space, pulls Epic's Unreal container image, and tries to launch a tiny project with software rendering and capture a screenshot. Check the "Probe tags" step to see which image tags exist, then rerun with another tag if needed. Results (log and screenshot, if any) are uploaded as the `unreal-smoke-results` artifact.

## What works (tested 2026-12-18)

- Unreal 5.6 runs on a free GitHub runner with software Vulkan (Mesa lavapipe). The key flag is `-AllowCPUDevices`.
- Shader Model 5 renders: PBR materials, sun shadows, sky atmosphere, reflections.
- Shader Model 6 (needed for Nanite and Lumen) does not: lavapipe lacks `VK_EXT_shader_image_atomic_int64`.

## Workflows and scripts

- Actions, "Unreal explore": pick a script from `scripts/`. `mesa.sh` builds a newer Mesa (cached) and runs `scene.sh`, which builds `project/` from `scripts/scene.py`, renders it, and commits screenshots to the `results` branch (`shots/`).
- Shader cache and the Mesa build are cached between runs. The 70GB image pull (about 5 minutes) is the fixed cost per run.
