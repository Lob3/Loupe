# Loupe

Hold the right mouse button to zoom in on a video. Release it to return to the original view. Loupe runs on 64-bit Windows 10 and 11.

**[Download Loupe 1.4 for Windows (ZIP)](https://github.com/Lob3/Loupe/releases/download/v1.4.0/Loupe-1.4-Windows-x64.zip)** · [Release notes and checksum](https://github.com/Lob3/Loupe/releases/tag/v1.4.0)

Extract the ZIP and open **Loupe.exe**. There’s no installer. The executable is unsigned. The release ZIP includes the app, source code and tests.

![Loupe showing the full-screen preview at 2.5× with Keep edges visible selected](Loupe-preview.png)

## Try it

1. Choose **Full screen**, set the zoom level and click **Fullscreen test**. You can also open a clip or drag an MP4 onto Loupe.
2. Press **F8** to enable zoom. Hold the **right mouse button** to zoom and release it to return to 1×.
3. Press **F8** again to disable zoom or **Esc** to return to the controls.

In the player, **Space** pauses or resumes playback. The **left and right arrows** move five seconds at a time.

## Choose what stays in view

| Mode | What you see |
| --- | --- |
| **Uniform zoom** | The centre fills the display. At 2.5× you see the middle 40% of the original width and height. |
| **Keep edges visible** | The centre stays enlarged while the edges compress to fit the entire frame. Shapes near the edges can look distorted. |
| **Large, Round or Box** | Only the selected area is magnified. Use **Fit to sight** to adjust its size and position. |

For a recording in another player, choose its display, put the player in borderless fullscreen and click **Enable & minimise**. The other player still receives right-clicks. Protected video or exclusive fullscreen can prevent the overlay from appearing. If that happens, open the clip in Loupe.

Loupe was tested with desktop patterns and MP4 playback. Use recorded footage for game comparisons. Live gameplay compatibility hasn’t been verified.

## Build and test

Run these commands in PowerShell from the repository folder on Windows with .NET Framework 4.8.

```powershell
.\Build.ps1
.\Build.ps1 -Test
```

The first command builds `Loupe.exe`. The second runs the checks on an interactive desktop and briefly displays full-screen test patterns. If `ffmpeg.exe` is available on the PATH, the tests also generate and play a short MP4. Tests use separate settings and simulate right-button states.

See the [full guide](Readme.txt) for shortcut binding, lens fitting and recording tips.
