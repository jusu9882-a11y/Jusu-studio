# JUSU Studio

**Create. Design. Build. Print.**

JUSU Studio is a beginner-friendly, cross-platform desktop application that brings 3D modelling, scene editing, slicing, and 3D printer control into one workspace.

Powered by **JUSU TECH TEAM**.

## Project status

Early development. The repository is being established around a modular .NET 8+ and Avalonia architecture. Features will be marked complete only when implemented and tested.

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

## Design principles

- No coding or 3D engineering knowledge required from end users.
- Technical operations are exposed through clear visual tools and plain-English controls.
- Non-destructive workflows and undo/redo wherever practical.
- Real implementations, with limitations documented honestly.
- Cross-platform desktop support, subject to hardware and driver capabilities.

## License

License to be determined by the project owner.
