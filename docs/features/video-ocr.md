# OCR Burned-in Subtitle (Video OCR)

Extract hardcoded (burned-in) subtitles from a video into editable text lines using OCR.

- **Menu:** Video → OCR burned-in subtitle...

<!-- Screenshot: Video OCR window -->
![Video OCR](../screenshots/video-ocr.png)

## How to Use

1. Open **Video → OCR burned-in subtitle...** (a video file is required)
2. Use the preview slider to find a frame that shows a subtitle
3. Adjust the scan area rectangle so it covers where the subtitles appear (default: bottom third) — drag to move/resize, or use the preset buttons
4. Pick an OCR engine and language (for Ollama and llama.cpp, also pick a vision model)
5. Optionally click **Test current frame** to try the current frame before running the full pass
6. Click **Start OCR** — lines appear in the list as they are recognized, already run through the OCR fix engine and spell check when a dictionary is selected
7. Click **OK** to load the result into the main window

To fix an OCR mistake, press **Enter** (or **F2**) on a line — or right-click and choose
**Edit...** — to open the text in a small edit window. The right-click menu also offers
**Italic** and **Delete** (the Delete key works too). Double-click a line to show the frame
it came from in the preview.

## Add on-screen text to the current subtitle

To add a few on-screen texts (signs, questions, titles) to the subtitle you are editing:

1. In the waveform, click and drag to select the time where the text is shown
2. Right-click and choose **OCR burned-in text for new selection...**
3. The window opens on that part of the video - drag the scan area around the text and click **Start OCR**
4. Review the lines and click **Insert into current subtitle**

The lines are added at their times in the video and the existing lines are kept. The scan area
is only used this once: it does not change the saved area of the normal scan. Text darker than
**Text brightness minimum** is not found, so lower it (0 = off) for dark or colored text.

## OCR Engines

