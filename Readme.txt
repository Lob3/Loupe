LOUPE 1.4    /    FULL-SCREEN VIDEO ZOOM

Extract the ZIP, close any previous copy and double-click Loupe.exe.
Runs on 64-bit Windows 10 or 11. No installation or administrator access
is required.

QUICK START

1. Loupe opens in Full screen. Pick Uniform zoom for an even picture
   or Keep edges visible to see the entire frame while zooming.
2. Drag Zoom to the magnification you want. The range is 1× to 8× in
   0.25× steps. The arrow keys adjust the slider one step at a time.
3. Choose Fullscreen test or Open clip. Loupe starts with the switch off.
4. Press F8 to enable hold-to-zoom. Press and hold the right mouse
   button to zoom. Release it to return to 1×.
5. Press F8 again to disable zoom, even while holding the button.
   Esc closes the test or clip.

F8 only changes the master switch. It never latches the zoom on.
The switch at the top right does the same thing. Click the shortcut
at the bottom left to rebind it. The smaller 1× and zoom buttons in
the chart change the preview only.

FULL SCREEN

Uniform zoom enlarges the picture around the display centre. It fills
the display without a separate lens or a gap around the enlarged area.
The outer edges move off screen. At 2.5× you see the middle 40% of the
original width and height. Lower Zoom to see more of the picture.

Keep edges visible applies the selected zoom in the middle and compresses
the rest of the frame towards the sides, top and bottom. This keeps the
edges visible. Shapes near the edges can stretch or bend, especially
at high zoom. Try Fullscreen test to compare the two modes. Look for the
four green marks near the edges of the chart.

The chart and its marks appear only in the preview and test. Full screen
uses the entire selected display and needs no size or position adjustment.

USE A BORDERLESS FULLSCREEN WINDOW

Choose the monitor and play your recording in borderless fullscreen.
Enable & minimise turns on the master switch and hides the controls.
The desktop overlay follows the physical right button while Loupe
is in the background. The underlying app still receives its normal
right-click input. F8 switches the feature off or on while the
shortcut is registered. Close Loupe to release the shortcut.

When Windows prevents global shortcuts, the app shows a warning.
F8 will still work inside Loupe, including Open clip and Fullscreen
test. In that case, return to Loupe to switch the feature off.
A restricted desktop may also block background mouse input.

OPTIONAL LENSES

Large magnifies a circle 524 pixels across at 1920 × 1080. It shows
only enlarged pixels from the source, with no added outline, housing
or centre mark. Anything outside this circle stays at 1×. Marks in
the source picture enlarge with the picture.

Diameter sets the size of the large circle from 400 to 800 pixels at
1080p. Zoom sets the magnification within it. Start at 4× with both
offsets at zero. At 1× the overlay is hidden.

Round starts with a smaller 280-pixel circle. Box starts at (840, 432)
and measures 240 × 200. Each fit is saved separately.
All four modes share one zoom setting. Reset restores the selected
fit. All dimensions scale with display height.

With Large, Round or Box selected, choose Fit to sight with a paused
frame behind Loupe or press F in the built-in player. Drag inside the
outline to move it. Drag the rim or handles to resize it. Arrows nudge
the outline. Shift + arrows resize it. Enter saves the fit. Esc cancels.

The lens stays in a fixed position. It does not track a moving sight.
For the two smaller fits, leave a little space inside the border.
Zoom is anchored at the display centre.
The live desktop renderer rounds to source pixels. At higher zoom,
the live circular edge can look slightly stepped. The clip player
uses a smooth mask.

FILM A COMPARISON

Open clip or drag an H.264 MP4 into Loupe. Space pauses and resumes.
The left and right arrows seek five seconds.
With zoom enabled, hold and release the right button on a paused
frame to compare the exact same instant. Esc returns to the controls.

Loupe does not record video. Use a recorder such as OBS Display Capture
on your selected monitor. Check a short recording first. Keep private
windows and alerts off that display. Protected content, exclusive
fullscreen and some graphics surfaces may hide a desktop overlay.
Use Open clip if the external player cannot be magnified.

Use recorded Siege footage for comparisons. Ubisoft prohibits programs
that give an unfair advantage. Loupe has no Ubisoft approval. It does
not read game memory, generate input or control recoil.

BUILD AND TEST

The included source uses .NET Framework 4.8, Windows Presentation
Foundation and the Windows Desktop Window Manager. Run .\Build.ps1
from PowerShell to compile. Run .\Build.ps1 -Test on an interactive
desktop to display temporary test patterns. The optional MP4 test
uses FFmpeg. The tests simulate right-button states and report if
Windows denies global key registration. Settings are saved in
%LOCALAPPDATA%\Loupe\settings.ini. Upgrading opens Full screen with
Uniform zoom and preserves your zoom level, lens fits, display and
shortcut. Loupe remembers subsequent mode changes.

https://obsproject.com/kb/display-capture-sources
https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/r8JQttOHXnT902HHbw7x3/player-protection-core-rules
