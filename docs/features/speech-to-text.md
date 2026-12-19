# Speech to Text

Subtitle Edit can automatically transcribe audio to text using Whisper-based and other modern speech recognition engines.

- **Menu:** Video → Speech to text...

<!-- Screenshot: Speech to text window -->
![Speech to Text](../screenshots/speech-to-text.png)

## Supported Engines

| Engine | Platform | Notes |
|--------|----------|-------|
| Whisper CPP | Windows, Linux, macOS | Local CPU engine. On Windows the cuBLAS (NVIDIA CUDA) and Vulkan GPU backends can also be selected from the Whisper CPP backend dropdown. |
| Purfview Faster Whisper XXL | Windows, Linux | Fast local engine, often used with NVIDIA CUDA |
| Whisper CTranslate2 | Windows, Linux (x64), macOS (Apple Silicon) | CPU / NVIDIA CUDA depending on installation; CUDA requires [CUDA 12.x](https://developer.nvidia.com/cuda-12-0-0-download-archive) |
| Whisper Const-me | Windows | DirectX-based engine |
| WhisperX | Windows (x64), Linux (x64), macOS (Apple Silicon) | Faster-Whisper with wav2vec2 word-level alignment, packaged as a standalone build (no Python install needed). Progress and the decoded lines are shown live while it runs |
| Whisper OpenAI | All | Python-based OpenAI Whisper workflow |
| OpenAI Compatible Server | All | Connect to any OpenAI-compatible speech-to-text endpoint |
| OpenRouter | All | Online. One API key routes to Whisper, gpt-4o-transcribe, Groq and Google Chirp |
| Alibaba Qwen3-ASR | All | Online Qwen3-ASR via Alibaba Model Studio (DashScope) |
| Google Cloud Speech-to-Text | All | Online Google Cloud Speech-to-Text v2 (Chirp models) with word-level timings. Needs a service account key file (JSON) - the v2 API does not accept API keys |
| Qwen3 ASR CPP | Windows, Linux, macOS | Local Qwen3 ASR engine with downloadable GGUF models |
| Crisp ASR | Windows, Linux, macOS | Single engine with selectable backends: Parakeet, Canary, Cohere, Fire Red, Fun-ASR Nano, GigaAM, GLM, Granite, Index-Echo, Jais, Qwen3, Mega, MOSS Diarize, Omni, Kyutai, SenseVoice, TheWhisper, Voxtral |

Engines and models are downloaded automatically on first use.

## Choosing a model

There is no single best model - it depends on the language. For the languages below these are good starting points, based on the benchmarks below:

| Language | Where to start | Alternative |
|----------|----------------|-------------|
| English, German, French, Dutch, Polish | Crisp ASR Cohere `cohere-transcribe-2-q8_0` (the default) | Crisp ASR Cohere `cohere-transcribe-2-nano-q8_0`, Crisp ASR Parakeet `parakeet-ultra-q4_k` (en/de/fr) or Crisp ASR GigaAM `gigaam-multilingual-v2-e2e-rnnt-q8_0` (fr/nl/pl) |
| Russian | Crisp ASR GigaAM `gigaam-multilingual-v2-e2e-rnnt-q8_0` | Crisp ASR Parakeet `parakeet-ultra-q8_0` |
| Japanese | Crisp ASR Cohere `cohere-transcribe-2-q8_0` (2.0% character error rate) | Crisp ASR Cohere `cohere-transcribe-2-nano-q8_0` |
| Spanish | Whisper CPP `large-v3-turbo-q5_0` (2.1% WER) | Crisp ASR Cohere `cohere-transcribe-2-q8_0` (2.4% WER). The two were close on [12 Latin American Spanish clips](#whisper-runtimes-compared-on-an-m4-cpu). |
| Swedish | Whisper `large-v3-turbo` | Crisp ASR Canary |
| Danish | Crisp ASR Qwen3 `rumble-2-flash-q8_0` | [TheWhisper](#thewhisper-large-v3-turbo) for accuracy or Crisp ASR Parakeet `parakeet-ultra` for speed |
| Arabic | Crisp ASR Cohere `cohere-transcribe-2-q8_0` | Crisp ASR Cohere `cohere-transcribe-2-nano-q8_0` |
| Other languages | Crisp ASR Qwen3 `rumble-2-flash-q8_0` (45 languages) or Whisper `large-v3` / `large-v3-turbo` | Crisp ASR Omni for languages nothing else lists |

### Measured word error rate

Word error rate (WER) counts substitutions, deletions and insertions relative to the number of reference words. **Lower is better** - 5% means about one word error for every twenty reference words.

| Model | en | de | fr | nl | pl | ru | da | sv | ar | Speed |
|-------|----|----|----|----|----|----|----|----|----|-------|
| Crisp ASR Cohere `cohere-transcribe-2-q8_0` (default) | **2.6** | **2.8** | **4.2** | **4.2** | **3.7** | - | - | - | **5.1** | Fast |
| Crisp ASR Cohere `cohere-transcribe-2-q4_k` | 2.4 | 3.1 | 4.2 | 4.1 | 4.1 | - | - | - | 5.1 | Fast |
| Crisp ASR Cohere `cohere-transcribe-2-nano-q8_0` | 4.1 | 3.4 | 4.0 | 5.7 | 6.5 | - | - | - | 6.0 | Very fast |
| Crisp ASR Parakeet `parakeet-ultra-q4_k` | 3.6 | 4.7 | 4.7 | 10.3 | 8.0 | 7.3 | 19.8 | 19.7 | - | Very fast |
| Crisp ASR Parakeet `parakeet-ultra-q8_0` | 3.6 | 5.2 | 6.0 | 9.0 | 8.0 | 5.7 | 18.9 | 18.7 | - | Very fast |
| Crisp ASR Parakeet `parakeet-ultra-f16` ([see Parakeet Ultra comparison](#parakeet-ultra-f16-q8_0-and-q4_k)) | - | - | - | - | - | - | - | - | - | - |
| Crisp ASR GigaAM `gigaam-multilingual-v2-e2e-rnnt-q8_0` | 6.0 | 4.7 | 4.5 | 4.9 | 4.4 | **3.9** | - | - | - | Very fast |
| Crisp ASR GigaAM `gigaam-v4-e2e-rnnt-q8_0` | 4.4 | - | - | - | - | 4.8 | - | - | - | Very fast |
| Crisp ASR Canary `canary-1b-v2-q8_0` | 6.7 | 8.3 | 5.7 | 6.8 | 8.2 | 10.6 | 16.9 | 15.5 | - | Fast |
| Crisp ASR Qwen3 `rumble-2-flash-q8_0` | 3.4 | 5.5 | 5.4 | 9.5 | 8.0 | 5.7 | **15.1** | 15.6 | 16.6 | Medium |
| Whisper `large-v3-turbo` (whisper.cpp) | 4.4 | 11.8 | 5.8 | 7.9 | 6.6 | 5.5 | 16.4 | **12.2** | 24.2 | Medium |
| Crisp ASR Granite `granite-speech-5.0-2b-q4_k` | 7.9 | 14.7 | 9.0 | - | - | - | - | - | - | Slow |
| Crisp ASR Jais `jais-asr-q4_k` | - | - | - | - | - | - | - | - | 9.0 | Slow |

"-" means the model does not support the language (or was not tested on it). Speed on an Apple M4 for 6 minutes of audio: very fast is under 10 seconds, fast 10-15 seconds, medium 20-30 seconds, slow over a minute. Speed and relative order can change with the hardware and runtime.

How this was measured: 30 sentences per language (about 600 words, 5-6.5 minutes of read speech) from the FLEURS validation set, with Crisp ASR v0.8.56 (v0.8.57 for Cohere Transcribe 2) and each backend's Subtitle Edit defaults (including VAD where Subtitle Edit turns it on). Punctuation and case were ignored. Differences under about one percentage point are within the noise of a test this size.

Keep in mind:

- This is clean read speech. Films and series with music, noise, accents and people talking over each other give higher error rates for every model, and the ranking can change - try two models on a few minutes of your own material before committing to a long job.
- Whisper models sometimes invent text in silence or music (in this test `large-v3-turbo` added a phrase that was never said in the German set). The Crisp ASR backends that need VAD have it turned on automatically, which avoids most of this.
- `q8_0` is usually a little more accurate than `q4_k`, but not always - the differences above are small. Pick `q4_k` when disk space or memory is short.
- Danish and Swedish are hard for every model tested; expect to proofread more.

### Parakeet Ultra F16, Q8_0, and Q4_K

All three variants ran on the same FLEURS test clips. The sample uses 24 clips each for English and Danish and 12 each for German, French, and Latin American Spanish. The noisy English condition reuses the clean clips with white noise added at +5 dB SNR. Crisp ASR 0.8.59 processed each clip individually on an Apple M4 CPU with four threads and greedy decoding. WER ignores case and punctuation.

| Condition | F16 WER | Q8_0 WER | Q4_K WER |
|-----------|--------:|---------:|---------:|
| English | 4.38% | 4.57% | 3.05% |
| English + noise | 9.90% | 10.10% | 10.48% |
| Danish | 15.80% | 15.44% | 15.98% |
| German | 3.40% | 3.40% | 3.74% |
| French | 5.88% | 5.88% | 5.88% |
| Spanish (Latin America) | 3.44% | 3.44% | 3.44% |
| Overall | 8.00% | 8.00% | 7.92% |

Overall WER pools the errors across all 2,549 reference words, including both English conditions. F16 and Q8_0 each made 204 word errors, and Q4_K made 202. The lowest WER varied by condition. Over about 20 minutes of audio, wall time including startup and model loading was 174 seconds for F16, 61 seconds for Q8_0, and 78 seconds for Q4_K. In this sample, Q8_0 matched F16's overall accuracy and finished in about a third of the time.

### Whisper runtimes compared on an M4 CPU

This smaller comparison uses 12 [FLEURS](https://huggingface.co/datasets/google/fleurs) test clips each for English, Danish, Spanish (Latin America), French and German. The same English clips were also tested with white noise added at +5 dB SNR. English and Danish clips were transcribed individually, while each of the other languages was joined into one recording with short gaps. This is separate from the validation-set benchmark above and does not measure subtitle timing accuracy.

| Engine and model | English | English + noise | Danish | Spanish | French | German | English and Danish wall time |
|------------------|--------:|----------------:|-------:|--------:|-------:|-------:|-----------------------------:|
| Crisp ASR Cohere Transcribe 2 2B Q8_0 | 3.8% | 5.7% | Unsupported | 2.4% | 5.3% | 2.0% | Not retimed |
| Crisp ASR Parakeet Ultra F16 | 3.0% | 9.1% | 16.1% | 3.4% | 7.0% | 4.1% | Not retimed |
| Whisper CPP, Turbo Q5_0 | 5.3% | 11.4% | 16.4% | 2.1% | 13.7% | 7.1% | 131.6 s |
| CrispASR Whisper CLI, Turbo Q5_0 | 5.3% | 10.2% | 16.4% | 2.1% | 13.4% | 7.1% | 131.3 s |
| Whisper CTranslate2, Turbo INT8 | 4.5% | 9.5% | 17.1% | 2.4% | 23.5% | 16.3% | 200.4 s |
| WhisperX, Turbo INT8 | 4.2% | 12.1% | 16.1% | 2.1% | 10.6% | 4.1% | 284.5 s |
| Whisper OpenAI (Python), Turbo FP32 | 4.9% | 9.8% | 17.1% | 19.2% | 12.6% | 16.3% | 104.8 s |

All Whisper runs used Large v3 Turbo on an Apple M4 CPU with four threads and no GPU. Whisper CPP (1.9.6-dev) and the CrispASR 0.8.59 CLI used the same GGML Q5_0 file. CTranslate2 and WhisperX used native CTranslate2 weights with INT8 compute, and the OpenAI Python engine used its original checkpoint with FP32 compute. WhisperX kept its built-in voice activity detection (VAD) on and ran without word alignment. The timed batches include startup and model loading. Where supported, Cohere and Parakeet's English and Danish scores come from the same clips in an earlier run and were not separately timed on this subset.

- **Whisper CPP and CrispASR Whisper were close with identical weights.** Both scored 5.3% on clean English and 16.4% on Danish, and their timed runs differed by less than half a second. This comparison used CrispASR’s standard `whisper` CLI backend. The [TheWhisper](#thewhisper-large-v3-turbo) option in Subtitle Edit uses TheStageAI’s separate model.
- **Cohere 2 led noisy English, French and German in this sample.** Parakeet Ultra led clean English and tied WhisperX on Danish. Small differences in this sample are not enough to establish a general ranking.
- **CPU speed did not predict recognition quality.** The OpenAI Python engine was fastest in the timed Whisper comparison, but inserted extra text in the joined Spanish sample. Results may differ on GPU or with film dialogue.

## SE5 Engine Notes

- **Whisper CPP** is shown as a single entry; the CPU / cuBLAS / Vulkan backends are selected from a secondary dropdown when Whisper CPP is selected.
- **Qwen3 ASR CPP** includes 0.6B and 1.7B model options, plus a forced-aligner model used for timing workflows.
- **Crisp ASR** is exposed as one engine that wraps multiple backends (Parakeet, Canary, Cohere, Fire Red, Fun-ASR Nano, GigaAM, GLM, Granite, Index-Echo, Jais, Qwen3, Mega, MOSS Diarize, Omni, Kyutai, SenseVoice, TheWhisper, Voxtral). Pick the backend from the Crisp ASR backend dropdown - see [Crisp ASR backends](#crisp-asr-backends) for what each one is good at, and [Choosing a model](#choosing-a-model) for measured accuracy.
- A **Forced aligner** option is shown for Crisp ASR backends and exposes the built-in aligner, Canary CTC, Qwen3, and the wav2vec2 zoo (12 language-specific CTC aligners that run on top of any Crisp ASR backend).
- **Detect speakers** (Crisp ASR backends, except MOSS Diarize which labels speakers itself) starts each line with the speaker, like `(speaker 0)`, using NVIDIA's Sortformer diarization (up to 8 speakers). The Nemotron-3-Diarization (Sortformer) model (107 MB) is downloaded on first use, and Crisp ASR v0.8.37 or newer is needed. Works best with backends that split lines where the speaker changes, like Parakeet and Cohere.
- **Purfview Faster Whisper XXL** has a **Multilingual (detect per segment)** language entry below **Auto detect**: the language is detected for every segment instead of once for the whole file, which helps with audio that switches between spoken languages.
- Automatic language detection: the Whisper engines (Whisper CPP, Purfview Faster Whisper XXL, CTranslate2, WhisperX, Const-me and OpenAI) and every Crisp ASR backend have an **Auto detect** entry at the top of the language list - except MOSS Diarize, which keeps its fixed languages.
- **Google Cloud Speech-to-Text** is Google's v2 API, which does not take API keys. In the Google Cloud console, create a project with billing, enable the Speech-to-Text API, create a service account with the *Cloud Speech Client* and *Storage Admin* roles, add a JSON key to it and pick that file as the **Key file**. If your organisation does not allow service account keys, leave the key file empty, run `gcloud auth application-default login` and fill in the **Project ID**. The other fields are **Region** (`us` or `eu` for chirp_3, or a specific region for other models), **Model** (`chirp_3`, `chirp_2`, `long`, `latest_long`...), a **Language** hint (leave it empty for automatic detection with the Chirp models), the Cloud Storage **bucket name** long audio is uploaded to (one named `<project>-subtitle-edit-stt` is created on first use, and uploads are deleted after each run), **Dynamic batching** (on by default - about a fifth of the price, but Google gives no latency guarantee) and a timeout.
- Each engine can have separate advanced command-line parameters.

## Crisp ASR backends

**Crisp ASR** is one engine wrapping many backends. Set **Engine** to *Crisp ASR*, then pick the backend from the Crisp ASR backend dropdown - the model list updates to that backend's models.

The languages column counts what the backend dropdown offers (an *auto* entry is not counted as a language).

**Output** is what you actually get back. *Native timings* means the backend times its own lines and can use the built-in aligner; *needs aligner* means the text arrives untimed and a forced aligner (Canary CTC, Qwen3, or a wav2vec2 aligner) places it in time. Anything else a backend adds - speaker labels, punctuation and casing - is called out there too.

| Backend | Languages | Output | Model size range | Good for |
|---------|-----------|------------|------------------|----------|
| **Parakeet** | 13 (European + zh, ja, ko) | Native timings | 75 MB - 2.14 GB | Fast, and covers European languages Cohere does not (Danish, Swedish, Finnish, Czech...). NVIDIA Parakeet TDT and RNN-T in 0.6B (v2 and v3) and 1.1B, plus the hybrid TDT+CTC models: `parakeet-tdt_ctc-110m` (the smallest Crisp ASR model of all) and `parakeet-tdt_ctc-1.1b` in q4_k, q8_0 and unquantized - same decoding and native timestamps as `parakeet-tdt-1.1b`, with a CTC head available to the runtime. Has a Japanese fine-tune |
| **Canary** | 25 (European) | Native timings | 705 MB - 1.97 GB | NVIDIA Canary 1B v2. Broad European coverage with its own timings; also usable as a CTC forced aligner for other backends |
| **Cohere** | 14 (en, fr, de, it, es, pt, el, nl, pl, zh, ja, ko, vi, ar) | Native timings | 284 MB - 4.30 GB | The default. Cohere Transcribe 2 (2B) is a strong starting point for the languages it supports. It led the noisy English, French and German samples in the [M4 CPU comparison](#whisper-runtimes-compared-on-an-m4-cpu). Transcribe 2 Nano (0.45B) is about twice as fast with a few more errors. VAD is always on. Needs Crisp ASR v0.8.57 or newer |
| **GigaAM** | 21 (Russian, European and Central Asian) | Native timings, punctuation + casing | 256 MB - 1.6 GB | GigaAM-Multilingual-v2 led the Russian results in the [validation-set comparison](#measured-word-error-rate) and is a fast alternative for French, German, Dutch and Polish. GigaAM-v4 is a small Russian + English model. VAD is always on. Needs Crisp ASR v0.8.56 or newer |
| **Jais** | 5 (Arabic + en, fr, es, it) | Native timings (from the VAD) | 3.2 - 6.1 GB | Jais-ASR: Modern Standard Arabic and the Egyptian, Gulf, Levantine and Maghrebi dialects. An option for Arabic dialects, but large and slower than the fast multilingual models. VAD is always on. Needs Crisp ASR v0.8.56 or newer |
| **MOSS Diarize** | 2 (en, zh) | Native timings + speaker labels | 1.41 - 1.82 GB | Labels who is speaking. This is the backend preselected by the text-to-speech speaker-separation workflow |
| **[TheWhisper](#thewhisper-large-v3-turbo)** | 100 | Native timings | 474 MB | TheStageAI’s Large v3 Turbo model. Supports automatic language detection and uses Silero and word-based splitting by default. Requires CrispASR v0.8.61 or later. |
| **Qwen3** | 30 | Needs aligner | 631 MB - 4.7 GB | Strong all-rounder in 0.6B and 1.7B, with an anime / visual-novel Japanese fine-tune. Also supplies the Qwen3 forced-aligner model |
| **Omni** | 149 | Needs aligner | 1.08 - 3.26 GB | By far the widest language coverage - the place to start for a language no other backend lists. Languages use NLLB-style codes (`eng_Latn`, `cmn_Hans`) |
| **Fire Red** | 49 | Needs aligner | 1 - 2.4 GB | FireRedASR2. Chinese-first, and the only backend covering Chinese regional languages: Cantonese, Shanghainese, Minnan, Gan, Hakka and Xiang |
| **GLM** | 17 | Needs aligner | 1.3 - 4.5 GB | GLM-ASR Nano, Chinese-first with a wide second tier of languages |
| **SenseVoice** | 5 (zh, yue, en, ja, ko) | Needs aligner | 136 - 469 MB | Tiny and quick for CJK audio - useful on machines where the larger backends are too slow |
| **Fun-ASR Nano** | 5 (en, zh, yue, ja, ko) | Needs aligner | 0.90 - 1.98 GB | CJK-focused Fun-ASR |
| **Index-Echo** | 3 target languages (Chinese → en, ja, es) | Native timings | 2.7 - 5.1 GB (model + decoder pair) | Speech *translation*: Chinese audio in, English, Japanese or Spanish subtitles out. The language dropdown picks the target language. Needs Crisp ASR v0.8.41 or newer |
| **Mega** | 2 (en, zh) | Needs aligner | 1.3 - 4.4 GB | Mega-ASR 1.7B. VAD is on by default (see the VAD section below) |
| **Granite** | 6 (en, fr, de, es, pt, ja) | Needs aligner | 1.54 - 5.58 GB | IBM Granite Speech 5.0 2B (`granite-speech-5.0-2b-*`, q4_k and f16) and 4.1 2B. For 4.1 the `plus` models are the newer revision; `mini` and `f16enc` trade encoder precision for size |
| **Kyutai** | 2 (en, fr) | Needs aligner | 0.67 - 5.01 GB | Kyutai STT in 1B and 2.6B |
| **Voxtral** | 8 | Needs aligner | 2.65 - 9.36 GB | Mistral Voxtral Mini 3B. The backend has no built-in aligner entry at all, so a CTC aligner is always used |

### TheWhisper Large v3 Turbo

Choose **Crisp ASR** as the engine and **TheWhisper** as the backend. Install CrispASR v0.8.61 or later and download `thewhisper-large-v3-turbo-q4_k.bin` (474 MB). Select the spoken language or **Auto detect**. The model supplies its own timestamps, so you can leave the forced aligner on **Built-in aligner**.

Leave **VAD** on **Auto** to use Silero. The default parameters `--max-len 50 --split-on-punct --split-on-word` keep words together when splitting long lines. Review very short cues after transcription.

TheWhisper is a useful option for Danish and Swedish if you can allow extra processing time. In a [FLEURS](https://huggingface.co/datasets/google/fleurs) comparison with CrispASR v0.8.61 on an Apple M4, each file contained the first 30 validation recordings for that language, separated by one second of silence. The table shows word error rate and processing time for one run per file.

| Backend and model | Danish (5 min 47 s) | Swedish (5 min 58 s) |
|---|---:|---:|
| TheWhisper Q4_K with Silero | 13.0% in 58 s | 13.0% in 57 s |
| Qwen3 Rumble-2-Flash Q8_0 with FireRed | 15.1% in 31 s | 13.6% in 31 s |
| Parakeet Ultra Q4_K | 19.4% in 8 s | 18.1% in 8 s |

The Swedish difference between TheWhisper and Rumble was only four word errors. For Danish, TheWhisper produced 10 cues under half a second, compared with four for Rumble. These are small samples of read speech. Try a short section of your video before choosing a backend.

### Picking a quantization

Most backends list the same model several times with a quantization suffix. The suffix only changes file size, memory use and speed - the model is the same:

- `q4_k` - smallest and fastest, with the most accuracy lost. A good first download
- `q5_0` / `q5_1` / `q6_k` - middle ground where offered
- `q8_0` - close to full precision at roughly half the size. The best default when disk space allows
- no suffix / `f16` / `unquantized` - full precision, largest and slowest, and rarely worth it over `q8_0`

A model name with a language in it (`-ja`, `-arabic`) is a fine-tune for that language and usually beats the general model on it - see below.

## Language-specific models

Some backends offer models fine-tuned for one language, which usually beat the general model on that language.

These models live under the **Crisp ASR** engine, not under the standalone Qwen3 ASR CPP engine. To reach them, set **Engine** to *Crisp ASR*, then pick the backend from the Crisp ASR backend dropdown - the model list updates to that backend's models. For Japanese:

| Backend | Model | Notes |
|---------|-------|-------|
| Crisp ASR Qwen3 | `qwen3-asr-1.7b-ja-anime-q8_0.gguf` (or `-q4_k.gguf`) | Fine-tuned on anime / visual novel speech - the best starting point for anime audio |
| Crisp ASR Cohere | `cohere-transcribe-2-q8_0.gguf` (also q4_k / f16, and Nano) | 2.0% character error rate on FLEURS Japanese, ahead of the old Cohere Japanese fine-tune (2.6%) |
| Crisp ASR Parakeet | `haas-ja-v1.0-dialogue-q8_0.gguf` (also q4_k / f16) | [DeNA’s Haas-ja Dialogue](https://huggingface.co/dena-ai/Haas-ja-v1.0-dialogue) is tuned for short replies, hesitation sounds and spoken numbers. It also aims to avoid subtitles during background noise alone. Requires Crisp ASR 0.8.50 or later. |
| Crisp ASR Parakeet | `haas-ja-v1.0-q8_0.gguf` (also q4_k / f16) | Original Haas-ja for general Japanese speech. Requires Crisp ASR 0.8.50 or later. |
| Crisp ASR Parakeet | `parakeet-tdt-0.6b-ja-q8_0.gguf` (also q4_k / unquantized) | Fast Japanese model |
| Whisper CPP, Purfview Faster Whisper XXL, Whisper CTranslate2, WhisperX | `anime.ja` | anime-whisper, a kotoba-whisper fine-tune for anime / visual novel dialogue - a Whisper model, so it is under the Whisper engines rather than Crisp ASR |

The general `qwen3-asr-1.7b` and Whisper `large-v3-turbo` models are also strong on Japanese if you prefer a single model for mixed content.

## How to Use

1. Open a video file in Subtitle Edit
2. Go to **Video → Speech to text...**
3. Select an **Engine** from the dropdown. Next to it are buttons for the engine website, engine download (when it is not installed yet) and engine settings (backend and update status, for installed local engines). A **Backend** dropdown appears below for Whisper CPP and Crisp ASR
4. Select a **Model** (larger models usually improve accuracy but take more time and disk space)
5. Select the **Input language** of the audio, or use auto-language when the selected engine supports it
6. Optionally enable:
   - **Translate to English** — Translate non-English audio to English
   - **Post processing** — Adjust timings, fix casing, merge lines, add periods, etc. (the settings button next to it opens the options)
7. Click **Transcribe** at the bottom right

## Models

Each engine has its own set of models. Common model sizes:
- **tiny** — Fastest, least accurate
- **base** — Good balance for quick work
- **small** — Better accuracy
- **medium** — High accuracy
- **large** / **large-v2** / **large-v3** — Best accuracy, slowest

Models ending in `.en` are English-only and perform better for English audio. Models with another language suffix are fine-tunes for that language: the Swedish `.sv` and Norwegian `.nb` models, and `anime.ja` - [anime-whisper](https://huggingface.co/litagin/anime-whisper), a Japanese fine-tune for anime and visual novel dialogue, offered by Whisper CPP, Purfview Faster Whisper XXL, Whisper CTranslate2 and WhisperX.

## Batch Mode

Transcribe multiple video files at once:
1. Switch to **Batch mode** at the bottom left. If you open Speech to text without a video, the window starts in batch mode.
2. Add video files
3. Click **Transcribe**
4. Results are saved as `.srt` files next to the video files

**Add language code to file name** names the output `video.en.srt` instead of `video.srt`.

## Advanced Settings

Click the **Advanced** button to configure custom command-line arguments for the Whisper engine:
- Use VAD (voice activity detection) for better timing
- Highlight spoken words in the transcript
- Adjust temperature or other model parameters

Advanced settings are stored per engine, so you can keep separate parameters for Whisper CPP, Qwen3 ASR, Crisp ASR, and other engines.

### Voice activity detection with Crisp ASR

With **VAD** set to **Auto**, Subtitle Edit uses Silero for **Cohere**, **Mega**, **Granite**, **Index-Echo**, **GigaAM**, **Jais** and **TheWhisper**. **Qwen3** uses FireRedVAD. For other backends, choose a detector in the **VAD** dropdown to enable it. Voice detection can prevent missing or repeated words where the engine would otherwise cut long audio into fixed chunks.

VAD usually gives tighter timings, but on some material it drops quiet speech and clips the first word of a line. Crisp ASR has no `--no-vad` switch, so VAD is turned off by asking for fixed chunking instead: add `--chunk-seconds 30` (or `-ck 30`) to the advanced parameters, and Subtitle Edit leaves `--vad` out of the command line entirely. Expect the trade-off that comes with it - with VAD off, long stretches of silence or music can produce invented lines.

If quiet words are missing, select **Silero** and append `--vad-threshold 0.25` to the advanced parameters. Subtitle Edit still supplies the selected model. Remove the parameter to restore the default of 0.50. If you have set `--chunk-seconds` or `-ck`, remove it first. To supply your own detector explicitly, use **Enable VAD** to insert `--vad` and the model path.

A lower threshold helped on unusually quiet English recordings. The results below use CrispASR v0.8.61 and Silero v6.2.0 on the first 90 English FLEURS validation recordings in three batches of 30, plus 30 recordings per other language. Percentages are pooled word error rates. Lower is better.

| Backend and sample | 0.50 (default) | 0.25 |
|---|---:|---:|
| TheWhisper Q4_K, English | 12.92% | 10.27% |
| TheWhisper Q4_K, Danish, French, German and Swedish | 8.03% | 8.03% |
| Cohere Transcribe 2 Q8_0, English | 12.39% | 9.69% |
| Cohere Transcribe 2 Q8_0, Dutch, French, German, Italian, Polish, Portuguese and Spanish | 2.83% | 2.94% |

Check the audio level if entire lines are missing. In the last English batch, Cohere missed three recordings at both thresholds. After normalizing each clip separately to a peak of −3 dBFS before joining them, Cohere covered all 30 clips and scored 5.17% at both settings. Normalizing a whole video at once can leave quiet scenes unchanged if other scenes are already loud.

Try the setting on a short section first. Lowering the threshold left the same gaps when we added pink noise to the second English batch at a file-wide signal-to-noise ratio of 10 dB.

If a Crisp ASR run with VAD comes back with no lines at all - Silero can reject a short clip as non-speech - Subtitle Edit retries once with VAD suppressed before reporting an empty result.

### Crisp ASR GPU builds on Linux

On Linux x64 the Crisp ASR download asks for a build: CPU, Vulkan, CUDA (12 or 13) or ROCm.

- **CUDA**: the Linux CUDA build does **not** include the CUDA runtime (the Windows build does). Install the CUDA toolkit from your distribution - it provides `libcudart` and `libcublas` - and pick the CUDA build with the same major version: CUDA 12 needs `libcudart.so.12` / `libcublas.so.12`, CUDA 13 needs the `.so.13` pair. Check the installed version with your package manager (for example `pacman -Q cuda` on Arch-based distributions).
- **Vulkan** only needs the GPU driver, so it is the easiest GPU option when you do not want to install CUDA.

Without the right runtime, the CUDA build does not fail - it quietly runs on the CPU, which is much slower. Subtitle Edit detects this after the run, writes it to the tools log and shows a *GPU not used* warning (once per session) that names the missing libraries. To check by hand:

```bash
ldd ~/.config/"Subtitle Edit"/CrispASR/libggml-cuda.so | grep "not found"
```

## Isolate speech (Crisp ASR)

With a Crisp ASR engine selected, **Isolate speech (slow)** splits the speech from music and sound effects before the audio is transcribed. The engine - and its voice activity detection - then only hears the dialogue.

Use it for audio with loud or constant music: trailers, music videos, action scenes, anime. On such audio it recovers lines that are otherwise dropped, stops line starts from being clipped, and keeps a subtitle from stretching across a musical passage. On plain dialogue it changes little and is not worth the wait.

- The first use downloads a source separation model (Mel-Band RoFormer, 457 MB) into the Crisp ASR models folder.
- It is slow: about as long as the audio itself on a GPU (Metal, CUDA, Vulkan), and many times longer on CPU only.
- There is no progress percentage while the speech is being isolated - only the elapsed time.
- If the separation fails, the original audio is transcribed instead and the console log says so.

## Post-Processing Settings

Click the settings button next to **Post processing** to configure:
- Adjust timings (using waveform peak data)
- Fix short durations
- Fix casing
- Add periods
- Merge short lines
- Split long lines
- Remove non-speech lines (lines that only describe sound, like "[Music]")
- Remove repeated lines (lines that repeat the previous line word for word)
- Show quality report after transcription (see below)
- Change underline to color (useful for highlight spoken words)
- Multiple replace - runs your saved [Multiple replace](edit.md#multiple-replace) rules (active categories only) on the transcript, e.g. to correct product names or terms the engine keeps mishearing; text only, timings are kept (off by default; works with every engine, also in batch mode)
- Fix common errors - runs the rules of a saved [Fix common errors](fix-common-errors.md) profile as the last step (off by default; also applies to batch mode, so no second pass in Batch convert is needed)

## Transcription Quality Report

With **Show quality report after transcription** ticked (the default), a report window opens after a transcription that has something to flag - nothing opens for a clean result. It checks the finished subtitle against your general timing settings, so it agrees with what the main grid colors as errors:

- **Too short** - display time below the minimum, or reading speed above the maximum
- **Too long** - display time above the maximum, or a long span with almost no text (the typical hallucination: two or three words stretched over 10-30 seconds)
- **Overlap** - a line that ends after the next one starts
- **Non-speech** - lines that only describe sound, like `[Music]` or `(laughs)`
- **Repeated** - the same text as the previous line (an engine loop)

Summary cards at the top filter the table by category; each row shows the line number, time codes, a detail (duration, cps or overlap) and the text. Lines the post-processor already dropped - when **Remove non-speech lines** or **Remove repeated lines** is on - are listed as *removed*, so you can tell what was fixed from what is still there. **Export...** copies the report to the clipboard or saves it as text, an Excel file or a web page. *Do not show again* turns the report off; it is the same setting as the post-processing checkbox.

## Console Log

The console log at the bottom shows real-time output from the Whisper process, useful for debugging issues.

## Tips

- For NVIDIA GPU users, use the **Whisper CPP** cuBLAS backend or **Purfview Faster Whisper XXL** for fastest transcription
- If you get "CUDA out of memory" errors, try a smaller model
- The `--standard` parameter is automatically added for Purfview Faster Whisper XXL
- Right-click the window for **View tools log file** and, for downloadable engines, a re-download item
- If an engine executable has gone missing (typically quarantined by antivirus software), Subtitle Edit detects it when transcription starts, names the missing file, and offers to re-download the engine
- If a new engine has no model installed yet, let Subtitle Edit download both the engine and the selected model before starting transcription
