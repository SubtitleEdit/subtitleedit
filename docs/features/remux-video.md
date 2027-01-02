# Remux Video

Repackage the video with new audio tracks and optional subtitle tracks or closed captions in an MP4, MKV, MOV or MPG file. You can also prepare an M2V stream or [create a DVD-Video folder or ISO image](#create-a-dvd-video-folder-or-iso-image).

- **Menu:** Video → More → Remux video...
- **Shortcut:** None (menu only)

![Remux Video](../screenshots/remux-video.png)

Remuxing normally copies the video without re-encoding it. MPG and M2V output can require video conversion. DVD-Video converts the video by default. Use it to attach a dubbed or translated audio track (for example from [Text to Speech](text-to-speech.md)), to add subtitle tracks that can be switched on and off in the player, to embed CEA-608 and CEA-708 closed captions, or to convert between MP4, MKV, MOV and MPG. To draw the subtitle into the picture instead, see [Burn-In Subtitles](burn-in.md).

The **More** submenu is shown while a video is loaded, and ffmpeg is required (you are offered to download it when it is missing).

## How to remux a file

1. Open **Video → More → Remux video...**
2. **Input video** is filled with the loaded video, and its own audio is placed first in the audio list (with several audio tracks you are asked which one to use)
3. Pick the **Output format**. For MP4 closed captions, set **Subtitles as** to **CEA-608 in video (SEI)** before adding subtitles.
4. Add the audio and subtitle files you want, then check the **Output file** name.
5. Click **Remux video** at the bottom right. The progress bar tracks the FFmpeg run
6. When the file has been saved, a confirmation opens. Back in the Remux video window, **Open containing folder** appears at the bottom left

**Cancel** while remuxing stops ffmpeg and deletes the partial output file. The window is not modal, so the main window stays usable while it is open; only one remux window can be open at a time.

## Input Video

Accepted formats: `.mp4`, `.mkv`, `.mov`, `.avi`, `.webm`, `.ts`, `.mpg`, `.mpeg`, `.vob`, `.m2v`. The first video stream is used.

When the video can't be stored in the chosen output format without re-encoding - for example VP8 video from an older `.webm`, which MP4 cannot hold - the output format switches to `.mkv` (unless a subtitle file needs MOV or MPG).

## Audio Files

Accepted formats: `.mp3`, `.aac`, `.ac3`, `.m4a`, `.wav`, `.mka`, and the video containers listed above except `.m2v`. Audio is optional for MPG with DVD Line 21 selected. M2V omits audio and disables the audio list. DVD-Video can be silent or include up to eight audio tracks. All other modes require at least one audio source. A file that has no audio track is refused with a message.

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

### DVD Line 21 captions in M2V and MPG

Use this option to prepare captioned video for an NTSC DVD authoring application.

1. Open **Video → More → Remux video** and choose your input video. For best results, start with DVD-ready MPEG-2 at 29.97 fps, including film encoded with 3:2 pulldown at that display rate. PAL and bare 23.976 fps streams are unsupported.
2. Select **.m2v** for a video-only elementary stream. DVD Line 21 is automatic. To include audio, choose **.mpg** and change **Subtitles as** from **ATSC A/53 (608/708)** to **DVD Line 21 (608)**.
3. Add the `.scc` file. For a second language, add another SCC file for CC3. Check **Caption offset**, especially if your SCC starts at one hour.
4. Click **Remux video**. To verify the captions, open the resulting file in Subtitle Edit and check the embedded CC1 or CC3 cues.

![DVD Line 21 selected in Remux video with a one-hour caption offset](../screenshots/remux-video-dvd.png)

Subtitle Edit writes the CEA-608 pairs into each MPEG-2 group of pictures (GOP). SCC positioning, italics and caption modes are preserved. DVD Line 21 uses only the 608 data from an MCC file. Choose ATSC A/53 to keep 708 data.

To finish a disc, use **DVD-Video** below with **Skip video encoding (requires DVD-compatible MPEG-2)** selected, or import the stream into an external authoring program that preserves GOP captions and sets the Line 21 flags. For analog playback, use a compatible player’s NTSC composite output and select CC1 or CC3 on the TV.

<a id="create-a-dvd-video-folder"></a>

## Create a DVD-Video folder or ISO image

Select **DVD-Video** to create a single title that plays automatically without a menu. You can save the DVD as a `VIDEO_TS` folder, an ISO image or both. Each contains the video files (VOB), navigation information (IFO) and backups (BUP).

![Creating an NTSC DVD folder and ISO image with Line 21 captions](../screenshots/remux-video-author-dvd.png)

### Requirements

FFmpeg is the only external tool required. Subtitle Edit creates the DVD navigation data, chapters and backup files itself. The writer splits large titles into sequential VOB files just under 1 GiB each. Allow temporary space for the video and multiplexed stream on the destination drive. ISO creation needs space for both the authored folder and the image, even when you keep only the image.

### Authoring steps

1. Open **Video → More → Remux video** and set **Output format** to **DVD-Video**.
2. Select **NTSC** (720×480 at 29.97 fps) or **PAL** (720×576 at 25 fps), and choose **16:9** or **4:3**. The default conversion fits the picture inside that frame with padding as needed.
3. Choose **DVD-5** or **DVD-9**. The encoder estimates the video bitrate from the running time and audio tracks. The finished title must fit the selected capacity. Keep **Add chapters every 5 minutes** enabled for chapter navigation, or turn it off for one continuous chapter.
4. Select **Skip video encoding (requires DVD-compatible MPEG-2)** only for a compliant source matching the selected resolution, standard and aspect ratio. Subtitle Edit checks the video codec before copying. Copying preserves existing DVD Line 21 data. If converting other video, add captions as a separate file.
5. For **NTSC**, add one SCC file for CC1 and an optional second for CC3. Check **Caption offset** for broadcast timecodes. Added captions replace existing caption packets. Subtitle Edit sets the corresponding Line 21 flags in the DVD navigation files. For **PAL**, remove subtitle files. This mode does not create graphical subtitle tracks.
6. Choose the audio tracks to include. Each is converted to 48 kHz stereo AC-3. Use **Mix audio into one track** to combine them, or clear the audio list for a silent title.
7. Select **Output type**. **VIDEO_TS** (default) saves the folder. **ISO image** saves a single disc image. **VIDEO_TS + ISO** saves both side by side.
8. For an image, enter an **ISO filename** ending in `.iso` without a folder path. The **Volume label** is the disc name shown when mounted. Subtitle Edit suggests both from the video filename. The label uses up to 30 uppercase letters A–Z, digits and underscores. Other characters become underscores, leading and trailing underscores are removed, and an empty label defaults to `DVD_VIDEO`.
9. Choose the **Output folder** and click **Create DVD**. For example, with both outputs selected, the folder will contain `Island.iso` and `VIDEO_TS`. Existing outputs are never overwritten.

After creation, the **DVD created** window shows the title duration, chapters, audio tracks, disc usage and file sizes. If you save both outputs, disc usage reflects the ISO size. Select **Open output folder** to find the finished DVD.

![DVD creation summary](../screenshots/remux-video-dvd-created.png)

The ISO uses UDF 1.02 and ISO 9660 and preserves the same chapters, audio tracks and Line 21 captions. Open the image in a DVD player application or mount it to inspect the files. To make a physical disc, use the **Burn disc image** option in your burning software. Subtitle Edit does not burn discs or create menus.

## Caption files and timing in MP4, MPG, M2V and DVD-Video

- Adding captions replaces any existing closed captions in the video.
- The first file supplies field 1 (CC1). An MCC file can also supply field 2. An optional second file replaces field 2 (CC3). You can add at most two files.
- DVD Line 21 uses only CEA-608 data. To retain CEA-708 from an MCC file, choose MP4 with **CEA-608 in video (SEI)** or MPG with **ATSC A/53 (608/708)**.
- SCC retains its original caption data. Other formats apart from MCC are converted to CEA-608 pop-on captions.
- **Caption offset** is subtracted from caption times. For example, use `01:00:00.000` if the broadcast timecode starts at one hour and the video starts at zero. Subtitle Edit suggests a whole-hour offset when the first caption falls beyond the video duration. Earlier caption data is dropped.

### Closed captions in MPG (ATSC A/53)

With **Output format** set to **.mpg** and the default **ATSC A/53 (608/708)** selected, Subtitle Edit embeds the captions in the MPEG-2 video as ATSC A/53 picture user data.

- The video must be MPEG-2. Any other video (H.264, HEVC, ...) is re-encoded to MPEG-2 after asking, which takes longer and lowers the quality a little
- The audio is copied when it is MP2, MP3 or AC-3, and converted to AC-3 (192 kb/s) otherwise

ffmpeg first writes the MPEG program stream, then Subtitle Edit adds the captions to the video; the progress bar shows both steps. To check the result: MediaInfo lists *Text* tracks "EIA-608" (and "EIA-708") muxed in the video, and `ffmpeg -f lavfi -i "movie=out.mpg[out0+subcc]" -map 0:1 out.srt` extracts it.

## Output Format and File

- **Output format** defaults to the input extension for MP4, MKV, MOV, MPG and M2V. MPEG and VOB default to MPG. Other inputs default to MP4.
- Outside MP4 caption mode, MPG, M2V and DVD-Video output, adding an SCC file switches the output to MOV and adding an MCC file switches it to MPG.
- Multiple separate audio tracks require MKV, MOV, MPG or DVD-Video. For MP4, use **Mix audio into one track** to combine them.
- Multiple subtitle tracks can trigger a switch to MKV, as can ASS/SSA tracks to preserve styling. These rules do not apply to captions embedded in MP4, MPG, M2V or DVD-Video.
- **DVD-Video** saves the selected outputs in an **Output folder**. It defaults to the video name with `_DVD` appended, next to the input video.
- **Output file** defaults to the video name with `_remuxed` appended, next to the video; a number is added if that file exists. It cannot be one of the input files

The window remembers its size and position.

## Keyboard Shortcuts

| Key | Action |
|-----|--------|
| Ctrl+Up / Ctrl+Down | Move the selected audio or subtitle file up / down |
| Delete | Remove the selected file from its list |
| Escape | Close (not while remuxing) |
| F1 | Show help (default key, [changeable](shortcuts.md#worth-knowing)) |
