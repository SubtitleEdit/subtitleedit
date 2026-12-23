# Embedded Subtitles

Add, remove, preview, and edit subtitle tracks embedded in a video file.

- **Menu:** Video → Add/remove embedded subtitles...

<!-- Screenshot: Embedded subtitles window -->
![Embedded Subtitles](../screenshots/embedded-subtitles.png)

## Supported Video Files

The embedded subtitle editor edits subtitle tracks in Matroska containers:

- `.mkv`
- `.webm`

MP4-style containers (`.mp4`, `.m4v`, `.mov`) open a separate MP4 editor instead — see [MP4 Files](#mp4-files) below.

Embedded subtitle reading supports a range of sources elsewhere in Subtitle Edit, including PGS/VobSub/DVB image tracks in Matroska, MP4-embedded VobSub/WebVTT, and CEA-708 (DTVCC) captions carried in H.264 SEI messages inside MP4.

FFmpeg is required. If FFmpeg is not available, Subtitle Edit will prompt you to install or configure it before generating the output video.

## What You Can Do

- View existing subtitle tracks in the loaded video.
- Add the current subtitle as a new embedded track.
- Add an external subtitle file as a new embedded track.
- Add Blu-ray SUP subtitles as image-based tracks.
- Mark existing tracks for deletion.
- Preview an embedded track before generating the new video.
- Edit track metadata such as title/language, default flag, and forced flag.
- Generate a new video file with the selected embedded subtitle track changes.

## Add the Current Subtitle

1. Open a video file.
2. Open or create the subtitle you want to embed.
3. Select **Video → Add/remove embedded subtitles...**.
4. Click **Add current**.
5. Edit the track metadata if needed.
6. Click **Generate** and choose an output file name.

If the current subtitle format is not suitable for Matroska embedding, Subtitle Edit converts it to ASSA for the generated output.

## Add an External Subtitle File

1. Open **Video → Add/remove embedded subtitles...**.
2. Click **Add**.
3. Choose a subtitle file.
4. Review the detected language and title.
5. Generate the output video.

Common text formats such as SRT, WebVTT, ASSA, and SSA can be embedded. Unsupported text formats are converted to ASSA before embedding.

## Remove or Edit Existing Tracks

In both editors, use **Ctrl+click** (**Cmd+click** on macOS) to select individual tracks or **Shift+click** to select a range.

- **Delete** marks all selected tracks for removal. If every selected track is already marked, the action changes to **Undelete** and removes the marks.
- **Move up** and **Move down** move the selected tracks one position while preserving their relative order. The list determines the output track order.
- Select a single track to **Edit** its title, language, default or forced flags, or to **Preview** its contents.

To keep just a few tracks, select all tracks, Ctrl+click (Cmd+click on macOS) the ones you want to keep to deselect them, then click **Delete**.

Changes are applied only when you click **Generate** and create the new video file.

## MP4 Files

When the loaded video is `.mp4`, `.m4v` or `.mov`, **Video → Add/remove embedded subtitles...** opens the *Add/remove embedded subtitles (MP4)* window instead. It copies the video and audio streams and rewrites the subtitle track set as `mov_text` (MP4 timed text).

- Existing subtitle tracks are listed with name, language, default/forced flags and codec.
- **Add** picks an external subtitle file; its split-button menu has **Add current subtitle**. Both add a `mov_text` track with the auto-detected language.
- `mov_text` is plain text, so the current subtitle and any non-SRT file (ASSA, SSA, WebVTT, ...) are converted to SubRip before muxing — styling tags are not kept.
- **Edit**, **Delete** (toggles the deletion mark) and **Preview** work as in the Matroska editor. Preview extracts the track to SRT with FFmpeg, so it is not available for bitmap-based tracks.
- **Generate** writes a new video file with the input file's extension.

## Keyboard Shortcuts

| Key | Action |
|-----|--------|
| Insert | Add an external subtitle file |
| Ctrl+A (Cmd+A on macOS) | Select all tracks when the list has focus |
| Delete | Mark selected tracks for removal or undo their marks |
| Ctrl+Up / Ctrl+Down | Move selected tracks up or down |
| Escape | Close or cancel generation |
| F1 | Show help (default key, [changeable](shortcuts.md#worth-knowing)) |

## Notes

- The original video is not overwritten unless you explicitly choose the same output file name.
- Track editing is intended for Matroska/WebM files; MP4-family files use the MP4 editor described above.
- Output naming follows the same output-folder and suffix preferences used by the video generation tools.
