# Neon Coast: step 1 Unity prototype

A browser test of look, handling and performance, built before committing to map size, visual target or performance numbers (as the spec asks). Everything in the scene is original, procedural geometry.

Status: written without access to Unity, so it has not been compiled or run yet. Expect a few fixes on first open.

## Set up (about 10 minutes after Unity is installed)

1. Unity Hub: install Unity 6.7 LTS (6000.7.0f1) with the **Web Build Support** module.
2. Unity Hub > New project > **Universal 3D** template > name it `NeonCoast`.
3. Copy the `Assets/NeonCoast` folder from this package into the project's `Assets` folder.
4. If Unity asks to enable the new Input System backends, choose Yes (the Universal 3D template normally has it on already).
5. Menu bar: **Neon Coast > Build Prototype Scene**. It creates `Assets/NeonCoast/Scenes/Prototype.unity` and adds it to the build list.
6. Press Play.

## Controls

| Action | Keyboard | Controller |
| --- | --- | --- |
| Accelerate / brake / reverse | W / S or arrows | Right / left trigger |
| Steer | A / D or arrows | Left stick |
| Handbrake | Space | A / Cross |
| Chase or interior camera | C | Y / Triangle |
| Cycle day, sunset, night | T | Left shoulder |
| Rain on or off | R | Right shoulder |
| Driving assists on or off | G | X / Square |
| Quality Low, Medium, High | Q | Select / Share |
| Switch car (coupe, convertible GT, saloon) | 1, 2, 3 | |
| Reset car | Enter | Start |
| Hide HUD | F1 | |

## What is in the scene

- A 4 km loop: palm-lined oceanfront boulevard with beach, promenade and lifeguard towers; a neon district with signs and blade signs; downtown towers and a multi-storey car park.
- Pier with a spinning observation wheel (landmark).
- One car body (original 1980s wedge) with three handling presets and paint colours matching the reference lineup.
- Day, sunset and night blending; rain with wet, reflective roads; bloom on neon.
- Low / Medium / High presets: render scale, shadows, MSAA, post-processing, reflection probe refresh, street-lamp lights.
- HUD with fps, 1% low, worst frame, graphics API, and a "Report for test log" button for step 2.

## Test it in a browser (step 2)

1. File > Build Profiles > Web > Switch Platform.
2. Player Settings > Other Settings > Graphics APIs: test WebGL 2 first, then add WebGPU and compare.
3. Build And Run. Unity serves it locally and opens your browser.
4. For each browser and preset: drive the loop for a minute at sunset and at night in rain, then copy the report text.

## Files

- `Scripts/Editor/PrototypeSceneBuilder.cs`: generates scene, materials, textures, meshes, lighting and post-processing.
- `Scripts/Runtime/CarController.cs`: handling model (bicycle model on a Rigidbody; replaced in step 4).
- `Scripts/Runtime/CameraRig.cs`, `DriveInput.cs`, `WorldTime.cs`, `QualityPresets.cs`, `PerfHud.cs`, `Spin.cs`.
