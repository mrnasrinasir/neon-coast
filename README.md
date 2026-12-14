# Neon Coast

Single-player, open-world driving game for desktop web browsers, set in an original 1980s-inspired coastal city. Built with Unity 6 (6000.7 LTS, Universal Render Pipeline) and exported to the web (target browser: Chrome).

- Spec: Notion page "Neon Coast" (owner's workspace)
- Build plan: Claude Doc "Neon Coast: requirements summary and build plan"

## Open the project

1. Install Unity 6.7 LTS (6000.7.0f1) with Web Build Support through Unity Hub.
2. Clone this repository (GitHub Desktop is the easiest way) and install Git LFS.
3. Unity Hub > Add > Add project from disk > select the cloned folder.
4. Menu: **Neon Coast > Build Prototype Scene**, then press Play.

## Web builds

Menu: **Neon Coast > Web Build > WebGL 2 - Build and Run** (or WebGPU). Output goes to `Builds/` (not committed).

## Layout

- `Assets/NeonCoast/Scripts/Runtime`: car handling, cameras, input, time of day and weather, quality presets, HUD.
- `Assets/NeonCoast/Scripts/Editor`: prototype scene generator and web build tools.
- `Assets/NeonCoast/Generated`: created by the scene generator; safe to delete and rebuild.

## Status

| Step | State |
| --- | --- |
| 1. Browser prototype | Done; mechanics confirmed in Editor (14 Dec 2026) |
| 2. Measure targets | Done for Chrome on RTX 3070 Ti desktop: 60 fps at 1080p on High, night, rain (vsync-limited). Laptops and WebGPU untested. |
| 3. Project foundation | In progress |
