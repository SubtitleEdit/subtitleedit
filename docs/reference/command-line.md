# Command Line (seconv)

`seconv` is Subtitle Edit's headless command-line converter. It reuses the same core libraries as the desktop app (`libse`, `libuilogic`), so it supports the same formats, operations, and OCR engines — without any GUI dependency. Useful for scripts, CI pipelines, server-side workflows, and bulk conversion.

`seconv` lives in the main Subtitle Edit repository and ships in lockstep with the desktop app — no separately maintained fork, no version drift.

## Highlights

- **380+ subtitle formats** — text, binary, and image-based.
- **Container input** — Matroska (`.mkv` / `.mks`), MP4, MCC, MXF, AVI (`.avi` / `.divx`), transport stream teletext, Blu-Ray `.sup`.
- **OCR for image-based sources** via seven engines (Tesseract subprocess, nOCR built-in, BinaryOCR built-in, Ollama HTTP, llama.cpp HTTP with automatic server start, PaddleOCR subprocess, Apple Vision built into macOS).
- **Auto-translate** via local LLMs (llama.cpp with automatic server start, Ollama, LM Studio — each also as an *advanced* engine that translates in batches with context, a synopsis and a glossary), any OpenAI-compatible API, DeepL, or self-hosted services (LibreTranslate, NLLB).
- **Image-based output** — Blu-Ray sup, BDN-XML, DOST, FCP (Final Cut Pro + image), D-Cinema interop / SMPTE 2014 (also as a DCP-ready SMPTE MXF track file), images-with-time-code.
- **Operations pipeline** — offset, fps change, change-speed, adjust-duration, fix-common-errors, merge/split, balance, redo casing, RTL fixes, multiple-replace, renumber, custom-text format, plain text.
- **Cross-platform** — Windows, Linux, macOS. The released binaries are self-contained, so no .NET installation is needed; no display or GUI either.

## Installation

Pre-built binaries are distributed alongside Subtitle Edit. To build from source:

```bash
dotnet build src/seconv/SeConv.csproj -c Release
```

The executable is `seconv` (or `seconv.exe` on Windows).

## Usage

```bash
seconv <pattern> <format> [options]
seconv <pattern> --format <name> [options]   # alternative syntax
```

The format may be passed as the second positional argument or via `--format <name>`. Multiple input patterns can be passed as separate quoted arguments or comma-separated:

```bash
seconv "file1.srt" "file2.srt" subrip --overwrite
seconv "*.srt,*.ass" subrip --input-folder:./in
```

Options accept either `--option:value`, `--option=value`, or `--option value`. The colon form is shown throughout this page.

An unrecognised option is an error, never a silent no-op: `seconv` exits 1 and suggests the closest real option rather than converting the file without the operation you asked for.

```console
$ seconv movie.srt subrip --remove-formating
Error: Unknown option '--remove-formating'. Did you mean '--remove-formatting'?
```

### Quick examples

```bash
seconv *.srt sami                                                  # SRT → SAMI
seconv movie.srt subrip --encoding:windows-1252                    # encoding override
seconv movie.srt subrip --encoding:source                          # keep input's encoding on output
seconv *.sub subrip --fps:25 --output-folder:./out                 # frame-based → time-based

seconv movie.mkv subrip --track-number:3                           # extract MKV text track #3
seconv movie.sup subrip --ocr-engine:tesseract --ocr-language:eng  # OCR a Blu-Ray .sup
seconv movie.sup subrip --ocr-engine:nocr --ocr-db:Latin.nocr      # OCR via nOCR
seconv movie.sup subrip --ocr-engine:binaryocr --ocr-db:Latin.db   # OCR via BinaryOCR
seconv movie.sup subrip --ocr-engine:ollama --ollama-model:llama3.2-vision
seconv movie.sup subrip --ocr-engine:llamacpp                      # OCR via llama.cpp (auto-starts llama-server)
seconv *.mkv subrip --ocr-engine:applevision                       # macOS: OCR via built-in Apple Vision

seconv subs.srt bluraysup --resolution:1920x1080                   # render text → Blu-Ray sup
seconv subs.srt bdnxml --resolution:1920x1080                      # render text → BDN-XML
seconv subs.srt bluraysup --background-color:"#B4000000"           # ... with a black background box

seconv subs.srt customtext --custom-format:my-template.xml         # custom template
seconv *.srt subrip --multiple-replace:rules.csv                   # search-and-replace pass (GUI export: .csv/.template/.xml)

seconv subs.srt subrip --offset:-2000 --renumber:1 --overwrite     # offset 2s back, renumber from 1
```

## Subcommands

```bash
seconv formats              # list all supported formats (also /formats, --formats)
seconv list-encodings       # list text encodings (for --encoding and --input-encoding-fallback)
seconv list-pac-codepages   # list PAC code pages
seconv list-ocr-engines     # list OCR engines + installation status
seconv list-fce-rules       # list FixCommonErrors rule IDs
seconv list-rf-rules        # list remove-formatting rule IDs (alias: list-remove-formatting-rules)
seconv dump-settings        # print a full --settings JSON with libse defaults (alias: default-settings)
seconv info <file>          # print format/encoding/duration/language for a file
seconv lint <pattern>       # validate subtitle(s); exit 1 if issues found
seconv improve-time-codes --help  # retime a roughly synced subtitle using audio
seconv optimize-nocr <db>   # remove nOCR lines that don't tell characters apart (in place + .bak, or --output:<path>)
seconv --help               # show help (same text as -h, /? and /help)
seconv --help-json          # print the whole command-line schema as JSON
seconv --version            # print version and exit
```

### Improve time codes

Use the same forced alignment as [Tools → Improve time codes](../features/improve-time-codes.md) on a roughly synced SRT, ASS or SSA file. Put FFmpeg and ffprobe on PATH and supply a Crisp ASR forced aligner model, such as the Canary CTC model used in Subtitle Edit. Use `--crispasr` if the executable is outside PATH.

```bash
seconv improve-time-codes episode.srt --media episode.mkv \
  --aligner-model /path/to/canary-ctc-aligner-q8_0.gguf \
  --crispasr /path/to/crispasr --max-shift 2 --output episode.retimed.srt
```

The default maximum shift is 0.5 seconds, and cues keep at least the minimum gap from Subtitle Edit's settings (24 ms unless you pass `--min-gap <ms>`). The command writes a new UTF-8 subtitle in the same format and never overwrites an existing file. Unconfirmed cues keep their original times, or follow the shared offset of nearby cues when those agree on one. Their row numbers appear in the summary and in the `reviewCues` array with `--json`. If the aligner fails on part of the audio, the affected cues keep their original times and are listed in `failedCues`; the rest of the file is still written. Use the desktop tool to listen to those proposals or run speech-to-text checking, rough synchronization, or shot-change snapping.

### Machine-readable output

Every subcommand above accepts `--json`, and so does a conversion run. Scripts and agents should prefer it: the tables are hundreds of box-drawing lines, while the JSON gives you the exact tokens each option accepts.

```bash
seconv formats --json | jq -r '.formats[] | select(.inputOnly | not) | .id'
seconv list-fce-rules --json | jq -r '.rules[].id'
seconv list-ocr-engines --json | jq -r '.engines[] | select(.ready) | .id'
```

In `formats --json`, `id` is the token `--format` matches on (the display name with spaces removed); `name` is the human-readable name; `inputOnly` marks formats that can be loaded but not used as a conversion target.

`seconv --help-json` describes the command line itself — every option with its aliases, type (`flag`, `string`, `integer`, `number`), whether it is an operation, its closed value set where it has one, and the subcommand that enumerates valid values otherwise. It is reflected off the parser, so it cannot drift from the options actually accepted.

```bash
seconv --help-json | jq -r '.options[] | select(.group == "operation") | .name'
seconv --help-json | jq -r '.options[] | select(.discover) | "\(.name)\t\(.discover)"'
```

Under `--json`, stdout is always a single JSON document — on success *and* on failure. A usage error (unknown option, bad value, no files matched) comes back in the same envelope as a failed conversion, with the message in `errors`:

```json
{ "success": false, "totalFiles": 0, "files": [], "errors": ["Unknown option '--bogus'."], "warnings": [] }
```

### Inspect & validate

```bash
seconv info movie.srt                # human-readable table
seconv info movie.srt --json         # machine-parseable

seconv lint *.srt                    # check overlaps, line lengths, tags, ...
seconv lint *.srt --json             # CI-friendly: exit 1 on any issue
```

## Options

### File / I/O

