# Subtitle Edit browser prototype

A standalone Avalonia 12 / .NET 10 WebAssembly editor. The desktop solution can still build without the WebAssembly workload.

## Run locally

Install the .NET 10 SDK and Node.js with npm. From this directory run

```sh
dotnet workload install wasm-tools
npm ci
dotnet run
```

Open the localhost URL printed by the server. For a static build run `dotnet publish -c Release` and serve the contents of `bin/Release/net10.0-browser/publish/wwwroot`. Use HTTPS for testing on an iPad over the network. WebCodecs needs a secure context. Serve .wasm as application/wasm and .mjs as JavaScript.

## Files and recovery

**File → New subtitles** starts a document with one editable cue. Without a video, Add inserts after the selected cue where space allows. Alt+Enter commits the text and selects the next subtitle, creating one at the end if possible. Ctrl/Cmd+O opens a file, Ctrl/Cmd+S downloads the default subtitle format, Ctrl/Cmd+Shift+S opens Save As and Ctrl/Cmd+F finds cues by text or number. Filter search results to rule issues, open Statistics or toggle video captions from File. Cue also has Duplicate and Merge with previous.

**Drafts** stores each editing session separately in browser local storage. Autosave runs within about half a second of edits, including in-progress subtitle text, and flushes pending updates when leaving the page. A draft includes cue sources, time codes, file name, format and selected row. To recover, open Drafts in the same browser profile and origin, choose Restore and reopen the video separately. Restoring opens a copy with fresh undo history. Drafts remain after export. Delete them or disable future autosaves from Drafts. Site data removal, storage quotas or private browsing can affect recovery. Download a file to keep an independent copy. Use the same host and port when returning to the editor.

**Settings → Subtitle files → Default subtitle format** sets the toolbar Save button and Ctrl/Cmd+S for all documents. The initial setting is SubRip (.srt). New documents use this setting. Save As keeps the detected format for imported files.

**File → Save as** offers 24 LibSE text formats. The selector defaults to the detected format. Set the import frame rate in Settings before opening frame-based files. The default is 25 fps. Save As can override it for one export and supports LF or CRLF and an optional UTF-8 byte order mark.

| Group | Text formats |
| --- | --- |
| General | SubRip, WebVTT, Advanced SubStation Alpha, SubStation Alpha, SAMI |
| Timed text | TTML 1.0, iTunes Timed Text, YouTube SBV, YouTube Timed Text, GPAC TTXT, RealText |
| Player formats | MicroDVD, SubViewer 2.0, MPL2, LRC, JACOsub, AQTitle |
| Authoring | Spruce STL, DVD Studio Pro, Adobe Encore, Avid Caption, QuickTime Text |
| Structured data | Subtitle Edit CSV and JSON |

These are text variants. Binary EBU STL and VobSub are unsupported. Import uses the extension and checks content for shared extensions. Automatic decoding handles UTF-8, BOM-marked UTF-16 and a Windows-1252 fallback. Choose a specific encoding in Settings for other legacy files. Conversion is intended for cue text and timing. Precision varies by format and style definitions, positions, drawing data and other metadata can be lost.

## Editing

