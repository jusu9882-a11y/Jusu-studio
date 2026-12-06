# 3D viewport

The initial viewport is hosted by Avalonia's `OpenGlControlBase` and uses Silk.NET.OpenGL for rendering. It currently renders a perspective floor grid and supports orbit (left-drag) and zoom (mouse wheel). The viewport owns no OpenGL calls outside Avalonia's context lifecycle callbacks.

Next rendering tasks: scene mesh buffers, selection, transform gizmos, lighting, and toolpath overlays.
