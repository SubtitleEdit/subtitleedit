# Remux Video

Repackage the video with new audio tracks and optional subtitle tracks or closed captions in an MP4, MKV, MOV or MPG file.

- **Menu:** Video → More → Remux video...
- **Shortcut:** None (menu only)

![Remux Video](../screenshots/remux-video.png)

Remuxing normally copies the video without re-encoding it. MPG output can require video conversion. Use it to attach a dubbed or translated audio track (for example from [Text to Speech](text-to-speech.md)), to add subtitle tracks that can be switched on and off in the player, to embed CEA-608 and CEA-708 closed captions, or to convert between MP4, MKV, MOV and MPG. To draw the subtitle into the picture instead, see [Burn-In Subtitles](burn-in.md).

The **More** submenu is shown while a video is loaded, and ffmpeg is required (you are offered to download it when it is missing).

## How to Use

1. Open **Video → More → Remux video...**
2. **Input video** is filled with the loaded video, and its own audio is placed first in the audio list (with several audio tracks you are asked which one to use)
3. Pick the **Output format**. For MP4 closed captions, set **Subtitles as** to **CEA-608 in video (SEI)** before adding subtitles.
4. Add the audio and subtitle files you want, then check the **Output file** name.
5. Click **Remux video** at the bottom right. The progress bar tracks the FFmpeg run
6. When the file has been saved, a confirmation opens. Back in the Remux video window, **Open containing folder** appears at the bottom left

**Cancel** while remuxing stops ffmpeg and deletes the partial output file. The window is not modal, so the main window stays usable while it is open; only one remux window can be open at a time.

## Input Video

Accepted formats: `.mp4`, `.mkv`, `.mov`, `.avi`, `.webm`, `.ts`, `.mpg`, `.mpeg`, `.vob`. The first video stream is copied as-is (for an MPG output it may have to be re-encoded, see below).

When the video can't be stored in the chosen output format without re-encoding - for example VP8 video from an older `.webm`, which MP4 cannot hold - the output format switches to `.mkv` (unless a subtitle file needs MOV or MPG).

## Audio Files

Accepted formats: `.mp3`, `.aac`, `.ac3`, `.m4a`, `.wav`, `.mka`, and every video format accepted as input video (its audio track is used). At least one audio file is required. A file that has no audio track is refused with a message.

- With **Mix audio into one track** off, each file becomes one audio track, in list order - use **Move up** / **Move down** (Ctrl+Up / Ctrl+Down) to change the order, **Remove** (Delete) or **Clear** to drop entries
- A file with several audio tracks asks which track to use when it is added; **Select audio track...** in the list's right-click menu changes it later
- The video's own audio is included only while it is in the list - remove it to replace the original sound entirely
- Each track gets a title (the file name, or the track name for multi-track files) and, when known, its language
- For an `.mp4` or `.mov` output, audio the container cannot hold is encoded to AAC (192 kb/s): `.wav` files, other PCM audio in MP4, TrueHD and Vorbis in both, Opus and FLAC in MOV. Everything else is copied

## Subtitle Files

You can add `.srt`, `.ass`, `.ssa`, `.vtt`, `.sub`, `.scc` and `.mcc` files. For ordinary subtitle tracks, MKV keeps the subtitle format and MP4 converts text to **Subtitle tracks (mov_text)**, which loses styling. For a QuickTime `c608` track, add a Scenarist `.scc` file with MOV output.

### Closed captions in MP4 (SEI)

1. Choose **.mp4** as the **Output format**. The video must be H.264 or H.265 (HEVC).
2. Set **Subtitles as** to **CEA-608 in video (SEI)** before adding an SCC or MCC file. This embeds captions in the video without re-encoding it.
3. Add one `.scc` file. To keep the original CEA-608 captions and add CEA-708 service 1, check **Generate CEA-708 from CEA-608**. Leave it unchecked for 608 alone.
4. Check **Caption offset**, then click **Remux video**.

The checkbox appears only for one SCC file in MP4 caption mode. Subtitle Edit uses CC1 (CC2 if CC1 is empty) to create centered pop-on captions. The original 608 stream keeps its positioning and display modes. The generated 708 service does not reproduce the original positioning or roll-up and paint-on effects.

If your `.mcc` file already contains CEA-708, add it as the first subtitle file. Subtitle Edit embeds its existing 608 and 708 data automatically. To verify the result, open the output in Subtitle Edit and inspect the embedded caption tracks. Playback requires a player that supports SEI captions.

### Caption files and timing in MP4 and MPG

- Adding captions replaces any existing closed captions in the video.
- The first file supplies field 1 (CC1). An MCC file can also supply field 2 and CEA-708. An optional second file replaces field 2 (CC3). You can add at most two files.
- SCC retains its original caption data. Other formats apart from MCC are converted to CEA-608 pop-on captions.
- **Caption offset** is subtracted from caption times. For example, use `01:00:00.000` if the broadcast timecode starts at one hour and the video starts at zero. Subtitle Edit suggests a whole-hour offset when the first caption falls beyond the video duration. Earlier caption data is dropped.

### Closed captions in MPG (ATSC A/53)

With **Output format** set to **.mpg**, Subtitle Edit embeds the captions in the MPEG-2 video as ATSC A/53 picture user data.

- The video must be MPEG-2. Any other video (H.264, HEVC, ...) is re-encoded to MPEG-2 after asking, which takes longer and lowers the quality a little
- The audio is copied when it is MP2, MP3 or AC-3, and converted to AC-3 (192 kb/s) otherwise

ffmpeg first writes the MPEG program stream, then Subtitle Edit adds the captions to the video; the progress bar shows both steps. To check the result: MediaInfo lists *Text* tracks "EIA-608" (and "EIA-708") muxed in the video, and `ffmpeg -f lavfi -i "movie=out.mpg[out0+subcc]" -map 0:1 out.srt` extracts it.

## Output Format and File

- **Output format** is `.mp4`, `.mkv`, `.mov` or `.mpg`; the default follows the input video (MKV in, MKV out; MOV in, MOV out; MPG/MPEG/VOB in, MPG out; anything else MP4)
- Outside MP4 caption mode and MPG output, adding an SCC file switches the output to MOV and adding an MCC file switches it to MPG.
- Multiple separate audio tracks require MKV, MOV or MPG. For MP4, use **Mix audio into one track** to combine them.
- Multiple subtitle tracks can trigger a switch to MKV, as can ASS/SSA tracks to preserve styling. These rules do not apply to captions embedded in MP4 or MPG.
- **Output file** defaults to the video name with `_remuxed` appended, next to the video; a number is added if that file exists. It cannot be one of the input files

The window remembers its size and position.

## Keyboard Shortcuts

| Key | Action |
|-----|--------|
| Ctrl+Up / Ctrl+Down | Move the selected audio or subtitle file up / down |
| Delete | Remove the selected file from its list |
| Escape | Close (not while remuxing) |
| F1 | Show help (default key, [changeable](shortcuts.md#worth-knowing)) |
