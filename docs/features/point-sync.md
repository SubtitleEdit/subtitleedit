# Point Sync

If subtitles drift further out of sync as the video plays, match two lines far apart. For a constant delay, use [Adjust all times](adjust-all-times.md). For drift that changes partway through, set additional points with [Point sync](#how-to-use).

- **Menu:** Synchronization → Point sync...

<!-- Screenshot: Point sync window -->
![Point Sync](../screenshots/point-sync.png)

## How to Use

1. Select a line and click **Set sync point**.
2. Find the start of the dialogue in the video or type the correct time. Click **Set sync point** to return to the list.
3. Repeat for other lines where the timing needs correction.
4. Click **OK** to apply the points.

## Sync Points List

- The list is kept in subtitle order, however the points were added
- A line has at most one sync point: setting a sync point for a line that already has one **re-points** it instead of adding a second
- **Delete** in the list's right-click menu, or the Delete/Backspace key with the list focused, removes the selected point; **OK** is only enabled while at least one point is left

## Set Sync Point Window

**Set sync point** opens a window with the video, the subtitle drawn on it like on the main window's video, and a waveform below when the main window has one - drag the handle between them to resize the waveform (the height is remembered).

- **Sync point time code** box: follows the video position while it plays or seeks, and can be edited directly - while the box has the focus the video leaves it alone. With no video loaded the box is the sync point, seeded with the line's own start time
- **One second back** / **One second forward**, **Play 2 secs & back**, **Go to sub pos** and **Find text** work as in Visual sync; without a video the nudge buttons move the time code box instead
- The video uses the audio track selected in the main window; **Open video file...** loads a video when none is open (a video found next to the subtitle file is used automatically)
- Click **Set sync point** to take the time code back to the list

## Two-point sync

Use this shortcut when you know two correct start times. You can work without a video.

1. Press **Ctrl+Shift+2** (**⌘+Shift+2** on macOS).
2. Choose two lines in playback order. The first and last lines are selected initially.
3. Enter each line’s correct **start time**. The second time must be later than the first.
4. Click **OK** to adjust the whole subtitle. Check a line near the middle to see whether the timing still drifts.

![Two-point sync with two lines and their corrected start times](../screenshots/two-point-sync.png)
