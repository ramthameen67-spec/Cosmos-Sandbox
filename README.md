# Cosmos Sandbox (Unity)

A 3D space simulator for Android and PC. It includes Newtonian N-body gravity, editable celestial bodies, orbital tools, save/undo systems, procedural spherical surfaces, atmospheres, rings, star coronae and a black-hole lensing effect.

**Build status:** source-level checks are available, but this project has not yet been opened, compiled or visually tested in the Unity Editor in this environment. Import it into the specified Unity version and check the Console before treating it as release-ready.

## Setup
1. Open with Unity 6.3.30f1 or a compatible Unity 6 URP project.
2. Copy `Assets/Cosmos` into the project's `Assets` folder.
3. Run **Cosmos > Setup Project**, then press Play.

## Controls
- Touch: drag to orbit, two fingers to zoom / twist / pan, tap to select, double tap to focus.
- Mouse: drag to orbit, Shift- or middle-drag to pan, wheel to zoom, double click to focus.
- Keys: Space pause, +/- speed, F focus, Tab or M overview, Home reset, Q/E next object, WASD fly, Del delete,
  O orbit lines, L names, F12 screenshot, C cinematic, Ctrl+Z / Ctrl+Y undo / redo, Ctrl+S save,
  Ctrl+O simulation library (Cmd on macOS), Esc closes.

## Current build: Expanded Solar System · v0.3

- **47-body Solar System preset:** Sun, eight planets, major moons, dwarf planets, Pluto-Charon, and a deterministic asteroid-belt sample.
- **70-entry object library:** planets, named moons, dwarf planets, asteroids and comets.
- **Live 3D rendering:** procedural spherical surfaces, multi-star illumination, eclipses, atmosphere scattering, cloud movement, ring shading and animated star coronae. Supplied transparent sphere artwork is used in the object library and inspector previews, not pasted over the live 3D bodies. Those PNGs are pre-lit camera renders, not equirectangular maps, so using them as live surface textures would produce incorrect lighting and projection.
- **Optional real texture maps:** the renderer supports equirectangular `<body>_albedo`, `<body>_clouds`, and `<body>_night` resources in `Assets/Cosmos/Runtime/Resources/PlanetTextures/`. The runtime now applies these overrides when present. No such map set is bundled in this archive. Solar System Scope offers planetary maps under CC BY 4.0: https://www.solarsystemscope.com/textures/ . Include attribution if you add those assets.
- **Inspector:** Overview, Motion, Composition and Orbit tabs.
- **Project systems:** simulation library, versioned saves, undo/redo, cinematic mode, touch/mouse controls and URP post-processing.

## Known limitations

This is not a 1:1 Universe Sandbox clone. Advanced collision fragmentation and debris, crater formation, full material/climate simulation, complete stellar evolution, galaxy creation, spacecraft systems, audio, extensive controller support and broad performance optimisation are not complete. Some composition figures are illustrative estimates, not a thermodynamic material solver. Black-hole lensing and accretion-disk visuals are visual approximations layered over the Newtonian simulation.

## Testing

- `python3 tools/reference_physics_check.py --quick`: 29 checks passed, 0 failed.
- All 52 C# source files passed a structural delimiter scan; shader resource references and all 19 supplied PNGs were checked.
- Follow-up code review fixed a GPU texture leak when changing a body's surface, capped texture resolution for moons/dwarf planets/small bodies to reduce memory use, and made asteroid/comet mesh selection safe for negative seeds.
- Supplied planet artwork files were copied byte-identically and the ZIP archive passed integrity validation.
- **Not verified here:** Unity C# compilation, shader compilation in Unity, Play Mode rendering, Android device behaviour or performance. A Unity Editor build and visual QA pass are still required.
