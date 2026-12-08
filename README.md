# JUSU Studio

**Create. Design. Build. Print.**

JUSU Studio is a beginner-friendly, cross-platform desktop application that brings 3D modelling, scene editing, slicing, and 3D printer control into one workspace.

Powered by **JUSU TECH TEAM**.

## Project status

Active development on a modular .NET 8+ and Avalonia architecture. Implemented features are listed separately from planned work and are accepted only after automated build and test verification.

### Implemented foundation

- Avalonia desktop shell and interactive OpenGL viewport.
- Scene objects with stable IDs, parent-child hierarchy, parent-relative transforms, and world-transform resolution.
- Expandable/collapsible hierarchy tree, parent/unparent controls, inherited visibility and locking.
- Undo/redo snapshots that preserve scene IDs, parent links, groups, and work planes.
- Native `.jusu` project format v6, with backward reading support for v1–v5.
- Parent-aware bounding dimensions, point-to-point distance, triangle surface area, and validated closed-solid volume measurements with linear, squared, and cubed unit conversion; slicing and OBJ/STL/PLY/GLB/3MF mesh interchange (Wavefront OBJ, binary/ASCII STL, ASCII Stanford PLY, glTF 2.0 binary GLB, and 3MF Core triangle meshes with build-item transforms).
- Analytical Euler-Bernoulli cantilever beam preflight for a rectangular fixed-free beam with tip load, reporting bending stress, tip deflection, support reaction, and factor of safety; this is a 1D idealisation, not 3D FEA or design certification.
- Construction work planes, coordinate spaces, grid snapping, structured mesh preflight (finite/degenerate triangles, duplicate faces, boundary/non-manifold edges, and local winding consistency), repair, and G-code validation.
- Triangle-face extrusion for consistently oriented coplanar face selections, including side-wall generation.
- Triangle-face inset with inner caps and border geometry.
- Manifold edge bevel/chamfer with generated transition strips.
- Vertex-level move and scale operations using unique exact coordinate positions; duplicated triangle corners at the same position are edited together.
- Uniform Laplacian mesh smoothing with configurable iteration count and strength, optional boundary pinning, non-manifold input rejection, and collapsed-triangle protection; edits are undoable and respect inherited object locking.
- Per-object editable surface materials with normalized RGB base color, metallic and roughness controls; OpenGL viewport shading uses per-face normals and a simple real-time diffuse/specular lighting model, with selection highlighting.
- Native `.jusu` project format v6 persists object materials and remains backward-compatible with project versions v1–v5.
- FDM slicer supports configurable solid bottom/top skin layers (0–20 each), alternating solid-fill direction, line/grid sparse infill, layer preview with separate solid-skin highlighting, filament/time estimates, and G-code export. Solid skins are generated even when sparse infill is disabled.
- Printer integration foundation includes a line-oriented acknowledged TCP transport, connection/job state tracking, per-command progress reporting, G-code syntax validation, an explicit safe-command allowlist, and configurable axis/nozzle/bed temperature bounds before any job command is sent. TCP support requires a printer configured for raw G-code TCP; USB/serial discovery and firmware-specific pause/resume are not implemented.
- CAD mesh editing controls in the object inspector; operations are undoable and respect inherited object locking.
- Precision engineering tools in the inspector: set explicit positive local dimensions, align the active object to a second selected root-level reference by minimum/center/maximum bounds anchors on X/Y/Z, and snap the selected object's position to a configurable grid. These edits are undoable and respect inherited object locking.

- BSP-based Boolean Union, Subtract, and Intersect for two selected closed triangle solids. Operations use world-space transforms, replace the first selected object, consume the second, and are undoable.

### Current limitations

- Scene transforms use position, Euler rotation, and positive scale (TRS). Reparenting or world-space edits that would require an unrepresentable shear are rejected rather than silently changing geometry.
- This is not yet a certified engineering analysis tool. Structural simulation, advanced CAD kernels, STEP/IGES exchange, advanced surfacing, and printer-device management remain planned work.
- PLY import/export currently supports ASCII Stanford PLY 1.0 with polygon triangulation; binary PLY, vertex colors, normals, texture coordinates, and arbitrary per-face attributes are not preserved. OBJ import/export preserves triangle geometry and object/group names but not materials or UVs. STL is geometry-only. GLB support is limited to the implemented triangle-mesh subset of glTF 2.0; unsupported extensions, sparse accessors, and external buffers are rejected. 3MF support currently reads/writes the Core 1.0 triangle-mesh subset, including build-item transforms and object names; components, materials, textures, production extensions, and other extension namespaces are rejected or not preserved.
- Boolean operations require finite, non-degenerate, consistently wound closed manifold meshes with exactly shared edge coordinates; open/non-manifold meshes and empty intersections are rejected. Objects with child objects cannot currently participate. This is a triangle-mesh CSG foundation, not a certified B-rep CAD kernel.
- Precision alignment and position snapping currently require root-level objects; parent-space alignment is rejected until fully supported. Explicit dimensions are applied through object scale and require non-zero extents on all three mesh axes. Alignment uses world axis-aligned bounding boxes, so rotated geometry aligns by its world bounds rather than oriented faces.
- Current CAD face/edge selection is index-based (zero-based triangle/edge indices), not yet direct viewport picking. Inset operates on selected triangles rather than merged polygon regions; extrusion currently requires coplanar, consistently oriented selections; bevel currently accepts only manifold edges with exactly two incident faces and shared exact vertex coordinates.
- Build success does not replace real-world testing across supported operating systems, graphics hardware, printers, and engineering models.

