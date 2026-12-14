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

## Controls

Keyboard: W/S drive and brake (hold S when stopped to reverse), A/D steer, Space handbrake, C camera, drag the mouse to look around, T time of day, R rain, G assists, Q quality, 1-3 or Tab car, Enter reset, F1 hide HUD.
Controller: triggers, left stick, A handbrake, Y camera, right stick look around, LB time, RB rain, X assists, D-pad right car, Start reset.
Touch: drag a finger on empty screen to look around. The view eases back behind the car after a moment.
Touch (phones and tablets): on-screen steer, gas, brake and handbrake buttons appear after the first touch, with the toggles along the top.

## Automatic web build

Every push to `main` builds the WebGL 2 version with [GameCI](https://game.ci) and publishes it to GitHub Pages: https://mrnasrinasir.github.io/neon-coast/

One-time setup (repo Settings > Secrets and variables > Actions > New repository secret):

| Secret | Value |
| --- | --- |
| `UNITY_LICENSE` | Full text of `C:\ProgramData\Unity\Unity_lic.ulf` (Windows; created when Unity Hub activates your Personal licence) |
| `UNITY_EMAIL` | Your Unity account email |
| `UNITY_PASSWORD` | Your Unity account password |

Until the secrets exist, the workflow skips the build. GitHub Pages must use **GitHub Actions** as its source (Settings > Pages).

## 3D models

Import models as glTF (`.glb`) through the [glTFast](https://github.com/Unity-Technologies/com.unity.cloud.gltfast) package (Package Manager > + > Add package by name > `com.unity.cloud.gltfast`). Large binaries are stored with Git LFS (see `.gitattributes`).

## Layout

- `Assets/NeonCoast/Scripts/Runtime`: car handling, cameras, input, time of day and weather, quality presets, HUD.
- `Assets/NeonCoast/Scripts/Editor`: prototype scene generator and web build tools.
- `Assets/NeonCoast/Generated`: created by the scene generator; safe to delete and rebuild.

## Status

| Step | State |
| --- | --- |
| 1. Browser prototype | Done; mechanics confirmed in Editor (14 Dec 2026) |
| 2. Measure targets | Done for Chrome on RTX 3070 Ti desktop: 60 fps at 1080p on High, night, rain (vsync-limited). Laptops and WebGPU untested. |
| 4. Driving model | Done (feel tuning ongoing): physics vehicle (suspension, tyres, engine, gearbox), three car presets, assists, touch controls |
| 5. World blockout | Done: street grid for Oceanfront, Neon district and Downtown, pavements, street lights, chunk streaming |
| 6. Art pass | In progress: car bodies, art deco kit, neon, wet roads, camera look-around, CC0 photo sky and textures (ambientCG, Poly Haven) |
| 8. Traffic and pedestrians | In progress: loop-road traffic (two lanes each way) and pavement pedestrians, density per quality preset |
| 3. Project foundation | Done 14 Dec 2026: repo, Git LFS, web build tools, automatic WebGL build to GitHub Pages (16.2 MB build). glTFast to be added via Package Manager. |