- **Apple Vision** (macOS) — the OCR built into macOS: local, fast, and nothing to download. Recommended on macOS.
- **Paddle OCR** (Windows/Linux) — local, fast and accurate; downloaded automatically. Recommended on Windows and Linux.
- **CrispEmbed** — local OCR engine with several model backends, downloaded automatically. For video the offered backends are GLM-OCR (default), DeepSeek-OCR-2 and PP-OCRv6 (see [OCR](ocr.md#crispembed)).
- **llama.cpp** — local vision model via a managed llama.cpp server; the engine and models are downloaded automatically. Available models, listed best-first for subtitles: GLM-OCR 0.9B (the default), LFM3-VL 2B, LightOnOCR-3 4B, PaddleOCR-VL 1.8 and 1.6, HunyuanOCR 1.5, QARI-OCR 0.2.2.1 (best for Arabic) and LightOnOCR-3 0.8B (the fastest). A green dot marks models that are already downloaded; custom vision models in the llama.cpp models folder also appear, as long as the `mmproj` vision projector sits next to the `*.gguf` (see [OCR](ocr.md#llamacpp)).
- **Ollama vision** — local vision model via a self-managed [Ollama](https://ollama.com) installation, e.g. `glm-ocr`
- [OpenAI Compatible API](ocr.md#openai-compatible-api) — Use a local or hosted vision model. Check the scan area with **Test current frame** before sending a full batch.
- **GLM API** — GLM vision model via the Z.ai / bigmodel.cn cloud API (requires an API key)

## How It Works

Frames are sampled from the scan area at a few frames per second with ffmpeg. Consecutive
near-identical frames are collapsed so each on-screen subtitle is OCR'ed only once, then
consecutive OCR results with near-identical text are merged into one line (the text variant
shown the longest wins, weighted by the engine's recognition confidence where available).
Finally each line's start and end are refined against the video's own frames, so the times
are precise to a few hundredths of a second even though the scan itself samples much coarser.

## Fix OCR errors and spell check

With **Fix OCR errors** enabled and a **Dictionary** selected (the list shows the
[spell check dictionaries](spell-check.md) already downloaded; the language is pre-picked
from the OCR language), every line runs through the OCR fix engine as it is recognized:
common OCR mistakes are corrected from the language's replace list, and the words are
spell checked. In the list, words the dictionary knows are shown green and unknown words
red — so the lines that need a human eye stand out while the OCR is still running.

## Remove burned-in subtitles

Once the OCR results contain lines, click **Remove burned-in subtitles...** in the bottom bar.
It uses the OCR lines to find the text in each frame and remove it from the video. Only the area around each line is changed, and only while
the line is shown.

**Methods:**

- **Remove - AI inpainting** — fills the text with a CrispEmbed inpainting model (downloaded on
  first use). The cleanest result, but slow. **Temporal consistency** reuses the real background
  from nearby frames to reduce flicker.
- **Cover with black boxes (ASSA subtitle)** — no video is written: the boxes are loaded into
  the main window as an Advanced Sub Station Alpha subtitle, replacing the OCR text.
- **Blur (ffmpeg)** / **Delogo (ffmpeg)** — fast filters over each line's box.

**Review before removing:** the preview shows the mask over the frame (press **R** or turn on
**Show result** to see the result instead). Use **Left/Right** to step one frame and
**Page Up/Page Down** to jump between lines. Drag a box on the timeline to fix a line's timing,
and clear a line's check box to leave it out.

**Rectangles:** for a logo, a sign or a line OCR missed, click **Insert rectangle** (or press
**Insert**). It is added for two seconds around the current position — or drag on an empty
spot of the timeline and press **Enter** (or right-click → **Insert rectangle**) to add it for
exactly that span. Drag on the preview to draw the box, and drag it on the timeline to time it.
Everything inside the box is removed on every frame it is shown (no text detection), with any
method.

**Delete** (the key, the button, or right-click in the lines list or on the timeline) removes
the selected lines — OCR lines or rectangles — from the review; the OCR result is not changed.

**Text mask settings:** *Text brightness minimum*, *Text has a dark outline*, *Grow mask* and
*Extra width* control which pixels are removed. For AI inpainting, turn off *Expand into dark edges*
if the mask spreads from the text into nearby picture detail. Check the preview for leftover outlines
or shadows before starting the full removal.
The video methods re-encode the video with x264 at the chosen **Quality (CRF)** and copy the audio.
**Start** asks where to save the new video, suggesting *video*.no-subs.mkv/.mp4 next to the original
(skipped when you just picked a file with **Browse**).

On Apple Silicon with macOS 15 or newer, enable **Use ProPainter for removal** to repair text using
neighboring frames. Subtitle Edit offers a one-time download from Support Files on export. The
download is optional and inference runs locally. ProPainter is licensed for
[non-commercial use](https://github.com/sczhou/ProPainter/blob/main/LICENSE). The preview shows the
mask, and the inpainted result is available in the exported video.

## Settings

- **Frames per second** — how many frames per second to sample (higher = more precise grouping, slower)
- **Text brightness minimum** — pixels darker than this are ignored when comparing frames, so the
  comparison follows the (bright) subtitle text instead of the moving video behind it; frames with
  no bright pixels are skipped entirely. With the Paddle engine, everything below this brightness is
  also blacked out in the image the engine reads, so darker scene text (shirt prints, credits) does
  not get mixed into the subtitles. Set to 0 to disable (e.g. for dark subtitle text).
- **Merge lines with similarity (%)** — how similar the text of two consecutive OCR results must be to merge into one line
- **Max gap between lines (ms)** — maximum time gap allowed when merging
- **Minimum duration (ms)** — lines shorter than this are dropped (removes OCR blips/false positives)
- **Add ASSA position tag** — prepend an alignment tag (e.g. `{\an8}` for a top scan area) based on
  the scan area position, for Advanced Sub Station Alpha output
- **Fix OCR errors** / **Dictionary** — see above

## Tips

- Scan only the region where subtitles actually appear — a smaller area is faster and has fewer false positives
- For subtitles at the top of the frame (e.g. sign translations), move the scan area up and enable the ASSA position tag
- If lines are duplicated with small OCR differences, raise **Merge lines with similarity** tolerance by lowering the percentage
- If short random text blips appear, raise **Minimum duration**