## Planned modules

- `JUSU.Studio.Core` — scene graph, transforms, geometry, mesh operations, and model I/O.
- `JUSU.Studio.Slicer` — slicing, perimeters, infill, supports, G-code, and printer communication.
- `JUSU.Studio.Rendering` — interactive 3D viewport, camera, selection, and toolpath rendering.
- `JUSU.Studio.App` — Avalonia desktop application and beginner-friendly workflows.

## Build

Requires the .NET 8 SDK or newer.

```bash
dotnet restore JUSU.Studio.sln
dotnet build JUSU.Studio.sln --configuration Release
```


## Release packaging

JUSU Studio uses the .NET 8 runtime and Avalonia desktop UI. The release workflow validates the Release build and automated tests, then creates self-contained preview packages for:

| Runtime | Package |
|---|---|
| Windows x64 | Setup.exe installer + portable ZIP |
| Linux x64 | TAR.GZ |
| macOS Apple silicon (arm64) | TAR.GZ |
| macOS Intel (x64) | TAR.GZ |

Packages include the application, this README, and the changelog. The .NET runtime is bundled, so a separate .NET installation is not required to launch a package. Graphics drivers and platform-native dependencies are still required.

To create preview packages manually, open the repository's **Actions → Package JUSU Studio** workflow and choose **Run workflow**. To build versioned packages from a tag, push a tag named `vX.Y.Z`. The workflow uploads checksum files alongside each archive as GitHub Actions artifacts; it does not publish a GitHub Release automatically.

On Windows, run the downloaded `JUSU-Studio-Setup-...-win-x64.exe` installer and follow the wizard; it creates a Start Menu shortcut, offers an optional desktop shortcut, and registers an uninstaller. You can also use the portable ZIP by extracting it and launching `JUSU.Studio.App.exe`. On Linux/macOS, launch the `JUSU.Studio.App` executable. On Linux/macOS, the executable may need permission to run (`chmod +x JUSU.Studio.App`). On macOS, Gatekeeper may warn because preview builds are not signed or notarized.

### Platform validation status

These are configured package targets, not a claim that each operating system has been physically tested. Windows, Linux and both macOS architectures must be smoke-tested on real hardware before a stable release. Printer transport has not been validated against a physical printer.

### Versioning

The project currently identifies itself as `0.1.0-preview.1`. Release tags provide the package version for tagged builds. The preview is not a stable or certified engineering release.


## Design principles

- No coding or 3D engineering knowledge required from end users.
- Technical operations are exposed through clear visual tools and plain-English controls.
- Non-destructive workflows and undo/redo wherever practical.
- Real implementations, with limitations documented honestly.
- Cross-platform desktop support, subject to hardware and driver capabilities.

## License

License to be determined by the project owner.


### Professional workspace navigation

The desktop shell provides focused Build, Scene and Print workspaces. Each workspace filters the shared horizontal, scrollable action bar to the relevant project/file, modelling/scene, or slicing/export commands. The active workspace is highlighted in navigation and has a contextual description. This is a workspace-level command filter; the scene hierarchy and inspector remain available alongside the viewport.


### Project reliability and recovery

Local `.jusu` saves are written to a temporary file in the destination directory, flushed to disk, and then atomically replace the destination. Before replacing an existing project, the previous file is retained as `.jusu.bak`. If opening a local project fails validation or parsing, the application attempts to open that backup and reports when recovery succeeds. A failed or cancelled write leaves the original project untouched. Non-local storage-provider locations retain the provider's normal write behavior and do not receive this local-file backup guarantee.


### Performance and quality (Round 17)

The viewport now builds scene geometry into an exactly sized interleaved GPU buffer rather than growing a `List<float>` and copying it to an array on every scene rebuild. Buffer construction is centralized in `SceneMeshBufferBuilder`, which resolves parent-composed transforms, filters effectively hidden objects, preserves per-object material parameters and selection highlighting, and validates scene hierarchy before producing upload data. GPU uploads use dynamic buffer usage because edits frequently rebuild the scene geometry.

Automated regression tests verify exact buffer sizing, transformed positions, normals, material channels, hidden-object filtering, selection highlighting, parent transforms, invalid hierarchy rejection, and a larger multi-object scene. This is a targeted CPU-side allocation and correctness improvement, not a claim of a measured frames-per-second gain on physical GPUs. Hardware-specific profiling and further work such as frustum culling, incremental per-object GPU buffers, instancing, and background mesh preparation remain future optimizations.


## Android preview

The Android application lives in `src/JUSU.Studio.Android` and reuses the shared Core and Slicer libraries. It is a separate touch-first Avalonia application so the Windows desktop shell and its OpenGL viewport remain unchanged.

The first Android preview includes a primitive mesh workspace, selectable scene objects, basic position controls, and a mesh wireframe preview. It is an early mobile foundation: desktop feature parity, full touch manipulation, project file workflows, mobile slicing controls, printer transport, and physical-device validation are not yet complete.

- Android package ID: `dev.jusu.studio`
- Minimum Android API: 23 (Android 6.0)
- Build target: Android API 34
- CI artifact: `JUSU-Studio-Android-preview` (installable debug-signed APK)
- Build locally after installing the .NET Android workload and Android SDK:

```bash
dotnet workload install android
dotnet publish src/JUSU.Studio.Android/JUSU.Studio.Android.csproj --configuration Debug --framework net8.0-android34.0 -p:AndroidPackageFormat=apk
```

