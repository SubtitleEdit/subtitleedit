# Third-Party Components

Subtitle Edit uses several third-party tools for features like video playback, audio extraction, and OCR. While Subtitle Edit includes built-in downloaders for these components, you might want to use a specific version or a custom build.

Subtitle Edit 5 also includes more downloadable AI components for speech-to-text, text-to-speech, and OCR. Prefer the in-app download prompts unless you need to install a specific build manually.

> **⚠️ Warning**
> Subtitle Edit is tested with specific versions of these components. Using other versions is **not officially supported** and may cause instability.
>

## Where are the files located?

Subtitle Edit stores these components in its **Data Folder**.

*   **Portable Version:** The folder containing `SubtitleEdit.exe` (Windows) or the executable.
*   **Installed Version (Windows):** `%APPDATA%\Subtitle Edit`
    *   (Press `Win+R`, type `%APPDATA%\Subtitle Edit`, and hit Enter)
*   **Linux:** `~/.config/Subtitle Edit` (or `$XDG_CONFIG_HOME/Subtitle Edit`).
*   **macOS:** `~/.config/Subtitle Edit` (or `$XDG_CONFIG_HOME/Subtitle Edit`).

> **Tip:** You can open the Data Folder directly from Subtitle Edit by pressing `Ctrl+Alt+Shift+D` (Windows/Linux) or `Control+Cmd+Option+Shift+D` (macOS).

---

## Windows

### Quick Reference Table

| Component | File(s) | Destination Path |
|-----------|---------|------------------|
| **FFmpeg** | `ffmpeg.exe`, `ffprobe.exe` (optional) | `[Data Folder]/ffmpeg` |
| **MPV** | `libmpv-2.dll` (+ `vulkan-1.dll`) | `[Data Folder]` (root) |
| **yt-dlp** | `yt-dlp.exe` | `[Data Folder]` (root) |
| **Tesseract** | `tesseract.exe`, `tessdata/` folder | `[Data Folder]/Tesseract` |
| **Whisper CPP** | `whisper-cli.exe`, `Models/` folder | `[Data Folder]/SpeechToText/Cpp` |
| **Purfview Faster-Whisper XXL** | `faster-whisper-xxl.exe`, `_models/` folder | `[Data Folder]/SpeechToText/Purfview-Faster-Whisper-XXL` |
| **WhisperX** | standalone build (no Python); models shared with Purfview (or the Hugging Face cache) | `[Data Folder]/SpeechToText/WhisperX` |
| **Crisp ASR** | `crispasr.exe`, `models/` folder | `[Data Folder]/CrispASR` |
| **Qwen3 ASR CPP** | `qwen3-asr-cli.exe`, `models/` folder | `[Data Folder]/SpeechToText/Qwen3ASR` |
| **PaddleOCR** | `paddleocr.exe`, `models/` folder | `[Data Folder]/OCR/PaddleOCR3-7` |
| **CrispEmbed** | OCR runtime, GGUF models in `models/` | `[Data Folder]/OCR/CrispEmbed` |
| **llama.cpp** | `llama-server.exe`, GGUF models in `models/` (translate, AI review, OCR) | `[Data Folder]/llama.cpp` |
| **audio.cpp** | `audiocpp_server.exe`, `BUILD-INFO.txt`, GGUF models in `models/` | `[Data Folder]/audio.cpp` |
| **Qwen3 TTS (CrispASR)** | shares `crispasr.exe` + `models/` from `[Data Folder]/CrispASR`; reference voices in `voices/` | `[Data Folder]/TextToSpeech/Qwen3TtsCrispAsr` (voices only) |
| **Chatterbox TTS (CrispASR)** | shares `crispasr.exe` + `models/` from `[Data Folder]/CrispASR`; reference voices in `voices/` | `[Data Folder]/TextToSpeech/Chatterbox` (voices only) |
| **OmniVoice TTS** | `omnivoice-tts.exe`, `omnivoice-codec.exe`, `models/`, `voices/` | `[Data Folder]/TextToSpeech/OmniVoice` |
| **Kokoro TTS** | `kokoro-tts-server.exe`, `models/` | `[Data Folder]/TextToSpeech/KokoroTtsCpp` |

