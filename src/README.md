# Loupe source

Build from the [repository root](../README.md) with `./Build.ps1` in PowerShell. The build embeds `Main.xaml` and compiles the C# files in this folder.

- `App.cs` connects the controls, selected display and test window. `Hold.cs` handles the master switch and right-button state.
- `ScaleTransition.cs` eases between 1× and the selected scale for the desktop, player and preview. Releasing early reverses the motion from its current position.
- `FullFrame.cs` maps the picture to the display. Uniform scale uses one centred crop. Keep edges visible uses adjoining rectangles with shared pixel boundaries.
- `Overlay.cs` uses Windows Desktop Window Manager thumbnails. `Clip.cs` draws the same layout with the built-in video player. `Chart.cs` renders the preview and test pattern.
- `Settings.cs` saves the shortcut, scale, mode and lens sizes. `Fit.cs` edits a copy of the selected lens until the user confirms the changes.