| Option | Description |
|---|---|
| `--input-folder:<path>` | Input folder; relative patterns resolve against it |
| `--output-folder:<path>` | Output folder (default: input file's directory) |
| `--output-filename:<name>` | Output file name (single input only) |
| `--output-filename-append:<text>` | Text appended to the output file name stem, before any language/track suffix: `movie.ts` → `movie_fixed.eng.srt`. Ignored with `--output-filename` |
| `--overwrite` | Overwrite existing files (default: rotate to `name_2.ext`, `_3.ext`, ...) |
| `--no-language-suffix` | Do not insert the language code before the extension (`movie.srt` instead of `movie.en.srt` for container tracks and `--translate-to`). A forced track keeps its marker (`movie.forced.srt`). With `--overwrite` and `--translate-to` the file is translated in place |
| `--keep-timestamp` (also `--keep-timestamps`) | Give output files the source file's modified/created date instead of the conversion time |
| `--encoding:<name>` | Encoding name or codepage. Special values: `utf-8`, `utf-8-no-bom` (also `utf-8-nobom`, `utf8-nobom`), a code page number, or `source` to keep the input file's detected encoding. Defaults: auto-detect on input, UTF-8 BOM on output |
| `--input-encoding-fallback:<name>` | Encoding to assume when the input is not UTF-8 / has no BOM, instead of the ANSI auto-detection (names as in `seconv list-encodings`). Ignored when `--encoding` is set |

### Time / frame

| Option | Description |
|---|---|
| `--offset:hh:mm:ss:ms` | Shift all timecodes (also accepts plain ms, signed: `-1500`, `+1500`) |
| `--fps:<rate>` | Source frame rate (used for frame-based input formats) |
| `--target-fps:<rate>` | Target frame rate (with `--fps`, calls `Subtitle.ChangeFrameRate`) |
| `--adjust-duration:<ms>` | Add/subtract milliseconds to each paragraph's duration |
| `--change-speed:<percent>` | Scale all times by 100/percent (e.g. `125` = 1.25× faster). Must be > 0 |
| `--renumber:<n>` | Renumber paragraphs starting at `n`. Applied last, so lines removed, merged or split by other options do not leave gaps or reset the start number |

### Format-specific

| Option | Applies to | Description |
|---|---|---|
| `--resolution:<WxH>` | ASSA, image-based | Sets `PlayResX`/`PlayResY` for ASSA; sets canvas for image outputs (default `1920x1080`) |
| `--layout-resolution:<WxH>` | ASSA | Sets `LayoutResX`/`LayoutResY` (libass 0.17+): the display size of the video the script is for, e.g. `1024x576` for an anamorphic PAL DVD. Keeps the script rendering the same on other resolutions of that video |
| `--assa-style-file:<file>` | ASSA | Apply `[V4+ Styles]` block from another ASSA file |
| `--burn-in-video:<file>` | ASSA | After writing the `.ass`, burn it into this video with ffmpeg's `ass` filter (needs ffmpeg on PATH). Output: `<subtitle name>_burn-in.<video ext>` next to the `.ass`; every converted subtitle (each input file, each container track) gets its own burned video. Without `--resolution` the video's size is used. An existing output is kept unless `--overwrite` is given; Ctrl+C stops ffmpeg and removes the partial video. Example: `seconv movie.srt ass --assa-style-file:style.ass --burn-in-video:movie.mp4` |
| `--burn-in-ffmpeg-args:<args>` | ASSA + `--burn-in-video` | ffmpeg encoder arguments (default: `-c:v libx264 -preset medium -crf 23 -pix_fmt yuv420p -c:a copy`); for a `.webm` video, which cannot hold H.264, the default is `-c:v libvpx-vp9 -crf 32 -b:v 0 -pix_fmt yuv420p -c:a libopus`, e.g. `"-c:v h264_nvenc -cq 23 -c:a copy"` |
| `--burn-in-effects:<list>` | ASSA | Comma-separated line effects, the same ones as the UI's Burn in > Effects: `fade` (fade in/out, 250 ms; `fade:<ms>` for another length), `font-kerning` (letter spacing slowly increases), `font-size-change` (text slowly grows to 120%), `scroll-up` / `scroll-down` (text drifts 20 px up or down, centered near the bottom), `rotate-in` (tilts in from 30° over the first half of the line), `tilt-bounce` (rocks left and right, settling over 1.25 s), `font-size-bounce-in` (grows from 50% with a bounce), `fix-rtl` (Unicode direction marks for right-to-left text). Written as override tags in the `.ass`, so they also work without `--burn-in-video`; sizes and positions use the style's font size and `PlayResX`/`PlayResY`. Example: `--burn-in-effects:fade,font-kerning` |
| `--pac-codepage:<page>` | PAC | Code page name (`Latin`, `Greek`, `Hebrew`, …) or numeric (0–12). See `seconv list-pac-codepages` |
| `--pac-secondary-codepage:<page>` | PAC | Code page for lines in another script (e.g. `Cyrillic` for the Russian lines of a Hebrew file); those lines are flagged "secondary code page". Reading detects it automatically |
| `--ebu-header-file:<file>` | EBU STL | Reuse the GSI header block from an existing `.stl` file |
| `--dcinema-font:<file>` | D-Cinema SMPTE MXF (`dcinemasmpte2014mxf`) | Font (`.ttf`/`.otf`) embedded in the track file under the `LoadFont` `urn:uuid` (required) |
| `--reel-duration:<hh:mm:ss:ff>` | D-Cinema SMPTE MXF (text and png) | Reel (picture) length at the output frame rate. Every asset of a DCP reel must have it, so set it to the picture's length; default ends the track at the last subtitle |
| `--plaintext-merge` | Plain text (`txt`) | Merge all subtitles into one space-separated block (no blank lines). Takes precedence over the two options below |
| `--plaintext-unbreak` | Plain text (`txt`) | Unbreak each subtitle, joining its lines into one |
| `--plaintext-no-blank-line` | Plain text (`txt`) | Do not put a blank line between subtitles (default keeps it) |

### Image output styling

When rendering a text subtitle to an image-based target (Blu-Ray `sup`, VobSub, BDN-XML, DOST, FCP / Final Cut Pro + image, D-Cinema, images-with-time-code, WebVTT thumbnails), these options control how the text is drawn. `<i>`, `<b>`, and `<font color=...>` tags in the subtitle text are honored. The same values can be set in a `--settings` JSON file's `exportImages` section (see [Settings JSON](#settings-json)); CLI flags win over the JSON.

| Option | Description |
|---|---|
| `--font-name:<name>` | Font family (default: `Arial`) |
| `--font-size:<pt>` | Font size in points (default: `50`) |
| `--font-color:<color>` | Text colour (default: `white`) |
| `--font-bold` | Render text bold |
| `--outline-color:<color>` | Outline colour (default: `black`) |
| `--outline-width:<px>` | Outline width (default: `2.5`; `0` disables) |
| `--shadow-color:<color>` | Shadow colour (default: `black`) |
| `--shadow-width:<px>` | Shadow width (default: `0` = off) |
| `--background-color:<color>` | Background box colour, e.g. `black` or `#B4000000` (semi-transparent black). Implies `--box-type:one-box` unless `--box-type` is given |
| `--background-corner-radius:<px>` | Corner radius of the background box (default: `0`) |
| `--box-type:<type>` | `none` (default) \| `one-box` \| `box-per-line` |
| `--box-padding:<px>` | Box padding: one value for all sides, or `left,right,top,bottom` (default: `5,5,3,3`) |
| `--line-spacing:<percent>` | Extra gap between lines as percent of line height (default: `0`) |
| `--alignment:<pos>` | Screen position: `bottom-center` (default), `top-left`, `middle-right`, ... |
| `--content-alignment:<align>` | Multi-line text justification: `left` \| `center` (default) \| `right` \| `from-alignment` (follow the `{\anX}` tag) |
| `--bottom-top-margin:<px>` | Vertical screen-edge margin (default: 5% of height) |
| `--left-right-margin:<px>` | Horizontal screen-edge margin (default: 5% of width) |
| `--override-position:<x\|y\|xy>` | Image → image only (DVB-sub, PGS, VobSub pass-through): ignore the source bitmap position on that axis and place it by `--alignment` and the margins instead. The other axis keeps the source position. Matches SE4's transport-stream "override original X/Y position" |
| `--full-frame` | Draw each subtitle onto a frame-sized image instead of one cropped to the text. Only `fcpimage` and `bluraysup` use it; other image targets warn and ignore it |
| `--full-frame-background-color:<color>` | Background of the full frame image (default: `transparent`) |
| `--no-assa-styles` | ASSA/SSA input: draw every line with these options instead of its own style from the file |
| `--mode-3d:<mode>` | Draw each subtitle for frame-packed 3D video, once per eye: `none` (default) \| `half-side-by-side` (`sbs`) \| `half-top-bottom` (`tab`). Works for text → image and image → image; D-Cinema warns and ignores it |
| `--depth-3d:<px>` | 3D depth, -100 to 100 (default: 0): positive brings the subtitle out of the screen, negative pushes it back. D-Cinema writes it as the image's Z-position |
| `--plane-3d:<file.ofs>` | A 3D Blu-ray's 3D-Plane (OFS file from BD3D2MK3D or OFSExtractor): each subtitle gets the disc's depth for the frames it is shown on. `--depth-3d` is used where the 3D-Plane has none. Needs `--mode-3d` |

Colours accept hex (`#AARRGGBB`, `#RRGGBB`, with or without `#`) or a colour name (`white`, `black`, `yellow`, ...).

**ASSA styles.** ASSA/SSA input is drawn with each line's own style from the file - font, size, colours, outline, shadow, box (BorderStyle 3/4), alignment, margins, scale, spacing and angle - so the font, colour, outline, box, alignment and margin options above do not apply to it. Override tags in the text still win over the style. `--no-assa-styles` (or `"useAssaStyles": false` in the settings JSON) draws it with the options instead, as before.

**Full frame** (`--full-frame`) draws the subtitle onto a canvas the size of the video frame, using the alignment and margins to place it there, so every image can be dropped on an editing timeline at 0,0 instead of being positioned one by one. It matches the "Full frame image" checkbox in the export dialog, and applies to `fcpimage` and `bluraysup` only. The background is transparent unless `--full-frame-background-color` says otherwise, so the images sit on a track above the video.

**3D** (`--mode-3d`) matches the "3D" option in the export dialog (SE4's 3D export). A half side-by-side or half top/bottom video holds a squeezed view per eye, so the subtitle is squeezed the same way and drawn once in each view, where the alignment, margins or `{\pos}` would put it. `--depth-3d` moves the two copies apart. With an image source (`.sup`, VobSub, DVB-sub, ...) it turns a 2D track into a 3D one, keeping each subtitle's position.

A 3D Blu-ray's subtitle track is flat: the player moves it by a depth stored for every frame, in the track's 3D-Plane. `--plane-3d` reads that 3D-Plane from an `.ofs` file, so each subtitle stands where the disc puts it. A subtitle gets the depth nearest to the viewer during its frames. The offsets are in pixels of the 1920 wide Blu-ray view, scaled to `--resolution` and halved for half side-by-side.

```bash
# SRT → UHD Blu-Ray sup with a semi-transparent black background box (SE4-style)
seconv movie.srt bluraysup --resolution:3840x2160 --background-color:"#B4000000"

# Custom font, bold, box per line
seconv movie.srt bluraysup --font-name:Verdana --font-size:60 --font-bold --box-type:box-per-line

# Final Cut Pro + image, one frame-sized png per subtitle
seconv movie.srt fcpimage --full-frame

# 2D Blu-ray sup → half side-by-side 3D Blu-ray sup, standing slightly out of the screen
seconv movie.sup bluraysup --mode-3d:half-side-by-side --depth-3d:4 --output-filename-append:.3d

# 3D Blu-ray subtitle track → half side-by-side sup, at the disc's own depth (tsMuxeR: "3d-plane: 2")
seconv track.sup bluraysup --mode-3d:half-side-by-side --plane-3d:3D-Plane-02.ofs --output-filename-append:.3d
```

### Containers / tracks

`seconv` automatically extracts subtitle tracks from container files:

| Extension | Sources |
|---|---|
| `.mkv`, `.mks`, `.webm` | Matroska text tracks (S_TEXT/UTF8, SSA, ASS, HDMV/TEXTST) and image tracks (S_HDMV/PGS via OCR) |
| `.mp4`, `.m4v`, `.m4s`, `.3gp`, `.mov`, `.m4a`, `.m4b`, `.cmaf` | MP4 text tracks and WebVTT VTTC |
| `.mcc` | MacCaption 1.0 |
| `.ts`, `.m2ts`, `.mts` | Transport stream — teletext (no OCR) and DVB-sub (via OCR) |
| `.sup` | Blu-Ray sup (via OCR) |
| `.sub`, `.idx` | VobSub (via OCR) — pass either file of the pair; the companion is found automatically. A `.sub` with no `.idx` is read with its stream timing and a default palette |
| `.avi`, `.divx` | XSUB / DivX subtitles (via OCR) |
| `.mxf` | MXF timed-text essences (TTML, SRT, …; auto-detected per essence). Image essences are not extracted |

When a container has multiple usable tracks, one output file is written per track with the track's language code as a suffix:

```
movie.mkv → movie.eng.srt
            movie.deu.srt
            movie.fra.srt
```

If two tracks share a language, the track number is added: `movie.#3.eng.srt`.

An AVI stream header carries no language, so a multi-stream `.avi` names its outputs after the stream number instead (`movie.xsub_track1.srt`, `movie.xsub_track2.srt`); `--track-number` takes those same AVI stream numbers.

| Option | Description |
|---|---|
| `--track-number:<list>` | Comma-separated track numbers to keep |
| `--forced-only` | Select only container tracks marked forced. Use `--forced-cues` for individual cues |
| `--forced-cues:<all\|only\|both>` | For image sources such as Blu-ray SUP, VobSub and MKV PGS, select cues by their individual forced flags. `all` (default) writes every cue, `only` writes forced cues to e.g. `name.forced.sup`, and `both` writes both files. Image-to-image conversion skips OCR. If no cues are forced, the forced file is skipped with a warning |
| `--teletext-only` | TS: skip DVB-sub OCR (teletext only) |
| `--teletext-only-page:<n>` | TS: extract only this teletext page |

### OCR

| `--ocr-engine` | Type | Setup |
|---|---|---|
| `tesseract` *(default)* | Subprocess | Install Tesseract (`apt install tesseract-ocr`, `brew install tesseract`, or the Windows installer); ensure it is on `PATH`. Pass `--ocr-language` as ISO 639-2 (`eng`, `deu`, `spa`, …). |
| `nocr` | In-process | Built-in nOCR matcher. Required: `--ocr-db:<path-to-Latin.nocr>`. |
| `binaryocr` *(alias: `binary`)* | In-process | Built-in BinaryOCR matcher (different accuracy profile, similar speed). Required: `--ocr-db:<path-to-Latin.db>`. |
| `ollama` | HTTP | Local Ollama server with a vision-capable model (e.g. `llama3.2-vision`, `qwen2.5vl`). Configure via `--ollama-url` (default `http://localhost:11434/api/chat`) and `--ollama-model` (default `llama3.2-vision`). Pass `--ocr-language` as a human name like `English`. |
| `llamacpp` *(aliases: `llama.cpp`, `llama`)* | HTTP | llama.cpp with a curated OCR vision model (best-first: GLM-OCR, LFM3-VL 2B, LightOnOCR-3 4B, PaddleOCR-VL, HunyuanOCR 1.5, QARI-OCR 0.2.2.1 (Arabic), LightOnOCR-3 0.8B). With no `--ocr-url`, seconv finds `llama-server` (SE data folder next to seconv, installed SE data folder, then `PATH`) and an OCR model — the first model in that order that is installed, unless `--ocr-model` names one — starts the server on a free loopback port, and stops it at exit. seconv never downloads engines/models — install them via the SE UI's OCR window (engine "llama.cpp") or point `--ocr-url` at a running server. Pass `--ocr-language` as a human name like `English`. |
| `paddle` *(alias: `paddleocr`)* | Subprocess | Install via `pip install paddleocr` (3.7 or newer, for the PP-OCRv6 models); ensure the `paddleocr` binary is on `PATH`. Pass `--ocr-language` as a short code (`en`, `de`, …). Images are OCR'ed in batches: the prepared images of a file are written to a folder and one `paddleocr` process reads the whole folder, so the roughly twenty-second model load is paid once per file rather than once per image. |
| `applevision` *(alias: `apple-vision`)* | In-process (macOS only) | macOS's built-in Vision framework — the same recognizer as the GUI's "Apple Vision" engine. Nothing to install. Pass `--ocr-language` as a Vision tag (`en-US`, `de-DE`, `zh-Hans`, …; default `en-US`); `de`, `deu` and `German` are mapped to the matching tag too. `seconv list-ocr-engines --json` lists the tags this Mac supports. |

| Option | Description |
|---|---|
| `--ocr-engine:<engine>` | `tesseract` (default) \| `nocr` \| `binaryocr` \| `ollama` \| `llamacpp` \| `paddle` \| `applevision` |
| `--ocr-language:<lang>` | Tesseract: ISO 639-2 (`eng`, `deu`); Paddle: short (`en`); Ollama/llama.cpp: human (`English`); Apple Vision: Vision tag (`en-US`) |
| `--ocr-db:<path>` | OCR database file: `.nocr` for `nocr`, `.db` for `binaryocr` (required for both) |
| `--dictionary-folder:<path>` | Folder with Hunspell dictionaries + `*_OCRFixReplaceList.xml`; enables the "Fix common OCR errors" pass of `--fix-common-errors` (English is bundled, so this is only needed for other languages) |
| `--ocr-auto-detect-assa-alignment` | Add an ASSA alignment tag from where each subtitle image sits in the video frame — the same logic as **Auto-detect ASSA alignment** in the OCR window. The frame is divided into a 3×3 grid: a caption at the top centre gets `{\an8}`, a sign at the left edge `{\an4}`, and so on; bottom-centre is the default and gets no tag. A tall image holding a few short lines placed apart (one at the top, one at the bottom) is tagged per line and written as separate subtitles with the same time codes. Sources that do not report a frame size (MP4 VobSub) are left untagged. Ignored with `--time-codes-only`. |
| `--ollama-url:<url>` | Default `http://localhost:11434/api/chat`. A bare `host:port` is completed to `http://host:port/api/chat` |
| `--ollama-model:<model>` | Default `llama3.2-vision` |
| `--ocr-model:<model>` | llama.cpp OCR model: the file name of a model in the llama.cpp models folder - curated (e.g. `GLM-OCR-Q8_0.gguf`) or your own vision model with its `mmproj` sidecar next to it - or a full path to a `.gguf` with its `mmproj` sidecar next to it. Default: the first downloaded OCR model. |
| `--ocr-url:<url>` | llama.cpp: endpoint of an already-running `llama-server` (a bare `host:port` is completed to `/v1/chat/completions`); skips the local auto-start. |
| `--ocr-prompt:<text\|file>` | Prompt for the prompt-driven OCR engines (`llamacpp`, `ollama`); rejected for the others. `{language}` is replaced with `--ocr-language`. A value that names an existing file, or ends in `.txt`/`.prompt`/`.md`, is read from that file; inline text gets `\n`/`\r`/`\t` unescaped. Default: the same prompt as the SE OCR window, except that the LFM vision models (LFM3-VL) get their own tuned prompt unless `--ocr-prompt` is given. |
| `--ocr-retries:<n>` | `llamacpp`/`ollama` only: times an image request is sent again when the server is busy (429, 502, 503 - llama-server answers 503 while it is still loading the model - 504, 408) or the connection drops, 0-100 (default 3; `0` turns retrying off). Before, one such reply failed the whole file. A refused connection, an unknown host and a timeout are not retried. |
| `--ocr-retry-delay:<seconds>` | `llamacpp`/`ollama` only: longest wait between retries, 0-3600 (default 10). The waits grow 5, 15, 45... seconds up to this; a `Retry-After` header from the server wins. |
| `--time-codes-only` | Image sources (`.sup`, VobSub `.sub`/`.idx`, MKV PGS/VobSub, MP4 VobSub, TS DVB-sub, AVI XSUB) → text format with time codes only and empty text. **Skips OCR entirely** — no OCR engine required. Ignored for text inputs and image output targets. |
| `--no-vobsub-isolate-colors` | Disable VobSub OCR colour isolation, which is **on by default**. Isolation rebuilds each subpicture as a crisp black-on-white bitmap via histogram-based colour analysis — the most frequent opaque colour (the glyph fill) becomes black and the gray outline / anti-alias colours collapse into the white background, which helps on discs whose outlines otherwise melt adjacent characters together (`Yuri` → `Yurl`). Pass this flag to OCR the raw palette instead. Ignored for non-VobSub sources and with `--time-codes-only`. |
| `--no-pgs-isolate-colors` | Disable PGS / DVB-sub OCR colour isolation, which is likewise **on by default** — except for `applevision`, which always reads the original images (binarising costs Vision umlauts and trailing punctuation, and the GUI does not binarise for it either), and for `nocr` / `binaryocr`, which split letters on the original image's transparency and cannot segment the opaque isolated bitmap. |

> **OCR database files are not bundled with `seconv`.** The `nocr` and `binaryocr` engines need a `.nocr` or `.db` file passed via `--ocr-db`. Sources:
>
> - If you have the desktop UI installed: `%AppData%\Subtitle Edit\OCR\` (Windows) or `~/.config/Subtitle Edit/OCR/` (Linux/macOS).
> - From the repo: [`Ocr/Latin.nocr`](https://github.com/SubtitleEdit/subtitleedit/raw/main/Ocr/Latin.nocr) and [`Ocr/Latin.db`](https://github.com/SubtitleEdit/subtitleedit/raw/main/Ocr/Latin.db).
> - Other languages: download from the SE UI (Tools → "OCR with nOCR" / BinaryOCR → download).

Run `seconv list-ocr-engines` for the per-engine installation-status table.

Long OCR runs report progress as images *finished* of the current source (per PID for TS
DVB-sub, per track for MKV). On a terminal this rewrites a single line - `  OCR 42/345 (12%)...`;
when stdout is a pipe or a file it prints one plain line per 10% instead, so a log of a
5000-image run holds ten lines rather than one endless one. Auto-translate reports the same way
(`  Translated 42/345 (12%)...`). Both are suppressed by `--quiet` and `--json`.

```bash
# Tesseract
seconv movie.sup subrip --ocr-engine:tesseract --ocr-language:eng

# nOCR (no external dependency)
seconv movie.sup subrip --ocr-engine:nocr --ocr-db:"C:\Users\me\AppData\Roaming\Subtitle Edit\Ocr\Latin.nocr"

# BinaryOCR
seconv movie.sup subrip --ocr-engine:binaryocr --ocr-db:"C:\Users\me\AppData\Roaming\Subtitle Edit\Ocr\Latin.db"

# llama.cpp — auto-starts a local llama-server with a downloaded OCR model
seconv movie.sup subrip --ocr-engine:llamacpp
seconv movie.sup subrip --ocr-engine:llamacpp --ocr-model:GLM-OCR-Q8_0.gguf
seconv movie.sup subrip --ocr-engine:llamacpp --ocr-url:http://127.0.0.1:8080

# Override the OCR prompt (inline or from a file); {language} = --ocr-language
seconv movie.sup subrip --ocr-engine:llamacpp --ocr-language:German \
  --ocr-prompt:"Identify the number of lines, then extract the text of each line exactly as written. The language is {language}."
seconv movie.sup subrip --ocr-engine:llamacpp --ocr-prompt:my-ocr-prompt.txt

# Apple Vision (macOS) — nothing to install
seconv movie.sup subrip --ocr-engine:applevision
seconv movie.sup subrip --ocr-engine:applevision --ocr-language:de-DE

# MKV with image (PGS or VobSub) tracks — OCR runs automatically
seconv movie.mkv subrip --ocr-engine:tesseract --ocr-language:eng
seconv "*.mkv" subrip --input-folder:"$HOME/Movies" --ocr-engine:applevision   # a whole folder on a Mac

# AVI with XSUB (DivX) subtitles — OCR runs automatically
seconv movie.avi subrip --ocr-engine:tesseract --ocr-language:eng

# VobSub .sub + .idx pair — the .idx companion is auto-detected
seconv movie.sub subrip --ocr-engine:tesseract --ocr-language:eng

# Transport-stream teletext (no OCR needed)
seconv broadcast.ts subrip

# Time codes only — extract timing with no OCR (empty text); works for any image source
seconv movie.sup subrip --time-codes-only
seconv movie.sub subrip --time-codes-only
```

### Auto-translate

`--translate-to:<language>` machine-translates each file as part of the conversion (after OCR for image sources, before the cleanup operations). Languages are given as a code or English name (`de`, `German`, `da`, `Danish`, …); the source language is auto-detected per file unless `--translate-from` is set.

Translated output is named with the target language code — `way.srt --translate-to:zh-CN` writes `way.zh-CN.srt` (for container tracks the target code replaces the track's own language suffix, since the content leaves in the target language). An explicit `--output-filename` is used as-is, and `--no-language-suffix` keeps the plain name (`way.srt`) — combine it with `--overwrite` to translate a file in place.

| Option | Description |
|---|---|
| `--translate-to:<lang>` | Target language — enables translation |
| `--translate-from:<lang>` | Source language (default: auto-detect per file) |
| `--translate-engine:<engine>` | `llamacpp` (default) \| `llamacpp-advanced` \| `ollama` \| `ollama-advanced` \| `lmstudio` \| `lmstudio-advanced` \| `openai-compatible` \| `openai-compatible-advanced` \| `libretranslate` \| `nllb-serve` \| `nllb-api` \| `deepl`. The `-advanced` engines translate in batches with context, see [Advanced local engines](#advanced-local-engines). |
| `--translate-url:<url>` | Endpoint of an already-running translate server. For `llamacpp` this skips the local server auto-start; a bare `host:port` is completed to `/v1/chat/completions`. |
| `--translate-model:<model>` | `ollama`/`lmstudio`/`openai-compatible` and their `-advanced` variants: model name (required for `ollama-advanced`). `llamacpp`/`llamacpp-advanced`: a `.gguf` file name from the models folder or a full path (default: the first installed translate model; the advanced engine skips completion-only models). |
| `--translate-api-key:<key>` | API key. Optional for `llamacpp` / `ollama` / `lmstudio` / `openai-compatible` and their `-advanced` variants: sent as a Bearer token, for a server that asks for one (`llama-server --api-key`, an LM Studio API token, Ollama's hosted models, a reverse proxy). `llamacpp` and `llamacpp-advanced` take it only together with `--translate-url`, since the server seconv starts itself has no key. Required for `deepl` (a free-tier `:fx` key is routed to `api-free.deepl.com`, a Pro key to `api.deepl.com`). `--translate-url` overrides the DeepL endpoint (default `https://api-free.deepl.com/`) or the OpenAI-compatible endpoint (default `http://localhost:8000/v1/chat/completions`). |
| `--translate-prompt:<text\|file>` | Prompt for `llamacpp` / `ollama` / `lmstudio` / `openai-compatible`, and the system prompt of the advanced engines — inline text or a path to a text file. See [Custom prompt](#custom-prompt) below. |
| `--translate-batch-size:<n>` | Advanced engines: subtitle lines per request, 1-50 (default 10). See [Advanced local engines](#advanced-local-engines). |
| `--translate-history:<n>` | Advanced engines: already-translated lines sent as context before each batch, 0-50 (default 12). |
| `--translate-synopsis:<text\|file>` | Advanced engines: what the content is about (genre, setting, tone), included in every request. Inline text or a path to a text file. |
| `--translate-glossary:<text\|file>` | Advanced engines: terms to translate exactly as given, one `source term = translation` per line. Inline text (`\n` = line break) or a path to a text file. |
| `--translate-formality:<value>` | Advanced engines: `default` \| `formal` \| `informal` — adds an instruction to use e.g. German "Sie" or "du". |
| `--translate-keep-line-breaks[:false]` | Advanced engines: ask the model to keep the number of physical lines per cue, repair straightforward mismatches, and ask again for a cue with one speaker per line that came back with fewer lines. On by default. |
| `--translate-request-json:<json\|file>` | Advanced engines: extra request body fields as one JSON object, inline (starting with `{`) or the path to a `.json` file, merged into every request last so they win over seconv's own fields; a `null` value removes a field. `messages` and `response_format` cannot be set. See [Advanced local engines](#advanced-local-engines). |
| `--translate-retries:<n>` | Times a request that failed with a busy server (429, 502, 503, 504, 408) or a dropped connection is sent again before the file fails, 0-100 (default 5; `0` turns retrying off). Each retry prints a line. A refused connection, an unknown host and a timeout are not retried. |
| `--translate-retry-delay:<seconds>` | Longest wait between retries, 0-3600 (default 60). The waits grow 5, 15, 45... seconds up to this, so a short rate-limit burst clears fast while a server that stays down gets the full delay. A `Retry-After` header from the server wins (up to 10 minutes). |

**llama.cpp (default engine).** With no `--translate-url`, seconv runs a local `llama-server` for you: it looks for the binary in Subtitle Edit's data folder (`llama.cpp` next to `seconv`, then `%AppData%\Subtitle Edit\llama.cpp` / `~/Library/Application Support/Subtitle Edit/llama.cpp` / `~/.config/Subtitle Edit/llama.cpp`) and falls back to `llama-server` on `PATH`. The server is started on a free localhost port with the model's correct chat-template flags and stopped again when seconv exits. Models resolve against the data folder's `models` subfolder.

> **seconv never downloads engines or models** (same policy as Tesseract/PaddleOCR). Get llama.cpp + a translation model in one of these ways:
>
> - Run auto-translate with llama.cpp once in the Subtitle Edit UI (Tools → Auto-translate → llama.cpp) — it downloads both into the data folder that seconv probes.
> - Install llama.cpp yourself (`brew install llama.cpp`, `winget install ggml.llamacpp`, or a [GitHub release](https://github.com/ggml-org/llama.cpp/releases)) and drop a `.gguf` translation model (e.g. [TranslateGemma](https://huggingface.co/SandLogicTechnologies/translategemma-4b-it-GGUF)) into the models folder, or pass it via `--translate-model:<path.gguf>`.
> - Point `--translate-url` at any llama-server you already have running.

```bash
# Translate to German via a local llama.cpp server (started and stopped automatically)
seconv movie.srt subrip --translate-to:de

# Specific source language and model
seconv movie.srt subrip --translate-from:en --translate-to:da --translate-model:translategemma-4b_Q4_K_M.gguf

# Already-running llama-server (local or remote)
seconv movie.srt subrip --translate-to:de --translate-url:http://192.168.1.10:8080

# The same, for a llama-server started with --api-key
seconv movie.srt subrip --translate-to:de --translate-url:http://192.168.1.10:8080 --translate-api-key:<key>

# Ollama
seconv movie.srt subrip --translate-to:da --translate-engine:ollama --translate-model:gemma2

# Rapid-MLX on Apple Silicon (rapid-mlx serve <model>) listens on the default URL
seconv movie.srt subrip --translate-to:de --translate-engine:openai-compatible --translate-model:<model>

# Any OpenAI-compatible API (vLLM, Together, ...)
seconv movie.srt subrip --translate-to:de --translate-engine:openai-compatible --translate-url:https://api.example.com/v1 --translate-api-key:<key> --translate-model:<model>

# DeepL
seconv movie.srt subrip --translate-to:de --translate-engine:deepl --translate-api-key:<key>

# OCR a Blu-Ray sup and translate the result in one pass
seconv movie.sup subrip --ocr-engine:tesseract --ocr-language:eng --translate-to:de
```

`openai-compatible` asks the model to skip thinking (`chat_template_kwargs.enable_thinking=false`),
retries without that field if the server rejects it, and stops with an error when a reply has only
thinking and no translation. See
[Thinking models](../features/auto-translate.md#thinking-models-openai-compatible-api).

#### Custom prompt

`--translate-prompt` is the command-line equivalent of the prompt field the GUI offers for the
local-LLM engines (see [Prompts: chat models and completion models](../features/auto-translate.md#prompts-chat-models-and-completion-models)).
It applies to `llamacpp`, `ollama`, `lmstudio` and `openai-compatible`, and to the advanced engines
as their system prompt (`{0}`/`{1}` only, see [Advanced local engines](#advanced-local-engines));
the translation services (`libretranslate`, `nllb-serve`, `nllb-api`) have no prompt, and passing
it to them is an error rather than a silent no-op.

The same placeholders as in the GUI are substituted: `{0}` = source language, `{1}` = target
language (both as English names, e.g. `English` / `German`). A prompt that also contains `{2}` is a
*completion template*: the subtitle text is placed at `{2}` and the filled-in block is sent as-is,
which is what raw-completion translation models such as MiLMMT-46 are trained on.

The value is either inline text or the path to a text file. Reading from a file is the practical way
to pass a multi-line completion template; in inline text `\n` (also `\r`, `\t`, `\\`) is unescaped, so
a short template still fits on one command line.

The two are told apart by shape: an existing file is always read, and so is a value that *looks*
like a path — no spaces, or a `.txt` / `.prompt` / `.md` extension. A path-shaped value that does not
exist is an error, so a typo (`--translate-prompt:prompts/mine.tmpl`) fails immediately instead of
being handed to the model as the prompt and quietly mistranslating the whole batch. Prompt text is
recognised by containing a space, a line break, or a `{0}`/`{1}`/`{2}` placeholder — which every
real prompt does.

```bash
# Inline instruction prompt
seconv movie.srt subrip --translate-to:de \
  --translate-prompt:"Translate from {0} to {1}. Keep the line breaks. Use informal address. Output only the translation:"

# Completion template, inline
seconv movie.srt subrip --translate-to:da --translate-prompt:"Translate this from {0} to {1}:\n{0}: {2}\n{1}:"

# The same, from a file (recommended for anything multi-line)
seconv movie.srt subrip --translate-to:da --translate-prompt:milmmt.prompt

# Ollama / LM Studio take the same option
seconv movie.srt subrip --translate-to:da --translate-engine:ollama --translate-model:gemma2 \
  --translate-prompt:my-prompt.txt
```

Precedence for `llamacpp`, highest first: `--translate-prompt`, then a curated model's own trained
prompt (MiLMMT-46, Hy-MT3 — applied automatically when that model is selected), then
`tools.llamaCppPrompt` from a `--settings` file, then the built-in default. `--translate-prompt`
deliberately overrides the curated template too: an option given on the command line must never be
a no-op. `ollama` and `lmstudio` have no per-model template, so it is simply
`--translate-prompt` > `--settings` > built-in default.

`--verbose` prints the prompt as the engine sends it, once per language pair (the source language is
detected per file): for the advanced engines the complete system prompt, which is the instructions
plus the keep-line-breaks sentence, formality, synopsis, glossary and protocol paragraph that the
prompt field never shows; for the other LLM engines the filled template with `<text>` where the
subtitle text goes. Nothing is printed under `--quiet` or `--json`.

#### Advanced local engines

`llamacpp-advanced`, `ollama-advanced` and `lmstudio-advanced` are the command-line form of the GUI's
*llama.cpp advanced*, *Ollama advanced* and *LM Studio advanced* engines (see
[Auto Translate: Advanced Local Engines](../features/auto-translate-advanced.md)). Instead of one
request per line or merged block, they send numbered batches of lines together with a rolling
history of the lines already translated, plus an optional synopsis, glossary and formality, and
require a schema-constrained JSON reply so every line stays in place. That is what keeps names,
terms and tone consistent across a whole file. It needs an instruction-tuned chat model: the
completion-only MiLMMT models are refused (use them with `llamacpp`).

| Option | Description |
|---|---|
| `--translate-batch-size:<n>` | Lines per request, 1-50 (default 10). An invalid reply is retried once, then the batch is halved. |
| `--translate-history:<n>` | Already-translated lines sent as context before each batch, 0-50 (default 12). |
| `--translate-synopsis:<text\|file>` | What the content is about (genre, setting, tone), included in every request. Inline text or a path to a text file. |
| `--translate-glossary:<text\|file>` | Terms to translate exactly as given, one `source term = translation` per line. Inline text (`\n` = line break) or a path to a text file. |
| `--translate-formality:<value>` | `default` \| `formal` \| `informal` — adds an instruction to use e.g. German "Sie" or "du". |
| `--translate-keep-line-breaks[:false]` | Ask the model to keep the number of physical lines per cue, repair straightforward layout mismatches, and ask again, on its own, for a cue with one speaker per line that came back with fewer lines (the GUI's "Keep line breaks" switch). On by default, also when the `--settings` file leaves `keepLineBreaks` out; `:false` turns all three off. |
| `--translate-request-json:<json\|file>` | Extra request body fields as one JSON object (inline, or a `.json` file), merged into every request last so they win: provider switches the options above do not know, e.g. a reasoning on/off field. A `null` value removes seconv's field. `messages` and `response_format` cannot be set. |

To enable whole-subtitle context, set `wholeSubtitleAsContext` to `true` under
`tools.llamaCppAdvanced` in your `--settings` JSON file. This overrides
`historyPairs` (including `--translate-history`) and `followingLines`. Each
request uses the nearest already-translated lines before the batch and source
lines after it that fit within `maxContextCharacters`. With
`maxContextCharacters` set to `0`, the budget is half of `contextSize`, expressed
in characters.

`--translate-request-json` carries the fields a provider needs that no option covers. The object is written into
every request last, so its fields win over seconv's own (`temperature`, `max_tokens`, `cache_prompt`, ...), and a
`null` removes a field a server rejects. Two fields are refused: `messages`, which the prompt options build, and
`response_format`, which the engine steps down from json_schema to json_object to none itself when a server
rejects one. Nothing is unescaped in the value: pass it as JSON, or point at a file. The same object can be set as
`tools.llamaCppAdvanced.requestJson` in a `--settings` file.

```bash
# llama.cpp sampling fields the options do not cover
seconv movie.srt subrip --translate-to:en --translate-engine:llamacpp-advanced --translate-request-json:"{\"top_k\": 40, \"min_p\": 0.05}"

# drop seconv's token cap for a server that sets its own
seconv movie.srt subrip --translate-to:en --translate-engine:lmstudio-advanced --translate-request-json:"{\"max_tokens\": null}"

# from a file; a value that does not start with { is a path
seconv movie.srt subrip --translate-to:en --translate-engine:llamacpp-advanced --translate-request-json:extra.json
```

`--translate-prompt` replaces the built-in system prompt for these engines (`{0}` = source language,
`{1}` = target language; no `{2}`, the lines travel in the request as JSON). The options are read
like `--translate-prompt`: a value with no spaces, or ending in `.txt`/`.prompt`/`.md`, is a file
path, so write an inline glossary with spaces around the `=`. Passing them to any other engine is an
error.

`llamacpp-advanced` finds and starts `llama-server` exactly like `llamacpp`, with the engine's larger
default context (16384 tokens) so history, synopsis and glossary fit. `--translate-model` picks the
`.gguf` as for `llamacpp`; the default is the first installed chat model. `ollama-advanced` uses
Ollama's OpenAI-compatible endpoint (default `http://localhost:11434/v1/chat/completions`) and needs
`--translate-model`; `lmstudio-advanced` uses `http://localhost:1234/v1/chat/completions` and sends
`--translate-model` when given.

`openai-compatible-advanced` runs the same loop against any OpenAI-style chat-completions endpoint,
for example a hosted provider. It takes its URL, model and key like `openai-compatible`: the default
URL is `http://localhost:8000/v1/chat/completions`, and `--translate-model` and `--translate-api-key`
are sent when given (a hosted provider requires the model, a single-model server ignores it). It
leaves out the request fields only llama.cpp knows (`cache_prompt`, the thinking switch), which a
strict server rejects. In the GUI it is the "OpenAI Compatible API advanced" engine.

A model that reasons before it answers spends the reply budget on its thoughts, as reasoning tokens
count against `max_tokens`. When a reply runs out of tokens that way, `openai-compatible-advanced`
asks once more with a larger budget (four times the usual one, at least 2048 tokens) and keeps it for
the rest of the file. If the endpoint turns the larger budget down, because it is more than the model
may write, the usual one stays. A `max_tokens` you set yourself is not raised. To switch reasoning off
or lower it, pass the provider's own field with `--translate-request-json`, for example
`{"reasoning": {"enabled": false}}` on OpenRouter.

Some endpoints take the reply budget under another name or refuse a sampling field: OpenAI's own
reasoning models (the o-series, gpt-5) want `max_completion_tokens` in place of `max_tokens` and accept
only their default `temperature`. Swap the fields with
`--translate-request-json:"{\"max_tokens\": null, \"temperature\": null, \"max_completion_tokens\": 8000}"`.
A budget set this way is yours, so it is not raised either.

Every setting of the GUI's "Advanced..." dialog can also be set in a `--settings` file under
`tools.llamaCppAdvanced`, including the ones without an option (prompt, sampling, server context
size, extra server arguments). An option given on the command line wins over the file, and the file
over the dialog's defaults (`--translate-prompt` > `tools.llamaCppAdvanced.prompt` > built-in); a
`profiles` entry can carry e.g. a per-film synopsis. The regular engines ignore the section, so one
file serves both. The keys and defaults are listed under [Settings JSON](#settings-json).

```json
{
  "tools": {
    "llamaCppAdvanced": {
      "batchSize": 8,
      "historyPairs": 10,
      "synopsis": "A Scandinavian crime drama. Erik is a police detective.",
      "formality": "informal",
      "contextSize": 32768,
      "temperature": 0.2
    }
  }
}
```

```bash
# Batches of 8 with 10 lines of history, a synopsis and a glossary file, local llama-server
seconv movie.srt subrip --translate-to:de --translate-engine:llamacpp-advanced \
  --translate-batch-size:8 --translate-history:10 \
  --translate-synopsis:"A Scandinavian crime drama. Erik is a police detective." \
  --translate-glossary:terms.txt --translate-formality:informal

# Ollama (model required)
seconv movie.srt subrip --translate-to:de --translate-engine:ollama-advanced --translate-model:gemma4

# LM Studio on another machine
seconv movie.srt subrip --translate-to:de --translate-engine:lmstudio-advanced --translate-url:http://192.168.1.10:1234

# A hosted OpenAI-style endpoint, reasoning switched off with the provider's field
seconv movie.srt subrip --translate-to:de --translate-engine:openai-compatible-advanced \
  --translate-url:https://openrouter.ai/api/v1/chat/completions --translate-api-key:<key> --translate-model:<model> \
  --translate-request-json:"{\"reasoning\": {\"enabled\": false}}"
```

### Templates / replacements

| Option | Description |
|---|---|
| `--multiple-replace:<path>` | Multiple-replace rules applied per paragraph after operations. Accepts the legacy SE *MultipleSearchAndReplaceGroups* XML **and** the file the SE5 GUI exports from *Edit → Multiple replace → export* — either `.template` (JSON) or `.csv`. Supports case-insensitive, `CaseSensitive`, and `RegularExpression` rules; only active rules are applied. A cue the rules leave without text is deleted, as in Batch convert; a cue that was already empty is kept. The format is chosen by extension, then by content |
| `--custom-format:<path.xml>` | SE *CustomFormatItem* XML (use with `--format customtext`) |
| `--settings:<path.json>` | JSON file overlaying `Configuration.Settings` (general / tools / removeTextForHearingImpaired) plus image-output styling (exportImages). Optional `profiles` map for named overlays. The `tools` section also carries the auto-translate prompts (`llamaCppPrompt`, `ollamaPrompt`, `lmStudioPrompt`), so a `profiles` entry can hold a per-target-language prompt. `tools.llamaCppAdvanced` holds the advanced translate engines' settings (see [Advanced local engines](#advanced-local-engines)). `tools.ocrUseWordSplitList: true` lets *Fix common OCR errors* split run-together words via the word split list (off by default, as in the GUI, because it also splits valid words missing from the dictionary) |
| `--profile:<name>` | Selects a named overlay from the settings file's `profiles` map. Requires `--settings` |

#### Multiple-replace rule files

The quickest way to share rules between the GUI and `seconv`: in Subtitle Edit open **Edit → Multiple replace**, then **export** the rules as `.template` (JSON) or `.csv`, and pass that file to `--multiple-replace`. Both are read directly — no conversion needed.

```bash
seconv *.srt subrip --multiple-replace:my-rules.csv       # exported from the GUI
seconv *.srt subrip --multiple-replace:my-rules.template  # JSON export
seconv *.srt subrip --multiple-replace:fixes.xml          # legacy SE4 XML
```

CSV columns (a header row is recognised; `Type` is `CaseInsensitive` / `CaseSensitive` / `RegularExpression`):

```csv
Category,Find,ReplaceWith,Description,Active,Type
Demo,colour,color,,true,CaseInsensitive
Demo,"\bteh\b",the,,true,RegularExpression
```

The legacy XML shape is still accepted (its `SearchType` value `Normal` = the GUI's `CaseInsensitive`):

```xml
<?xml version="1.0" encoding="utf-8"?>
<MultipleSearchAndReplaceGroups>
  <Group>
    <Name>Demo</Name>
    <IsActive>true</IsActive>
    <Rules>
      <Rule>
        <Active>true</Active>
        <FindWhat>colour</FindWhat>
        <ReplaceWith>color</ReplaceWith>
        <SearchType>Normal</SearchType>
      </Rule>
      <Rule>
        <Active>true</Active>
        <FindWhat>\bteh\b</FindWhat>
        <ReplaceWith>the</ReplaceWith>
        <SearchType>RegularExpression</SearchType>
      </Rule>
    </Rules>
  </Group>
</MultipleSearchAndReplaceGroups>
```

#### Custom text format XML

```xml
<?xml version="1.0" encoding="utf-8"?>
<CustomFormatItem>
  <Name>JSON-ish</Name>
  <Extension>.json</Extension>
  <FormatHeader>{
  "lines": [</FormatHeader>
  <FormatParagraph>    {"start": "{start}", "end": "{end}", "text": "{text}"},</FormatParagraph>
  <FormatFooter>  ]
}</FormatFooter>
  <FormatTimeCode>hh:mm:ss.zzz</FormatTimeCode>
</CustomFormatItem>
```

```bash
seconv subs.srt customtext --custom-format:lines.xml
```

Available template tokens: `{title}`, `{number}`, `{start}`, `{end}`, `{duration}`, `{gap}`, `{text}`, `{text-line-1}`, `{text-line-2}`, `{actor}`, `{cps-comma}`, `{cps-period}`, `{text-length}`, `{bookmark}`, `{media-file-name}`, `{media-file-name-full}`, `{#lines}`, `{#total-words}`, `{#total-characters}`, `{tab}`. Time-code tokens accept `hh`/`h`, `mm`/`m`, `ss`/`s`, and `zzz`/`zz`/`z` for milliseconds (or `zzzzzzz...` for total milliseconds without breakdown).

#### Settings JSON

> **This is seconv's own schema — not the Subtitle Edit GUI's `Settings.json`.** The desktop app's settings file uses different key names (e.g. the GUI's `IsRemoveTextUppercaseLineOn` is `removeIfAllUppercase` here) and a different structure; feeding it to `--settings` won't do what you expect (unrecognized keys are ignored with a warning). To get a correct starter file, run **`seconv dump-settings`** — it prints this whole schema populated with the current libse defaults:
>
> ```bash
> seconv dump-settings > my-settings.json   # edit, then: --settings:my-settings.json
> ```

The keys and defaults below are exactly what `dump-settings` emits:

```json
{
  "general": {
    "subtitleLineMaximumLength": 43,
    "subtitleMinimumDisplayMilliseconds": 1000,
    "subtitleMaximumDisplayMilliseconds": 8000,
    "currentFrameRate": 23.976,
    "defaultFrameRate": 23.976,
    "minimumMillisecondsBetweenLines": 24,
    "maxNumberOfLines": 2,
    "mergeLinesShorterThan": 33,
    "subtitleMaximumCharactersPerSeconds": 25,
    "subtitleOptimalCharactersPerSeconds": 15,
    "subtitleMaximumWordsPerMinute": 400,
    "dialogStyle": "DashBothLinesWithSpace",
    "continuationStyle": "None"
  },
  "tools": {
    "mergeShortLinesMaxGap": 250,
    "mergeShortLinesOnlyContinuous": true,
    "llamaCppPrompt": "Translate from {0} to {1}, keep punctuation as input, keep line breaks exactly the same, do not censor the translation, give only the output without comments:",
    "ollamaPrompt": "Translate from {0} to {1}, keep punctuation as input, keep line breaks exactly the same, do not censor the translation, give only the output without comments or notes:",
    "lmStudioPrompt": "Translate from {0} to {1}, keep punctuation as input, keep line breaks exactly the same, do not censor the translation, give only the output without comments:",
    "ocrUseWordSplitList": false,
    "llamaCppAdvanced": {
      "batchSize": 10,
      "historyPairs": 12,
      "followingLines": 3,
      "maxContextCharacters": 0,
      "wholeSubtitleAsContext": false,
      "synopsis": "",
      "glossary": "",
      "formality": "Default",
      "keepLineBreaks": true,
      "requestJson": "",
      "prompt": "",
      "temperature": -1,
      "topP": -1,
      "topK": -1,
      "repeatPenalty": -1,
      "maxTokens": -1,
      "contextSize": 16384,
      "serverArguments": "",
      "serverArgumentsOnly": false
    }
  },
  "removeTextForHearingImpaired": {
    "removeTextBetweenBrackets": true,
    "removeTextBetweenParentheses": true,
    "removeTextBetweenCurlyBrackets": true,
    "removeTextBetweenQuestionMarks": true,
    "removeTextBetweenCustom": false,
    "removeTextBetweenCustomBefore": "\u00B6",
    "removeTextBetweenCustomAfter": "\u00B6",
    "removeTextBetweenOnlySeparateLines": false,
    "removeTextBeforeColon": true,
    "removeTextBeforeColonOnlyIfUppercase": true,
    "removeTextBeforeColonOnlyOnSeparateLine": false,
    "removeInterjections": false,
    "removeInterjectionsOnlyOnSeparateLine": false,
    "removeIfContains": false,
    "removeIfAllUppercase": false,
    "removeIfContainsText": "\u00B6",
    "removeIfOnlyMusicSymbols": true
  },
  "exportImages": {
    "fontName": "Arial",
    "fontSize": 50,
    "fontColor": "#FFFFFFFF",
    "isBold": false,
    "outlineColor": "#FF000000",
    "outlineWidth": 2.5,
    "shadowColor": "#FF000000",
    "shadowWidth": 0,
    "backgroundColor": "#00FFFFFF",
    "backgroundCornerRadius": 0,
    "boxType": "None",
    "boxPaddingLeft": 5,
    "boxPaddingRight": 5,
    "boxPaddingTop": 3,
    "boxPaddingBottom": 3,
    "lineSpacingPercent": 0,
    "isFullFrame": false,
    "fullFrameBackgroundColor": "#00FFFFFF",
    "mode3D": "None",
    "depth3D": 0,
    "alignment": "BottomCenter",
    "contentAlignment": "Center"
  }
}
```

The `exportImages` section styles text → image rendering (see [Image output styling](#image-output-styling) for the semantics); the equivalent CLI flags override it. Colours are emitted as `#AARRGGBB` (so `backgroundColor` / `fullFrameBackgroundColor` default to fully transparent, `#00FFFFFF`, and `boxType` to `None`); `boxType`, `mode3D`, `alignment`, and `contentAlignment` are emitted as enum names but also accept the CLI spellings (`one-box`, `half-sbs`, `bottom-center`, …). Two optional `exportImages` keys are read but not emitted: `bottomTopMargin` and `leftRightMargin` (pixels; default 5% of the frame height / width). The `tools` section holds the merge-short-lines settings, the auto-translate prompts and, under `llamaCppAdvanced`, the advanced translate engines' settings (see [Advanced local engines](#advanced-local-engines)): `formality` takes `default` | `formal` | `informal`, and a sampling value of `-1` leaves the override unset. Sampling then uses the curated model's values when available, otherwise the server's defaults, except that temperature falls back to `0.2` and `maxTokens` uses a batch-derived response cap. The `general` section mirrors `Configuration.Settings.General`; any key left out keeps the libse default. The profile-shaping values (`minimumMillisecondsBetweenLines`, `maxNumberOfLines`, `mergeLinesShorterThan`, `subtitleMaximumCharactersPerSeconds`, `subtitleOptimalCharactersPerSeconds`, `subtitleMaximumWordsPerMinute`, `dialogStyle`, `continuationStyle`) feed Fix common errors and the split/merge operations, so set them to reproduce an SE4 profile. `dialogStyle` and `continuationStyle` take the enum names (case-insensitive): `dialogStyle` ∈ `DashBothLinesWithSpace`, `DashBothLinesWithoutSpace`, `DashSecondLineWithSpace`, `DashSecondLineWithoutSpace`; `continuationStyle` ∈ `None`, `NoneTrailingDots`, `NoneTrailingEllipsis`, `OnlyTrailingDots`, `LeadingTrailingDots`, `LeadingTrailingEllipsis`, `LeadingTrailingDash`, … (see the Fix common errors continuation styles).

Keys that seconv does not recognize are ignored, so a settings file written for a newer version still applies everything this one understands — but they are listed in a warning, so a typo (or a key your seconv is too old to know) does not silently give you default output.

A `profiles` map (not emitted by `dump-settings`) adds named overlays with the same sections, selected with `--profile`:

```json
{
  "profiles": {
    "broadcast": {
      "general": { "subtitleMaximumDisplayMilliseconds": 6000 },
      "removeTextForHearingImpaired": { "removeInterjections": true }
    },
    "uhd": {
      "exportImages": { "fontSize": 100 }
    }
  }
}
```

```bash
seconv *.srt subrip --settings:my.json --profile:broadcast --remove-text-for-hi
```

### Verbosity

| Option | Description |
|---|---|
| `--quiet` / `-q` | Suppress per-file progress, the parameters table, and the OCR/translate progress lines; only print the final summary |
| `--verbose` / `-v` | Print extra diagnostic information, including full exception details (stack traces) on errors and, with `--translate-to`, the prompt the translate engine sends (see [Custom prompt](#custom-prompt)) |
| `--json` | Emit per-file results as JSON to stdout (suppresses Spectre output). Also accepted by every subcommand. Failures use the same envelope, so stdout is always one JSON document |

## Operations

Operations run after the structural transforms (offset, fps, change-speed, adjust-duration) in a fixed, sensible order regardless of where they appear on the command line. `--renumber` is applied after all of them:

| Option | Description |
|---|---|
| `--apply-duration-limits` | Apply duration limits |
| `--apply-min-gap[:<ms>]` | Enforce a minimum gap between paragraphs. Without a value, uses `minimumMillisecondsBetweenLines` from `--settings` (libse default: 24 ms) |
| `--balance-lines` | Balance line lengths |
| `--beautify-time-codes` | Beautify time codes |
| `--bridge-gaps:<ms>` | Bridge gaps shorter than N ms (extends previous end time) |
| `--convert-colors-to-dialog` | Convert colors to dialog |
| `--delete-first:<n>` | Delete first N entries |
| `--delete-last:<n>` | Delete last N entries |
| `--delete-contains:<word>` | Delete entries containing the given word |
| `--fix-common-errors` | Fix common subtitle errors (all 40 rules) |
| `--fix-common-errors-rules:<list>` | Run a subset of FCE rules (CSV; supports `all,-RuleId`) |
| `--fce-language:<code>` | Force the language for FCE language-gated rules (code or English name, e.g. `es` / `Spanish`); default: auto-detect from content |
| `--fix-rtl-via-unicode-chars` | Fix RTL via Unicode characters |
| `--merge-continuation-lines` | Merge lines that continue a sentence into the next line - the same rules as [Merge continuation lines](../features/merge-continuation-lines.md#what-counts-as-a-continuation) in the GUI, with every candidate merged |
| `--merge-continuation-lines-max-gap:<ms>` | Merge continuation lines: only merge lines less than N ms apart (default: 250, like Batch Convert) |
| `--merge-continuation-lines-max-chars:<n>` | Merge continuation lines: the two texts together must be shorter than N characters (default: `subtitleLineMaximumLength` × `maxNumberOfLines` from `--settings`, 86 with the libse defaults) |
| `--merge-same-texts` | Merge entries with same text |
| `--merge-same-time-codes` | Merge entries with same time codes |
| `--merge-short-lines` | Merge short lines |
| `--redo-casing` | Redo text casing |
| `--remove-formatting` | Remove **all** formatting tags |
| `--remove-formatting-rules:<list>` | Remove only some kinds of formatting (CSV; supports `all,-RuleId`) |
| `--remove-line-breaks` | Remove line breaks |
| `--remove-text-for-hi` | Remove text for hearing impaired. What is removed comes from `removeTextForHearingImpaired` in `--settings`; `removeInterjections` uses the built-in list for the detected language (da, de, en, es, et, fr, it, nb, nl, pl, sv) |
| `--remove-unicode-control-chars` | Remove Unicode bidi control characters (LRM, RLM, embeddings, overrides) and turn no-break spaces into spaces, like the UI command |
| `--reverse-rtl-start-end` | Reverse RTL start/end |
| `--split-long-lines` | Split long lines |

```bash
# Common cleanup pass
seconv *.srt subrip --remove-text-for-hi --merge-same-texts --split-long-lines --overwrite
```

#### `--apply-min-gap` vs `--fix-common-errors-rules:FixOverlappingDisplayTimes`

Both touch boundary timings but solve different problems:

- **`--apply-min-gap[:<ms>]`** walks every pair of adjacent paragraphs and, when the gap is shorter than `<ms>`, **shortens the previous cue's end time** to open it up. It does **not** move the next cue's start. Pairs are also **skipped** when shortening would drop the previous cue below `General.SubtitleMinimumDisplayMilliseconds` — so this is best-effort, not a hard guarantee. Use it for delivery specs (e.g. broadcast standards that ask for 2 frames between cues) while accepting that minimum-display-duration collisions are left alone.
- **`FixOverlappingDisplayTimes`** is one rule inside Fix Common Errors and only resolves cases where a paragraph's end > the next paragraph's start (a true overlap). It does *not* enforce a non-zero minimum gap once overlaps are gone.

In most batch pipelines `--apply-min-gap` is the better choice; reach for the FCE rule when you specifically want to keep the tight gaps the source already has and only repair true overlaps.

### FixCommonErrors rule selection

`--fix-common-errors` (no value) runs all 40 rules (39 fixes plus the `FixCommonOcrErrors` pass). Pass `--fix-common-errors-rules:<list>` to pick a subset — supplying that option implies `--fix-common-errors`.

```bash
seconv movie.srt subrip --fix-common-errors                                  # all rules
seconv movie.srt subrip --fix-common-errors-rules:FixCommas,FixMissingSpaces
seconv movie.srt subrip --fix-common-errors-rules:all,-FixDanishLetterI      # all except one
seconv movie.srt subrip --fix-common-errors --fce-language:es                # force the Spanish gate
seconv list-fce-rules                                                        # show rule IDs (marks language gates)
```

**Language-specific rules.** A few rules only make sense for one language and mirror the GUI's *Fix Common Errors* window, which only offers them when the detected language matches: `FixAloneLowercaseIToUppercaseI` (English), `FixDanishLetterI` (Danish), `FixSpanishInvertedQuestionAndExclamationMarks` (Spanish), and `FixTurkishAnsiToUnicode` (Turkish). `seconv list-fce-rules` marks each gated rule with its language in a *Language gate* column. These run **only when the language matches** — so e.g. the Spanish inverted-`¿` fix never lands on English content (issue #11037). This holds however the rule was selected: naming it in `--fix-common-errors-rules` picks it into the run but does **not** bypass the gate, which makes mixed-language batches safe (a Spanish rule in your rule set self-skips on the English and French files).

The language is auto-detected from the content. To force it:

- **`--fce-language:<code>`** forces the language used for *all* gated rules (and the OCR-fix pass). Use it when a genuinely Spanish/Danish/Turkish file mis-detects (e.g. it's too short), or to run a named language rule on content that would auto-detect as something else. Accepts a two-letter code, three-letter code, or English name (`es`, `spa`, `Spanish`); an unrecognized value warns and falls back to auto-detection.

**Rule selection is CLI-only.** The set of rules is chosen with `--fix-common-errors-rules`, not through the `--settings` JSON. The settings file shapes *how* the rules behave (line length, min gap, dialog/continuation style, CPS — see [Settings JSON](#settings-json)); it does not select which rules run.

**Opt-in rules.** `FixMisreadQuotes` can change correct text (British-style `'quotes'` become `"quotes"`), so it is not part of `all` — neither the `--fix-common-errors` default, `all`, nor a negation-only spec runs it. Name it explicitly to use it, e.g. `--fix-common-errors-rules:all,FixMisreadQuotes`.

`FixCommonOcrErrors` runs only when a dictionary folder is available — bundled for English, or supplied via `--dictionary-folder` for other languages (see [OCR options](#ocr)). Without one, that rule is skipped and every other rule still runs.

#### Rule ID ↔ GUI equivalent

The CLI rule IDs match the check-box rules in the desktop app's *Fix Common Errors* window. If you prototyped a fix set in the GUI, use this table (or `seconv list-fce-rules`, which prints the same three columns) to find the matching `--fix-common-errors-rules` IDs. *Language gate* marks rules that only run for one detected language (override with `--fce-language`, or by naming the rule).

| Rule ID | GUI equivalent | Language gate |
|---|---|---|
| `FixMisreadQuotes` | Fix apostrophes misread as double quotes (OCR, English) | en only, opt-in |
| `AddMissingQuotes` | Add missing quotes (") | — |
| `Fix3PlusLines` | Fix subtitles with more than two lines | — |
| `FixAloneLowercaseIToUppercaseI` | Fix alone lowercase 'i' to 'I' (English) | en only |
| `FixCommas` | Fix commas | — |
| `FixContinuationStyle` | Fix continuation style | — |
| `FixDanishLetterI` | Fix Danish letter 'i' | da only |
| `FixDialogsOnOneLine` | Split dialogs on one line | — |
| `FixDoubleApostrophes` | Fix double apostrophe characters ('') to a single quote (") | — |
| `FixDoubleDash` | Fix '--' -> '...' | — |
| `FixDoubleGreaterThan` | Remove '>>' | — |
| `FixEllipsesStart` | Remove leading '...' | — |
| `FixEmptyLines` | Remove empty lines/unused line breaks | — |
| `FixHyphensInDialog` | Fix dash in dialogs via style | — |
| `FixHyphensRemoveDashSingleLine` | Remove dialog dashes in single lines | — |
| `FixInvalidItalicTags` | Fix invalid italic tags | — |
| `FixLongDisplayTimes` | Fix long display times | — |
| `FixLongLines` | Break long lines | — |
| `FixMissingOpenBracket` | Fix missing [ or ( in line | — |
| `FixMissingPeriodsAtEndOfLine` | Add period after lines where next line starts with uppercase letter | — |
| `FixMissingSpaces` | Fix missing spaces | — |
| `FixMusicNotation` | Replace music symbols with preferred symbol | — |
| `FixOverlappingDisplayTimes` | Fix overlapping display times | — |
| `FixShortDisplayTimes` | Fix short display times | — |
| `FixShortGaps` | Fix short gaps | — |
| `FixShortLines` | Remove line breaks in short texts with only one sentence | — |
| `FixShortLinesAll` | Remove line breaks in short texts (all except dialogs) | — |
| `FixShortLinesPixelWidth` | Unbreak subtitles that can fit on one line (pixel width) | — |
| `FixSpanishInvertedQuestionAndExclamationMarks` | Fix Spanish inverted question and exclamation marks | es only |
| `FixStartWithUppercaseLetterAfterColon` | Start with uppercase letter after colon/semicolon | — |
| `FixStartWithUppercaseLetterAfterParagraph` | Start with uppercase letter after paragraph | — |
| `FixStartWithUppercaseLetterAfterPeriodInsideParagraph` | Start with uppercase letter after period inside paragraph | — |
| `FixTurkishAnsiToUnicode` | Fix Turkish ANSI (Icelandic) letters to Unicode | tr only |
| `FixUnnecessaryLeadingDots` | Remove unnecessary leading dots | — |
| `FixUnneededPeriods` | Remove unneeded periods | — |
| `FixUnneededSpaces` | Remove unneeded spaces | — |
| `FixUppercaseIInsideWords` | Fix uppercase 'i' inside lowercase words (OCR error) | — |
| `NormalizeStrings` | Normalize strings | — |
| `RemoveDialogFirstLineInNonDialogs` | Remove start dash in first line for non-dialogs | — |
| `RemoveSpaceBetweenNumbers` | Remove space between numbers | — |
| `FixCommonOcrErrors` | Fix common OCR errors (using OCR replace list) | — |

### Remove-formatting rule selection

`--remove-formatting` (no value) strips **every** tag — HTML plus SSA/ASSA override blocks. Pass `--remove-formatting-rules:<list>` to remove only some kinds of formatting; supplying that option implies `--remove-formatting`.

```bash
seconv movie.ass subrip --remove-formatting                              # remove every tag
seconv movie.ass subrip --remove-formatting-rules:RemoveItalic,RemoveBold
seconv movie.ass subrip --remove-formatting-rules:all,-RemoveColor       # every named rule except colors
seconv list-rf-rules                                                     # show rule IDs
```

**`all` is narrower than the bare flag.** The bare `--remove-formatting` removes tags wholesale, including ones no named rule covers — positioning (`{\pos(..)}`), fades, karaoke timing, and any other ASSA override. `--remove-formatting-rules:all` is the *union of the seven named rules*, so those tags survive it:

```bash
# "{\pos(10,20)}<i>Hi</i>"
seconv in.ass subrip --remove-formatting                     # -> "Hi"
seconv in.ass subrip --remove-formatting-rules:all           # -> "{\pos(10,20)}Hi"
```

This mirrors the desktop app, where batch convert's *Remove formatting* function has a separate *Remove all formatting* check box above the seven per-kind ones.

#### Rule ID ↔ GUI equivalent

| Rule ID | GUI equivalent | Removes |
|---|---|---|
| `RemoveItalic` | Remove italic | `<i>`, `{\i0}`, `{\i1}` |
| `RemoveBold` | Remove bold | `<b>`, `{\b0}`, `{\b1}` |
| `RemoveUnderline` | Remove underline | `<u>`, `{\u0}`, `{\u1}` |
| `RemoveFontName` | Remove font name | `<font face="..">`, `{\fnArial}` |
| `RemoveFontSize` | Remove font size | `<font size="..">`, `{\fs24}` |
| `RemoveAlignment` | Remove alignment | `{\an1}`–`{\an9}`, `{\a1}`–`{\a9}` |
| `RemoveColor` | Remove color | `<font color="..">`, `{\c&H..&}`, `{\1c&H..&}` |

## Output format aliases

| Aliases | Format |
|---|---|
| `srt`, `subrip` | SubRip |
| `ass`, `assa` | Advanced Sub Station Alpha |
| `ssa` | Sub Station Alpha |
| `vtt`, `webvtt` | WebVTT |
| `smi`, `sami` | SAMI |
| `sbv` | YouTube SBV |
| `pac` | PAC (Screen Electronics) — binary |
| `unipac`, `pacunicode` | PAC Unicode |
| `ebu`, `ebustl`, `stl` | EBU STL — binary |
| `cavena`, `cavena890` | Cavena 890 — binary |
| `cheetah`, `cheetahcaption` | CheetahCaption — binary |
| `capmaker`, `capmakerplus` | CapMakerPlus — binary |
| `ayato` | Ayato — binary |
| `bluraysup`, `blurayup`, `sup` | Blu-Ray sup — image |
| `dvdsup`, `spdvdsup` | DVD sup (SP-wrapped DVD subpictures) — image |
| `vobsub` | VobSub — image |
| `bdnxml`, `bdn-xml` | BDN-XML — image (folder of PNGs + index.xml) |
| `bdnxml8bit`, `bdn-xml8-bit` | BDN-XML with 8-bit palette-indexed PNGs — image |
| `imscimage`, `imsc-image` | IMSC 1.1 image profile — image (`.ttml` plus one PNG per subtitle next to it) |
| `dost`, `dostimage` | DOST/image |
| `fcpimage`, `fcp` | FCP/image |
| `dcinemainterop`, `dcinema-interop` | D-Cinema interop/png |
| `dcinemasmpte2014`, `dcinema-smpte` | D-Cinema SMPTE 2014/png |
| `dcinemasmpte2014mxf`, `dcinema-smpte-mxf` | D-Cinema SMPTE 2014 as a SMPTE ST 429-5 MXF track file (DCP subtitle asset), font embedded (requires `--dcinema-font`) |
| `dcinemasmpte2014pngmxf`, `dcinema-smpte-png-mxf` | D-Cinema SMPTE 2014/png as one MXF track file, PNGs embedded — image |
| `imageswithtimecode`, `imagesintc` | Images with time codes in file name |
| `webvttthumbnail`, `webvtt-thumbnail`, `vttthumb` | WebVTT Thumbnail — image (sprite sheet + `.vtt`) |
| `plaintext`, `text`, `txt` | Plain text (HTML stripped) |
| `customtext`, `customtextformat` | Custom-templated text (requires `--custom-format`) |

Run `seconv formats` for the full catalog (380+ entries, including input-only formats like Matroska, MP4, and MCC), or `seconv formats --json` for the machine-readable list whose `id` field is exactly what `--format` accepts.

## Exit codes

| Code | Meaning |
|---|---|
| `0` | Conversion succeeded for all matched files |
| `1` | Any error: bad usage, unknown option, rejected option value, no files matched, parse error, OCR engine missing, invalid `--settings` file, or one or more files failed to convert |
| `130` | Stopped with Ctrl+C |

Every failure path — including argument parsing — exits 1.

The first Ctrl+C stops the run at the next safe point — between files, tracks, OCR images or
translation batches — and an output that was being written is not replaced, so an existing file
is left as it was. Files finished before that are kept and listed (with `--json`, the result has
`"cancelled": true`). A second Ctrl+C ends seconv at once.

## Legacy syntax

- Old SE 4.x `/parameter:value` syntax is auto-translated to `--parameter:value`.
- Older smashed-together long options (`--inputfolder`, `--ocrengine`, `--FixCommonErrors`, …) are kept as hidden aliases for the new POSIX-style names (`--input-folder`, `--ocr-engine`, `--fix-common-errors`, …), so existing scripts keep working.

## More examples

### Bulk format conversion
```bash
seconv "*.srt" assa --input-folder:./input --output-folder:./output --overwrite
```

### MKV → SRT extraction
```bash
seconv movie.mkv subrip --overwrite                       # one SRT per language
seconv movie.mkv subrip --track-number:3 --overwrite      # only track 3
seconv movie.mkv subrip --forced-only --overwrite         # forced tracks only
seconv movie.sup bluraysup --forced-cues:only             # movie.forced.sup without OCR
```

### Blu-Ray sup OCR with cleanup
```bash
seconv subs.sup subrip \
  --ocr-engine:tesseract \
  --ocr-language:eng \
  --remove-text-for-hi \
  --split-long-lines \
  --overwrite
```

### DCP subtitle track file (SMPTE MXF)
```bash
# text, font embedded; reel duration = the picture's length (here 1:32:10 + 4 frames at 24 fps)
seconv movie.srt dcinemasmpte2014mxf --fps:24 --dcinema-font:Arial.ttf --reel-duration:01:32:10:04
# rendered images instead of text, e.g. from a Blu-ray sup
seconv movie.sup dcinemasmpte2014pngmxf --fps:24 --reel-duration:01:32:10:04
```

### Round-trip via image-based output
```bash
seconv subs.srt bluraysup --resolution:1920x1080 --overwrite
seconv subs.srt bdnxml --overwrite
```

### Styled Blu-Ray sup (SE4 `/convert` parity)
```bash
# SE4: SubtitleEdit.exe /convert movie.srt blu-raysup /Resolution:3840x2160 (+ styling from Settings.xml)
seconv movie.srt bluraysup \
  --resolution:3840x2160 \
  --font-name:Arial --font-size:100 \
  --background-color:"#B4000000" \
  --overwrite
```

### EBU STL with reused header
```bash
seconv new.srt ebustl --ebu-header-file:original.stl --overwrite
```

### Time shift + frame-rate conversion
```bash
seconv subs.srt subrip --fps:24 --target-fps:25 --offset:500 --overwrite
```

### Plain text export
```bash
seconv movie.srt plaintext --overwrite
```

### Custom JSON output via template
```bash
seconv movie.srt customtext --custom-format:lines-template.xml --output-filename:movie.json --overwrite
```

## Architecture

`seconv` depends only on Subtitle Edit's core libraries — no Avalonia / GUI runtime:

```
src/
├── libse/        Core subtitle library (NuGet-shippable, netstandard2.1;net10.0)
├── libuilogic/   Shared headless logic (BatchConverter pipeline, OCR matchers, image renderer)
├── seconv/       This CLI
└── ui/           Avalonia desktop UI (not referenced by seconv)
```

This means `seconv` can run on systems without a display (CI, headless servers, Docker) without bundling Avalonia or any X server.

## See also

- [Supported Formats](supported-formats.md) — full format catalog
- [Batch Convert](../features/batch-convert.md) — GUI equivalent
- [OCR](../features/ocr.md) — engine details and language packs