---

### FFmpeg
Used for reading media info, extracting audio, and generating waveforms.

*   **Download:** [ffmpeg.org](https://ffmpeg.org/download.html) — Look for builds from `gyan.dev` or `BtbN`. Use "release-essentials" or "release-full".
*   **Destination:** `[Data Folder]/ffmpeg`
*   **Files to place:**
    *   Extract `ffmpeg.exe` from the download (usually found in a `bin` subfolder).
    *   Place `ffmpeg.exe` **directly** in `[Data Folder]/ffmpeg` — **do not** include the `bin` subfolder itself.
    *   (Optional) `ffprobe.exe` can also be placed in the same folder.
*   **Alternative: Custom Path**
    *   You can point to an existing FFmpeg installation in `Settings.json` (located in the Data Folder):
    ```json
    "General": {
      "FfmpegPath": "C:\\path\\to\\your\\ffmpeg.exe"
    }
    ```
    *   Use double backslashes (`\\`) for Windows paths in JSON.

### MPV Media Player (libmpv)
Used as a video player engine.

*   **Download:** [Subtitle Edit’s Windows packages](https://github.com/SubtitleEdit/support-files/releases/tag/libmpv-2026-12-10) include the Vulkan loader. Extract the x64 or ARM64 ZIP into the Data Folder.
*   **Alternative:** [mpv-winbuild-cmake Releases](https://github.com/shinchiro/mpv-winbuild-cmake/releases)
    *   Look for files starting with **`mpv-dev-...`** (e.g., `mpv-dev-x86_64-20261210-git-afd386480c.7z`).
    *   **Note:** Builds with "v3" in the filename (e.g., `mpv-dev-x86_64-v3-...`) may offer better performance but require a newer CPU with AVX2 support. Use the standard builds (without "v3") for broader compatibility.
*   **Destination:** `[Data Folder]` (The root data folder)
*   **Files:** Extract `libmpv-2.dll` to the **root** of the Data Folder.
*   **Also needed: `vulkan-1.dll`** — builds from August 2026 onwards link the Vulkan loader dynamically, so `libmpv-2.dll` will not load at all without it (the symptom is a black video with no sound, while the waveform still works). It is normally installed by your graphics driver, but drivers for GPUs older than Vulkan — and the generic Microsoft Basic Display driver — do not provide it.
    *   Subtitle Edit's own "Download libmpv" button already includes it, so you only need to fetch it separately if you use the upstream build.
    *   To get it: download the **Vulkan Runtime** components zip from [vulkan.lunarg.com](https://vulkan.lunarg.com/sdk/home#windows) and place `vulkan-1.dll` (the `x64` one, or the ARM64 build on ARM devices) next to `libmpv-2.dll` in the root of the Data Folder.

### yt-dlp (Online Video Playback)
Used to enable mpv to stream online videos (e.g., YouTube, Vimeo, and [many other sites](https://github.com/yt-dlp/yt-dlp/blob/master/supportedsites.md)) via **Video > Open from URL**.

*   **Download:** [yt-dlp releases](https://github.com/yt-dlp/yt-dlp/releases)
*   **Destination:** `[Data Folder]` (The root data folder)
*   **File:** Download `yt-dlp.exe` and place it directly in the root of the Data Folder.

> **Tip:** Subtitle Edit can download yt-dlp automatically. When you use **Video > Open from URL** for the first time, you will be prompted to download it.

### Tesseract OCR
Used for converting image-based subtitles (Sup/VobSub) to text.

*   **Download:** [Subtitle Edit’s Tesseract 5.5.6 package](https://github.com/SubtitleEdit/support-files/releases/tag/tesseract556) for Windows x64
*   **Destination:** `[Data Folder]/Tesseract`
*   **Files:** Extract the ZIP here so that `tesseract.exe`, its DLLs and the `tessdata` folder are side by side. Keep any language files already in `tessdata`.

### Whisper CPP (Speech-to-Text)
Used for AI-based speech recognition.

*   **Download:** [ggml-org/whisper.cpp releases](https://github.com/ggml-org/whisper.cpp/releases)
*   **Destination:** `[Data Folder]/SpeechToText/Cpp`
*   **Files:** Download the Windows zip and extract to the destination folder. The download already includes `whisper-cli.exe`.
*   **Models:** Models (`.bin` files) go into a `Models` subfolder: `[Data Folder]/SpeechToText/Cpp/Models`.

> **Note:** It is generally recommended to use the internal downloader for Whisper due to the complexity of model and library dependencies.

### Purfview Faster-Whisper (GPU Speech-to-Text)
Used for GPU-accelerated AI-based speech recognition.

*   **Download:** [Purfview/whisper-standalone-win releases](https://github.com/Purfview/whisper-standalone-win/releases)
*   **Destination:** `[Data Folder]/SpeechToText/Purfview-Faster-Whisper-XXL`
*   **Files:** Download the Standalone Archive, extract contents so `faster-whisper-xxl.exe` is in the folder root.
*   **Models:** Place model directories (e.g., `faster-whisper-medium`) inside the `_models` folder.

### WhisperX (Speech-to-Text)
Faster-Whisper with wav2vec2 word-level alignment, shipped as a standalone build so no Python install is needed.

*   **Download:** Built by Subtitle Edit's own workflow and published in [SubtitleEdit/support-files releases](https://github.com/SubtitleEdit/support-files/releases); the Speech to text window downloads it for you. Windows x64, Linux x64 and macOS Apple Silicon.
*   **Destination:** `[Data Folder]/SpeechToText/WhisperX`
*   **Models:** The Whisper model list is shared with Purfview Faster-Whisper XXL; models downloaded in Subtitle Edit go to Purfview's `_models` folder and are used by both engines. A model WhisperX fetched itself (into the Hugging Face cache) also counts as downloaded.

### SE5 Speech-to-Text Engines
Subtitle Edit 5 can download additional ASR engines directly from the **Speech to text** window.

*   **Crisp ASR:** Stored in `[Data Folder]/CrispASR`. Models go into its `models` folder. Crisp ASR backends include Parakeet, Canary, Cohere, Fire Red, Fun-ASR Nano, GigaAM, GLM, Granite, Qwen3, Mega, MOSS Diarize, VibeVoice ASR, Omni, Kyutai, SenseVoice, and Voxtral.
    *   The speech-to-text dialog also offers a **Forced aligner** combo for word-level timestamps. Built-in (where the backend supports it), Canary CTC, Qwen3, and 12 language-specific wav2vec2 aligners (the WhisperX aligner zoo): `en`, `de`, `fr`, `es`, `it`, `ja`, `zh`, `nl`, `pt`, `ar`, `uk`, `cs`. The default is the built-in aligner when the backend supports it, otherwise Qwen3 or Canary CTC depending on the backend; pick a wav2vec2 entry manually to use one of those.
*   **Qwen3 ASR CPP:** Stored in `[Data Folder]/SpeechToText/Qwen3ASR`. Models go into `[Data Folder]/SpeechToText/Qwen3ASR/models`. Installs in the old `[Data Folder]/Qwen3ASR` location are moved there automatically. (Parakeet is no longer a standalone engine; it is a Crisp ASR backend.)
*   **llama.cpp:** Stored in `[Data Folder]/llama.cpp` with the GGUF models in its `models` folder. One install serves the llama.cpp auto-translate engines, AI review, the AI assistant and the llama.cpp OCR vision models; a `.gguf` you download yourself and drop into `models` is listed as *(custom)*.
*   **CrispEmbed:** The local OCR runtime, stored in `[Data Folder]/OCR/CrispEmbed` with its GGUF models in `models`.

Use [Speech to Text](features/speech-to-text.md) for the current engine list and workflow.

### PaddleOCR
Used for OCR of image-based subtitles.

*   **Destination:** `[Data Folder]/OCR/PaddleOCR3-7`
*   **Models:** `[Data Folder]/OCR/PaddleOCR3-7/models`
*   **Builds:** Subtitle Edit can download CPU, CUDA 11.8, or CUDA 12.9 builds, on both Windows and Linux (Linux x64 only; the Linux builds need glibc 2.35 or newer).
*   **Recognition models:** PP-OCRv6 (PaddleOCR 3.7) recognizes Chinese, English, Japanese and the Latin languages with one unified model; Arabic, Cyrillic, E-Slavic, Devanagari, Korean, Greek, Tamil, Telugu, Thai and Pali still use their PP-OCRv5 models, and Georgian its PP-OCRv3 one. All of them ship in the same bundle.
*   **Version:** The folder name follows the PaddleOCR release the standalone engine is built from, so upgrading installs into a new folder instead of mixing files. The old `[Data Folder]/OCR/PaddleOCR3-1` and `[Data Folder]/OCR/PaddleOCR3-4` folders are deleted automatically after the new one is installed.
*   **Paddle OCR Python:** The pip-installed engine uses the same downloaded models, so it needs `paddleocr` 3.7 or newer - older versions do not know the PP-OCRv6 model names.

### Local Text-to-Speech Engines
Subtitle Edit 5 can download local TTS servers and models from the **Text to speech** window.

*   **Qwen3 TTS (CrispASR):** Reference voices are stored in `[Data Folder]/TextToSpeech/Qwen3TtsCrispAsr/voices`. The talker GGUFs (VoiceDesign 1.7B, CustomVoice 1.7B or Voice clone Base 1.7B) and the 12 Hz codec are downloaded into the shared `[Data Folder]/CrispASR/models` cache alongside the Crisp ASR speech-to-text models, not under `TextToSpeech/Qwen3TtsCrispAsr/models` — installing Crisp ASR first is therefore recommended. Older installs that still have model files under the legacy `TextToSpeech/Qwen3TtsCrispAsr/models` folder are migrated automatically the first time the engine is used.
*   **Chatterbox TTS (CrispASR):** Reference voices are stored in `[Data Folder]/TextToSpeech/Chatterbox/voices`. The Base / Turbo model GGUFs (T3 + S3Gen) are downloaded into the shared `[Data Folder]/CrispASR/models` cache alongside the Crisp ASR speech-to-text models, not under `TextToSpeech/Chatterbox/models` — installing Crisp ASR first is therefore recommended. Older installs that still have model files under the legacy `TextToSpeech/Chatterbox/models` folder are migrated automatically the first time the engine is used.
*   **OmniVoice TTS:** Stored in `[Data Folder]/TextToSpeech/OmniVoice`. Brings its own `omnivoice-tts` and `omnivoice-codec` binaries. Supports 646 languages and voice cloning on CPU. `models/` and `voices/` subfolders.
*   **Kokoro TTS:** Stored in `[Data Folder]/TextToSpeech/KokoroTtsCpp`. Models go into the `models` folder.
*   **Piper:** Stored in `[Data Folder]/TextToSpeech/Piper`. The [Piper 1.9.2 package](https://github.com/SubtitleEdit/support-files/releases/tag/piper-1.9.2) keeps the executable and libraries in `engine-1.9.2`. Leave voice files in the parent Piper folder when upgrading. A custom voice is an `.onnx` model with its `.onnx.json` beside it in that folder (imported from the voice settings dialog or copied in by hand).

### audio.cpp (Text-to-Speech runtime)
The runtime behind **IndexTTS 2.5**, **Higgs Audio v3**, **Fish Audio S2 Pro**, **Breeze TTS 2**, **FireRedTTS3** and **KugelAudio**. One install serves all six engines, and each of them prompts for it on first use.

*   **Download:** Built by Subtitle Edit's own workflow from upstream audio.cpp and published in [SubtitleEdit/support-files releases](https://github.com/SubtitleEdit/support-files/releases) (upstream only ships Windows builds). CPU, CUDA and Vulkan builds for Windows and Linux x64, and a Metal build for macOS Apple Silicon.
*   **Destination:** `[Data Folder]/audio.cpp` - `audiocpp_server.exe` (`audiocpp_server` on Linux/macOS) plus a `BUILD-INFO.txt` listing the model families the build was compiled with. Subtitle Edit reads that file and offers an update when an engine needs a family the installed build lacks, so keep it next to the binary if you install by hand.
*   **Models:** GGUF weights come straight from Hugging Face (`audio-cpp/audio.cpp-gguf`) and go into `[Data Folder]/audio.cpp/models/<family>-GGUF`: `IndexTTS2.5-GGUF`, `Higgs-Audio-v3-TTS-4B-GGUF`, `Fish-Audio-S2-Pro-GGUF`, `Breeze-TTS-2-GGUF`, `FireRedTTS3-Base-GGUF` and `KugelAudio-0-Open-GGUF`. IndexTTS 2.5, Higgs Audio v3, Fish Audio S2 Pro and Breeze TTS 2 show a licence window before the first download.
*   **Voices:** Reference recordings are kept per engine under `[Data Folder]/TextToSpeech/IndexTts25AudioCpp`, `HiggsTtsAudioCpp`, `FishTtsAudioCpp`, `BreezeTtsAudioCpp` and `FireRedTts3AudioCpp`. KugelAudio has no reference recordings: its four preset voices are inside the model file.

These are examples, not the full set — many more local engines are downloadable from the Text to speech window (IndexTTS, CosyVoice3, dots.tts, VoxCPM2, MOSS-TTS, Zonos, VibeVoice, Confucius4-TTS, Pocket TTS, Supertonic, and more), following the same layout: CrispASR-based engines share the `[Data Folder]/CrispASR` cache, the audio.cpp engines share `[Data Folder]/audio.cpp`, and the rest live under `[Data Folder]/TextToSpeech/<engine>`.

Use [Text to Speech](features/text-to-speech.md) for the full engine list and engine-specific options.

---

## Linux

### FFmpeg
Used for reading media info, extracting audio, and generating waveforms.

*   **Install:** Via package manager (e.g., `sudo apt install ffmpeg`) or download static builds from [ffmpeg.org](https://ffmpeg.org/download.html).
*   **Files:** Subtitle Edit will look for `ffmpeg` in system paths (e.g., `/usr/bin/ffmpeg`).
*   **Alternative:** Place the `ffmpeg` binary in `[Data Folder]/ffmpeg`.
*   **Custom Path:** You can specify a custom path in `Settings.json` (located in the Data Folder):
    ```json
    "General": {
      "FfmpegPath": "/path/to/your/ffmpeg"
    }
    ```

### MPV Media Player (libmpv)
Used as a video player engine.

*   **Install:** Use your package manager to install `libmpv` (e.g., `sudo apt install libmpv2` or `libmpv-dev`).
*   **Files:** Subtitle Edit looks for `libmpv.so.2` or `libmpv.so` in standard library paths (`/usr/lib`, `/usr/local/lib`, etc.).

### yt-dlp (Online Video Playback)
Used to enable mpv to stream online videos via **Video > Open from URL**.

*   **Download:** [yt-dlp releases](https://github.com/yt-dlp/yt-dlp/releases)
*   **Destination:** `[Data Folder]` (The root data folder)
*   **File:** Download `yt-dlp_linux` for x64 or `yt-dlp_linux_aarch64` for ARM64. Place the file in the root of the Data Folder.
*   **Permissions:** In the Data Folder, run `chmod +x yt-dlp_linux` on x64 or `chmod +x yt-dlp_linux_aarch64` on ARM64.

> **Tip:** Subtitle Edit can download yt-dlp automatically when you use **Video > Open from URL** for the first time.

### Tesseract OCR
Used for converting image-based subtitles (Sup/VobSub) to text.

*   **Install:** Use package manager (e.g., `sudo apt install tesseract-ocr`).
*   **Files:** Subtitle Edit will detect the system installation. Ensure language data (`tessdata`) is also installed (often separate packages).

### Whisper CPP (Speech-to-Text)
Used for AI-based speech recognition.

*   **Download:** [ggml-org/whisper.cpp releases](https://github.com/ggml-org/whisper.cpp/releases) or build from source.
*   **Destination:** `[Data Folder]/SpeechToText/Cpp`
*   **Files:** Download or build the binary and ensure it is named `whisper-cli`.
*   **Models:** Models (`.bin` files) go into a `Models` subfolder: `[Data Folder]/SpeechToText/Cpp/Models`.

### Purfview Faster-Whisper (GPU Speech-to-Text)
Used for GPU-accelerated AI-based speech recognition.

*   **Download:** [Purfview/whisper-standalone-win releases](https://github.com/Purfview/whisper-standalone-win/releases)
*   **Destination:** `[Data Folder]/SpeechToText/Purfview-Faster-Whisper-XXL`
*   **Files:** Download the Linux Archive, extract so `faster-whisper-xxl` binary is present.
*   **Models:** Place model directories (e.g., `faster-whisper-medium`) inside the `_models` folder.

### SE5 Speech-to-Text, OCR, and TTS Engines

The same data-folder layout is used on Linux. Prefer the in-app downloaders for Crisp ASR, Qwen3 ASR, WhisperX, PaddleOCR, CrispEmbed, llama.cpp, audio.cpp and the local TTS engines because the required files differ by build and model.

---

## macOS

### FFmpeg
Used for reading media info, extracting audio, and generating waveforms.

*   **Install:** Via Homebrew (e.g., `brew install ffmpeg`) or download static builds from [ffmpeg.org](https://ffmpeg.org/download.html).
*   **Files:** Subtitle Edit will look for `ffmpeg` in system paths (e.g., `/opt/homebrew/bin/ffmpeg`).
*   **Alternative:** Place the `ffmpeg` binary in `[Data Folder]/ffmpeg`.
*   **Custom Path:** You can specify a custom path in `Settings.json` (located in the Data Folder):
    ```json
    "General": {
      "FfmpegPath": "/path/to/your/ffmpeg"
    }
    ```

### MPV Media Player (libmpv)
Used as a video player engine.

*   **Install:** Use Homebrew (e.g., `brew install mpv`).
*   **Files:** Subtitle Edit looks for `libmpv.dylib` or `libmpv.2.dylib` in standard library paths (`/opt/homebrew/lib`, `/usr/local/lib`, etc.).

### yt-dlp (Online Video Playback)
Used to enable mpv to stream online videos via **Video > Open from URL**.

*   **Download:** [yt-dlp releases](https://github.com/yt-dlp/yt-dlp/releases)
*   **Destination:** `[Data Folder]` (The root data folder)
*   **File:** Download `yt-dlp_macos` and place it directly in the root of the Data Folder.
*   **Permissions:** The file must be executable. Run: `chmod +x yt-dlp_macos`

> **Tip:** Subtitle Edit can download yt-dlp automatically when you use **Video > Open from URL** for the first time.

### Tesseract OCR
Used for converting image-based subtitles (Sup/VobSub) to text.

*   **Install:** Use Homebrew (e.g., `brew install tesseract`).
*   **Files:** Subtitle Edit will detect the system installation. Ensure language data (`tessdata`) is also installed.

### Whisper CPP (Speech-to-Text)
Used for AI-based speech recognition.

*   **Download:** [ggml-org/whisper.cpp releases](https://github.com/ggml-org/whisper.cpp/releases) or build from source.
*   **Destination:** `[Data Folder]/SpeechToText/Cpp`
*   **Files:** Download or build the binary and ensure it is named `whisper-cli`.
*   **Models:** Models (`.bin` files) go into a `Models` subfolder: `[Data Folder]/SpeechToText/Cpp/Models`.

### SE5 Speech-to-Text, OCR, and TTS Engines

On Intel Macs, Subtitle Edit uses [llama.cpp b13171](https://github.com/ggml-org/llama.cpp/releases/tag/b13171), the last build with a macOS x64 archive. Apple silicon uses the ARM64 build.

Some newer local engines are platform-specific or model-specific. Use the in-app downloaders where available, and check [Speech to Text](features/speech-to-text.md), [Text to Speech](features/text-to-speech.md), and [OCR](features/ocr.md) for current engine notes.
