# Change Speed

Use **Change speed** when subtitles start in sync and gradually drift earlier or later at a steady rate. It changes subtitle start and end times. The video plays at its usual speed.

If every line is off by the same amount, use [Adjust all times](adjust-all-times.md). If you can match two lines to the video and want Subtitle Edit to calculate the correction, use [Point sync](point-sync.md).

- **Menu:** Synchronization → Change speed...
- **Help:** Press **F1** in the Change speed window to open this page.

<!-- Screenshot: Change speed window -->
![Change Speed](../screenshots/change-speed.png)

## How to correct drift

1. Find a line near the end of the video. Compare its start time in the subtitle grid with the moment you hear the dialogue.
2. Open **Synchronization → Change speed...** and check which lines to adjust. **Adjust all** is the default each time, even when a row is selected in the grid.
3. Enter a **Speed in %** above 100 to show subtitles **earlier**, or below 100 to show them **later**.
4. Click **Apply** or press **Enter** in the speed field. Check the new times in the grid. To fine-tune the result, change the percentage and click **Apply** again. Each attempt uses the times from when you opened the window.
5. Click **Close** when you are finished. This keeps changes you already applied and ignores any percentage you typed since then.

## Examples

Suppose you hear a line at exactly 10 minutes. Choose the percentage based on when the subtitle currently appears.

| Subtitle starts at | Timing problem | Speed in % | After Apply |
| --- | --- | --- | --- |
| 00:10:06 | 6 seconds late | 101 | 00:10:00 |
| 00:09:54 | 6 seconds early | 99 | 00:10:00 |
| 00:10:00 | Already in sync | 100 | 00:10:00 |

To calculate the percentage for your file, convert both times to seconds and use **100 × subtitle time ÷ dialogue time**. In the first example, 10 minutes and 6 seconds is 606 seconds, so **100 × 606 ÷ 600 = 101**. Enter **101**.

For smaller corrections, use decimals. If a subtitle appears at 01:00:03.600 and the dialogue starts at 01:00:00.000, enter **100.1**.

## Which lines change?

- **Adjust all** changes every line.
- **Adjust selected lines** changes only the rows selected in the main window.
- **Adjust selected lines and forward** changes every line from the first selected row to the end.

All three options scale times from 00:00:00. Even the first selected line can move. To keep one line in place, use [Point sync](point-sync.md). Set one point at that line’s original time and a second at the corrected time of a later line.

## Speed settings

**Speed in %** accepts values from 1 to 1000. The initial value is 100. Subtitle Edit remembers the last percentage you applied.

**From drop-frame value** sets the speed to 100.1001%. **To drop-frame value** sets it to 99.9001%. Click **Apply** after choosing a preset.

If you know the original and target frame rates, use [Change frame rate](change-frame-rate.md) to enter them directly.
