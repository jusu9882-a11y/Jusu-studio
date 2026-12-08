# Changelog

All notable changes to JUSU Studio are recorded here.

## 0.1.0-preview.1 — Release candidate preparation

This is an early preview intended for evaluation and feedback, not a certified engineering release.

### Added
- Cross-platform Avalonia desktop shell with Build, Scene and Print workspaces.
- Scene hierarchy, grouping, transforms, undo/redo, and versioned native `.jusu` projects.
- Mesh editing, triangle-mesh Boolean operations, geometry validation, and engineering measurements.
- Basic material controls and real-time viewport shading.
- FDM slicing with solid top/bottom skin, sparse infill, preview, estimates, and G-code export.
- Initial acknowledged raw-G-code TCP printer transport with command allowlisting and configurable motion/heater bounds.
- OBJ, STL, ASCII PLY, GLB subset, and 3MF Core triangle-mesh import/export.
- Atomic local project saves and previous-version backup recovery.

### Known limitations
- No STEP/IGES or parametric B-rep CAD kernel.
- Face, edge and vertex editing selections are index-based rather than direct viewport picking.
- The beam calculation is a simplified 1D analytical model, not 3D FEA or a design approval.
- Rendering is a basic diffuse/specular viewport shader, not a complete PBR renderer.
- Slicer support structures, multiple perimeter generation, adaptive layers and advanced travel/retraction planning are not complete.
- Printer support is raw-G-code TCP only; USB/serial discovery, firmware-specific controls and physical printer validation are not complete.
- Cross-platform packages require testing on real target machines and graphics drivers.
- No safety-critical engineering certification is claimed.
