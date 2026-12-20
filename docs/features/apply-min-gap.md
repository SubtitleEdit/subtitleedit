# Apply Minimum Gap

Shorten the earlier subtitle to leave a gap before the next one. Both start times stay fixed.

- **Menu:** Tools → Apply min. gap between subtitles...

<!-- Screenshot: Apply minimum gap window -->
![Apply Minimum Gap](../screenshots/apply-min-gap.png)

## Options

Enter the minimum gap in milliseconds or frames, depending on **Time code mode**. In millisecond mode, use the calculator beside the field to convert a frame count at a given frame rate.

For example, with an 80 ms minimum and a 20 ms gap, the earlier subtitle ends 60 ms sooner.

Review the proposed changes before clicking **OK**. Subtitle Edit skips a change if it would leave the earlier subtitle with zero or negative duration. Check very short lines with [Apply duration limits](apply-duration-limits.md).

To reduce long pauses instead, use [Bridge gaps](bridge-gaps.md).
