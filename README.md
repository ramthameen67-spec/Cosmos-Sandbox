# Cosmos Sandbox (Unity)

A 3D universe sandbox for Android and PC with real N-body gravity, editable worlds and cinematic rendering.

**Status: not yet opened in the Unity editor.** Everything is verified outside Unity (see Testing), so the first import
may still surface problems. If the Console shows red errors, send the first one.

## Setup
1. New Unity 6 project, "Universal 3D" (URP) template.
2. Copy `Assets/Cosmos` into the project's `Assets` folder (replace any older copy).
3. Menu **Cosmos > Setup Project**, then press Play.

### Optional: photo-real planets (the biggest visual upgrade)
Drop 2:1 equirectangular maps into `Assets/Cosmos/Runtime/Resources/PlanetTextures/`:
`earth_albedo`, `earth_clouds`, `earth_night`, `moon_albedo`, `mars_albedo`, `jupiter_albedo`, `saturn_albedo` (.jpg).
NASA imagery is generally public domain; check each file's terms and credit it.

## Controls
- Touch: drag to orbit, two fingers to zoom / twist / pan, tap to select, double tap to focus.
- Mouse: drag to orbit, Shift- or middle-drag to pan, wheel to zoom, double click to focus.
- Keys: Space pause, +/- speed, F focus, Tab or M overview, Home reset, Q/E next object, WASD fly, Del delete,
  O orbit lines, L names, F12 screenshot, **C** cinematic, **Ctrl+Z / Ctrl+Y** undo / redo, **Ctrl+S** save,
  **Ctrl+O** simulation library (Cmd on macOS), Esc closes.

## New in this update (v0.2)
**Save and load** (Phase 1)
- Simulation library with picture thumbnails: save, save as new, load, rename, duplicate, delete (with confirm).
- Saves every body property, positions, velocities, derived orbital elements, sim time, speed, physics settings, camera.
- Versioned format with checksum. Files are verified before replacing the old one, the previous version is kept as a
  backup, and a damaged save loads from that backup. Autosave every minute, when the app is backgrounded or closed,
  and when you leave a simulation; **Continue** on the main menu.
- Files live in `Application.persistentDataPath/saves`.

**Undo and redo** (Phase 2)
- Buttons next to the menu button. Creation, deletion, mass, radius, velocity, position (new "Move orbit" slider),
  orbit tools, collisions, surface/atmosphere edits, speed, accuracy and collision settings.
- Dragging a slider counts as one step. Undoing pauses so a collision doesn't immediately repeat.

**Cinematic look**
- Cinematic mode (movie-camera button or C): letterbox, planned shots lit from the side, slow dolly, fades, titles.
- New animated solar corona and prominences, richer star surfaces, finer black-hole disk rings.
- Blue / violet / magenta nebulae in the Milky Way, and a URP film grade (vignette, grain, warm contrast; Settings).

These effects are artistic. They do not change the physics.

## Still to do
Phases 3-11 are not built yet: advanced collisions (fragments, debris, craters, rings), galaxy creator, star
evolution, atmospheres/climate, advanced planet features, audio, the rest of the UI upgrade, customisable controls and
controller support, and performance work (pooling, LOD, instancing). Phase 12 testing in Unity and on devices is open.
The browser prototype (`cosmos-sandbox.html`) was not changed.

## Testing (outside Unity)
- All 11 assemblies (game, adapters, editor) compile as C# 9 against .NET Standard 2.1, with stand-in Unity APIs.
- 25/25 EditMode tests pass (also runnable in Unity's Test Runner): physics, save round-trip of every body field,
  damaged files, backups, undo/redo, collision rewind, cinematic planning, thumbnail cropping.
- 76/76 end-to-end checks against a functional stand-in Unity: menus, buttons, save library, autosave, undo,
  cinematic mode, portrait layout.
- All 10 shaders compile with an HLSL compiler (glslang).
- **Still needs Unity / a device:** real rendering and layout, URP post-processing, touch gestures, Input System,
  screenshot capture, performance, Android save paths.

Physics checks without Unity: `python3 tools/reference_physics_check.py`
