# Loupe tests

Run `./Build.ps1 -Test` from the [repository root](../README.md) on an interactive Windows desktop. Keep the temporary test patterns unobstructed while the checks run.

- `OverlayCheck.cs` checks both full-screen modes at all 29 scale settings, including odd dimensions and monitors with negative coordinates. On the primary display it samples the test pattern at the centre, edges and corners and checks that clicks pass through.
- `AppCheck.cs` checks setting migration, shortcuts, hold and release, preview controls and lens fitting. With FFmpeg available it also tests video playback and paused frames. The detailed playback pixel checks use a 1920 × 1080 display.
- The transition checks cover intermediate sizes, reversing direction, the instant setting and cancelling with the master switch. The desktop test measures the enlarged centre and all four edges as the scale changes.

The test programs write their temporary settings, screenshots and video fixture to `build/`. They do not need a game or a personal video.