- Open or drop a video, subtitles, or both. Try H.264 and AAC in MP4. Replacing an existing video clears its subtitles. You can also edit subtitles without video.
- Blu-ray SUP import runs nOCR with the bundled Latin database. Check the recognized words, especially similar letters. Large SUP files are loaded in memory.
- Choose List, Split or Video. The browser remembers the layout. Tap a row to seek. Drag the middle of a waveform block to move the subtitle without changing its duration, drag either edge to resize, or edit Show and Duration in seconds. Show uses hours, minutes, seconds and milliseconds. Moving Show preserves duration. Timing edits enforce a 100 ms minimum and protect neighboring gaps.
- When two borders are close together, drag left to shorten the earlier subtitle or right to shorten the later one. Alt/Option-drag a shared border to move both times while keeping the gap. On touch screens, hold the border until “Both” appears, then drag. Escape cancels the edit. Enable **Preview video while dragging subtitle edges** in Settings to see the frame at the moving edge.
- Drag across an empty waveform interval in either direction. Release to insert a subtitle and type to replace the selected placeholder. The selection stops at the configured gap. Escape, a second finger or a cancelled drag discards the preview. The selection must be at least 100 ms long.
- Click or tap the waveform to seek. Pinch or Ctrl/Cmd-scroll to zoom. Scroll or drag the bottom time ruler to pan when zoomed in. Use Fit to reset. With timeline focus, use +/− to zoom or the arrow keys to seek by the configured step.
- Open Cue to jump to a cue number, play once (P), loop (L), zoom to the selection (Z), set its start or end at the playhead ([ or ]) or move it 100 ms earlier or later. Space toggles playback with timeline focus. Timing commands obey the neighboring gaps. Review playback uses the browser clock.
- Edit text and leave the field or press Ctrl/Cmd+Enter to commit. Escape cancels. Split uses the caret and playhead when possible. Merge joins the next cue. Undo and redo include batch operations.
- Settings stores the theme, rule profile, overrides, character counting and playback settings locally. Select the issue count to visit flagged cues.
- Press F8 or Shift+F8 to visit the next or previous cue with rule issues. Settings also lets you amplify the waveform display without changing playback volume.
- In batch previews, Apply to limits the edit to the current cue, everything from that cue onward, a numbered range or the entire file. Adjust durations supports percentage, millisecond offsets, fixed duration and optimal reading speed. Apply minimum gap shortens cue ends when at least 100 ms can be retained.
- Tools includes previews for Fix common errors, Adjust all times, Find and replace and US English Hunspell spell check. Review the proposed changes before applying. Auto-break lines uses the active length rules. Remove line breaks joins lines within each cue. Remove formatting strips markup. Change casing supports uppercase and lowercase. Change frame rate scales subtitle times by the source rate divided by the destination rate. Each batch can be undone in one step.
- Two-point sync maps the first and last cue starts to new times. Apply duration limits uses Rules, and Bridge short gaps extends cue ends while respecting the minimum gap. Merge identical cues combines adjacent repeats within the chosen gap. Remove bracketed text strips square-bracketed descriptions and removes cues left empty. Review deletions before applying.
- Speech to text uses a local Transformers.js worker. The first transcription downloads quantized multilingual [Whisper Tiny](https://huggingface.co/onnx-community/whisper-tiny) from Hugging Face. Audio is decoded in 25-second windows. Review the preview before replacing the current subtitles.
- Use the toolbar Save button or File → Save as to download subtitles, including WebVTT. Video captions and text editing use plain text. Editing or splitting formatted cues can lose markup.

## Implementation and limits

The browser plays a local blob URL. Media stays on the device. A Mediabunny worker uses browser codecs to read the primary audio track and collect the minimum and maximum across channels 128 times per second. Decoded samples are released after processing. Playback and audio decoding have separate codec requirements. A playable video can lack a decodable audio track. The prototype supports finite timelines up to 24 hours. Seeking uses the browser clock.

If the browser cannot decode the audio track with WebCodecs, the waveform and speech tools try Web Audio. This loads the entire file into memory, so the fallback accepts files up to 128 MiB with at most 64 MiB of estimated decoded audio at 16 kHz. Streaming WebCodecs decoding does not have these limits.

The Avalonia waveform uses the desktop Skia renderer, frame, draw operation, peak type and timing drag logic. A second Avalonia view uses the desktop TableView column manager and row theme. A browser-specific cue model connects both to the video text track, LibSE parsers and undo history. The Rules panel shares the desktop profile definitions. The grid and waveform use Inter with Noto Sans CJK TC as a fallback for Traditional and Simplified Chinese. The browser requests the 15.7 MiB font from the editor's own host only when CJK text appears. No subtitle text is sent. During setup, `npm ci` downloads and verifies the pinned font and its [license](https://github.com/notofonts/noto-cjk/blob/f8d157532fbfaeda587e826d4cd5b21a49186f7c/Sans/LICENSE).

## Checks

With Chrome and FFmpeg installed and the published app running, pass its URL to

```sh
npm test -- http://127.0.0.1:5188/
npm run test:documents -- http://127.0.0.1:5188/
```

The document suite covers recovery, batch undo, format downloads and reopening, encodings, frame rates and storage errors. The smoke test generates a silent clip and covers row selection, drawing and retiming cues, pinch cancellation, ruler panning, cue playback, undo and redo, split and merge, batch previews, spelling, SRT export, portrait layout, saved preferences and the repository's SUP fixture. It skips model downloads. Check speech with a spoken clip separately. Test touch dragging, pinch zoom, rotation and the on-screen keyboard on real tablets before distribution.

## Frame and cue navigation

The buttons beside Play step backward and forward one video frame. The comma and period keys do the same, and Shift jumps to the previous or next keyframe. File → Go to video position accepts seconds or a one-based frame number. The index worker reads packet metadata, sorts presentation timestamps and skips duplicate times. This supports variable frame rates without decoding a second video stream. The frame counter describes the requested presentation time. HTML video decoding and seeking still depend on the browser. If indexing fails, the counter says Estimated frames and stepping uses the configured FPS.

Cue includes playback of the last second or one second of context on each side, jumps to the start and end, one-frame timing nudges, insertion before and after, and bookmarks. Use Ctrl/Cmd+F2 to toggle the current bookmark and F2 or Shift+F2 to navigate. Find a subtitle can filter bookmarks. Bookmarks persist in local drafts and are omitted from text exports. File → Swap video and list remembers pane order.

Tools also includes Merge short lines, Merge continuation lines, Merge same time codes, Change formatting and Remove Unicode characters. The last tool lists characters above U+00FF in the chosen range and previews removal or replacement of one selected character at a time.

Run the additional frame and tool checks with Chrome and FFmpeg installed.

```sh
npm run test:frames -- http://127.0.0.1:5188/
```

## Static hosting

Build on a machine with the prerequisites above and the zip command. From src/browser run

```sh
npm ci
npm run package:site
```

The archive at `bin/subtitle-edit-web.zip` contains a clean Release site with index.html at the root. Extract it into an HTTPS static directory. Serve the directory URL with a trailing slash and preserve the _framework and _content directories. Keep JavaScript modules and workers on the same origin. Serve .wasm as application/wasm and .js and .mjs as JavaScript. When serving precompressed .br or .gz files, set the corresponding Content-Encoding and keep the original content type. The plain assets work without precompression. Revalidate index.html and unversioned scripts on updates. Speech recognition needs outbound access to Hugging Face for the model download.

### GitHub Pages

To publish from `main`, open [Manual Docs Deploy](https://github.com/SubtitleEdit/subtitleedit/actions/workflows/deploy-docs.yml) in GitHub Actions, choose **Run workflow**, select `main` and run it. Merging a PR does not deploy the site.

The workflow builds the editor archive, runs Jekyll, then extracts the editor into `_site/editor/`. It publishes the [documentation](https://subtitleedit.github.io/subtitleedit/) and [browser editor](https://subtitleedit.github.io/subtitleedit/editor/) together. Keep both in the same Pages artifact because each deployment replaces the entire site.

### Local preview

To test a subdirectory locally, extract the archive to a fresh directory and serve its parent.

```sh
mkdir -p bin/preview/editor
unzip -o bin/subtitle-edit-web.zip -d bin/preview/editor
python3 -m http.server 5188 --bind 127.0.0.1 --directory bin/preview
```

Open http://127.0.0.1:5188/editor/ and use that URL for the three test commands. Test both initial load and reload, a local video with audio, subtitle import and export, and draft recovery before switching public traffic.
