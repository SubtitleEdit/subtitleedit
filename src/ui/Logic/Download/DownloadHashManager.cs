using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.UiLogic;

namespace Nikse.SubtitleEdit.Logic.Download;

/// <summary>
/// Central registry of SHA-256 hashes for downloadable artifacts (release archives).
/// Used to decide whether a locally installed download is up to date, outdated, or unrecognized.
/// </summary>
public static class DownloadHashManager
{
    public enum UpdateStatus
    {
        /// <summary>Hash is not in the known set — do not prompt for updates.</summary>
        Unknown,

        /// <summary>Hash matches the latest known release.</summary>
        UpToDate,

        /// <summary>Hash is known but older than the latest release.</summary>
        UpdateAvailable,
    }

    public static class CrispAsr
    {
        // Hashes of the release archive (.zip / .tar.gz) — used when a sidecar hash exists alongside the install.
        public const string WindowsCuda = "CrispAsr.Windows.Cuda";
        public const string WindowsCuda13 = "CrispAsr.Windows.Cuda13";
        public const string WindowsVulkan = "CrispAsr.Windows.Vulkan";
        public const string WindowsCpu = "CrispAsr.Windows.Cpu";
        public const string WindowsCpuLegacy = "CrispAsr.Windows.CpuLegacy";
        public const string MacOs = "CrispAsr.MacOs";

        /// <summary>
        /// Intel Macs - upstream's crispasr-macos-x86_64.tar.gz from v0.8.39, built by
        /// SubtitleEdit/support-files before that; see <see cref="CrispAsrDownloadService"/>. Its own key because it is a different
        /// archive with its own history, and an arm64 hash must never read as up to date
        /// on an Intel install (or the other way round).
        /// </summary>
        public const string MacOsX64 = "CrispAsr.MacOsX64";

        /// <summary>
        /// Intel Macs without AVX2/FMA - upstream's crispasr-macos-x86_64-cpu-legacy.tar.gz from
        /// v0.8.40, when <see cref="MacOsX64"/> started needing AVX2 + FMA + F16C.
        /// </summary>
        public const string MacOsX64Legacy = "CrispAsr.MacOsX64Legacy";
        public const string Linux = "CrispAsr.Linux";
        public const string LinuxCuda = "CrispAsr.Linux.Cuda";
        public const string LinuxCuda13 = "CrispAsr.Linux.Cuda13";
        public const string LinuxVulkan = "CrispAsr.Linux.Vulkan";
        public const string LinuxHip = "CrispAsr.Linux.Hip";
        public const string LinuxArm = "CrispAsr.Linux.Arm";

        // Hashes of the unpacked main executable (crispasr.exe / crispasr) — used to detect the
        // installed version when no sidecar is present (e.g. installs from older SE builds).
        public const string WindowsCudaExecutable = "CrispAsr.Windows.Cuda.Executable";
        public const string WindowsCuda13Executable = "CrispAsr.Windows.Cuda13.Executable";
        public const string WindowsVulkanExecutable = "CrispAsr.Windows.Vulkan.Executable";
        public const string WindowsCpuExecutable = "CrispAsr.Windows.Cpu.Executable";
        public const string WindowsCpuLegacyExecutable = "CrispAsr.Windows.CpuLegacy.Executable";
        public const string MacOsExecutable = "CrispAsr.MacOs.Executable";
        public const string MacOsX64Executable = "CrispAsr.MacOsX64.Executable";
        public const string MacOsX64LegacyExecutable = "CrispAsr.MacOsX64Legacy.Executable";
        public const string LinuxExecutable = "CrispAsr.Linux.Executable";
        public const string LinuxCudaExecutable = "CrispAsr.Linux.Cuda.Executable";
        public const string LinuxCuda13Executable = "CrispAsr.Linux.Cuda13.Executable";
        public const string LinuxVulkanExecutable = "CrispAsr.Linux.Vulkan.Executable";
        public const string LinuxHipExecutable = "CrispAsr.Linux.Hip.Executable";
        public const string LinuxArmExecutable = "CrispAsr.Linux.Arm.Executable";
    }

    public static class Qwen3AsrCpp
    {
        // Hashes of the release archive (.zip) — used when a sidecar hash exists alongside the install.
        public const string Windows = "Qwen3AsrCpp.Windows";
        public const string WindowsVulkan = "Qwen3AsrCpp.Windows.Vulkan";
        public const string MacArm64 = "Qwen3AsrCpp.MacArm64";
        public const string MacX64 = "Qwen3AsrCpp.MacX64";
        public const string Linux = "Qwen3AsrCpp.Linux";
        public const string LinuxVulkan = "Qwen3AsrCpp.Linux.Vulkan";
        public const string LinuxArm64 = "Qwen3AsrCpp.LinuxArm64";

        // Hashes of the unpacked qwen3-asr-cli(.exe) — used to detect the installed version when
        // no sidecar is present. That is every install up to and including v5.1.0-rc4: the sidecar
        // for this engine is first written by the release that introduces these keys, so the
        // executable fallback is what recognizes the old, broken-JSON builds (issue #11375).
        public const string WindowsExecutable = "Qwen3AsrCpp.Windows.Executable";
        public const string WindowsVulkanExecutable = "Qwen3AsrCpp.Windows.Vulkan.Executable";
        public const string MacArm64Executable = "Qwen3AsrCpp.MacArm64.Executable";
        public const string MacX64Executable = "Qwen3AsrCpp.MacX64.Executable";
        public const string LinuxExecutable = "Qwen3AsrCpp.Linux.Executable";
        public const string LinuxVulkanExecutable = "Qwen3AsrCpp.Linux.Vulkan.Executable";
        public const string LinuxArm64Executable = "Qwen3AsrCpp.LinuxArm64.Executable";
    }

    public static class CrispEmbed
    {
        // Hashes of the release archive (.zip / .tar.gz) — recognised from the .installed.sha256
        // sidecar written at install time. Index 0 must match the release CrispEmbedDownloadService.cs
        // is pinned to. Like OmniVoice there is no executable-hash fallback: CrispEmbed has only
        // ever shipped via SE with a sidecar.
        public const string WindowsCuda = "CrispEmbed.Windows.Cuda";
        public const string WindowsVulkan = "CrispEmbed.Windows.Vulkan";
        public const string WindowsCpu = "CrispEmbed.Windows.Cpu";
        public const string MacOs = "CrispEmbed.MacOs";
        public const string Linux = "CrispEmbed.Linux";
        public const string LinuxCuda = "CrispEmbed.Linux.Cuda";
        public const string LinuxArm = "CrispEmbed.Linux.Arm";
    }

    public static class LlamaCpp
    {
        // Hashes of the release archive (.zip / .tar.gz) — used when a sidecar hash exists alongside the install.
        public const string WindowsCpu = "LlamaCpp.Windows.Cpu";
        public const string WindowsVulkan = "LlamaCpp.Windows.Vulkan";
        public const string WindowsCuda = "LlamaCpp.Windows.Cuda";
        public const string WindowsCuda13 = "LlamaCpp.Windows.Cuda13";
        public const string LinuxCpu = "LlamaCpp.Linux.Cpu";
        public const string LinuxVulkan = "LlamaCpp.Linux.Vulkan";
        public const string LinuxArm64Cpu = "LlamaCpp.Linux.Arm64.Cpu";
        public const string LinuxArm64Vulkan = "LlamaCpp.Linux.Arm64.Vulkan";
        public const string MacOsArm64 = "LlamaCpp.MacOs.Arm64";
        public const string MacOsX64 = "LlamaCpp.MacOs.X64";

        // CUDA runtime sidecar archives (NVIDIA cudart redistributables) downloaded
        // separately by LlamaCppDownloadService.DownloadCudaRuntime when the user
        // picks one of the Windows CUDA variants - one per CUDA major version.
        public const string WindowsCudaRuntime = "LlamaCpp.Windows.CudaRuntime";
        public const string WindowsCuda13Runtime = "LlamaCpp.Windows.Cuda13Runtime";

        // Hashes of the unpacked llama-server / llama-server.exe — used to detect the installed
        // version when no sidecar is present (e.g. installs from older SE builds). The Windows
        // CPU/Vulkan/CUDA builds ship an identical llama-server.exe (the backend lives in the
        // ggml-*.dll), as do the two Linux builds, so there is a single executable key per OS
        // (plus per-arch on macOS / Linux) — enough to tell "outdated" from "up to date".
        public const string WindowsExecutable = "LlamaCpp.Windows.Executable";
        public const string LinuxExecutable = "LlamaCpp.Linux.Executable";
        public const string LinuxArm64Executable = "LlamaCpp.Linux.Arm64.Executable";
        public const string MacOsArm64Executable = "LlamaCpp.MacOs.Arm64.Executable";
        public const string MacOsX64Executable = "LlamaCpp.MacOs.X64.Executable";
    }

    // Pinned archives without a sidecar - the hash only guards the download
    // against a corrupt, truncated or tampered file. Index 0 must match the URL in the service,
    // and PinnedHashUrls must record that URL.
    public static class Ffmpeg
    {
        public const string Windows = "Ffmpeg.Windows";
        public const string MacOsX64 = "Ffmpeg.MacOs.X64";
        public const string MacOsArm64 = "Ffmpeg.MacOs.Arm64";
    }

    public static class Tesseract
    {
        public const string Windows = "Tesseract.Windows";
    }

    public static class LibMpv
    {
        public const string WindowsX64 = "LibMpv.Windows.X64";
        public const string WindowsArm64 = "LibMpv.Windows.Arm64";
        public const string DllWindowsX64 = "LibMpv.Dll.Windows.X64";
        public const string DllWindowsArm64 = "LibMpv.Dll.Windows.Arm64";
    }

    public static class LibVlc
    {
        public const string WindowsX64 = "LibVlc.Windows.X64";
        public const string WindowsX86 = "LibVlc.Windows.X86";
        public const string MacOsX64 = "LibVlc.MacOs.X64";
    }

    public static class OmniVoice
    {
        // Hashes of the release archive (.zip) - used at download time to fail fast on a corrupt
        // or tampered file, and later to recognise the installed version from the .installed.sha256
        // sidecar. There is no executable-hash fallback because OmniVoice has only ever shipped via
        // SE with a sidecar (no legacy installs to migrate).
        public const string WindowsCpu = "OmniVoice.Windows.Cpu";
        public const string WindowsVulkan = "OmniVoice.Windows.Vulkan";
        public const string WindowsCuda = "OmniVoice.Windows.Cuda";
        public const string MacOs = "OmniVoice.MacOs";
        public const string LinuxX64 = "OmniVoice.Linux.X64";
        public const string LinuxArm64 = "OmniVoice.Linux.Arm64";
        public const string Voices = "OmniVoice.Voices";
    }

    public static class Qwen3TtsCpp
    {
        // Hashes of the release archive (.zip) - same role as OmniVoice's set. Index 0 must match
        // whatever release Qwen3TtsCppDownloadService.cs is pinned to, otherwise installs will be
        // misreported as "update available" immediately after a fresh download.
        public const string WindowsVulkan = "Qwen3TtsCpp.Windows.Vulkan";
        public const string WindowsCpu = "Qwen3TtsCpp.Windows.Cpu";
        public const string WindowsCuda = "Qwen3TtsCpp.Windows.Cuda";
        public const string MacOs = "Qwen3TtsCpp.MacOs";
        public const string LinuxX64 = "Qwen3TtsCpp.Linux.X64";
        public const string LinuxArm64 = "Qwen3TtsCpp.Linux.Arm64";
        public const string Voices = "Qwen3TtsCpp.Voices";
    }

    public static class Qwen3TtsCrispAsr
    {
        // Hashes of the GGUF model files served by cstr's HuggingFace repos. Unlike the
        // qwen3-tts.cpp archive keys these never change unless cstr re-uploads a model, so
        // each key holds a single hash rather than a release-pinned list.
        public const string VoiceDesignTalker = "Qwen3TtsCrispAsr.VoiceDesignTalker";
        public const string CustomVoiceTalker = "Qwen3TtsCrispAsr.CustomVoiceTalker";
        public const string BaseTalker = "Qwen3TtsCrispAsr.BaseTalker";
        public const string Codec = "Qwen3TtsCrispAsr.Codec";
    }

    public static class VibeVoiceCrispAsr
    {
        // SHA-256 of the GGUF talker files served by cstr's HuggingFace repo. Same shape as
        // the Qwen3 keys — pulled from the HF tree API's lfs.oid for each file, verified
        // against a local sha256sum of the Q8_0 file.
        public const string TalkerQ4K = "VibeVoiceCrispAsr.TalkerQ4K";
        public const string TalkerQ8_0 = "VibeVoiceCrispAsr.TalkerQ8_0";
        public const string TalkerF16 = "VibeVoiceCrispAsr.TalkerF16";
    }

    public static class IndexTtsCrispAsr
    {
        // SHA-256 of the GPT talker (3 quants) and the shared BigVGAN codec. Verified
        // against local sha256sum of the Q8_0 + bigvgan files.
        public const string TalkerQ4K = "IndexTtsCrispAsr.TalkerQ4K";
        public const string TalkerQ8_0 = "IndexTtsCrispAsr.TalkerQ8_0";
        public const string TalkerF16 = "IndexTtsCrispAsr.TalkerF16";
        public const string Codec = "IndexTtsCrispAsr.Codec";
    }

    public static class PocketTtsCrispAsr
    {
        // SHA-256 of the per-language Pocket TTS checkpoints on cstr/pocket-tts-GGUF (HF LFS
        // oid; the English F16 value was confirmed against a local sha256sum of the
        // downloaded file).
        public const string EnglishF16 = "PocketTtsCrispAsr.EnglishF16";
        public const string EnglishQ8_0 = "PocketTtsCrispAsr.EnglishQ8_0";
        public const string GermanQ8_0 = "PocketTtsCrispAsr.GermanQ8_0";
        public const string SpanishQ8_0 = "PocketTtsCrispAsr.SpanishQ8_0";
        public const string ItalianQ8_0 = "PocketTtsCrispAsr.ItalianQ8_0";
        public const string PortugueseQ8_0 = "PocketTtsCrispAsr.PortugueseQ8_0";
        public const string FrenchQ8_0 = "PocketTtsCrispAsr.FrenchQ8_0";
    }

    public static class SupertonicCrispAsr
    {
        // SHA-256 of supertonic3-f16.gguf on cstr/supertonic-3-GGUF (HF LFS oid, confirmed
        // against a local sha256sum of the downloaded file).
        public const string ModelF16 = "SupertonicCrispAsr.ModelF16";
    }

    public static class DotsTtsCrispAsr
    {
        // SHA-256 of the dots.tts SOAR GGUFs on cstr/dots-tts-soar-GGUF (HF LFS oid; the
        // vocoder and speaker-encoder values were confirmed against a local sha256sum of the
        // downloaded files).
        public const string CoreQ4K = "DotsTtsCrispAsr.CoreQ4K";
        public const string CoreQ8_0 = "DotsTtsCrispAsr.CoreQ8_0";
        public const string CoreF16 = "DotsTtsCrispAsr.CoreF16";
        public const string Vocoder = "DotsTtsCrispAsr.Vocoder";
        public const string SpeakerEncoder = "DotsTtsCrispAsr.SpeakerEncoder";
    }

    public static class Confucius4TtsCrispAsr
    {
        // SHA-256 of the Confucius4-TTS GGUFs on cstr/confucius4-tts-GGUF (HF LFS oid; the Q8_0
        // pair, the vocoder and the w2v encoder were confirmed against a local sha256sum of the
        // downloaded files).
        public const string T2sQ8_0 = "Confucius4TtsCrispAsr.T2sQ8_0";
        public const string T2sF16 = "Confucius4TtsCrispAsr.T2sF16";
        public const string S2aQ8_0 = "Confucius4TtsCrispAsr.S2aQ8_0";
        public const string S2aF16 = "Confucius4TtsCrispAsr.S2aF16";
        public const string Vocoder = "Confucius4TtsCrispAsr.Vocoder";
        public const string W2v = "Confucius4TtsCrispAsr.W2v";
    }

    public static class IndexTts25AudioCpp
    {
        // SHA-256 of the IndexTTS-2.5 GGUFs on audio-cpp/audio.cpp-gguf (HF LFS oid, confirmed
        // against a local sha256sum of the Q8_0 file), plus the audio.cpp engine archives we
        // build ourselves in SubtitleEdit/support-files.
        public const string ModelQ8_0 = "IndexTts25AudioCpp.ModelQ8_0";
        public const string ModelF16 = "IndexTts25AudioCpp.ModelF16";
        public const string EngineMacArm64 = "IndexTts25AudioCpp.EngineMacArm64";
        public const string EngineWindowsCpu = "IndexTts25AudioCpp.EngineWindowsCpu";
        public const string EngineWindowsVulkan = "IndexTts25AudioCpp.EngineWindowsVulkan";
        public const string EngineWindowsCuda = "IndexTts25AudioCpp.EngineWindowsCuda";
        public const string EngineLinuxCpu = "IndexTts25AudioCpp.EngineLinuxCpu";
        public const string EngineLinuxVulkan = "IndexTts25AudioCpp.EngineLinuxVulkan";
        public const string EngineLinuxCuda = "IndexTts25AudioCpp.EngineLinuxCuda";
    }

    public static class HiggsTtsAudioCpp
    {
        // SHA-256 of the Higgs Audio v3 TTS 4B GGUFs on audio-cpp/audio.cpp-gguf (HF LFS oid).
        // The engine binaries are the shared audio.cpp archives keyed under IndexTts25AudioCpp.
        public const string ModelQ8_0 = "HiggsTtsAudioCpp.ModelQ8_0";
        public const string ModelBf16 = "HiggsTtsAudioCpp.ModelBf16";
    }

    public static class FishTtsAudioCpp
    {
        // SHA-256 of the Fish Audio S2 Pro GGUFs on audio-cpp/audio.cpp-gguf (HF LFS oid).
        // The engine binaries are the shared audio.cpp archives keyed under IndexTts25AudioCpp.
        public const string ModelQ8_0 = "FishTtsAudioCpp.ModelQ8_0";
        public const string ModelBf16 = "FishTtsAudioCpp.ModelBf16";
    }

    public static class AceStepAudioCpp
    {
        // SHA-256 of the ACE-Step 1.5 Turbo GGUF on audio-cpp/audio.cpp-gguf (HF LFS oid), used by
        // Video > Generate background music. The runtime is the shared audio.cpp archive keyed
        // under IndexTts25AudioCpp.
        public const string ModelQ8_0 = "AceStepAudioCpp.ModelQ8_0";
    }

    public static class SidonAudioCpp
    {
        // SHA-256 of the Sidon v0.1 GGUF on audio-cpp/audio.cpp-gguf (HF LFS oid), used to clean
        // voice-clone references. The runtime is the shared audio.cpp archive keyed under
        // IndexTts25AudioCpp.
        public const string ModelF32 = "SidonAudioCpp.ModelF32";
    }

    public static class FireRedTts3AudioCpp
    {
        // SHA-256 of the FireRedTTS3-Base GGUFs on audio-cpp/audio.cpp-gguf (HF LFS oid).
        // The engine binaries are the shared audio.cpp archives keyed under IndexTts25AudioCpp.
        public const string ModelQ8_0 = "FireRedTts3AudioCpp.ModelQ8_0";
        public const string ModelOrig = "FireRedTts3AudioCpp.ModelOrig";
    }

    public static class BreezeTtsAudioCpp
    {
        // SHA-256 of the Breeze TTS 2 GGUFs on audio-cpp/audio.cpp-gguf (HF LFS oid).
        // The engine binaries are the shared audio.cpp archives keyed under IndexTts25AudioCpp.
        public const string ModelQ8_0 = "BreezeTtsAudioCpp.ModelQ8_0";
        public const string ModelBf16 = "BreezeTtsAudioCpp.ModelBf16";
    }

    public static class KugelAudioAudioCpp
    {
        // SHA-256 of the KugelAudio-0-Open GGUFs on audio-cpp/audio.cpp-gguf (HF LFS oid).
        // The engine binaries are the shared audio.cpp archives keyed under IndexTts25AudioCpp.
        public const string ModelQ4_K = "KugelAudioAudioCpp.ModelQ4_K";
        public const string ModelQ8_0 = "KugelAudioAudioCpp.ModelQ8_0";

        // The acoustic encoder (reference-audio cloning) and the clone-aware model spec, which
        // the preset-only GGUFs above lack; both from SubtitleEdit/support-files.
        public const string ReferenceEncoder = "KugelAudioAudioCpp.ReferenceEncoder";
        public const string ModelSpec = "KugelAudioAudioCpp.ModelSpec";
    }

    public static class VoxtralTtsAudioCpp
    {
        // SHA-256 of the Voxtral-4B-TTS-2603 GGUFs on audio-cpp/audio.cpp-gguf (HF LFS oid).
        // The engine binaries are the shared audio.cpp archives keyed under IndexTts25AudioCpp.
        public const string ModelQ8_0 = "VoxtralTtsAudioCpp.ModelQ8_0";
        public const string ModelBf16 = "VoxtralTtsAudioCpp.ModelBf16";
    }

    public static class ZonosTtsCrispAsr
    {
        // SHA-256 of the ZONOS3-Mini backbone and fast codec (Zyphra/ZONOS3-Mini gguf/, HF tree
        // API lfs.oid). The preset voice embeddings carry their hashes in ZonosVoicePresets.
        public const string Backbone = "ZonosTtsCrispAsr.Backbone";
        public const string Codec = "ZonosTtsCrispAsr.Codec";
    }

    public static class CosyVoice3CrispAsr
    {
        // SHA-256 of every GGUF the cosyvoice3-tts backend needs. We stage all of them in
        // CrispAsr/models/ rather than letting crispasr --auto-download them, so each has a
        // verified hash. Hashes are HF LFS oid from the tree API. Companions are F16-only —
        // crispasr 0.6.12's sibling discovery is hardcoded to those filenames.
        public const string LlmQ4K = "CosyVoice3CrispAsr.LlmQ4K";
        public const string LlmF16 = "CosyVoice3CrispAsr.LlmF16";
        public const string LlmRlQ4K = "CosyVoice3CrispAsr.LlmRlQ4K";
        public const string LlmRlF16 = "CosyVoice3CrispAsr.LlmRlF16";
        public const string FlowF16 = "CosyVoice3CrispAsr.FlowF16";
        public const string HiftF16 = "CosyVoice3CrispAsr.HiftF16";
        public const string S3TokF16 = "CosyVoice3CrispAsr.S3TokF16";
        public const string CampPlusF16 = "CosyVoice3CrispAsr.CampPlusF16";
        public const string VoicesGguf = "CosyVoice3CrispAsr.VoicesGguf";
    }

    public static class F5TtsCrispAsr
    {
        // SHA-256 of the F16 talker (single GGUF — Vocos vocoder is bundled in).
        public const string TalkerF16 = "F5TtsCrispAsr.TalkerF16";
    }

    public static class VoxCPM2CrispAsr
    {
        // SHA-256 of each GGUF the voxcpm2-tts backend needs: the two main quants and the small
        // shared voxcpm2-ref.gguf companion. Hashes are the HF LFS oid from the tree API.
        public const string ModelQ4K = "VoxCPM2CrispAsr.ModelQ4K";
        public const string ModelF16 = "VoxCPM2CrispAsr.ModelF16";
        public const string Ref = "VoxCPM2CrispAsr.Ref";
    }

    public static class OmniVoiceCrispAsr
    {
        // SHA-256 of each GGUF the omnivoice backend needs: the three main quants and the F16
        // tokenizer companion. The q8_0 tokenizer is deliberately absent — it breaks reference
        // encoding, so SE never downloads it. Hashes are the HF LFS oid from the tree API.
        public const string ModelQ4K = "OmniVoiceCrispAsr.ModelQ4K";
        public const string ModelQ8_0 = "OmniVoiceCrispAsr.ModelQ8_0";
        public const string ModelF16 = "OmniVoiceCrispAsr.ModelF16";
        public const string TokenizerF16 = "OmniVoiceCrispAsr.TokenizerF16";
    }

    public static class MossTtsCrispAsr
    {
        // SHA-256 of each GGUF the moss-tts backend needs: the four backbone quants and the
        // shared moss-tts-v1.5-codec.gguf companion. Hashes are the HF LFS oid from the tree API.
        public const string ModelQ4K = "MossTtsCrispAsr.ModelQ4K";
        public const string ModelQ6K = "MossTtsCrispAsr.ModelQ6K";
        public const string ModelQ8 = "MossTtsCrispAsr.ModelQ8";
        public const string ModelF16 = "MossTtsCrispAsr.ModelF16";
        public const string Codec = "MossTtsCrispAsr.Codec";
    }

    public static class KokoroTtsCpp
    {
        // Hashes of the release archive (.zip) - same role as OmniVoice's set. Index 0 must match
        // whatever release KokoroTtsCppDownloadService.cs is pinned to.
        public const string Windows = "KokoroTtsCpp.Windows";
        public const string MacOs = "KokoroTtsCpp.MacOs";
        public const string LinuxX64 = "KokoroTtsCpp.Linux.X64";
        public const string LinuxArm64 = "KokoroTtsCpp.Linux.Arm64";
    }

    public static class Piper
    {
        // Release archive hashes used to verify downloads and track the installed engine.
        public const string Windows = "Piper.Windows";
        public const string MacOs = "Piper.MacOs";
        public const string MacOsArm64 = "Piper.MacOs.Arm64";
        public const string LinuxX64 = "Piper.Linux.X64";
        public const string LinuxArm64 = "Piper.Linux.Arm64";
    }

    public static class WhisperCpp
    {
        // Hashes of the release archive (.zip) — used when a sidecar hash exists alongside the install.
        // Each backend has its own folder (Cpp / CppCuBlas / CppVulkan), so the variant is implicit.
        public const string WindowsBlas = "WhisperCpp.Windows.Blas";       // whisper-blas-bin-x64.zip — default Cpp on Windows
        public const string WindowsCuBlas = "WhisperCpp.Windows.CuBlas";   // whisper-cublas-12.4.0-bin-x64.zip
        public const string WindowsVulkan = "WhisperCpp.Windows.Vulkan";   // whisper-vulkan-x64.zip
        public const string MacOs = "WhisperCpp.MacOs";                    // whisper-mac.zip
        public const string LinuxVulkan = "WhisperCpp.Linux.Vulkan";       // whisper-vulkan-linux64.zip — default Cpp on Linux
        public const string LinuxCuda = "WhisperCpp.Linux.Cuda";           // whisper-cuda-linux64.zip — CuBlas backend on Linux

        // Hashes of the unpacked main executable (whisper-cli / whisper-cli.exe) — used to detect
        // the installed version when no sidecar is present (e.g. installs from older SE builds).
        // The Linux Vulkan and CUDA builds shipped an identical whisper-cli up to v1.8.4 (the
        // backend lives in libggml-*.so), and they have differed since v1.8.5. Either way the
        // lookup is unambiguous: the key comes from the engine choice being asked about, and each
        // backend has its own install folder, so a hash shared by both lists is simply listed
        // under both.
        public const string WindowsBlasExecutable = "WhisperCpp.Windows.Blas.Executable";
        public const string WindowsCuBlasExecutable = "WhisperCpp.Windows.CuBlas.Executable";
        public const string WindowsVulkanExecutable = "WhisperCpp.Windows.Vulkan.Executable";
        public const string MacOsExecutable = "WhisperCpp.MacOs.Executable";
        public const string LinuxVulkanExecutable = "WhisperCpp.Linux.Vulkan.Executable";
        public const string LinuxCudaExecutable = "WhisperCpp.Linux.Cuda.Executable";
    }

    public static class PurfviewFasterWhisperXxl
    {
        // Hashes of the release archive (.7z) — written to the sidecar at install time.
        // Upstream publishes every build under one rolling "Faster-Whisper-XXL" tag, so it is the
        // file name pinned in WhisperDownloadService.cs that identifies the release, not the tag.
        public const string Windows = "PurfviewFasterWhisperXxl.Windows";   // Faster-Whisper-XXL_<rev>_windows.7z
        public const string Linux = "PurfviewFasterWhisperXxl.Linux";       // Faster-Whisper-XXL_<rev>_linux.7z
    }

    public static class WhisperCTranslate2
    {
        // Hashes of the release archive (.zip) — written to the sidecar at install time.
        public const string Windows = "WhisperCTranslate2.Windows";         // whisper-ctranslate2-win64.zip
        public const string MacArm64 = "WhisperCTranslate2.MacArm64";       // whisper-ctranslate2-mac.zip
        public const string LinuxX64 = "WhisperCTranslate2.Linux.X64";      // whisper-ctranslate2-Linux64.zip
    }

    public static class WhisperConstMe
    {
        // Hash of the release archive (.zip) — written to the sidecar at install time.
        public const string Windows = "WhisperConstMe.Windows";             // cli.zip (Const-me/Whisper)
    }

    public static class WhisperX
    {
        // Hashes of the release archive (.7z) — written to the sidecar at install time.
        // SE-built standalone bundles under https://github.com/SubtitleEdit/support-files/releases.
        public const string Windows = "WhisperX.Windows";                   // whisperx-standalone-windows-x64.7z
        public const string MacArm64 = "WhisperX.MacArm64";                 // whisperx-standalone-macos-arm64.7z
        public const string LinuxX64 = "WhisperX.Linux.X64";                // whisperx-standalone-linux-x64.7z
    }

    // The URL that index 0 of KnownHashes was computed from, for each pinned download
    // (Ffmpeg/Tesseract/LibMpv/LibVlc). When a service's URL is bumped, update the URL here together with
    // its hash - PinnedDownloadHashTests fails when the service URL and this URL differ, which
    // catches a URL bump whose stale hash would fail every user's download.
    internal static readonly IReadOnlyDictionary<string, string> PinnedHashUrls =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Ffmpeg.Windows] = "https://github.com/SubtitleEdit/support-files/releases/download/ffmpeg-v9-1-0/ffmpeg91.zip",
            [Ffmpeg.MacOsX64] = "https://github.com/SubtitleEdit/support-files/releases/download/ffmpeg-v8/ffmpeg80intel.zip",
            [Ffmpeg.MacOsArm64] = "https://github.com/SubtitleEdit/support-files/releases/download/ffmpeg-v9-1-0/ffmpeg91arm.zip",
            [Tesseract.Windows] = "https://github.com/SubtitleEdit/support-files/releases/download/tesseract556/Tesseract556.zip",
            [LibMpv.WindowsX64] = "https://github.com/SubtitleEdit/support-files/releases/download/libmpv-2026-12-10/libmpv2-win64.zip",
            [LibMpv.WindowsArm64] = "https://github.com/SubtitleEdit/support-files/releases/download/libmpv-2026-12-10/libmpv2-win-arm64.zip",
            [LibVlc.WindowsX64] = "https://get.videolan.org/vlc/3.0.24/win64/vlc-3.0.24-win64.7z",
            [LibVlc.WindowsX86] = "https://get.videolan.org/vlc/3.0.24/win32/vlc-3.0.24-win32.7z",
            [LibVlc.MacOsX64] = "https://github.com/SubtitleEdit/support-files/releases/download/vlc3/libvlc-osx64.7z",
        };

    // For each key, hashes are ordered newest-first. Index 0 is the latest known release.
    // All hashes are lower-case hex SHA-256.
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> KnownHashes =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            // ffmpeg - FfmpegDownloadService (SubtitleEdit/support-files releases)
            [Ffmpeg.Windows] = new[]
            {
                "4860a37d04d603e35130a566375b64f6a2dc247f26cd162a3a73fb427bda6575", // ffmpeg-v9-1-0/ffmpeg91.zip (current download URL)
            },
            [Ffmpeg.MacOsX64] = new[]
            {
                "439c92ccbc6cf3116c4713d1724c3765f4fc68ad2351be6fa5709d7b52e1f063", // ffmpeg-v8/ffmpeg80intel.zip (current download URL)
            },
            [Ffmpeg.MacOsArm64] = new[]
            {
                "55b396cc5c2cb825faf3c29143e201052f954ae5718f7eb98a07f45c96c4e055", // ffmpeg-v9-1-0/ffmpeg91arm.zip (current download URL)
            },

            [Tesseract.Windows] = new[]
            {
                "ac1f1b71623ef74276a43d8a2e6ecb8d0c501a412ac1dc8c28ac371a9f89a1d5", // tesseract556/Tesseract556.zip
            },

            // libmpv - LibMpvDownloadService (SubtitleEdit/support-files releases)
            [LibMpv.WindowsX64] = new[]
            {
                "7e4c8bf23610652bcd496a94e4c6422c9b9a6e548c2e9883f508c17b71d28570", // libmpv-2026-12-10/libmpv2-win64.zip (current download URL)
                "ce99ee7a9cab0ada2f696b04132def67b0978157d5f4a1a7966d04c92aebbfec", // libmpv-2026-08-14b/libmpv2-win64.zip
            },
            [LibMpv.WindowsArm64] = new[]
            {
                "33791dfb291637cb35e3deb4cae75ca16a230ffafeb723da78e364fcc3ea1437", // libmpv-2026-12-10/libmpv2-win-arm64.zip (current download URL)
                "d8be93f69eb102026ba81d5d237887b858701510c9e5e26996a2d30f9829df00", // libmpv-2026-08-14b/libmpv2-win-arm64.zip
            },

            // Installed libmpv-2.dll (portable builds have no archive or download history).
            // Keep these in sync with the ZIPs above and the Windows packaging workflow.
            [LibMpv.DllWindowsX64] = new[]
            {
                "0cdea144d82472c0fa7b74e6184d30cbea123d2bcad9f4f8dec9bded4fccb62a", // 2026-12-10
                "f709c7ca8b183bec76b8158bf0c45c53018c63366750729352612f228ff7bdea", // 2026-08-14b
            },
            [LibMpv.DllWindowsArm64] = new[]
            {
                "afb339384ce58c636581c82e01b8d67418e3091a1ba828027bf1a7b32948227b", // 2026-12-10
                "1afe7d01a0f0b914b3042aba6373b88db5cee8820ea887a114fd3e6d29e1139e", // 2026-08-14b
            },

            // libVLC - LibVlcDownloadService. The Windows hashes match VideoLAN's published .sha256 files.
            [LibVlc.WindowsX64] = new[]
            {
                "1ed59c09152e78aff84663fa76efab26057716576db74332858810e5ef54ae1f", // vlc-3.0.24-win64.7z (current download URL)
            },
            [LibVlc.WindowsX86] = new[]
            {
                "80b61c03a5c7c4d4b44a79a2db34eda244ad6b09f1e0f44fcf6183f4c10e9966", // vlc-3.0.24-win32.7z (current download URL)
            },
            [LibVlc.MacOsX64] = new[]
            {
                "301c3c4a78ae2339d075f557af7ab0006c427dbd3e903c4778c59de9684c353a", // vlc3/libvlc-osx64.7z (current download URL)
            },

            // CrispASR — https://github.com/CrispStrobe/CrispASR/releases
            // Index 0 must match whatever version CrispAsrDownloadService.cs is pinned to,
            // otherwise users will be prompted to "update" to the same version they just got.
            // v0.8.26 is absent throughout: its Linux legs never built and SE never pinned it.
            // v0.8.33 is absent from the four Linux CUDA lists alone: upstream's v0.8.33 release
            // run failed both build-linux-x86_64-cuda jobs and published neither tarball, so
            // those keys went straight from v0.8.32 to v0.8.34.
            // v0.8.27 is absent from the two HIP lists alone, since it never shipped that tarball
            // (CrispStrobe/CrispASR#339, repaired in v0.8.28).
            [CrispAsr.WindowsCuda] = new[]
            {
                "4c12cfab5e9cd416c0a122fcee177cd4d955c30ab48f86af5b49923a8ae2d363", // v0.8.61 (current download URL)
                "e5f728c0238c8b89b798954d4ed14461f3f56d1ce13228c45c421477a6a1bd30", // v0.8.60
                "ad27af31e45de64c5511e78d7587872bb6a72196c0866f22dd6a7bcdb79aefed", // v0.8.59
                "633faeedc4b4d32c603e9af98279ad789284062970ae81833f62e16aafd63c1b", // v0.8.58
                "4b05f79318c5938f476ff850b4493b21ea30dd1200d9fc4ff2c0a857d004df6a", // v0.8.57
                "8ca35d7ab7e8db816954747e267f78fe7734f1c4d5757b97c13303b7bf33174a", // v0.8.56
                "1ffe6eea9b1705f4585bd47fda83996a416e6918baac6f91bb2cd20350eb77a2", // v0.8.55
                "9506a83dabedd9e702922f01aefc18c63c4c6ac4aa8002a73e89d23939446ef4", // v0.8.54
                "d1ec290f2c077706aa5fde7337fcedc618744622b035b9dc7a2be7cae7bc4293", // v0.8.53
                "a65777ec0149114f54546a3b6b146059b744ae7b9024b35e30e29fcff8729da0", // v0.8.50
                "79560b267696c40eadfc6084736b416a2b1cb33b15ffde47fdb38ab5f17e3ef2", // v0.8.48
                "6d95b120da2646fe789df5cc8b2be320fecd7d722281f500b2129969a92a2c40", // v0.8.46
                "94c292069a339e76109e17cc7218b17ceeb70eabf15eb8e1b1afdf7b9ee2b1b0", // v0.8.43
                "62b0806f15f744d231e62b52371dc5c67dc80d7c35c196f0d1c99aa14a12dfb2", // v0.8.42
                "78b2989d832ae2d540636bade42feaf865d3d0a398018c09777bad0448e1d921", // v0.8.41
                "5bca3b6095f6167b43d81491201d1365b93b8dccc772e4823e80c26bdd7f6ec8", // v0.8.40
                "95be171adefc2df2c3149591a90f9129bd7030c4e871a7f0ae9380f411197e67", // v0.8.39
                "cae80eebb66b0008d7de29ab73e4918a58b39c6d15857e4ea537f5734709f1f3", // v0.8.38
                "4711f0473ebc3b9b1f682a4891e2bbf21d3fd4d7fadaebb0891401fbae90936c", // v0.8.37
                "4d14ce34cbc089259e897bed369214f6f920efa31e3236845bb6c7464ed7fba0", // v0.8.36
                "3bdf7c4af2f63b741047d6022d4d332ec1b63318e9368b6f900860de99bd8be6", // v0.8.34
                "c0991490e3eb4a694f869375caf02d2375f2cbb03c67083057bc080191fa626e", // v0.8.33
                "9108d2be9b61415cf2c6d758d09a6fbfda369c2cda2d98f1f3d61e1326792d01", // v0.8.32
                "8ecb5b245d24d8008914ba1c4f3687c99d7c10c9dd86a1401e6cdbbf605717ff", // v0.8.31
                "035ce417ee32a2374b528066be93e156a9d74379ce23258dcf76172015b67988", // v0.8.30
                "9d3b6fe1f8c3bfce3169e8599c482239cf7fd7f45f9544a3a654b11eb00baa6b", // v0.8.29
                "f8b71d12518b2b31ca5491f20b07a82657f143c56a5f3c64df5efe53ccc51107", // v0.8.28
                "4847b650e8b52c2c681c7387e5cf90abf92e1d1011e70e43b695aeddb66a4c66", // v0.8.27
                "3a19127a8f082e5ef4f9eaa0505cd2d9bf93f7ec45dff174a51990ef675f055e", // v0.8.25
                "832af6218508ac52fc71ac5653c433786bdfae81f775e2c77bfefd05df6f255b", // v0.8.24
                "e5786bd9622735349977dd5da52c294d4ebafb58ba85316383178d6062fe036e", // v0.8.23
                "8f59bc6d124397db38d0ff4d6a53a99c5a502ccdfd5ca563064d0d53138bda20", // v0.8.20
                "478a74780a514ede1d5cc2d66074252e94855c90628f3feafee0caa378ed2e4b", // v0.8.15
                "454c748f2b8b7ecbcb6b6f41d90440df5f26f979c57410eb7a953156cd710094", // v0.8.13
                "218b574a107b954283548ee0f753414b01d23686a360edf84b0ddb459b10f0eb", // v0.8.12
                "b1d850975bb6a48f192e9a2da0ec8362c3668b811fc087a1cb1f164833bd3ced", // v0.8.11
                "80496d05f71735757c4686f58f0f42c9668035804ca4884dc0219f6fe0b32a87", // v0.8.10
                "0de7b2ed37862124b9083e533589fc9fc4fb6c893ccd99eadac096b92684afa0", // v0.8.9
                "8d67dc73b3e7c07cc7f05e19b487f1c60ddf9a4acd32c2af9b73286a82230651", // v0.8.8
                "750ded56aff09f6fd9c774784f9ff766317c18e3852a37301d7d04b86a2a374b", // v0.8.6
                "d45f524cf011f44a482ce6eaca45eb99004a571f450dc82e12fae0bc7dd1c917", // v0.8.5
                "da08c059d0a75af409ab141da402dc4601d8989739ed1f55dc04894df11d5452", // v0.8.4
                "5dbe78d0de65492ced722c57300378f45e56ed121d204b30445b4ab17e0f442d", // v0.8.3
                "e81cbba2360ee77b99e63303277c0cce855b03b708d2ab20a88af0bde1232852", // v0.8.2
                "13d049addbeadbcc4f505894fbbb90a34fe9fad0cbb3fc765f33b6273e295c98", // v0.8.1
                "ff539943f3db43f34cbe8a51332b0d30fde68afb566ba260ac50d1a091a35c19", // v0.8.0
                "ee8baa3230d699bf72cad7811fd7560c62e8d582b84eb85ec3fc9d0885fc4e76", // v0.7.2
                "348a90a71524ccebbb133e6751dd90c355a5d72e2fc9ef8f445097c7377cf863", // v0.7.1
                "318f6722bfe34be6b2900902a95cc74e436872d37a6ea477c7841f550c441f8d", // v0.7.0
                "49d05553b40bc714a687b183a1287692858ab4ed10fc133e74541e05d1f0838b", // v0.6.12
                "59735edc57b3d1a6ea10a50a46040977514da03a26e48eafa2fa2103ecca206b", // v0.6.11
                "9294f01473fe2cd5cc346897f763b04d91534475640f41b791f5343dc1007ff9", // v0.6.10
                "a9a04f7a9eb3eca727112f217338329907323ed4a69dc42523acc216bd1989d3", // v0.6.9
                "b2a3eb60bd674d8a176b885227783036014193a84e25f597ddf62a06ad363f2d", // v0.6.8
                "43dc3ed70aaac3eec976871905fadbf818d8dc34bc0d7f868d0a6b1622f4c63b", // v0.6.7
                "be610e9a8bb283cc283dc3d0df45b5f110ccb350a13443e9b8e4092345d78596", // v0.6.6
                "48d279a0d8358dde68d95ccdc6a5ac8e3eb8dd65dc2a400166f33dd072aa7202", // v0.6.2
                "85f78707ddd072e084d89fef9b0d63c0bd2afe017b72d2f0841ceba8c89a42c7", // v0.6.0
                "b2cde0597c6653d2a0c71738258d226c29fb84258b4d90e8f7d734ebdce01681", // v0.5.7
                "a9c92c4dbe62e88fb63f124d7f2ba3999e03785c7137dfba5265f56a59b23781", // v0.5.6
                "3d13af48ea00b7eab78a854e298c2bb06860801f87b2d7f0f161912fb9fae8c1", // v0.5.5
                "5e0f30065219a1ddf0bc03c74d10b411f210534d8318e87a9b9eb8cea99908df", // v0.5.4
                "a5296dc09d3cbd393ac694b39a629aaa521d7130ff0a369b90117fcab2bdd805", // v0.5.3
                "eee943adef921529e0a1c5d1d14f358cbafe8e5dc1260147e374b029932e774c", // v0.5.2
            },
            // Windows CUDA 13, new in v0.8.31 - upstream added it beside the CUDA 12 build
            // rather than replacing it, so this list starts at v0.8.31. Archive hashes.
            [CrispAsr.WindowsCuda13] = new[]
            {
                "3de98a08ba70cc2f4ff89faba7c421eda56b12bd042307db2f2483b4cd316009", // v0.8.61 (current download URL)
                "854fadd5bd1db27022a4de23519893ac563b4ef179e43e71e82334ef4612c097", // v0.8.60
                "4339818df9d3cd98a54438a54c84f6fc71f35ec37c82f75963eb1e8b787c612d", // v0.8.59
                "c56e764c772b24c788214020f56d28d389b1bf7da3e5dd95258678cbe0f9f600", // v0.8.58
                "9f9f15195794cb9b284bac6d5d0ea7b3e10bcd0d3a8d01d477de0c34625e844c", // v0.8.57
                "bec09e344d24d43a1ef60ae9ac51c050e7aec01bcce6f01e1bee978e177e4f19", // v0.8.56
                "55110590ae8d32a973ad04b7096884f3eb958e73aa6171ad14481c31c3549c92", // v0.8.55
                "38bcabd2139c83b9264272a4120309529f15cbebf7d55cbf91ba6064df7676e1", // v0.8.54
                "c56c1dc6777308f3f8edb56db8f82fdfeaa48d0f7fcb8ee449d41af62ab5c2d2", // v0.8.53
                "f26ded177372f584f87f2644340d94ece7346ce7b7b8bc4c068a09333bd6b120", // v0.8.50
                "4bb8bc7aa85b4264fca3af9fcf2586fd95800e17b795bfa0be907b659e5524b4", // v0.8.48
                "2dcb8064e9500ee4a0f097312d874ad76e45f4b1f9c6f97d23df659494fefc04", // v0.8.46
                "3cc113e6bf5efd4481ed666dc7d46946f06c9ef31a9340c6abb8d3d747bdf812", // v0.8.43
                "0c6851dd954e0a83deba861fb2ef59dbf5a480d4dae310f4f86230448926db3a", // v0.8.42
                "a7a6791a179084782f2e9630f33db7f90b6a45364c32784ac411ae1e3d4d1e39", // v0.8.41
                "cc81c55d24be9a5759a7887245db1b3842c8c57141757cb45fae9c6b7767b117", // v0.8.40
                "f98ee10599a1f9c08c535569c49e63305aa83bcb7cf4abf6a379b3ed51936db5", // v0.8.39
                "a5bbf06ccfd6f3a0ef8bb26e60dd922f5f69288d8ecdcd7a0299a187952c534f", // v0.8.38
                "3bb7d629637a337cba210797a8bd96fd2d92357c91b073640c9db076b96daaba", // v0.8.37
                "d81795954af9b9f08ccd43ab875e6db8d538881fef3b910e7b6bddd07617a98f", // v0.8.36
                "05b10d7f2cfe0f78d9ca9a95064f1dc2e1a7bfa31e4ad55f836faaf245771116", // v0.8.34
                "2a510427beb0cb4cac0258bd732c631d7ac9bd3fb83f894150a67c34cd2aba48", // v0.8.33
                "e2183d839d13a2eeea175f167acfafbd66ba5cc072bd21500777c2a43e1aa8a4", // v0.8.32
                "cff0dd759e511fcba0ee25f41dd5c2e3402ce6d0accf93ff44d81543927f5fd3", // v0.8.31
            },
            [CrispAsr.WindowsVulkan] = new[]
            {
                "528de6bcf1c98691a7c6900ab2599c194725b62613b77429ea534b43b70a8071", // v0.8.61 (current download URL)
                "2cc6efa693eb5bec9cc9bce2d46f4c9e88c6af8d851b571d1f2839358fccdb3d", // v0.8.60
                "08c555326f17cef477829241e02f81687072869ec77db4f99964fef4daf93392", // v0.8.59
                "cdace76940ead94b0a44eae2ab36123dd8705f493f6003ac7e82e88cb0796c11", // v0.8.58
                "71170db79c9d0e42f1d652a98eabca19198e5eaceb517201437c9d28a38db568", // v0.8.57
                "23e3e6902d8b928098e95b99706a17943192c31cc9c6246befa7e9e5da403d33", // v0.8.56
                "17c49ce37de0eedb8aa5077564fd29ec5f789c440057c3126cbe09bf7dd88c33", // v0.8.55
                "a05f479cf27842d053b2ba416a537fc0fee830dade1fdd94c4f7688f3c7685ef", // v0.8.54
                "25b9a1e450f0831a887f5af19e51ad190514635e888e348f9039f15d08f5f57e", // v0.8.53
                "ac6fbfd527d782d7b999a135721dd131d76b18016283256c842b8f12411b1978", // v0.8.50
                "3a88ea0e6f97d12986c181706ee5e5547ffb4669b549012a44e3d9bd83c6b217", // v0.8.48
                "eef2c2edcb85506f6669762c966f8609e1a84f86f8979bc52607a0dab0b09493", // v0.8.46
                "9294c7c6cca319714da2ae913a8839d81d53e2e9583020162ff9573c47654fc8", // v0.8.43
                "9239e36be77daad03e02a4d6479445a06657e831daf9ca254a5c776937e541fa", // v0.8.42
                "146a38edb97a83fbc1b526e7767d3e25ab03bf6f4118c41342eda09abe9af6a0", // v0.8.41
                "d78135b46d7881aec909aa398def315427ad784a268979accd18fa569a3b5ce9", // v0.8.40
                "49f8bf9cf835aa97ee18f12a8ba6dd0a6087858294895f53ad7f0fc8b8ce0877", // v0.8.39
                "cae3f60051379eebf64330accc7c706b65eba169705b85b90d3fcd49f049fcab", // v0.8.38
                "de82af0b5cdb3aca9a4666ec4ac18ab1f283dd2d108c65f37eac354f9fb2088c", // v0.8.37
                "659e6cc1d3d0c7d65e1ce2df61efd7295c5b017e8a95c4d340c20ba70793d9cc", // v0.8.36
                "d903647b9894134e5475267878dda72172d64dbdf5471f236e5e92a67a2d09a6", // v0.8.34
                "a774ff3cc205e34a87f2ddd94817f634e6379f1b72ba9e25b73f740c1b146ea1", // v0.8.33
                "112a33912d464346ba1c2a75f975864a7ed0a3c1bd1ad0c3cf8806b6919efd7d", // v0.8.32
                "207efee1e09badcd802a8345bb3405a6d4f97872bfbcbca6be6007bd085e3e20", // v0.8.31
                "f62f06b47765553ca75fdfa4c92b1ae1c8c7008c93599a49b230be855c72bfef", // v0.8.30
                "d43c17f8a6c351fd988578d992f1b7753a342af26a8eea1416d7cf58f9daab0f", // v0.8.29
                "4825feeee6220d93064c21e658c8a9c253c46892dd68ceb2a3d0b6f2a038e7b1", // v0.8.28
                "f56529ddbdce8fb4551deb81877ddaec3be0d7d2f31acb007494876eef5b49e8", // v0.8.27
                "938f30ee33c673934b0869945cf04750e8a89e3318863c516b54c3a9949fe3df", // v0.8.25
                "70956638045042b49f61f9f04ee9ceae9fc8b450f6f56a10fc98c2088207628a", // v0.8.24
                "17b5a4cca2186a58d0cedc1ac58ddd0636c0f856c7094ec9bbaecada360ec52e", // v0.8.23
                "676952e1459cd75de2d70450f5417eb7076d1cdb58299085599d3e19dd3b523f", // v0.8.20
                "a13e9714e8b8a6318c32b56442b914338d39aeafd088b7fd49262daccfd74d5b", // v0.8.15
                "33d2806c0ddd23b41fe681be5cf9e06eb31888826caa2267759d2f353bfa9e82", // v0.8.13
                "900c8211aade1bd5086d51f3155eb09b4e9d81c0f905b3a02e65c3cb692175fe", // v0.8.12
                "d37725a7ff1e46a3d0fd8a44457a59043635b94c0ece43ccdcc093d4765f4d18", // v0.8.11
                "3e90ca3499e7e284af6952c8cdd0c41ead39f805be1a064d29eaefa40175656f", // v0.8.10
                "39b803fce62e534215e210a214376996754f0d5c9827cd5ba9cfd230084a5aff", // v0.8.9
                "fe3c397ac036826c569a62d5990e00b31bb044ac348e57f652deab665c028043", // v0.8.8
                "a92ac9892f210e0a980852292c55156ff1adf81a5dcfdb48cc8d2d1bd699477a", // v0.8.6
                "9f9f146847f35d9b1f167b1e5f65370dc0a3bade8c7f22603447689d2fa9371a", // v0.8.5
                "a4a3173caeec00ebee618b76382af48cde628f75d2139b3bec1be7c42872c026", // v0.8.4
                "79d5963ed2972fa06fc697f4d11a187a5172d7774b941f670f3d232d36eccee5", // v0.8.3
                "fa9701ce5d79d830ff74b65130ea855e2848dea5fb49796a2940cae3f837f894", // v0.8.2
                "52bd9e9db29f9a96b02bf88f4b9f327260ad9aec5bc39c1ee47cc2ae32d726d6", // v0.8.1
                "40e511d203646e83028f1fac43f84effad3279fe619751f3f0adeb6a4acbed2d", // v0.8.0
                "5ff9a9efdad4bfcc50249d555583086f9c07b6fea21493896f44bcef5cfcc7b7", // v0.7.2
                "6296cb678706803e0ef545f057284c6037e5473d0994b813091dd8bbf84ef269", // v0.7.1
                "65ca72fe06bdd93a58936f41ecd8c3c316a7853db6c3295e85b89b01b8c433c0", // v0.7.0
                "3522ffa10bbe0d678fd1a0c51c67b9ecc7c31acb02bcb0f4b8d76fe6b9ce42fc", // v0.6.12
                "7aeb3b823e747cdb89ff0a717d939c85467cabf90395481e2091d6cac678a98c", // v0.6.11
                "c9fa45a03e52c1bc642d713b8cf02953bfa7905a83911e723fe7aae546c3d41f", // v0.6.10
                "38047a59e03cd69f32f4e7dc8de39649e62c993a459289e4636659d4105769d7", // v0.6.9
                "da28d90f1883ea2cb0b08583b00f442a39b3732232f06ea6c9cd96e6c2d24b81", // v0.6.8
                "95dc640e612cc9cc95266268cc2fd03841f5fa82088a64bddb0c7ff881d7737d", // v0.6.7
                "3fda38ec66b75eca1d9145787ace497a4ca56ce2d6c218773f925f458790622d", // v0.6.6
                "b70420f6f2ed71f7390bc9f3960175ead212f41f03d0509d485902c1b2c8c882", // v0.6.2
                "1b779c606cf514b543455a3afc72c63046d1423494045feebe5ff5ea414811d9", // v0.6.0
                "999d582ed6d6ba22ec51fc02b5f2d43d48d2c69cd562e22760aad223b138c391", // v0.5.7
                "7f9c804e2a4d1c0a6b01bef2be9326e27a9ceb34534834e3c027b00dd5661c8b", // v0.5.6
                "902d1c5e8b83887cfe407048a56c67406074fa7724225ac6770cd56544487a76", // v0.5.5
                "1f0793e6279bc5e82a17eaacc6a2227842d4a839f9ed3b2e244b8515746a66bd", // v0.5.4
                "aadb324d33dea7c28ff703a64403169a0814dc71449f7d635f270e8bc1e0b7c3", // v0.5.3
                "b7c58fba959f8a7a013e458764cf526a4cf6595d8c6247b8893c37cb8c9dd000", // v0.5.2
            },
            [CrispAsr.WindowsCpu] = new[]
            {
                "35dcb2920a5b0f8f2f9c4f70245baa3ba02b3ad67658e6415273898bb9ae7dee", // v0.8.61 (current download URL)
                "fb8627056e18729c10128e542eb64792ccf77083c2a4f66a14999b37f1d19cbb", // v0.8.60
                "e1e5ecb3e3bf11abedc8480a55238b98b39b2b9cf9cc60916dd550e4108a27dd", // v0.8.59
                "f106a1a8a776df11e1515008fde40eb0543f277872068ae2bd97657ebbf92de9", // v0.8.58
                "08beddf6eb2fed9e4c099211945e0ddb591c16b8825edee46b664a2b2d04807e", // v0.8.57
                "a32576b7985dd98b6c05b815dc8e4976c8254393bd25c26c3954228e8042432f", // v0.8.56
                "f3b9643b7874e66cd366cda81d37d101677f18ab6e3a3255ff65dae19a439740", // v0.8.55
                "7bfb1f91babc278032235b9210c2b867f6968152b70a9eccc615db488a8a6c1e", // v0.8.54
                "6dbb713c537248d76dde3384f0f62676ff275248774e93dbb7281f655c2e5db5", // v0.8.53
                "03565a3c60249ead81b6934f719af3ef09f48d28121d4231490db1c43522c53e", // v0.8.50
                "f7e7a50328477f77ff87962b4e41505266fffb5aa4bf72b9e7f1f5c8f06fa1ab", // v0.8.48
                "59d81d7d279b8857674a1c5c860898880632459966079710755629efa3dfec74", // v0.8.46
                "997bc39f541e5d5d0bd14144159c038bd95d6ab8b523718c34a54e03ab404f47", // v0.8.43
                "b8d9102f695238c04d5c676098c8af60d40010396ff25ac5f9aadcc3d00ea7c5", // v0.8.42
                "c803e79d1c0dc1b7160bd4b402268673803727029946c33687b33929584f7b83", // v0.8.41
                "86b67ec6483aebf73cc79f4d3ee6dcf19ff1a3ce5d3097a1bce95b78fc24f8c2", // v0.8.40
                "ae54e89c9f53e153aa5015f9d319c746ce0a5128630af3cd6b7b8471782c170f", // v0.8.39
                "178b19d8d4bfbdd7a31e486c6c2c57d7ac61b5ebdcda9c03184731df17808c3c", // v0.8.38
                "630ffec138e4247bd05b91ddab8df3a82b15d9ba72a26212006be52e7db73f0b", // v0.8.37
                "1d8c853d102671f4036ccf4da8573a6d9ed3d45ae4530aa07573760a4bc93dc1", // v0.8.36
                "2df3b287e55529513939c97477b8a5d528badf9fd3af0cf7c36d602bd52c8908", // v0.8.34
                "f50a5e4d296fa877cabe4610804aed9fd60bb221d7a01f521342b8772bf7bc8d", // v0.8.33
                "ac8b6caf4dd448d00c5050907275bce4d154747110c37943aa4f69ee7fac9541", // v0.8.32
                "dfc8ab78dfd2cb4b2e059887785876e0024b3d262a3cc35cf1b284c2ca5850a2", // v0.8.31
                "182c093f6c70f164efcd152700adb7fa03cd4c8ec04fc717dd12bf29d4557e0f", // v0.8.30
                "fdfeb735172403b86537a106b218e26dc25ef1cf21094461d0269c69d155c1be", // v0.8.29
                "7f220e7ab1b83e44d464fca14a44df17f3c9fe82a9c8762b50c8eebddf6eb09f", // v0.8.28
                "9536d0530b6ec05b80ac1c95450950d1c3e4dd11858d8ab2171497f69d97fd5c", // v0.8.27
                "07c668ecfa2942f6d6d4bfc82429a84d35824a7419a796d03fae6f15a3ce8d45", // v0.8.25
                "a05456c9adac276289060ae83bd77ed7b4d87ccfd447aed804e497d76e73f8f8", // v0.8.24
                "43451e16c7ba3617beb41747bd857bebd0c4ed6c2af918da98c8280daf167d8e", // v0.8.23
                "463df25f8b201566dc3cea9b1bb94ae45e85fd887e068bf4875e99de01c8aae7", // v0.8.20
                "652bd964381ef716e0fd06bb975a7a4775855111d47bd29e0abb56c8e3515885", // v0.8.15
                "13ad85c008ae74a189f7e1472082a527e4020a18c51f61d1b00e7ec5c72b358d", // v0.8.13
                "d6ff6adcfd2df2e90081466fceabce5a22dfd70c9e50d1fba59d54cf27db7483", // v0.8.12
                "3722297ec384c6255d8cdff8f87b1de10a45e6bdf30147937a3cffd22ae5d6bf", // v0.8.11
                "31f2de20ffc161e6501653590f1ce4ccaaeb83949277a4a1dcb3764f8ef3f0f1", // v0.8.10
                "3ccc4ce194c5a5c9a435118a530d602ba23e2a291f099ee2ca698c5d37945656", // v0.8.9
                "754478313cd652bc2ff58709e15422787c198282b4a6344e30c7a7cdf7f0358b", // v0.8.8
                "4227088bb5858f96fd7204454eb06276cc5ea7ce016b1350b2a7101891db0514", // v0.8.6
                "e188ec32aec0c87a54f876f9c62aea265f6b5e011a731a743c5ca47ca1603839", // v0.8.5
                "8d8fa568a2cc206b6f62385738e96fa190bace8f72dc22d572cdbac8c0506eea", // v0.8.4
                "4219ced422e933c48933c4f315d90c180397af6120b747ae8c75328e96054f13", // v0.8.3
                "ab67b04b71e52dd9b041f4907db05fa515a8b963e710c3be12a36d037b734908", // v0.8.2
                "7bd01d099a45f44c57e8bff96cdadcd048118a1a298d51ff494bdfebc1dfb946", // v0.8.1
                "71cbe7f770a7ccedd5dec8461acfe276159184084afd51042233cd32c4237a1c", // v0.8.0
                "1a9e52647ac353239048a215869faeb5f39ce9587ce1d9f262dc5fce96d8b82f", // v0.7.2
                "25b451ad3abbd868e8779b9ca40d69c7001081da4091826742080ca0f6718efb", // v0.7.1
                "a8c317c03080086357441d98f659b816fc759bf14d60d942d14e1409d1a8d58d", // v0.7.0
                "90b3d102c58a73ea7f436c2651028774694ff4d7054cfd064020f0addcc152da", // v0.6.12
                "439f6dc567d43326a25fbbe982e4936c20230423bbfc3e57b2e9e6bb39f4f1bd", // v0.6.11
                "3b04b6e4d601f8d5aeac2809a887138e07d20ab65704ac55279a7253b88d182c", // v0.6.10
                "44175685b630cb8e657dc9cc173c70218fcc8fdbcf2271a09c5061b8019b48ef", // v0.6.9
                "621c6e811eeba9873abfe8f01fb2f4c08c7190a14106384b3e11a4b25bc4c86d", // v0.6.7
                "05f629c4d022fb8a05a24b16cb155c45ab65e90dc0aa7eed46ae31feccf43de8", // v0.6.6
                "4b36e5634c1acc7f7387c9bce3b1302e8fbd8441b3e10d37b5d5952064bbc552", // v0.6.2
                "46fe3bc88966c973eef66b7c2271f95bb40b2b4bf338643e71834186cba0ae3d", // v0.6.0 (first non-legacy CPU build SE has shipped)
            },
            [CrispAsr.WindowsCpuLegacy] = new[]
            {
                "19bcba787ba12519819cf988fc642871e598322b5ac7399d1f65599c6c6e123e", // v0.8.61 (current download URL)
                "4b07de82322b5ab40d73e5376a59217867658bab17e11fe5c0eda07d5ca28f34", // v0.8.60
                "6baa70077c3ce9c2314f125dff9752bbeb2ecb1c2cdbbb17005f4d62b318ac77", // v0.8.59
                "a286018ba8a892cdc4d280b3a006c88933c4efb1f4f1c63f5138e873facea030", // v0.8.58
                "58bc5caa5c41ebb96d5ef6ec34777b071882e203669b501acc0d445ea3f12e01", // v0.8.57
                "9fbc77f0aead2087fc23d07f95aa4ad170b99f4936622dd83f59b5bdce244285", // v0.8.56
                "38da2792bb8afd36b7b0eea568bd33f36c42ee3d2736ff0334e06c36316d4527", // v0.8.55
                "0c2c7968e0a35d5919707933dfed2e334d94f371dd451556f74ee3ee1e29234d", // v0.8.54
                "f02ac73a57216285fdbc1bf95c047f384591bc6fad2e6a896e238109ac64ac14", // v0.8.53
                "4f5d6ef087a6bd6ba5d88fcecb4485320a88c7b762aee1a4b856350484f39ba7", // v0.8.50
                "163eea99dba236e8a8f7925b205e51448e19226d0402cda82cfa4b482b5b5a17", // v0.8.48
                "8c49ed382818569d370442bce51f855173fe611f8dfe9dbc5f6b2464da033b27", // v0.8.46
                "be0f4978d0613999954215090c2345e613c055d94ab59de0f436487933eae9ba", // v0.8.43
                "b27923bbd836656facf2d3dd6ec46fd26802f3172a7c3a2c6c768e3f3c493072", // v0.8.42
                "738c634360d9f7e1d13bc6d9e05def5e221a24858752536c69c9617b54efb87a", // v0.8.41
                "1b3aca854b3ec2c4cb92685eb5a2f786916f5a2f02b9dd35d4d5bd9b5f892b93", // v0.8.40
                "33b8e71b349bb1c8bab1a5a2bec1cce26e7e924492f3a59896fc392aefd18cc7", // v0.8.39
                "b44f5f90223a41c56dae5f22d5636114a71afe895e256739cfaa01798f973062", // v0.8.38
                "9bce650c1b21dce945e6b334510c7fa7fd6dc46abfacc873d13fa339c315418d", // v0.8.37
                "fb0b8555343daf434533e53d4eca2d10726f991f5014008e50af64607f184bd1", // v0.8.36
                "aa1f80f2073b965491377b7c44e7511ffff1f2050d39577949391c1b9520a073", // v0.8.34
                "683df592ff4f3687936aabd440569d18b7bedb80241ecba9f3bf192a3e49de76", // v0.8.33
                "ba4e23fb8dfcc99b8a76af034954576a75f88193e3dbf62fc774287bcbd1114b", // v0.8.32
                "8fa7a43ed14f13a00cb64089946b8dfe820ce5c8f4ac82b4cf834748a58a4ad0", // v0.8.31
                "c5f6b3b22674a954e016237e96c97a7b6856d62f77d4304cf1fa8a287d5209ee", // v0.8.30
                "c9de44543033bc98880b877f3dcf5c83b08107f234b43adc53745f01f58ac530", // v0.8.29
                "05304f9d8ace6c7bbef4de2117045058cfffd86ae4fde38cb3cf0f51e650adf0", // v0.8.28
                "ba788abb293e8102c69634ae1cd669816fec9e394ab6400624091769deb0eb76", // v0.8.27
                "964890a77147365f92ad41e358889026db8b31fbc839c039a13a97f271c8b861", // v0.8.25
                "589846e35e760f4cfa090ffea363cbd2648cf4bb41d7bf5cc0a8df7b91e6d7eb", // v0.8.24
                "126965dc4daa644c014d1a3f0e1d9be57e568ffe55f02f89b57bf56573d48122", // v0.8.23
                "11cd2dd552bbb22b8f8df5cb3b6a9c2191e3b0417df6a112a83678bbecc07995", // v0.8.20
                "d1673ae438eb6a87e5b9f8392686a2b6b31a82ce2fe3c5b9164ed685274815e5", // v0.8.15
                "f9f682223b93437a8a68d1a9d99149ceecf53040c53a1210ed413544c2685462", // v0.8.13
                "7782a5017c3297be07e254e0fa31bb1bc3fcc9b46650657e73e57ef45140a13f", // v0.8.12
                "cbb11d7f12d814d35517539ac965a62392abc695e5284212186ed7bd2593af97", // v0.8.11
                "fd83ce8e3ba7af727c24df18cce8c780371dafec5f27d5f122583190fafea481", // v0.8.10
                "b3c5ee21ce5dae929b08459310293fc47491884ed0df60ffe2905b2a8ce1a8d9", // v0.8.9
                "a9ff995f377d8606f3beaeb51ec3fa402e7050ae5d8e0b60d0b284040f0770cc", // v0.8.8
                "3c3d3dcc5d872492008ce79157a333798398d073280c7dd9bea548e685ff9791", // v0.8.6
                "b59e19708472a94bbfaa945380282b23a2a8095d81c3e06fb343a66e504d23e8", // v0.8.5
                "e639bc0d98ad8fb0ff09d4b6b1539e2b950c086acaed7fd54e6d443fe3d7b2c2", // v0.8.4
                "d7400507fc39f7b24aec54d9fe426bfea608345e5b4c3c294ffcd54b5107b5d6", // v0.8.3
                "da24dc8f90cc0c09ceb7f014a062fef8f0b6acfd8677c695e129b39137a0e382", // v0.8.2
                "6b858f3fed9173c1046ac61095e6526e17a412a51c3fa3338b06de5feffea2df", // v0.8.1
                "fd5097654ae21842ff88a1845b2177927e4c0957b078b3d8a4e06221e5d8f2b0", // v0.8.0
                "f43855f75852d37db29488b257a4784f911644f0047a571bbf0d1cafb3584701", // v0.7.2
                "1fb461f1b222a7ec50f31eab3f333fed8b91c6453a3ba00fccba0f5b43124026", // v0.7.1
                "310a7fa263c5e90af79d4c2bf87444d783f64db161aac816d5abd7cfc251a331", // v0.7.0
                "c088088922bf1da60c5ec8b29f975b1f3b576a8a6c184b8485351421e50f973c", // v0.6.12
                "3cdf426fe74d61f80aa5ce0e4e939fcfd6135c7a9d46ab1bdb82084df4741917", // v0.6.11
                "ef8961d3b7ca069245670f692340ca0305686a670a3e10eb4f9978da6298a7c0", // v0.6.10
                "7d0631467890b4c865b89c01029c1332129e255b9755c77592d9ffe6380f344e", // v0.6.9
                "8a33a0fb0444e95f06ff1a48bb4b48436d6a59bd7c96c6e74db0221a1a215423", // v0.6.7
                "d9fd9306246cda7b4b3006441aad8ba755d617b066f6f033358b51c860d28f89", // v0.6.6
                "eb27d98fc8051d38dca76c0e0fc2a2b1fcbfbbac18267e781dbb2839367b9f18", // v0.6.2
                "5b59d9268f37c683cc8793322d553121d850163d7a8ac3ca8323a05270b5a999", // v0.6.0
                "e04be09ca8fb608c54de0d823a6a761adc93a16ab9ff5d4c7025e5515e1759e7", // v0.5.7
                "e8eddaa4a988be019919c8a0c3fae32680732f4b17ab2ee06a8756200cc4883a", // v0.5.6
                "c111fe567df600e52754e0eab93d2cd37527623328abe2c4f8dae283ae2ae059", // v0.5.5
                "bbc6422fb0346dc79a7be41b0800ffd67b42dfe81691084c4bc76c85a1caa985", // v0.5.4
                "88e62281ce19047e34290680ecab35ea2e24af6fc2b9edd6244234733a228703", // v0.5.3
                "7faa7c92b4b48a64fb653f13e0e985618d4495d6d05abc366b3fd4b27098e65c", // v0.5.2
            },
            [CrispAsr.MacOsX64] = new[]
            {
                "d6b3e562658f5e87e3ca7925cce2685f22867e7545665e671523013403de6409", // v0.8.61 (current download URL)
                "4e14d27f7b0b22bb4a4d5310287f87c4535a960c16b5bb12cd4ea5eebd3272f5", // v0.8.60
                "f3ff75a56541c6eb52e3d388eb2149d4f30bdc60cb8005d50beec6fe37e932fe", // v0.8.59
                "ca6f608bb2d97ddae27e04e903469410c590ace2b731d9183ad8db0a63940d6a", // v0.8.58
                "28702f6b1f13306506a534049d7ee792fabd0ee6bef3f0e90860af4d9dd28759", // v0.8.57
                "31fa49a0380bf919d5fb3ed216a7c0285ee2dd9d8936e4d98bea60888b54b377", // v0.8.56
                "a2378f2631cdb06f397dc9692d0556c217470950b839f24d9d519af8830e14a1", // v0.8.55
                "b1f263696566de64f1a8d36ae4014acf8dcb2c6376431d0cb30a011d7bd7c5c6", // v0.8.54
                "31d9ffa491d7a7911756fd24a716f65bfa1ca894e9e0c53e2bf61ff0170c1e0a", // v0.8.53
                "d618bb933c939f7ace8120f7c4f81029f53525fc8ac77b1fa7b06fa46a87590a", // v0.8.50
                "b254cb88082d2f3dfba38de988e50d92f2f53df1123bdc399f537281be9b81ff", // v0.8.48
                "b8dccf84f85b4a5d82d7f54e9621eeb773ccfb97e303a8e783e93bcd16e5d846", // v0.8.46
                "26c7ed772472330a354f08122a59107fff6830f9e7a784df8ab9c1d7dfc4b023", // v0.8.43
                "cdbcdc60af6c5579965bdf6463eb6789f1b008e5ab8c83b878b696920e33ee1d", // v0.8.42
                "f8ab9490345d1c7880e64282386ee3c63218790e5101158e4c8176b9dbdda4d6", // v0.8.41
                "f1413a8a1fc5e5e7a65622d42d2c73d547257f932d6b7353501d4d22b51ccb46", // v0.8.40
                "7ff91661aca72787a1536dace26d94291f22a9d2647349d906902a0635c5b49f", // v0.8.39
                "0c9f05e7fa14648e8fe5d013c1dfa3034e3a3aaacea7c9c23378f92593344507", // v0.8.38
                "1adfb0bb6ab1e219acd98ddc65e2f44d42d8e3223a3893b1da79a49c03ae991d", // v0.8.37
                "10740c497d2091ee8980e25d226397d80ff8598daae675d845d1661fe1094152", // v0.8.36
                "52b69c9c5d84ebca92c25f945d536d219a23ad1b85e359d380f0756c38c6bf7f", // v0.8.34
                "fda08191c57e65b08c5ccc1c874f0b6c78d0b8b95edcc0622091c59a695cdbe0", // v0.8.33
                "a2760e096d64aeab03904f2d3a57bdee3db7f9d8ebdc621075473463236d2b01", // v0.8.32
                "ae781eda4a1e1223a617f753da4df3feff892fda84e1cd7e666d51a11dfbb846", // v0.8.31
                "ab6d673642e6a7c52374cdab9558d63c455ab8485654f56fcdae8054d34f7f75", // v0.8.30
                "1ab9bc657c81e9ffcb5c733b66aaa340977cae7308309f4de13651e4896d7783", // v0.8.29
            },
            // Intel Macs without AVX2/FMA and x64 under Rosetta; upstream split this archive off in v0.8.40.
            [CrispAsr.MacOsX64Legacy] = new[]
            {
                "099053de495d9fc640d480165b22412f651c94831408d920b7c765c8e421fd13", // v0.8.61 (current download URL)
                "9f8fb0176e5e08edf285997ffc6d5eff7e4747aad8741d2501a27ed502e3e9e4", // v0.8.60
                "2748f9065651b60ab3ad1cdb9986d7ec7d2fc514fcfbc88b9745d53009581c1f", // v0.8.59
                "11ba27b8e7d164fce5c794ff99ab1f967cef1e4ee0775ca5d75cbb1ce8b6444c", // v0.8.58
                "3a0806c5fd77b5f2d73189ee02af70a12e17f3f71688f26b896612a2a7fc706e", // v0.8.57
                "3b2c14ce1c9cd85ac25106b0dbea2b7aafbed8001ffb35c0718151d3a18003d8", // v0.8.56
                "fd25b6c2948217c469649268cfa649669d6e5954747ea3aeb907c0f9e6e2caa4", // v0.8.55
                "b8fccdd8ba078216e909c00c6114fdf73f26eff59ee476e91bb1a114cc40bb83", // v0.8.54
                "c4dfdb7ea2772c6d3373d4b5b58e7c0ba5e9065471bac4b42fa9389b532255d6", // v0.8.53
                "2246328f56d520af4027b79fd79dd434dd7555ad918ed5a2e6b99c54968e6931", // v0.8.50
                "74dfc5e44a34e66e688605bdb911c795c27f22f89575399f2d69cb99fceb0b57", // v0.8.48
                "c2a5ed5afc06c63e4d1bd613133e53f365f5edbe6cc56ed6dfd626d8d9764333", // v0.8.46
                "f632510b55552545ff0c18d6fe716f5c890c948fe96c5ef25cec49aeba9d275a", // v0.8.43
                "a828d2f85b67a2e2d5e638023a880bc9439e8fb00f3ed9ed43f83963e1499121", // v0.8.42
                "a6ec60d94f86ed315cbfde61a7b37c1b0c1344f077562fc75ff5cf72571ed3eb", // v0.8.41
                "9e2ca49bbd80963f19919e2e7019fcecfe2a1508065b8d89d3267636733f6e55", // v0.8.40
            },
            [CrispAsr.MacOs] = new[]
            {
                "62f42277b32da5137a79882407a32e77c0c6d5a2a82ef89ef3f40a5c004522ae", // v0.8.61 (current download URL)
                "a395f06b3a1864c919e07b016d1949d16cd6e6439315a3652a0f1b71424c440e", // v0.8.60
                "11667a7e1e139fd69e91660754e5c5d1429dd99deafaf52e7cc9559637dfe60d", // v0.8.59
                "e3541b0fa1ed98a71fefc00138e243e2dc4e67bc112d67f85e5c0b4ac0a54008", // v0.8.58
                "f2a9e7a78eb6bf75182b59f8a25ffb8969096eb107c29d6f39f7a407c6b54e8d", // v0.8.57
                "c4618d64654ad7fdeb439e4bb107d0f4e5d9587d7b321e454b3c645d64fe7cb0", // v0.8.56
                "b828cf1065ab1c4196b595ac04b5cf2f5bffe3edebaf629f0637d433407a1b18", // v0.8.55
                "3d03315456dec8561d57295464d221dda856ae8b87357bfa600aca6945bcab65", // v0.8.54
                "ad887a6247d83f3f26795ccdbfc401cd018e4af69932fec9c1f78f68ddfd08af", // v0.8.53
                "4af6861aeb04a9f255fccb278ad8cd44889c313a7fdd18fb8d23c38390d7761a", // v0.8.50
                "9bbd917694aba21dbffed7e5e442e3dda7e039d5122f911d7cabf01f4b1439b9", // v0.8.48
                "9138cecabb96c8a9fe48d0e2aa25f5e26ce7b5129d16cb1c6ac3388027863021", // v0.8.46
                "354b49ba525f1f3b29620add2506d738e7a5b5a1a33225ac613f95a69237c78b", // v0.8.43
                "ad0d520ba9c899f44c2f838d076de9c1289ff5600fa4262b6bdcd5cb86ab8668", // v0.8.42
                "e3c1f1be6493f6247dfc11d9209b8287e3955f5a4012c3c2c56465dad6282823", // v0.8.41
                "dc1d656585efbe65c0026e735f44c9d32f32113b64f7c1d198ad85862feaf0e2", // v0.8.40
                "45c93a1783b11d8a1a97045f7019c79074cd9213356dec985e800360b872c592", // v0.8.39
                "5a94e4c0d42828f13d9e3123d91dd3ef9871e33e405c3b2e95c5627bbeb24ae1", // v0.8.38
                "4d3525c26d52cb0cfdfa0888b810b4b4e98e2d5c7035ced43e333a8ecc72377a", // v0.8.37
                "0a494b48759ce9756cb0e0fcf72c0beed4c00335f8ae081e571c93d480a500f9", // v0.8.36
                "73ef0ee1b1239fa8667d6a38e7e90af34ba7b598c914a6a9ee297e200377ae7d", // v0.8.34
                "6e0c65ae72d14d3f443ee457ca720f95a7db8819977ec0a9a3a728d3d12955ee", // v0.8.33
                "5e740d35e91a8dcaa79efd3ef0be3412de4796b68066921a9ea6984d2fc6b2ad", // v0.8.32
                "dac9d8fe197921e5fbca3b37cfe3213727ce8e5e8ba8302220b27c7d7417b345", // v0.8.31
                "51b83d6b4a2d68e0a7d1f5351963ac162b250b3f2fc0791813db4928b88e096c", // v0.8.30
                "1425b177a19ff763dcf057c13f4f5244b902e53dc72c3c8be037276a66faf941", // v0.8.29
                "1972e6b7df4cf0d62dd458d07e39373db59b612f60949ec389338410bfca20a6", // v0.8.28
                "7c40c53dfaf1d93d9fa744207f65f4a6ef2ccd0346fe2ffdaf0349399186af43", // v0.8.27
                "0aa78b9a5e1e0e930e4d7a79706b486306c36c0a358ec432ea6729727a767891", // v0.8.25
                "78397afd5aef2dbd6fa73f8d60800dd4d5725589fb4b04800efd2fb3ff88930c", // v0.8.24
                "e605c7cbfbd61da708b61f5faff8657f276b6d30797f20fcf49dece2cf2d3eb1", // v0.8.23
                "ce7c4837314ba378007da4b3a4019cc5e80678a900e8b442a60026140942a285", // v0.8.20
                "80c0a4fdbc1c44de08c4a92cf04d9301192e65b96d84f4e26d1a9f57e1703f14", // v0.8.15
                "943b290c616e9d901e77d52ddd573433e46cbe75bb911fab9965b9a7a5985cb6", // v0.8.13
                "8bdbefba837d151c1e42b85c16d89e48526149a25fb0f16d26f7f5948c9413a5", // v0.8.12
                "f41c78816cb2598693030790c5cfd54a51ce7593e2efff47e0899e8f48c00d59", // v0.8.11
                "10bfbcfde8c96dfef64b21bd6efe3043ef3ed1005695baad0bdacaa7e54fae3a", // v0.8.10
                "5d5fbaf60431142d1f99a23ed0d4b94923f6a235030694c6ea4ce5a68e2aa5da", // v0.8.9
                "f4475d4d764439f5d14e50a0eb99079721a85b120472a1f8f10c06edf554c5e2", // v0.8.8
                "523353db94cbd0490d31a61e684d85a85221cb9ef3738a8b19ec162be63fc6ad", // v0.8.6
                "6b01588c4833b419d562229a3a3dcba597105ba97d9e1f09974bb43b85d5be82", // v0.8.5
                "fddf530b03ecb008fe2a365f22a4da8860f19afd3038965e47b0df2d70e4f4b8", // v0.8.4
                "97470d506fe7f685e5d98513c61fe84acde379a6a18373441f997aef978bd976", // v0.8.3
                "f56a962cfd447b5668123fee0ce62d9c02b34f52019150c4026e8f57c062f77e", // v0.8.2
                "175569a541ad451289caf8d4c05f617d918918ce5655885aa7d831fad8c320d7", // v0.8.1
                "19e20d1b660191ec9173656f540acda75dabf1978be376fd2fd75b88d2cc1fdd", // v0.8.0
                "658ba1a35eb42ab49a3242cf24b84999fa0ee0a4f35d7e8c5688f02893907c17", // v0.7.2
                "1dfd50979b8d5d2b940fad34460f0ab4a237fca4fb6d58d43723dcf311c6086b", // v0.7.1
                "ac0bd6e583c5611a9f277ae5d2428505bd92976406f823ae04b9f07503834afb", // v0.7.0
                "48a7652983a2a6f798f62ecdd3ef43708af2f0c9493c55dfb30474a23f24a41e", // v0.6.12
                "242c0267525c5587e23591d43f60b480e9aff7bef80817ab51ddc882476f2020", // v0.6.11
                "b73b2af074477c5ca7e99235d5ddb80d71464501c6c7946ee54b8eb4da585a2c", // v0.6.10
                "df0989bbca7d87ab2343405058cb5fa3e985fc3a601e54ac35eb7a3ae10d27b4", // v0.6.9
                "8fa0fc2bd7ff8889de87c5b19bcf24c5882abd1aa9a03b98a980cd944a70c914", // v0.6.8
                "a2360c4c425345338cf468a19c978cabd61ddd9873d863075e882bb46695abd8", // v0.6.7
                "32dab6eb5f2be8150f3f66131dfdd09da5f7a2682ff1e594794bcbf51b5a3c91", // v0.6.6
                "8d8a882cd4887c521197e03389e1cfad693ccd85a78eb66af24d348e97add41b", // v0.6.2
                "0594f4d499f4fb78ecb2c8b25287fd61b7708339a501b4eb609cf0c508126fea", // v0.6.0
                "dd5ff92c4ba587e35c41667d0390fadbcc4c7e6397682369025fd1e526c99ccc", // v0.5.7
                "20bdcd64a2e33d1f111be9b9447073486080dc73b153bb6d51aed23f5e4d4c23", // v0.5.6
                "04881204e0d18fada97206cfda6f7ea5b9a8ca2a62992f66a798e51ea285d97d", // v0.5.5
                "87c5b462f97a47af2e7d6050674955ba5ae4a05e9a1a0e1e05690e2797c2889d", // v0.5.4
                "0a68e2c24e3985f7a57c1923f5f789e317f78e2193ce93bdc27f53ee26a3f145", // v0.5.3
                "24aeadd5b4d80e3a817ac11db8c8acd9fedf444e44fcf12e7ebec57d93d599d3", // v0.5.2
            },
            [CrispAsr.Linux] = new[]
            {
                "f1ada06d9b60820d5367df9b1b4f53aca3197000c2228821a9faa93cc8de474b", // v0.8.61 (current download URL)
                "f1b5c0d8908a40c2ac7671c1bd8cdae185edd303148fecbd167bd8cefdc874ef", // v0.8.60
                "14c0c17a2a67f2048b03f049451908dc4badc47ba4871dfa41b0c8ac91177900", // v0.8.59
                "aae26dc8092ebd81e37665baef6ddd8f8b405d3f5223d8a6c35b19fcebe59baf", // v0.8.58
                "fbe7f34ce647eb0c76e020bc2295c37d17ae8f166a3a9f009c16877aaec838d4", // v0.8.57
                "d753528f250c7b17194067caa76b086fbed42331d7c06628671cf25be9155107", // v0.8.56
                "93fae68ebd8d22e705447ce01d4953003628ec6b42fddf446ea6892a9c6899ed", // v0.8.55
                "a5612bca2dbb096b81972f573ec024a5944d3a63fc18ccd2d9a8489758ddb6f1", // v0.8.54
                "3396d49473642d1097b667270b54125279bdca740b735e15c3c96c1b32f787c0", // v0.8.53
                "bd034b6b45088fb55a39900f2a6661322dc4f1ef89e55e93cb540fe25f307b26", // v0.8.50
                "92138ebc0fa9a7911b4a3f78a9d691d650364cbf6990e22810a9db439acacf3a", // v0.8.48
                "37a11962fd3f01c8299d15dc766aa2b233528dd8d60f367f72c6934f36d2ee4f", // v0.8.46
                "e81b597cb80e49d8687a4bceb1eb24bf55928c55ff1292a9cde12e9b4fe0eb57", // v0.8.43
                "1b942bb9bd85f9e732bb3c222dbc97a644d50a8f3a4378b1507d121fae39e91f", // v0.8.42
                "d6c33300836c7747450b7156e8b4b06a5079e5c1e02fd063e41ef553c13344cc", // v0.8.41
                "dcb322648516fe3de9695e5d264b0ee79a43ee6b0d80f739eddbf6aff132aace", // v0.8.40
                "c4667dbd7cd8c3e74b312716e0ad327cbd71f5585b11612145a14fb53ac487eb", // v0.8.39
                "75e69237920466950a402eef71db656419402fe88e6934082822757477b5df3f", // v0.8.38
                "2da16802b081fe04b2ad564941b05850c9ceb931c2a1e4b0d84608919034df30", // v0.8.37
                "8c0547c07e900f9587fc68a947e4e37938745e6a8ecf6aa9e876cf3a98d18e0f", // v0.8.36
                "4c6c79dc8e6aceb94f18b72209823fcb9558980fd4d4cda32841fd795201c7b3", // v0.8.34
                "fbb06d55d98047177aec6c1d34484d17024d984f5d5e93c706242a2f51349ea4", // v0.8.33
                "6953d1e6cd8d7d828183befcf76877f1a7e3908514548a511de786887106ff08", // v0.8.32
                "05aae003ff95e7841a403d317040f7479e70d556fde230a8e1cf1648566d2f7e", // v0.8.31
                "d0a74a4f541f39065ea1d084b526a56f120169b6ac676c4d5999803d52a339c5", // v0.8.30
                "a864d07de5fa1c22c4ed3bd0d39e42dd9fc7e176518b563af065336b0609eee2", // v0.8.29
                "8dc5a5b5727218616de640787799700ceaaf8685eddebf25d8dfb91123f7ee11", // v0.8.28
                "a8ce6facef237bdba8727ec8dc12d322e7ef5560658bc88e4a983fb4c1f1f1aa", // v0.8.27
                "050be2dd783d9c5c213b2455c45d00844c7cbbbb06afe3166fc010108a6a5a08", // v0.8.25
                "9b909ae765774e7e73e3a5b06e8e23df388ed62c9451141abbbc08b685e2e34b", // v0.8.24
                "3f911304a0a013d5ec7409011ca0899e16a60a931fa714b9a85c4d35e1653c59", // v0.8.23
                "4a0a772ea1903d4d65682506c42c36356fe3806189d08b9f9f09af590e29babf", // v0.8.20
                "ecae0527284423c3908a0dbb6bac8046a2206298dc7849e6eb0390cd4a711a30", // v0.8.15
                "5b4ef551e6a3808611157af24f237de611b68b910238ef28aa2f602a28b20c54", // v0.8.13
                "5163e89d84eee3f10e6e22c5c82f87668bc358fc029782e873660716d3069cc6", // v0.8.12
                "05fad4ff617ad18d2959751a85a38fed3bc6047fcfc96ae973a844cdfaaf81d0", // v0.8.11
                "8d00a8876b0d4034e977556608f71fa6c3d4592fab9412ab9cd4137b5737a77b", // v0.8.10
                "9137baa6cf689462093feb6123d0917e0df64bc9b2744ca0c68ada7e02845126", // v0.8.9
                "c2a915cd3ffa22ecf792a55d349ccc096ac1bb0dda2830931b91aefcc6cab215", // v0.8.8
                "905282e5d5f9aae9f506a01abfc23305cfd3523476a5e3427b0b8ac5a853fea6", // v0.8.6
                "8b6f134bcd05bd7db7e0a0321cb5fde232a3de08c08fe26761c24ab9ee002fbf", // v0.8.5
                "b7468d308f352ed6a8603792dcb8adeedcbc0810fd43718de04e79463ea4fd79", // v0.8.4
                "eb18be8f3b0bd375f4ac0c2e16f168062e249809fd73e528adf50e9e92af3b49", // v0.8.3
                "253ea76722663821348bd0ab753ec469916a0be2d35659f16e0ffcbff0ac3082", // v0.8.2
                "322134ae21356441c9fc538d0150b9cf3e480b664d397cf801fd037c4aca7842", // v0.8.1
                "570670cdf90f143a9f9350f588ada861b831bcc32c5b34662d5ad4673f6214d5", // v0.8.0
                "6d62f9c7ec4d0efae3e4c1b15c88ab1e765840576e13bb08717706c2789c8a83", // v0.7.2
                "b4b41823bd891dd5182c5d3c1d62196379ca0b08cfd1f4b19dc3dcac73348517", // v0.7.1
                "66ba2cac1220e527f84b928c55d26fd4232b2b3708ffe656af60f547875b6758", // v0.7.0
                "f196afbf8f38618d8b98001d43c43bbfe3c4c7f3a6c2bd5a3dac64e073c861f0", // v0.6.12
                "1fdca9e9f239519be3f339b899b5bf390d6d25428fec55470f8932f7df10c92e", // v0.6.11
                "b2e3a20866ef282dbe08cf9c98491efd3396bffd6b688d0c13626593b83d3b0f", // v0.6.10
                "7d2642301b7185f6e18a219da8b9e363ce0972f9331f51eb91a6af530c16d484", // v0.6.9
                "da3ea0675168a3c7396858ffe9c483a401e581ae3bb080f8825a5e0cbc8b5589", // v0.6.8
                "54edc828b29ab25217582d906416f07109dfd6d085f9c407521d0411268a9665", // v0.6.7
                "2ac612bada388345c2dd9580353e2401e07924cb3fbe37c0cae6c5564b51068e", // v0.6.6
                "52a9b6791ef23c73b0448475712611cd97bbd8598ee0101e7f28ff3e8ba5906b", // v0.6.2
                "f63aba89b6371128d0cd11167e280d1b987853996c4110de9ce48dabe55b20f6", // v0.6.0
                "9981f330a96715bdd232a08ca6d485305e7e0e95c1eb1b51ffac68424f14d311", // v0.5.7
                "b7cd7b95180e85bb5f76d3b0c22c2ab8dfabc616df8baf2d918f215736131134", // v0.5.6
                "ee476a912b5525874a70c2dc52604915c97672104c8c0a207e8a9c6ebbbe1f37", // v0.5.5
                "ea751eaedcc5dc2a5772f9e3f1fd8aae87314d501b07fa6d4acd03bacf8e7ecb", // v0.5.4
                "74c96662f49b4ae4640d12f152cc892dad2f21c354810a4bc38a630dc0da8195", // v0.5.3
                "4763b6f92f4813da7380a8da82eb1b234189c1c67e8cacb119a5d115f041ec30", // v0.5.2
            },
            [CrispAsr.LinuxCuda] = new[]
            {
                "52f59ba938dffcf8283b050ab70e3c8825115ea0836395adce8754d528bb050d", // v0.8.61 (current download URL)
                "097030d4781f25529171ba2fdc4602a54d5dffd131b54b0a52fd20513643a93d", // v0.8.60
                "d5d4a9f9250bd96750a46d413ef3593a16ccd359d8e9e8a4fbbdb9df3c3a0415", // v0.8.59
                "43dfc055a184fa320acd4d0a189ce8ab6d871a13d3f1cf91e32ba4e46f3d44a9", // v0.8.58
                "b2a7798c8c4215c3c69fbea1a3680c4bd41dbc3523c554e006a8af2dfc3a711b", // v0.8.57
                "b23afd4ecf376ec1b4011197483e20b1d45170aece5418fd6a75079c7996ed64", // v0.8.56
                "e731f76acf13303a18c4dd9939b1c63f97700621fcc1c0741d03f971938b02e1", // v0.8.55
                "b1bf954536bab1059c3c1bb035f2e269935dd64790b41f88abad7d3101b75272", // v0.8.54
                "c7dcfbb9af470c654a8334982aa3b70b6a8b605c9d1bc6975dbc68f73ba94985", // v0.8.53
                "f98cc4c8ec28f8f9ee959fec6ab6a2da2d7af60c7b156d9968c5507376fabe13", // v0.8.50
                "772160483fe5fb43024237fac43563f270bed7877d72b3333282024d070bced4", // v0.8.48
                "1877bd6f6216a06a1d94c870e1db57493035f6555ba8903008609a18b163b868", // v0.8.46
                "abeb01ea8c5183685ef05d5f167ee2b51dfcf83a67aedfbdd2e0802683f0a178", // v0.8.43
                "40e90cd1fdcbf815c8def1e0db0a3dc6becf512d23411aa1fd6766369b9dd90c", // v0.8.42
                "fb7e615478d15853959a155fbb8f25296ad5e41a5eeb85bd614d8f19ed7fae88", // v0.8.41
                "5eab290968dd2cd6dfbd3b3adba47fe9ec9ca24ee1fcef9f6e5069c96b6db182", // v0.8.40
                "2b3563fcfbac3c16a5a2e5908723d859577684bd6e73a02b6bd4f213af88789b", // v0.8.39
                "4b59f573163d1ebbe74feb458782887dd05195eb94a6cd93f79633c2ca0aa62a", // v0.8.38
                "616298b500915608c48726eed6e4943f2ce5be368ae823e695142a6aa4cdc4b0", // v0.8.37
                "5a6e68f4e021a08ae49d265b002cc1eb0a80e2fa41bb0f12200f718d1d65537d", // v0.8.36
                "3ce66481f36c612a4c93be516400b83dc793c7253bb398596eb66766106f2b1a", // v0.8.34
                "becc7ae1359713af19fa09446cdc32d55c7cbca137b0a0f8cfddb6d45be04cde", // v0.8.32
                "21657ab1c1a6b30c94203484e04e2d8ac16847ed34ff21fe363b0827a368b057", // v0.8.31
                "0fc0797910c08ea6d953516708adb727d26ce0fc5620286eda4e1056c39a0126", // v0.8.30
                "1c6736d76618cbf997ebf4a6db147c57efaac4d2691e738f2529580dba25dca2", // v0.8.29
                "1143faf24c77ac0b8f4edc6513e836406cff4a2d9c8445a4f852c8e52af5d673", // v0.8.28
                "e6252049d42046fba3fdeda411630f1f756482f50f6995b8a7c1cdb6a8b7d5d7", // v0.8.27
                "bc504fff3d9c02d92e348b1c624169fd4a37de7b87eccb1276fe34fa1c2ebe1f", // v0.8.25
                "36cd1877438efa03adcf2a40c3c169e8b9a421d63b9ab786bc08fae0576bb775", // v0.8.24
                "6eda215837da0ffbbd5f362945b0197ea81d9e29b7fd5e9889dc237e222539ac", // v0.8.23
                "620dc66a75e4774cb645b6ee642c6dff61123e9939d762ba1d89ff8cffe6f81a", // v0.8.20
                "e89f460523ac8ef9018a1e7d120b974d51c252b98b7c8be02f5e6e593f296dc4", // v0.8.15
                "780b25b90c2f4351589817ade07c8ca6bb855e2d496e6d216e382da38c42186d", // v0.8.13
                "6c4add67ce38b9e208184301aa9f986544b46ef116dfc356afd80348b9560882", // v0.8.12
                "4daaaf5c79c5a94925a43659ad614baa2f6b8a70fb962cf38da6262e40e01f85", // v0.8.11
                "c31024da7d58c02def75f2fd43fd17f12883da8712a87d370e2e360436dad109", // v0.8.10
                "c77c81a46b9a31de53903386a4c471c2013ad03d9ec3c076fad2659b32454487", // v0.8.9
                "0c0570293a1e5f875a7f700f83fce4584fd11f6fa1b79833d9129d852f96a0c1", // v0.8.8
                "16e95023c471db4de7ee7842eb504a1fdf22d0ad9a7d6edd06e30dcd904528e8", // v0.8.6
                "20ccce6c8c2f0382eacdf3fc7b9dcb8abc23f2287a554e97cdfa61105c17a766", // v0.8.5
                "92e554a4a6d29f76be803b62457832f6bedeeb4380b37f5eaa8db3aecaaca142", // v0.8.4
                "682008f784efa782bcf67d26dfed5e108098805f028bab90c0f7a453a0cd5e0a", // v0.8.3
                "014bd6e6009e2eff3fbb7faba106f7782bba46167778263fb28b5fbfd0e109d5", // v0.8.2
                "54463eef855e8f3543d4cc1bbae6b35a35909663dfdf354ad5479ad3991fedee", // v0.8.1
                "c6a4b9e2280a35d5169536581acb5b46fb0d219668f81be03a21941a5ca08eb8", // v0.8.0
                "546a8ef9ba5b556ba803c50029f7b783363e97ba07f85a988b4c25161cc74953", // v0.7.2
                "865c9483862728385cb6604129c7124f1af51a1e92812a39052a46dba6a95043", // v0.7.1
                "472768e41e2183c795e9221a95024f5df56f6d66469d66772acb489b8d73df54", // v0.7.0
                "ed9feb7a5f57083cccb9abb06c7cbecba84501c992e440a989ecb20858f5fe24", // v0.6.12
                "b1b772fd5d17c6ab288830a7afc07cffc448951fd9b673f73f77686c563302b3", // v0.6.11
                "76223ab25faaf03be98afd9c934932e29bb527f32642123395435d47e3089228", // v0.6.10
                "870c37ef44afc8d63f216c192719c9cc5291493eeac43d2709d64fe5c826cecb", // v0.6.9
                "9a493e0f19421e3b73307a48113dd18c326756dfe751bd3a9bc4bc8d049137d1", // v0.6.8
                "0e2ebbcb8012285a8c2089c5254d61f8e4e870e3397f220bcd9708ec569f3037", // v0.6.7 (first SE-tracked Linux CUDA build)
            },
            [CrispAsr.LinuxCuda13] = new[]
            {
                "0dc8f26fade208a5fdd87381f6b8ea35a7f76fecc718243ccc3badff4ff60db8", // v0.8.61 (current download URL)
                "4209a584dd54adae3e456ace4e46a709e71ec88b8f662d41af097344c4a792fa", // v0.8.60
                "6623926bbd72a8a702d3861aec716e1917791162acfd65b4c2d74298ac1436a7", // v0.8.59
                "11e6eb147179ec49028dd99406ad32f23126c13365625af0e0425faf5a7926b7", // v0.8.58
                "5ca80bb806a99a6de372701625466b38efa67a14af3f33e778cb02e863945919", // v0.8.57
                "e982fddf0442f10114f50e54754d26088bc95fc8bab112249a13eb66e713514d", // v0.8.56
                "22f7d3107dccb36d08f9950ae37801e78d3845dd9ec8493accfcc727ec685092", // v0.8.55
                "1d34480226de17e3505756f14f0d34e08a8292cffc449cb4f5b8e0ae6624c5e1", // v0.8.54
                "fdf20efeae0916bcd4dfcf6638d00af06cab36a761d44c6c3ca867b241f177ae", // v0.8.53
                "e1c97c2801fc4068c558a03c44e5b7693c29159fe3d6b16b5458e4a3d4dc83f9", // v0.8.50
                "f7cf2ce9417957e69f11c6d570764202d092b94ecd163361a2f052020f542147", // v0.8.48
                "9aed20069e6ea34f9938abb8b0f38c1d85ec597e249775781c79735feb8b43e5", // v0.8.46
                "fea397a3d7eb13741e3c65027fb1f51d0b362f9098257fbfe2d0e97e6c4fdf54", // v0.8.43
                "8bfb828151fd3c9c15e49bbd5a7946ccb1c332be68eb9b3b029fcc4e3e4ce4d2", // v0.8.42
                "7b663795bba48f267f451b8c5cad8ee3fbc4277fb69cf92db7845f1bae2cc020", // v0.8.41
                "f28bdc911c6d9b470d71239bebba92923c34cd9c6734c461b5efcd181f0794af", // v0.8.40
                "7fbe2a0617ad3dd09be11b7e39afcc0e835fcfa5d228b86e63a135dda20d7b7b", // v0.8.39
                "79d0482eb51bbe8caa6b00c75697b80088aa69f4b017021635b6a0bb61ec6cc8", // v0.8.38
                "6bbb1b0a7a5e3dcbc157a28c682e84a989a485e582fe9824ec22030b51c08922", // v0.8.37
                "2dd1f04809c4dd571584b342cf0f90c6740e9f3edbaebd59ffe37db489acd2bf", // v0.8.36
                "85c922f9285e1feb1ff2cbf62ed4e80d7f08624625d037eb1c69ab406ac87b48", // v0.8.34
                "ef59f54e9409bb2ba52508c7a115a2f0fe73a04c0313dea79842bea3a231fb7a", // v0.8.32
                "53783890cf452af15763ed2638bb7cd97404445e20bcc692c36377a177ad7dc3", // v0.8.31
                "b02f928607f4defb83ff42188301f44bfe9031c96c8fb581a0e301ff7d467194", // v0.8.30
                "78b94314eb3aa8092c41beb22afcf27d88e8a3d2ecb526eaeebb7db895a9ceb8", // v0.8.29
                "2e7b99e09c725de66e3175fca7effee17e5fddc3ee63b02c515159b837fa948d", // v0.8.28
                "c6875a77e3f9bf2658c4d3a8e86bad8cb64fa8ad0a5c97fc452b5f464226e813", // v0.8.27
                "176dab15daded7e7b7fcc9a1685ff2b9a63047d4365d4ba5fa8dc4e97c069771", // v0.8.25
                "5e753a2850d779ade96d3d9578728686363934f92024a45e9ca4db9e69a6165c", // v0.8.24
                "e8278bdcddfbc24b162391353490158318eb9a6c85504453348ca22d61f4bbd0", // v0.8.23
                "2bb3d45a3623fd6422624b4912c1b1f903f59a6563c7e6acfdea9e5fb96f6743", // v0.8.20 (first SE-tracked build)
            },
            [CrispAsr.LinuxVulkan] = new[]
            {
                "479b57c950200bd191a06682e1b08a46b99c21768c23bc0984a88ca9a20b33c3", // v0.8.61 (current download URL)
                "eb41ae6b455bce01e4e238260b29c3697b9e0c0e65af4b2e97856cc17abb8ab5", // v0.8.60
                "a2dc289ef5ef0bb807c19d5885b1afefb0f4bc6e3e715b2f7d9e9ecc14e748aa", // v0.8.59
                "abc22c8562ec3143c49c9fae9997d9a97efc259e81a971311fdd79452c9553f0", // v0.8.58
                "91b77cb22ad0f9a5a6ec292655525c7a0181dbc8c192957a5655279217ef0f60", // v0.8.57
                "bd9fe4a8a573c90cb0733e484afe261a99c01e0c59f7461430d4ef85210c210c", // v0.8.56
                "383e09a387601016daf75024ccb9f891c55e4bb5c5c2c24d2549c0cb08726976", // v0.8.55
                "a34b05b39e3b4ae6e83f30c3c64dc486b6f9363d971dcfc3f1bfdddad5ba55ab", // v0.8.54
                "0992449c05b6dd1fc38351b171d510912d4c48037f934995ca8015fbaaad4f67", // v0.8.53
                "32f7fdcc1b0ccecb7ca9e85831ce1e3f91aa6a235316eeb15b0ee8641cd60af5", // v0.8.50
                "965fd6945459d07325b3bdb1c9e0227e3d07c2e2a9cb84be7d4cc9b5c2393ed3", // v0.8.48
                "a7036399fe8f33584addf5a58e62be1c9aa7fbf8033220f5b704ef261463ee8a", // v0.8.46
                "d5c676e023df6fac61971dcef06fb7cce22ff3de95367f8e01efb8743c11ca46", // v0.8.43
                "355f6af387e4073aecbda95465da8f605c1621a74671ede7935f95e2aad42fe0", // v0.8.42
                "4bed13dc20c018d7cca978dd92e78d8ded25d4defe8ea66c2986ba6d8cd76d1c", // v0.8.41
                "062273658d9dd8a38ffb355c4d18ae682e28a5090cf73fd911e6472283421483", // v0.8.40
                "5d5815ed9a59b1d68033f61b8d85ff31389e23d92cd3a9a0e6c7c9ed47670118", // v0.8.39
                "cdc3ecc91dff6964a275081962e1c22566a2b83622773c0d79d903bf6ba512c2", // v0.8.38
                "5422157c0d0a80f10b088556a89a2ef011021e474b65d3c1beff5aa65c928cbe", // v0.8.37
                "8eb99a0c7dde45aecf707a39aef84733df84af4d7f4531813cdaa898d0b5d59a", // v0.8.36
                "2913e0d542cf0bfaa4d5539131ea513296ff3a62f09c78eb0189e1dccdda8949", // v0.8.34
                "bea65eb3b3b7252ae146959e3e904ebc9632aae7aa7e289daa52d317c078ca9d", // v0.8.33
                "8d670a24830610861a3f47c4b2e78eeefc5174ef68cf415c8b0accc6545141fe", // v0.8.32
                "ff8b8d6eca2a4b5c49001a7a08e2126030eabe1d8234e345dc87044589546899", // v0.8.31
                "f1f81ae19f7cec8bccaa9bfcbf97ff63f8977fe951350ca9e6895dd640e1da2c", // v0.8.30
                "74906231768a8e96cf5e21a37bd983bd85aeab47c928d08391eb1ab753fd12b7", // v0.8.29
                "081e814933ab3d1e1b3ab4da46243d6fc8fe9a6cc89d98ae05b0e2157fe59ad6", // v0.8.28
                "088648011b6123d7fa81e8ba09224c4e1dcf26345ec825d4ef7df4a6ba8fe37d", // v0.8.27
                "d8bd2d0dbbf3bb721dd185f40b35974b47322bf010fde05d2052d6f04e48ef33", // v0.8.25
                "0a9c872347c259d3d55e8baac83687afc7ce9a3e185441a934fd4f17e103dacb", // v0.8.24
                "22bcca4c87325e9af4560fd6db5528074b17f6ef5855a8130b6e9b23d55d9cfb", // v0.8.23
                "0dd956a1a7f7beb0c715cdd2f0d028d6de64a23427a923be7f7f5c57cfabc903", // v0.8.20 (first SE-tracked build)
            },
            [CrispAsr.LinuxHip] = new[]
            {
                "207b009c31256e042583c916e59102860c4e4e359526dfd21433a49b10fe57d2", // v0.8.61 (current download URL)
                "0edb275591bcbad3b435b7fba7ee7103caffbc6a4403dcea44805b02578b19e6", // v0.8.60
                "2c276dab44ba4f5e2b639723c420984484be0e96038adeddbacc1679e22bb0ea", // v0.8.59
                "ac884b3460b9917153edf0a60b9cee650044973b45e8428e3cbc620a742e09b3", // v0.8.58
                "1d7d71aa99fd38cc909e31e17e31c8eaa2d1980988742607593160fc0322e47a", // v0.8.57
                "5e9752d6cf67cabdbdbd255f7367f209ae26b55b8ed1e4f7a1920e53b5fe346b", // v0.8.56
                "4338168ca482c869ad314d1423079f73beb71881a2bd0963e9f99c2ecf45113d", // v0.8.55
                "95a382d55031538c19227c6a5357c6eb4852ff4cb3cdf212c39294df19b1200d", // v0.8.54
                "4da1d9e9d7a1af55b0deeb1396e4e522659eb907f231cddc7cca1859529eeacb", // v0.8.53
                "5480ccb29fff67723aeda5b120dcd9799dd2c2e3275b1767698a759fc84903ea", // v0.8.50
                "0777c7e13326e146d95a34104f72cd6ee381d66f98faaddfc638117250d2ee46", // v0.8.48
                "f8c7347b6d9eece6132882e4b31630fd6778c9b3633ce94bbcfa6f8ab5bee7c1", // v0.8.46
                "09a5dfb68b9d2d6d0b135eed4f42b9aefed66a39424ed583154d1336f9d753a8", // v0.8.43
                "672b1a9483681ea8d772159391cfa85f2642a6d4ce123ddd391b068e190f1267", // v0.8.42
                "ed2491969d09ee0e4ff54da3ae45931bcf43b4e52baaf29f5b91b5966c72fec0", // v0.8.41
                "36a2f63e263daa0ac3266e50ec646ce399f9c069a18036307b7076b7db47f8f5", // v0.8.40
                "871becd18666c6fb2f8271c08e75786e574281efc4b91dda71e7b7b9c3cdf2f9", // v0.8.39
                "8495b6cfcbc911533bff9bb1b2885f18b96774497c7ac95ab603c0dbe5067f33", // v0.8.38
                "66362aaeac1e4d4cfae0e2700d9e9f5a325fb37ed32ae6f0d916939cf4b0a18a", // v0.8.37
                "b557f6e23b9230d08a815f198fa37e0d8be76c5e44dce2eecbf74a38c51a3746", // v0.8.36
                "1ec253c20ecaa069fe05e3a8c1c7bf3a570e10ddefca9db0df2ac46008e0ee06", // v0.8.34
                "296af2711f3d1b236326bc23ab33bc100cd325f542a3557e789e0a67d953dccc", // v0.8.33
                "5a3d2ff4fa02d91d56cce6d3f4162faf70a5798e3ecbb857153d56fd637de711", // v0.8.32
                "5363603581b9a26f84cfc40e19a7bdc4bffad8bbcc7cba0b545979a41a3300ef", // v0.8.31
                "327095743d73525c2ac12a647f0ad7860c59b9ad3f1c15ff943d52c6102a0b3e", // v0.8.30
                "d8820c259ed544c883ae60c69913dc2950bf1f5bc64c16df31acb9256604a6c4", // v0.8.29
                "1e990a1c9489db344ad51beddb2be583434024b34b397e1cbedf7dcca8b74e34", // v0.8.28
                "f6469c530113a8336018e1d769c2f0383889f6691f93d858a7106655dfea643d", // v0.8.25
                "3b3c4ec77f4d977e7dad5969a5938321f61694819cba03b5d7b3738d35ade8e4", // v0.8.24
                "5a355826f717375e75dca6bdf6ea3fc987678975aa95c0f18863877bad7b9af5", // v0.8.23
                "427dc48c311fba3aa05436185bfefa879ddf20510e1b72d4da2b0f43a4a49c63", // v0.8.20 (first SE-tracked build)
            },
            [CrispAsr.LinuxArm] = new[]
            {
                "fb5bf3d8f1e7f31d6975a41fb6d03a27859d27018e195eee296d90b182ffa00c", // v0.8.61 (current download URL)
                "187aab59f04cffca9891bbe28a9daa585a9bc4b806ed19d13753cb333187e6b7", // v0.8.60
                "8574d95e7123f062202012d44203a26bac887f4a75d8a2bf856526a24a8c77b5", // v0.8.59
                "fa9369b77fa5bbe5f5c3610d6767bef5cf286c6eeb70ed97202f9f3024f7f2a6", // v0.8.58
                "d4fd9a8e3dc8e3e7901ae8c456fe04681b4c2185f70285692902b7e22c31cb22", // v0.8.57
                "e4d5789a2f444a247c4ee3b636a3cbd11ffef084bd1e87cfa404e8d07a9688f2", // v0.8.56
                "9d70561bb67d6ff2e6922ea4ebc871b1951e3ede353c44b78a34cd1e1f801697", // v0.8.55
                "550ea0bd2bcd8cc57d4cb8defb76436bf7bba803a468b2f56c3a9b662159bc6a", // v0.8.54
                "a79c587b1c8cb8e006e52cfc804a640cdca942c0055f43c34fb615a94ec687c2", // v0.8.53
                "f399b3626ccc2a6f90fe496bc5aba5981162b3f426d5d150b668ecec2b8957b4", // v0.8.50
                "07f7e43d17f5db9c27d4e8fe6e9d15c8d56583a30fe8117f56301fde4a2ca10a", // v0.8.48
                "ac670d76c2282b86e6782f617abc997ed56a9fc9a88a9d4c5f6706574ca9b2ba", // v0.8.46
                "ae6e3f13e795fa6dec55d20c8bf1c96fca0bd581eab1495f344cb9f9195ec2d2", // v0.8.43
                "2d75644e943dc2d02f519b3c24fd44d190af85c32eb89ae7c560ca11a7408ce1", // v0.8.42
                "a0c66f1108735b68569a02b6f245799749cc9968613241733fdf83e706ba77b9", // v0.8.41
                "8b555f1e2fff44848ebdcf2c17caef46d24888e0f744fea5245860f703471efa", // v0.8.40
                "e07c83a0e1c2168e8ee09ebc6f71d00987c62df159437db699e81cb2213c6ecb", // v0.8.39
                "ed4337d5e3ce35ff171035f3a97bd26bc2aa319d77668873b1604317e21bf9ad", // v0.8.38
                "fc61cc8dfcb8bcc3a619aefd357fa014a7814099ff702ce503bf664774e3afb6", // v0.8.37
                "f1900065e633c73a242e15df10e18fc53174e6ff95aabee60287995fb248df9e", // v0.8.36
                "f36bacf7c4964a64a7a045cf26af364bed4616e81459165b7cfd4a8772a90720", // v0.8.34
                "00a5fe0c787efec924a6f1c97080b20d6fdfd68def50eba17b2144a49cc22019", // v0.8.33
                "eb39ca1274084add172764ce638a600e50fc4b65f4b18776aa78dcf31486570c", // v0.8.32
                "3eedcce261191daa22b94db97e6c778a263ec814ba8e6432be8b56d971d28b3c", // v0.8.31
                "3239b875dc0eb429031d7f7aef153cf4b92abd3a66eb29dc32004e54947385d5", // v0.8.30
                "f1ff16d3727263afd3518c395eace3802e46d259ac9f57adda5d3ae18621355e", // v0.8.29
                "0a343c3bf1c52e89dd6f916b13c0c5260a9eab9cfa5be7194f79df7bfbd77b38", // v0.8.28
                "f9caefac964f67a101eabb63892c37776f24b9fe8e11f1607d784944968347d4", // v0.8.27
                "19d6031178a3a9a223f4a7cc47c97d87ae1bd11270fd26a68f3accb2397e5183", // v0.8.25
                "1268db9d415c1aff727f67e8612301445db4073b754a0fd8f020625c8b139065", // v0.8.24
                "5fe8e5bef06c15515dd3418818795e7e9287ea3eee5a18a7d3aea8add9de0e6c", // v0.8.23
                "61604a17ffe17f8683d79fe41cf482886d9ed4215557b6fdf7f78dff74ec088a", // v0.8.20
                "7d9a0740631fab57289b36e5970a792853c45da7a386d729be875212709de034", // v0.8.15
                "bb58272a2463e36bfb94d6c237e6a472c8ce7ecf3a6b2c521927a5f676a849ed", // v0.8.13 (v0.8.11/v0.8.12 shipped no linux-arm64 build)
                "535e5b460318d6ea49676b0401d4f90fec089df8c5f90a8551a83dc84fad98fe", // v0.8.10
                "72872630b5ad93e11916b7871d686a3f8697377a2ee4e43ff7bbba8ddb915bc1", // v0.8.9
                "c3e8e78a32d575840714d555f284f50496bb234edb180a78556ce1f8fcb17e9f", // v0.8.8
                "683de00674aeeedcdf87547eebad8fba28077ac075a584edc5702c51253e7201", // v0.8.6
                "780c54a5436cb19f1d035bd925eb5abc704d8f1022cee891b0349773780f3842", // v0.8.5
                "d616544a281339945709d581956a8642d914c133bedb265b3b2613dce8cd2933", // v0.8.4
                "124ed44089a27d70971b31d435852ff47b2c6772ac80aebffd914e85930e94ec", // v0.8.3
                "c23cb2d007d215de6a865e16440911ca3702c1f9e086a7fabc7c8776e7d7ea4c", // v0.8.2
                "be0c076670ec285c35539d9fb459ff6fede09098b2894647d21b8c399524ce5d", // v0.8.1
                "ec01bbc7fac1e32598beee9054c5fd4d117b7cbc68481e0b18ad0438509498af", // v0.8.0
                "100168336d56de3f7870dd0c2694ba2effaba32082f76303efbb6d02cd4923e3", // v0.7.2
                "7a595663c5401c77f8b3ca0b6ca984c1d1027d819dd4a15f5241b7fb4fe4c8a0", // v0.7.1
                "b9bf474ea9a5ae6ba829069742d7dd932ac639e872d878f99e618563a50e4773", // v0.7.0
                "bb8f462fc6082a90c209e13405a38f9c08a7c9c216aaa51688a4b05b16e109da", // v0.6.12
                "8a8edb05d25ba793bcba90c528332ae17ef9324d689aa3ffd7c9dda48262bdbb", // v0.6.11
                "f8b6e6f080dc5bd227b39417a48d525de3962c85519fa40debc1aec4e0251bfa", // v0.6.10
                "b3dacccb8d16afb88a7c426edbeefaa6c8bee0f6bc5a5e6493fb4616c2ec32d1", // v0.6.9 (first SE-tracked Linux ARM64 build)
            },

            // Qwen3 ASR CPP — https://github.com/niksedk/qwen3-asr.cpp/releases
            // Index 0 must match whatever version Qwen3AsrCppDownloadService.cs is pinned to,
            // otherwise users will be prompted to "update" to the same version they just got.
            // Older lists include the pre-fork qwen3-asr-cpp-2026-3 builds from
            // SubtitleEdit/support-files, so installs from before the JSON fixes are
            // recognized and offered the update (issue #11375).
            [Qwen3AsrCpp.Windows] = new[]
            {
                "5e00111fcd4a595bb0e0ca8902237516b08463c1d6d7c1ad78f3f5cc5d20ae87", // v0.1.12 (current download URL)
                "a1f1bac36aac521a27f7f4ed71e252f0fa3577415c3e846984fe5264ac85610f", // v0.1.11
                "5f80872f619d62539fe3fd7747a92160e36c308b65423bc3e14f8dcd7728874a", // v0.1.10
                "075e2e4a811235842ea7ce16f186c4af994dea39ebf4348a287a5b3a56876594", // v0.1.9
                "ad9c196aa52ceb42a3f46946644e4145fc7e297c84fa54e4cdf7fd9c22556300", // v0.1.8
                "2899cfd563b8343fde6b74b617f32b17a26b611e1187c91ba416334364075af7", // v0.1.7
                "4b0e23b2124c3e64c00dbc727bdfd86f7deca4a802edec9e6470701892371942", // v0.1.6
                "4382904b6110e3ba636f927f484a0545a66783f4fd29fd514fd3ce05ba0f0b30", // v0.1.5
                "d660e2ba5628a883bfff9e57729e8001f4f6e6d9c256cc87e43a13a9ed4ba39d", // v0.1.4
                "dc57c16975cc34a0cf86dcf2b231f68c5dbab2ecc899ca4313af5e0fbe3bde31", // v0.1.3
                "66ab6fbede85f0a001ec99575c26c6d24363274b618c81640908ed5a55187dfb", // v0.1.2
                "e9a1877dfa66b70055bb9cb2568ee410e90e89e1130fcf83f65d637d0ab64283", // v0.1.1
                "d1d69ac85529912ebd1fc041ae4a7ca50d406ffc31c4610b02138e208fe10cf4", // qwen3-asr-cpp-2026-3 (SubtitleEdit/support-files)
            },
            [Qwen3AsrCpp.WindowsVulkan] = new[]
            {
                "b605890cf687b7e83e6d854a5a4a73c044671901576744eb84fe1fc9a97752da", // v0.1.12 (current download URL)
                "67e6fb19d27630a7a8857e97c937385eee3c5dad8821be6ce45d4e27e64eedb5", // v0.1.11
                "1dcb24785e282c9d2b4416ff9c9d140b74f0575c687e01547ced7748df293af8", // v0.1.10
                "8ab5a8eabd2c2bd76494de5a77fe3970c6406d2cd3f7d550b96ac83436fe54e6", // v0.1.9
                "a9971a24ba08765568c8a83a547924e42f15bd576b2cf594f6757fff66baf244", // v0.1.8
                "b1bff40ba1c7f0103c6016c4845481053686761f0c375eb71612d1f07192099b", // v0.1.7
                "b5ee87d7f9290f0fec651f727fb015bff14ca4e297df83e46c64f489e2ca64f5", // v0.1.6
                "c608f9c00ed5e2f568d75045b9f3079dc2f2b4b064925dce77f53e0626d06100", // v0.1.5
                "19ddde3eb5392fb376fa3af53795c36286eddbebdfc84ded1ebea9be8f883a51", // v0.1.4
                "8a0a80135221d31036fdaf76fcefb226d3035e42d27d7a6046e3478816b8c537", // v0.1.3
                "2a258bcb37d2b9cf7454c56a524d500f6e8ea8d9244a96440d72f2c693c9f16f", // v0.1.2
            },
            [Qwen3AsrCpp.MacArm64] = new[]
            {
                "1d6063884b273eb70e2ede883f2cca8ab8db4c17e724bd4d039ce71bc58d8c1b", // v0.1.12 (current download URL)
                "3ab78a80cd21618dbb830778710fae2ba46e6777293c4c3f783b2aa4d5707151", // v0.1.11
                "e48f6d91180acdd8073b596e2e4a28fdc38bf188c677b01265a64bc9bd0e325c", // v0.1.10
                "28c9f90f3e87a511f4e3685d438c862bec06b1e747399c6820a2f3f13ad243b7", // v0.1.9
                "a9e9f33ff8ba651591974824e886ecd28a034d00aaf8203365a7198cd5012325", // v0.1.8
                "a4355282cbde03d99ddc1be7724a2e0fd2520ad6d07e875bb4a01ce4f8a83fcd", // v0.1.7
                "cf594a18afc7bfa42c8e784d83842c842177310289471ad211ca58e3d3c0642a", // v0.1.6
                "e01a1b3aee6105dbaaa5612b77001a1d17e3f3654bd5f0f47fdf9a38e340fdb0", // v0.1.5
                "6b7d9bb8d9ce70196b137c432d1e7d6a8ee3181f696b56a17d11f297d4e61850", // v0.1.4
                "dbea2f1fff20af26cb0531f0a166609f64102e08288a8c73fada1425ae0e2876", // v0.1.3
                "d52cb967c5f11f04eee4d7bf3685470cdecfa8a0dc9600b3d24c1dd00f800374", // v0.1.2
                "e9c4252aa62deca121ee28512e542254dca00e1608bfc5267adf3308e91f282e", // v0.1.1
                "366c0b3d1134690b58dfd74f5ccacb6f29454c9ce7b68dc034bc732ac1d334ac", // qwen3-asr-cpp-2026-3 (SubtitleEdit/support-files)
            },
            [Qwen3AsrCpp.MacX64] = new[]
            {
                "f06eda5b909774ee11f58bf87fc0cb24cd632e8a540169a15d45dcf0849e48fd", // v0.1.12 (current download URL)
                "2a99adbb1ba9953dde3f92f501e916ff504c3df29ff75b3de2972b83f3ca1706", // v0.1.11
                "bcd7ada8a31ee17afe85d3d4526584b9bd9cbbcde6faebc3404959fda09d083f", // v0.1.10
                "b44a358669d59d3e354b88554b5898420050542067ef8a046b5c0fee5044e2e0", // v0.1.9
                "6dbb978b74829c080177f6c70e89b363a8bc24d543b718ad06ecea7a7c833c53", // v0.1.8
                "8295b7c36fd49fe6073d9a05b126a66ac1a5eaf0cc2768d45a5145f3d6a07fae", // v0.1.7
                "ebe8afd2fce42c1dc7780a96f45757dc1eabf1c94dc639cf8a8664cc807f4b78", // v0.1.6
                "94aef4605ebc6d0933d0d2d741f994afd2ad51e5a1f4603b1f37cb7425dda565", // v0.1.5
                "bc41b07cd3229784d48096924303d3339d051d1f92655bed6773bc5ab77e8037", // v0.1.4
                "69b71827980c83f8c3bff455062f7aad4978555205f2cde09c9599adcae96abd", // v0.1.3
                "aed607fbbad4c3d80aab01679d13f48916a155d894c94c7aee732dfc68766d4e", // v0.1.2
                "424a0f9a1841164909355ddfd9a86e22406af95aff68da2a0fa3f3d599210bbb", // v0.1.1
            },
            [Qwen3AsrCpp.Linux] = new[]
            {
                "49970ae26c7ac34b68b0feada408460009aa16f491123191532273e06465101d", // v0.1.12 (current download URL)
                "073c3c1bed4d3157a6c54cff9b29c43a322c6a5bd30567cf91018ae209e105e6", // v0.1.11
                "5de2c78636b7a9fc8bd603e797a5974cff7cdc44414357fe2363031159289ec3", // v0.1.10
                "28bcf1df65818674514fa88e7e1845b6bf15141c3931aa48a2f8607ffc7631b6", // v0.1.9
                "22b37a1917ca4083df7b57c62497a9f30c237ee13c2eee4b36a46320cf8506ed", // v0.1.8
                "d6843919444f447b5b4cc307565f07cdec4a233e8584f1cb88ded6d5413f5caa", // v0.1.7
                "6dccfe589febd6001b37b9be9248227f1278a966c94e86606b159867ca78f5d3", // v0.1.6
                "abaae9b655fc8b4c50ab21df4a1e7e7354b69506aff67f0a6a0d2df4eb7a1091", // v0.1.5
                "cd7c1c3ce9f4a2b3fcebbc0bee1d4db14e49e907ecb7dbfcfa5c814b9e304534", // v0.1.4
                "cdafe9326f05d97887b036ff2df6028fb1265f6affb4c792b77739b3ba176fe5", // v0.1.3
                "621233d103d8b33cd3c151bf0fd88415b1962af925fe8b68dfcf3c3359e2433f", // v0.1.2
                "bf4c8f1ab88f57c19e5fbd8e40ef2a2fe7c0b2893989d33e7f9ca4bbaa5ebbd6", // v0.1.1
                "ce5bae4c7c2b41f90edcec1777d2b3911668b2d7c9a5ee3a6ea4960767f35723", // qwen3-asr-cpp-2026-3 (SubtitleEdit/support-files)
            },
            [Qwen3AsrCpp.LinuxVulkan] = new[]
            {
                "f6ea5e8ef4e0c9b60c969e1d65f0051b442c101a6b29b4f83e829c36d9a99e32", // v0.1.12 (current download URL)
                "3b152e58762c4436e8cf24f78b53852cbf28ec4a07f6511f225d3ebae2f0963e", // v0.1.11
                "0641a35ba38c1eaba0b25f9f168ee1194a3ab6ccd4120af971caae38966a9528", // v0.1.10
                "4c7bf45a3d79ffe9a3eb5d9508a7121226055c013bd8c20659b9c88c4d9bb0e8", // v0.1.9
                "d881e30dfc6f5311496355a08668d22d7f592ba4f7120a266abf8024d0f59a24", // v0.1.8
                "4c3147af8e9077f8758d9ed86c23f213b22ccbc0df1d8990f27308e34279f831", // v0.1.7
                "c455b92c8143416abfd201024c1707c0b52350e410908c6b718c8cea4eae44ff", // v0.1.6
                "aae44a23a2ccdd6bc0b43e8d0f97651ee215b435e07f330bc19197d715e28e3b", // v0.1.5
                "195c0224f6bec2dec31c1b595f1826e737d67300749c699f1aacdeaa228c5fc1", // v0.1.4
                "14d8fbdd109e44ea5be4a053083dd9fb869577fed596eba623a2a3875bc2e5f3", // v0.1.3
                "ee1dd5f1c41a7d93fedf961a58247f8478d962a786c7ec7b10c1bd97c72ef2e2", // v0.1.2
            },
            [Qwen3AsrCpp.LinuxArm64] = new[]
            {
                "8f463bed44c512fc3facce09ce29291759b9c20841dac5be987eef4b48d23636", // v0.1.12 (current download URL)
                "8f69e3f9b07a39d7443cb286c391d21862bca87f9c69481dff0f58681acd4b66", // v0.1.11
                "1411d484f12ebccce4d682e63ba15ff675d74436115f9872d1977611d0d0ddae", // v0.1.10
                "c74f8a79b66c4888fc6701dcb516f06c0ea5ef20f9982cbac78bd0694c008957", // v0.1.9
                "8d3a1ac745fa60f5576a6db599c7b4b9bc0302ea527cbdab9be3223f80a555e4", // v0.1.8
                "1a67596e18da7ad5ad2adcca72ce5986033120ba25835493a92b52885a6c1903", // v0.1.7
                "4127c2567b6512a4377ff5b3b077468d915fcf76ab156458ec7be81d5e5690e0", // v0.1.6
                "b54a89bff6b26ac0d2471f7b1fcdb7e6be6bde6570e358e76daf60f0156516f8", // v0.1.5
                "dd488714fd1582a33a79ecefe3f6d69e9214a32fa4a54a195c1aaaf0167300cc", // v0.1.4
                "3df6f2e470b66b57f4b335abd62c67695b0f679f0c5c538d8258aba0393ab4ea", // v0.1.3
                "33edbca9700727a5d600c3adf745a78dd12ef54b832af3e3c05788f1b33815a1", // v0.1.2
                "f8f3ad69f69a78979e6fe4e7964b4df8f15d62f38e77c105f2ad9e92e18e6c38", // v0.1.1
            },
            [Qwen3AsrCpp.WindowsExecutable] = new[]
            {
                "3b38f3c7aea6c5c272ee374487f656a0aba7ab3a145482a3251d0532e228ba40", // v0.1.12 (current download URL)
                "a31f07e5ae58ba6be807a5d33ddafc6476b35e91868556edf343bae0fe34470f", // v0.1.11
                "b79f34d119ab7a3400284e780502a2c2e09b63d17958ed0b85cffd58cc3b7716", // v0.1.10
                "029b520b2a2e692bdf7a8855bdd6bda80afc55b3ee15d331f5fb952e2dc9eef9", // v0.1.9
                "4774a1662b8dfd15083e8ffd1e318aeedc86a55931c0bcdec72890547e48c91b", // v0.1.8
                "0abdde2ebb6cea8059aa8fe3b7ed61277b9c17bfa223715c431320c575e653c6", // v0.1.7
                "8f9e0f8c85e2c95fe0627d442dd15908d36ae9c0076ab4109e84c00ec6f2ab78", // v0.1.6
                "29dba7a3808eb18f787486104a6d542e32fd32b4c177cc4f6e9c262d5ac1b46d", // v0.1.5
                "fabfbeba21f7bece38a8beff3947f4a2aed1d189fab7d5ba5e67e8f761292039", // v0.1.4
                "73d54bda5cc4addf2673dff330afd447f860ed035beacf61455b1eb6ebd2af18", // v0.1.3
                "87c4d01478c85f530e1fd1ce3e860bd37000da29814a6707b9d3c4ba1578e341", // v0.1.2
                "84012efedfccb2277fb376dbd4ff367358a2ddcffeb029e96f8c65c39408ce96", // v0.1.1
                "08f5cc758586f08840b410e2c89b9ec585a2dcec735bcc3a3f5536c96bf22b60", // qwen3-asr-cpp-2026-3 (SubtitleEdit/support-files)
            },
            [Qwen3AsrCpp.WindowsVulkanExecutable] = new[]
            {
                "6981f604fe915cdd626821191886c3be8fe06ebbac6aea22d334d5ad53557fa9", // v0.1.12 (current download URL)
                "11a8b267065eff8cb492226318edd551d7dd8021ef2b61cf385d55227d896bd8", // v0.1.11
                "d25487a319f7bc6a17ac6bc88b951da1361fb1e61710face5ae2b6cc7fa96411", // v0.1.10
                "529222fe88a9f2ea7d7f0fa48c7b5770b150242800b8d441f38144b90e42ee9e", // v0.1.9
                "f0e8dd1d4de3b5a71cfe8e9d04e8e1dbaff58768ccd8b0859279035e63c9c12a", // v0.1.8
                "eba7c228d04a3124e48bcb6342bb372a2fc5338a344e2ee8bd3971518ea4e780", // v0.1.7
                "998b0577d5d3cbe35917603f86a72acf201f5010757ed611216574eb67d3570e", // v0.1.6
                "38546750d753666cc767c4ccafa483e1fff83ddd5feed6f7945a8a35acea3e8f", // v0.1.5
                "6011e77f1b881c409447d0fbd5314f6306f439358ed0d2bd914cb397ed6443c4", // v0.1.4
                "4913668d5524a44ce8d42bf5620cefb0c8a8347e5484ce8f659433d0b147d60d", // v0.1.3
                "2d294582118f1e54fd783a8e3ac7fb47c2313918b06fb75803544950f652a8b8", // v0.1.2
            },
            [Qwen3AsrCpp.MacArm64Executable] = new[]
            {
                "469a8d85967ffeee3aa7124c7bdbe5b0ed373d47ae494f5d1112b81738b6a73c", // v0.1.12 (current download URL)
                "23c8b935e8b528caa6c0b3f9ba5a8a9af4e47062869dd929f2f1926ff9912a7b", // v0.1.11
                "37fbec028c82debade4cba2c07bfc535d1c00bfd3e3ec5ff1295ee92e9d6e6dc", // v0.1.10
                "5ec504cd96f6808b4d9a31e2a9bce9e0c6a2f5548dd8358249c701aa3bdf0bc7", // v0.1.9
                "26e0cfb663aeb73999e6de0f946e2ddb37cb7a2a28161b41fc9e23ddb8247904", // v0.1.8
                "0c637dad09da1198c755d75f4d0e52d74443220743ee4c5f396c8a95ecc41d2a", // v0.1.7
                "e2cd42381858a853ece9ca6f00eab4fb940b34efbfc5d6b5a332fae6371fb90c", // v0.1.6
                "2c8ea51851a6ac70ab4971e0d32c314e17eb916cb6b0ead64fb36761924e4de2", // v0.1.5
                "bdd5051aed56e4abfcc4d3dfce550e3a818fd446a1da58d37c5d2b32e8e5d570", // v0.1.4
                "f3e811d4932946c3fb1b517e21387b239b6010584e7b30f4b979d3d7e2593307", // v0.1.3
                "1ae97c684bc4312b5a243b7d0020a1e81779545de819f8818e325e42fba00de3", // v0.1.2 / v0.1.1
                "6a02580fe9244855e465e4e671b03fc3f6e56246cd99231a5dc460c94a91dcbb", // qwen3-asr-cpp-2026-3 (SubtitleEdit/support-files)
            },
            [Qwen3AsrCpp.MacX64Executable] = new[]
            {
                "542fbd74ee3cefd9b0b5b901d0cbb76822a562cffe941eb7acb5a08b8200127f", // v0.1.12 (current download URL)
                "37fd84d8f4a41447022ffcdc79f78b8229bcd0c17657ad679ad2ab4e1a6255ad", // v0.1.11
                "dc086961834263589a1b53fb362914eacea04dcb65eb1c58f497d801e2f03e4b", // v0.1.10
                "d277fd254bf55797ff63761eda7ce08d94bf8f5dde56d87d4e09f163bc2dca5e", // v0.1.9
                "b2e55b521d97a731488caf6439b7ecc1e8166dd20fd8770d341849065cbc8172", // v0.1.8
                "e4b9c56a373656d67ca0ef0ef383ccc75b62b788b323bdd43f922f351a3864c1", // v0.1.7
                "eff1cf91866b6168f5544dec6018fe339cd60cb9acba5003fc0142e240f96172", // v0.1.6
                "6ab8faa6170c202b0faef8d943f7a1ee9ae7d0e5906c6f40ba7a64944d54762f", // v0.1.5
                "e3c4002c68dfa3ee773ebf7d177f97c910c6126f56097b8cf2da8882163007d9", // v0.1.4
                "472db2846b47289fccfe77bbc2392df555ab49f7aafb047dbbfc31b939da8069", // v0.1.3
                "890d732d9c85b8e1708ed296ac2d623517cb6dbd4e119625d43ad42210f0c4f5", // v0.1.2 / v0.1.1
            },
            [Qwen3AsrCpp.LinuxExecutable] = new[]
            {
                "f011a51cbd3b4a52f0c0c60b970caef1f3b9f6182b67b60a6dfd0e304608b0c4", // v0.1.12 (current download URL)
                "3f46e3de89809a452c00afa398ce98b73f2d8e3bb5aa8444bf892330314e6336", // v0.1.11
                "b657c6baf867d9f832dca8f48155c59e4dc8ce91efba87b5ad86ff29d41cbc20", // v0.1.10
                "df95f8cd851f170a752a0dd84f72880f7ed0a8e546b921bae08911150dff558b", // v0.1.9
                "1f768c0f8dfe3ac7ed21b3e6a4510fb9ee421b9949e813e1de54ecee57a18051", // v0.1.8
                "a02d9e2ba60201ad8e778dca9a9f7ca1f5cafc145955488a1b2c611615b997ba", // v0.1.7 / v0.1.6
                "b7d9f1450eba98f8e1a63ae2e9cfbf79c5ceea648d981b31636e25eb0e1d8b0b", // v0.1.5
                "1378d1d968446b19452f7463007b6707cbfa703e025b1309650fc928d1972ddc", // v0.1.4 / v0.1.3
                "959c7a807902d4fc17426818204224f500d5dc29716cad6bc924281f19cbf01b", // v0.1.2
                "b380453203b97bc5b0d6a3cc68f032882cd0c054c72487abb1855828dafffbcb", // v0.1.1
                "86211505fb469e0d6b6f96c96b886ddefb626ec8fba9d435b3c4ac8394c57327", // qwen3-asr-cpp-2026-3 (SubtitleEdit/support-files)
            },
            [Qwen3AsrCpp.LinuxVulkanExecutable] = new[]
            {
                "f011a51cbd3b4a52f0c0c60b970caef1f3b9f6182b67b60a6dfd0e304608b0c4", // v0.1.12 (current download URL)
                "3f46e3de89809a452c00afa398ce98b73f2d8e3bb5aa8444bf892330314e6336", // v0.1.11
                "75da7aca5cd8067f310ac639302cd0539de4d5dc9b86e18fca01d75be377bf78", // v0.1.10
                "1d1e99ef0936321216fba2257c4d31fdfaf97779519e8ae333e0295c8b433081", // v0.1.9
                "1f768c0f8dfe3ac7ed21b3e6a4510fb9ee421b9949e813e1de54ecee57a18051", // v0.1.8
                "a02d9e2ba60201ad8e778dca9a9f7ca1f5cafc145955488a1b2c611615b997ba", // v0.1.7 / v0.1.6
                "b7d9f1450eba98f8e1a63ae2e9cfbf79c5ceea648d981b31636e25eb0e1d8b0b", // v0.1.5
                "1378d1d968446b19452f7463007b6707cbfa703e025b1309650fc928d1972ddc", // v0.1.4
                "618432a1d4da28a500e51aa1c7706e33ef4c32c8875aeb7b2f0c9044cef5f51e", // v0.1.3
                "b380453203b97bc5b0d6a3cc68f032882cd0c054c72487abb1855828dafffbcb", // v0.1.2
            },
            [Qwen3AsrCpp.LinuxArm64Executable] = new[]
            {
                "34ce373e34c4e0231635fde5f8a22a1343d450fb028f4ce6648148284093a648", // v0.1.12 (current download URL)
                "76ef43ae9e00a7997a18ac420a4b81a95b3b2ad0efe85cabd005471d1aa36f41", // v0.1.11
                "4e7a82912dceaac238776a32035ebf751afac1f6584f81cfcb79258b6ae6b732", // v0.1.10
                "a1c4c2941b47f64113bbe6f7819d97974eaf3b224e4e28f6761404bd13f47a36", // v0.1.9
                "ffd6e80c743f5e2b977c2dfd3a7e945c29104fda9d2a43c91a2f3aa0dfef548d", // v0.1.8
                "fe453c7f30efc717fbfb2b9d4ff4ff5d50f862300d8c390d6e4c0066c31e6c60", // v0.1.7 / v0.1.6
                "bcb155a93474b074897c7680a2c2cfdbfe1cf4478652db5a4bec8c83cf688541", // v0.1.5
                "a6087e81c1975cecb644391130e2efb3cef3442b12928abd333c8fe856a6226d", // v0.1.4 / v0.1.3
                "f1a5318f740108c21b597493ad28bf2cc430d9f5fa0d19b5d741d47a6781a2b5", // v0.1.2 / v0.1.1
            },

            // CrispEmbed — https://github.com/CrispStrobe/CrispEmbed/releases
            // Index 0 must match whatever version CrispEmbedDownloadService.cs is pinned to,
            // otherwise users will be prompted to "update" to the same version they just got.
            [CrispEmbed.WindowsCuda] = new[]
            {
                "59062aa554d16d8f6923d0cf65d2d88d29917e7597b4dbdf1480b17b6fc5b79f", // v0.17.21 (current download URL)
                "5d36a82ca095377b52675e51339fb93ab152fd63d41826291d3ae2bbded0860f", // v0.17.20
                "817646967c67b1a868bf3dba28455f2b769a1726ccf2ac66b4fafecbdddd8cac", // v0.17.19
                "b8030d21ec76adc20ab909989dcc767eabfad84260a719172b0c9a1154dda8cf", // v0.17.15
                "5871d45f9fd5a05f4f16b0c8556f111eea28b89162d32059a78bec1102667c93", // v0.17.14
                "56d83fd25253de920d5d7f8f949366eddcb202ff6b57d4158f5e886fc39f9b31", // v0.17.11
                "89bcdde6d81634461278bd877e6e35f477cd6771dec7de40f0cfeeca1c5b732a", // v0.17.9
                "7572b58d33c70d308938a9cafa4fe26dd3521412ab1dbc8d6b75765140e3c5bd", // v0.17.8
                "ff5d85824ecdbf2c29c4ed19f63024c94b963f3a7634e62f18140d9cb020ef8f", // v0.17.7
                "b8c9355f5cdc318b84bcef50c293998d643ef0b0305215b6fc34213c43eaedb4", // v0.17.6
                "3cc05e2a8d166956cf56ed633b562b1df61f1c829ea3ea56468bfc287d3df18a", // v0.17.5
                "62c67b9ee210ae39f46fc416faa7125a2db82b8766b2518924e1c1c2ee166466", // v0.17.2
                "957cd0292caa2962927b78a64d897cf6a86404212e37e7907233f9c675a30ef1", // v0.17.0
                "8c546e2f10dc70873f1ed904634f8642d4f76b36132aad8c70d96548e99e98a9", // v0.16.1
                "98423ef22da5b60420ca74f3b3ef41d152d1181659b06b6f873c369eea8dcdf7", // v0.15.0
                "faf376578103b37d7b1d5a385072ff8c66f35cbb7f20a801a6ab0d4e85802cda", // v0.14.0
            },
            [CrispEmbed.WindowsVulkan] = new[]
            {
                "0ced92b53b4041be83f18d42c221b0c86a70d18ca182b4984a05ef7534eaf917", // v0.17.21 (current download URL)
                "cf458f7049c6dda6d9dc6fcae7119e91f1fd014b87ac3364ded7d6641c687373", // v0.17.20
                "4e79870ea7d3f97da9598d6c1104da40e01bf6dd4864664598cf3d7a98705daa", // v0.17.19
                "9a4f3b92f8f6f1dfa687c76260bc2a5841a4816cc74ece98d1050791d9da365e", // v0.17.15
                "ff20fc3d9775a66c13932068c5aca1c18c1a13fc7af4be27e40eb935f9d17227", // v0.17.14
                "0579cc3d04e4493a6791887de518b29241ea50a0d8401b0dd82fb81e24a95d68", // v0.17.11
                "ce2d3eb91b6dda3b9a50b96cf26e70010854c0b28fa38413c87cefe732dd9fc2", // v0.17.9
                "d6fe7d73689b801318214ff45ffc38e4aeb238b51abeb7569b31768c21222eea", // v0.17.8
                "7a9b6cc9190be3283aa7f72e8f9ab9e035530f02d766afe77ee091e027ac9970", // v0.17.7
                "591edc9c91991df575f867f10b91d69166daa80eaf49f9b5a8bd80e0541c890c", // v0.17.6
                "8936580e143d6e0382e1ed44203800733627f1db8d9856f88df641c8319b11b1", // v0.17.5
                "aad639f14bfb4202ade4140cd6d1505abd97b69cd0e00639158ac5ef7fe211bd", // v0.17.2
                "4c25232b037291c8ff1ce6999de7cd669fe7a4d6ebed84735173dd458edb0250", // v0.17.0
                "91b6ea29a2f9ab9dae387dee90f2195c19d44bdb6baae35b008870abef80af94", // v0.16.1
                "bae16ce2d475a48d9fb4573a5ed156b2c9ecff6c1565c509461ce5d70f11c6d9", // v0.15.0
                "d1722ae897a0909de877e6d1defeb5cf56041ced923cb058770fc76f9dcc8a37", // v0.14.0
            },
            [CrispEmbed.WindowsCpu] = new[]
            {
                "49dd1ad4cf05acb6bf58c2390fb1f21af8225c3d61cfa2ef88d7806e997a4619", // v0.17.21 (current download URL)
                "2a61c9246d46ce7ae0c6b220b975d7b7782708469995df9c7a764dc502efa621", // v0.17.20
                "33798109aa23f06ad1d1f39d1ab73a369ee164e9a872078c70e8cd72119642d3", // v0.17.19
                "3bbf1d415d8796c49b3ffab61bd33b54a930824da2b77f219875986bb2426c67", // v0.17.15
                "1fab4a2ee5cd140f5b526b75ccaddf4c98fd0e69aa6a64bcd2b8a340890abfe8", // v0.17.14
                "49a1e4a89bf6f7d2df100794914f15aeb9a2b69513c3dbfb93364208994cc717", // v0.17.12
                "46a70c42eb1bfd079332e63ce41683fe48bf12d8dbba262de2a00ba87cbfff15", // v0.17.11
                "dabf9483f1a2e6e801b85a3fe67a6dab2b55359fc604c91e80a44756a21e4b07", // v0.17.9
                "b302d567f40dd0f577aaf536735c1bab5548e579c5228bdc0ac2059602c95227", // v0.17.8
                "e7b7dbbcfe192462d7a4b1d25a903d2394eae83c1c8efb8b8270fe9b3ec90f2e", // v0.17.7
                "bcb3c1b5c2b88fea34390fdcd5a0f4e9805024aa31d2a30ab2526e2d9e28b0e2", // v0.17.6
                "46a3c4dad9b6fe7bb96cb95d277435db8b2a5591481dd2bb99123156d0b7f5d2", // v0.17.5
                "4e06b89a315a75f5aa495a88278039d4e89800f56b15f1ada4a99998da3020a3", // v0.17.2
                "601f722b8fd01896ea4943f87099b5bc1f32177c6163cabfbd327e5a9866c0a0", // v0.17.0
                "2337b553090d48dfdd24f11f23e126ed1cea521d77fa01800ca14b261b1834ad", // v0.16.1
                "90cbe585e202d55c917ce4d14a5b92ca0db459f927ea396203822d94aa149e60", // v0.15.0
                "49ba9a172f918c82648d69a4758841a45e29bb8e2700ffa64e4c94f325d0fec3", // v0.14.0
            },
            [CrispEmbed.MacOs] = new[]
            {
                "2a8bdbcb199ecd128de72bc84947a457435c20946969da6f0e3780822b6cf14d", // v0.17.21 (current download URL)
                "cd1c55a4042b974795ef1a16e854c5fba301a7688ac1c2258503314567f21a34", // v0.17.20
                "48565f5a6edf4480ac8ff2061c16ca6971550f19943a13d1cc9265cebb3c2af0", // v0.17.19
                "f13899f9bd5cb1b0a581f95f817325ed014ba9d0bb50f0b9c741b84ce607a9c2", // v0.17.15
                "ce5ec4f73a5e198522d397428fcc2d94f1fd94494ad90b72fb20f3817a6cf711", // v0.17.14
                "6bdbf65587eac063ec6658d9e03345a63614cee680ea887ef51eaabcc72f7a56", // v0.17.12
                "24d64f99ebeb6797e3808f2ed933d5bc66d28c054ad4fd48c990e1c27f3d321b", // v0.17.11
                "b85b636dfc5dfb2e9d7b7d6403931864bc42a756629a3962396cf750d6f604ca", // v0.17.9
                "1b3b454daa7ce39063c57bd577308b6a534c952d06a91c1e04bcf64c47089ddc", // v0.17.8
                "0718bfc35e44ed4acd9d2c8d4c20a4b5b4134af826178a362b08a8c9985e0d7d", // v0.17.7
                "09291257a15ea766373ef0a96126590d5ff6d65184b8ce1e80c4172f3ad5e5bb", // v0.17.6
                "fe92b64bc4937f2fa60d3eb71c67774e47bc30678f4e6312ef82f0b1c9f1023b", // v0.17.5
                "6b5f44da74da4a99bce41aaaa2ddb1f8905e60ec455d45780ba32d9d05f4d0f2", // v0.17.2
                "4146cf85ab13bad1ebab0a9903022e8098dc5eafec4f844e2eeaa65a6ae069dc", // v0.17.0
                "22d41f046fda10b02b3908fac28d62247788f311d792b80c07f9b97aefc9d52d", // v0.16.1
                "369605d468c0433eb3bd6c356d2220eaa49467f7a5970423e6373771cadece9c", // v0.15.0
                "2a47142eea71f0120fbf86eda21a0d972618e01c2bf5d67e54204d8e5644411e", // v0.14.0
            },
            [CrispEmbed.Linux] = new[]
            {
                "23be24dc94ab00f34ca2e1f406c54ea477de4aeedf138a6c63460c609a92d09e", // v0.17.21 (glibc 2.27 floor) (current download URL)
                "996f94f576e3a4fe8832119e952900d46d33cb2e4a56f011cb213b680e387d23", // v0.17.20 (glibc 2.27 floor)
                "66073c14e446ea87dc1c4652b2decaff32cf2bf79c8a83d2b5102e07b93749c6", // v0.17.19 (glibc 2.27 floor)
                "b247e6bbf50b1d576af69335cbb098a8b120cc61d738dd3139eda9ec9bac4ea7", // v0.17.15 (glibc 2.27 floor)
                "2429f26d94e61f964e69912c99b692d7cef3df7e98732bbf202db607928e9d73", // v0.17.14 (glibc 2.27 floor)
                "1e53efd8d78e6f6abeed252e3f715c5c34c8b97508922c5983285400c96e2b63", // v0.17.12 (glibc 2.27 floor)
                "8ded8e3162dc01717545ddf34cf1782469a075e9f5f84f7a737d5380b0c5cec0", // v0.17.11 (glibc 2.27 floor)
                "775b138650a60064b66f976da3e22c8f5b36fa605f7ebd767967fb0c3b412984", // v0.17.9 (glibc 2.27 floor)
                "d5cf6b6929c4aab481a556fe2c85b8607155556c3bd70e26644b91a4f8941b55", // v0.17.8 (glibc 2.27 floor)
                "a5bbcbeb321489cc6cec79ea81ae12a6a93a35fd097a1ef907cee0e33f8c10e0", // v0.17.7 (glibc 2.27 floor)
                "df9e2308b670d92135e48629baa5eb6278db35aeab324b787ae155589d113918", // v0.17.6 (glibc 2.27 floor)
                "43466635f2da9b5acd8d28346e1f4bb67dc1785c436211a15a67ff6b95e71796", // v0.17.5 (glibc 2.27 floor)
                "149e3c3db4a2b5e8efad0396cf9382902f529e40be0ebca894ea1eeb92f8fb92", // v0.17.2
                "61b4a47c471743665d6629e38babc3e7eb32ccffb79f35e99ce76da192c3d61e", // v0.17.0
                "3fbe97c86444eaf3b164bdc69684a571a0a31497fa91ca5321bd33d961ecbdc2", // v0.16.1
                "8863cb689d892a7aaa7555306a019b99c863c3669571205db49032c4f8b34450", // v0.15.0
                "e255a59c615fcdf869794c7fabc2f7a4da7babddce5a7ef4771e4fc4a51ff65c", // v0.14.0
            },
            [CrispEmbed.LinuxCuda] = new[]
            {
                "113213057eae0e100d15dd71db2416ddf1e86d27c7e6166a885d311cd5c8f5cb", // v0.17.21 (bundled CUDA runtime) (current download URL)
                "c072bf49a0a2650553fe70c364ffb7377528e01caac777272951c9ddfe474cf4", // v0.17.20 (bundled CUDA runtime)
                "f403153964b5f4f2b7bf2f7396d16727a169d0ff1139e122d1776ff5ba4fe7f6", // v0.17.19 (bundled CUDA runtime)
                "af1d71cc68430e2c9df0798ae2843e2c79f53437bd3a9e314d176c8cb8516c71", // v0.17.15 (bundled CUDA runtime)
                "6010918d3edc96bfc698b7245f7adf9d95b982336bad0f5de9dd9a4273a70929", // v0.17.14 (bundled CUDA runtime)
                "254fcd58d5a7f0fd13e2e303918048420dcfb9464329f35c5bea3e3ba6eaefc0", // v0.17.11 (bundled CUDA runtime)
                "3e1447bc93f8f7039c94b91d4bb97c739cc3b754d9b1ee3006616dbd445a1b6f", // v0.17.9 (bundled CUDA runtime)
                "2282c04015be8f65005dab3739ccee82ebe14e6ee97812242996361d0f1fa8a6", // v0.17.8 (bundled CUDA runtime)
                "5639e562dde68730d4086c92366cdd2b95879164e5491096c1617e8ce88bd94f", // v0.17.7 (bundled CUDA runtime)
                "337c7bf20b52eccd8d50159b8ca415224a9252aca3fbae53eb1ffea2432f5484", // v0.17.6 (bundled CUDA runtime)
                "5aea8caf95ccf6b3bd6a782e5ce1a858dfd35d272d89128e66980174bf96fb0d", // v0.17.5 (bundled CUDA runtime)
                "82be9b2546c741d236c96ee244f7264303f743dd62421f0a0391796aafd5237d", // v0.17.2 (bundled CUDA runtime)
                "2d8b9c242c3c50fd8092ccde954d8540feefbcfc800f763b8a4a227b226c59d7", // v0.17.0
                "1bd9e322617c5c63490d1054140e8109ff7b8b471a26381d5cea12bf7a8c6e62", // v0.16.1
                "5ce79deb4845c2b04757ee398b5f7ac0ff65bd5435a70da1f18491f3ff8c7c30", // v0.15.0
                "48e2c0e8536c7db717155adb418330e29bb5f7b1c8eda8686fe7513ae6ea58d9", // v0.14.0
            },
            [CrispEmbed.LinuxArm] = new[]
            {
                "9a5cc21bea65c23ed34797620f99b7d12517329a7e0eb1bb594416cfc4eff50a", // v0.17.21 (glibc 2.27 floor) (current download URL)
                "eece879b08ca405d5b5ce432dc264202d0e01f45dad3fba28d8f077769db85b0", // v0.17.20 (glibc 2.27 floor)
                "9ed03759a0a356f557001f290d13060c1c0836f372113dc95f5404905923dabe", // v0.17.19 (glibc 2.27 floor)
                "c5c30444c1514adef14bd5b4d56fd45263f76f5a4c60a21085d94caf89b22b76", // v0.17.15 (glibc 2.27 floor)
                "e9e4bd2f210fcc7268bdc100c7dc8f2c6233996495cc2463c4529188692d11d1", // v0.17.14 (glibc 2.27 floor)
                "38cbaaa020cd17d4cd4f0b78003c79fba7a1051628b06b8e39734c39f15032bb", // v0.17.12 (glibc 2.27 floor)
                "6e459cadf7e2273a5aeb6a802f6bc55f47613ebde7a90f4bad5f6de03fc6e78d", // v0.17.11 (glibc 2.27 floor)
                "247915ad0c870814498a81731ddc037a79d00be5f05aee7c7c85a5dd5fae9c40", // v0.17.9 (glibc 2.27 floor)
                "afeff7b6f957b28d4914fe12caec400c50eb74f930461c0e5fc4edbb1c1e46ce", // v0.17.8 (glibc 2.27 floor)
                "9045e69e06fd9b456d3fbb4df37ec6cc0586e5eae74790e61b968d1befce5b07", // v0.17.7 (glibc 2.27 floor)
                "90243108d6388bbb2780948a2dbe35a55b7f5670716fb5fb4f87576069f95427", // v0.17.6 (glibc 2.27 floor)
                "5e40342a1e6017057f5012292a6ec206af56da35e47f57819ae7897379a971ef", // v0.17.5 (glibc 2.27 floor)
                "088874ae9f79a8aec1bd1f16699bad18beb130693d69465fadccfe7751d6ca99", // v0.17.2
                "77309c2ab93a01e255a806ba8d54be2854ee160b3e6bb0a85b11cd68e22093a9", // v0.17.0
                "b89d26ee3e0b2091bbbdb1b6f337add44faae5b4914c0d54c4cb50a25bd2bcf6", // v0.16.1
                "3a5056e831ddd5af26cc9d623a2c2de7d51d2297bcac67045feb1dac117dece8", // v0.15.0
                "3d08ea2cb15da4f1d71dfc3ae030f855d7a5d32a662952b6ea43ff17d3b37788", // v0.14.0
            },

            // SHA-256 of crispasr.exe / crispasr extracted from each archive above.
            [CrispAsr.WindowsCudaExecutable] = new[]
            {
                "cabee9fa56e369c87d357ad646a869b800970fe6792859550ce0e82eab83f3c4", // v0.8.61 (current download URL)
                "e96d79d6717439182d9c93bd176a79634e54b225d904fc0085e0844c143754d2", // v0.8.60
                "fa7c1e495e698d907580b09c1a80c927e42e44b1424d52318ce3feba1d92fe94", // v0.8.59
                "f691856383e283cf633a8d6e41b05bde7edcea9c95bdabd8c7915e0b41d9e538", // v0.8.58
                "d2c315ca1144415d045a45703a53dcf65697b87ab6eb27c01d66bc67a6071cb9", // v0.8.57
                "ccb71595b3db2ee19cafdf86e8eb7d6f720f301d2ce916eae60ca2dc463681fd", // v0.8.56
                "9b768855dabc5cb92736a2883f3ea9605e4cad02f99aeae189ef04e15269e71e", // v0.8.55
                "8f771ac1705329d8642db0136338a6c0943073270ffed9ae9546d27189dd08e8", // v0.8.54
                "cd2bba03288d5ed87e948aee367471eb13cc1122a6edf180302e0bb178e70cc9", // v0.8.53
                "012e41c7848464dce820826433a5aa8c5f8fd68b8abea48a15e0694040f34672", // v0.8.50
                "7e900db3b859072205fcf7a34ce323f8c189e5593bad0e1e347d44799c9d8892", // v0.8.48
                "1047b383fcc87c7d0193c172703fa05e7a67fa7808f60e36eea5d7f6bb7e3681", // v0.8.46
                "77e3175d8235c9e8f6e18913f6a5e8b3d01436ac3e30d9c0097546a122dae450", // v0.8.43
                "6d77e667f142079476dbbff157b069fa2f30285d4c12244c988f9ac4893d2355", // v0.8.42
                "de9008a6f7a15967589d382b7d3b9af0ff63d33d1a6cf6a93016eac2017b6bda", // v0.8.41
                "aa0b3e2742e85156fd7db35c2321bca2600896e2b4a01b0a0c73cbd778c6a5a2", // v0.8.40
                "32acef17bcc141a32f7e4863c3ca12cf5247923aae0d2f6a26ee132b64e6861f", // v0.8.39
                "e5c636ed1b196fefe30d486dec10b73eb987e9c077787ef8f67e4baebdea1ea9", // v0.8.38
                "a80d59b43374566fd50c2355ad288ddfba19f7c23320738e493a68247996c6a2", // v0.8.37
                "5749bbe97a54d91f1e5164c5b5319c8cbb71d5897fe37c421ad3a6bdb5963667", // v0.8.36
                "574a7d64418a124db710b125e9210ce88a5e124c2a84c911c7d0b11471e01488", // v0.8.34
                "8bb916674321354be48f14e2188aeaecb98abb75e0732ee79eba3ad0181ab475", // v0.8.33
                "6737844e77410760ad6b95f53d358b7485a1bd4252ddc7002ab4af23e5bc6b47", // v0.8.32
                "93638202f3a6c5d44d937b6f38222f0742e945582ffbdd974a3f6e5cc8cc108b", // v0.8.31
                "c9fd01bdb0b9a46cea73710267a8fe847da42d32f73af1db74e2994e346d7c86", // v0.8.30
                "d0253d7e62cfc9a82b94e9e265f1a3b145cc4ca0923b219a3c4be6be54397150", // v0.8.29
                "3c7045d9cbef62f9bcd977654c5e51ad987ea98448f53c0755793d94f9f14430", // v0.8.28
                "dc6d836151800fab02ed87baff10e0b72dccc58362bff7cfb41035a5bea324d9", // v0.8.27
                "75d770cb6d876d87b457c7aee7e498a62e18f1a54930afc31c72fec2471103b7", // v0.8.25
                "a6aa443d82a0fac7429172c8c707e668cd5ebf2f45411266cb6f8acd36283f0d", // v0.8.24
                "a9e77b8522ba8959b5bf0bd631df0c0a0e46a95437fb1e7fd0a22e510b9f0e45", // v0.8.23
                "a82f91533889968c8d6f3db75938629ed52722664decf962f703e675d6c59816", // v0.8.20
                "281df85cca3920b6a1c6aa5b51c94285677efd4cdcf17e837a2b5754db6ae2c5", // v0.8.15
                "9911d530345d10ceecb31c152a87911ec964909921134b1bfe26ffa942da403a", // v0.8.13
                "e2a64859bf3294f96a7b0573b7226abe0d50b11ea76b6c67c6520c515f79b4c9", // v0.8.12
                "e494ab0bcc88224c394bcfb6dc896e18a4ada6f4c16dda5d9b51dadf65e031ea", // v0.8.11
                "cdd4383fe1b3e6f941c7131aac528420e8662f36b19ddab8ee923e1e3cb18e54", // v0.8.10
                "9cfc4b40db5377aea5c19575f671318aae349b01ec598f69b100d6948b15dd07", // v0.8.9
                "7388d7e1df4f06b4fce7e547f5993574228ee6e1c431b33d80a05b821e5a1de7", // v0.8.8
                "786e37ba357c07721e5c57bbdb38d7b2d62a40bea69ca93777b2e4194d248e0d", // v0.8.6
                "5499324c08d19d3998234691cf1e52666f903773ecccd6a7a9cf00b061789cc4", // v0.8.5
                "442e2304e3d4dee441570c8c366e64f07545d868ee51159a2ed079707c647300", // v0.8.4
                "c00b460641495394b415fe0b11c83b041c2f28e347ad92bbbeb764ded20d70b1", // v0.8.3
                "364462405080b040ca764882558120cb6643b89827387d1f02070e420d668a76", // v0.8.2
                "41a12738b22c1f3dac3dc94454e6600d5a3d4805ad3d33d0529927cab7a3bda2", // v0.8.1
                "a04214f1f3bb02c216cc7f9affb218a8887e872d17503c8744c3d99bb8fde7b6", // v0.8.0
                "ed703ebd0701cea53c0b64a57e78b2099304c026d625842bef6a5903b74d8b5a", // v0.7.2
                "f48979a07eac3c0bc0698f0d01c0e5dd25436867afc99d314d3fbc5113587b52", // v0.7.1
                "d771396ed4d9fe66626a8be9f648af904798f39ec73549ed9d3ba795e2ef51f4", // v0.7.0
            },
            // Windows CUDA 13, new in v0.8.31 - upstream added it beside the CUDA 12 build
            // rather than replacing it, so this list starts at v0.8.31. Executable hashes.
            [CrispAsr.WindowsCuda13Executable] = new[]
            {
                "8ad93016cac9780bf6665af5065d9e8eb6e8d18e2e481f9a5dc57868c5fb2570", // v0.8.61 (current download URL)
                "34175c4e05c8f931b4834c9ca57ba57b391707ca5d4f90834880e18c1cffd9e0", // v0.8.60
                "cb6df4d8e4b63d7de1581f602835d61a68cd53281a9d0d58657b2beea5f9fb70", // v0.8.59
                "ddb9248e169450c36c9e61481945b3e959420c12bc726e3d977517792c024bda", // v0.8.58
                "9557a1c52691461270e4dec86e783dbdbf7b52682c037cabb193c179a0558358", // v0.8.57
                "daa931774ea5cde6f0e1effcd121266ce1d762844a2c7598afddd88a97c35152", // v0.8.56
                "627dbf650b34912d5abb2c7221c33d8281a6cdbefcfc7b2bc083b03fbd6d9286", // v0.8.55
                "fdf5fe18e54baa417475ff8cae51c1228a634a46ca0706a4e04fb397ce4855df", // v0.8.54
                "04e9928378722250b0a5b800f39220bfa613ad0a13522e2c43a13085753eb868", // v0.8.53
                "bfebc7e932d507346ab27b6155ceb468e605d452f348248904e811e661778ec5", // v0.8.50
                "7d726456937bbe8964c6e608d34a256359d3b2bad4f22f3ecdcba6a00e3bbfbc", // v0.8.48
                "55b04cf3dcc87b7817ae7e56e6fd2110e35b04eff81baf1616d49d69dded7faf", // v0.8.46
                "7ad5f078b417b871c58e445c32d71f001518a8d91d30db40eaaf9b082de352b1", // v0.8.43
                "e87f1600b7eeb91976add4de3b81acddcc241e6a4e4b55d9b3dae8a77d7492b9", // v0.8.42
                "4d3f06e3d79936212dc3b3f1092609b9ce27db48ab26d7973f5199a988b0d4bf", // v0.8.41
                "cba50282b8f055fa0542e3de7301511ccaabc20c618ff35f2b990454cf87783d", // v0.8.40
                "75158a4078424867214777fe00aa117e660e04ce2cc61294ba299a12360fd26b", // v0.8.39
                "72afe8c5809e33bb442b82020f9b0e970eb90e4550faf9b35d2d806e296f0525", // v0.8.38
                "b8897ad64ed6da422a3c897bbd061cc3827aae9a33bbd1e8ce6aced68fdd720f", // v0.8.37
                "69dfcfb3789149d442e2156889466204a8bbe852aa3ee6a1b0f285d0a8ccff64", // v0.8.36
                "f42cf3d91cee24ae66a9ffb9df446aa604d938550453b721af59666cb2726769", // v0.8.34
                "5082fb11bf9b311c3ea8889455b38af850a87ba0b7f9d894f749a1f7b2e1d507", // v0.8.33
                "98d5679c06f6f8b197be9d8159cd138e79d05d4f424e71425f3825ff9b6785d9", // v0.8.32
                "c4b32c46ad52acaf6901f93dbedf8fdf407448db6e67cf00cda7f29bb32a153b", // v0.8.31
            },
            [CrispAsr.WindowsVulkanExecutable] = new[]
            {
                "d78672d66b6afef7ec7f7db07b37fb38f3569fc935dc38996b80f438aa30e64e", // v0.8.61 (current download URL)
                "834092621292a7ffd8809319079bad80ab1e7983ba1dbd840679dff35e4b7675", // v0.8.60
                "1793d03f14533785aaa1db6346d1d102a4863c6a156f0d28f159172e21ca76c0", // v0.8.59
                "2a44a22efb1e3344b06fb1c6fa3ef83c330eacdf49b25ae416f6cfe4c1c6faac", // v0.8.58
                "ad5560e67122875a9cb503ab4fa7e7050a5eb0fd476e22dfabbc89b37a7d6d22", // v0.8.57
                "df23938d4a49eb3c73c7e8561d6465f74a4037113e1082b9d9b9d51ec6b9cc3c", // v0.8.56
                "eca3bba370e54aee57c92b332a4fa97a34f6d490e3c3a17ef01ffbd5a1eaa39d", // v0.8.55
                "0161481e4c38d8b5af0fed9f5fcb5600935d53b2fe1faca5e05e408bea3a740b", // v0.8.54
                "66594cdf5c97dbf99aefbb41a40dff5918c11333bb7936d544fc5e6b7b7dec6e", // v0.8.53
                "90c1f5ec63beab471e3a1d812bc4710a02ae64fd8cd0e069555748f4c7312107", // v0.8.50
                "d06ed5a930d3ba7576f922b0851f12d4421a9032e9bbf84420975694e99f2696", // v0.8.48
                "0bf4ad9e26790268f4efa644cacd934afb93b29b314ab51b231d94a584cc4402", // v0.8.46
                "2251c0d8e938aedbca5a79c233caefd22b193f8203a921bc43e4528abc36b0f0", // v0.8.43
                "ccef0b980c350f36a67067d5e1e6b0f216b1a475252a00eb0983c48ac9d68a92", // v0.8.42
                "07dbe65c4adbea6e977bc0253d0991175cbd92ee871e5a5cf33ac4eda5303658", // v0.8.41
                "7ca4c0ace1f6750ae8ea8adfed6b8828de5dd44628b72711b94461a87fe53c30", // v0.8.40
                "73b32e87f2fcdfc5c0cf283ff310a6e67182c3e7ad478797bde02619c1523bd4", // v0.8.39
                "8431011b106d971158e4cf6d63892c34aa16fa1b316e17aff680f304eec57098", // v0.8.38
                "ee0aa858862906e8dae9817f424adec33144eb41d570d8fac79fd67b0974118f", // v0.8.37
                "e7b98da9c2524b25019284c47fb4b845a2c9ca8b5452cd8bb6e9027a033830c9", // v0.8.36
                "a208c9a63953eb55e45278174f5964a64e12381b6ff2e498ef8515c71bbb0f53", // v0.8.34
                "0ed112c5f39b9d0e5627f09e54ffad8fff4646f77b9d701f508e7b10f6348929", // v0.8.33
                "0eec3634361d383b458bffc248fc34946b0272056f4950a887671e9d8c17944a", // v0.8.32
                "dd80203049d00664ad852a8944815c049dc3f831b8a0a982ea537936f5f4adf5", // v0.8.31
                "305589fa623a58737608180fc72c7ee3c3633d831c0fb57e761bdf533f6fd9a2", // v0.8.30
                "86c775545161cb3206d781dbd7961a9a7ecd9069c7f5658fd93b080a5126e80c", // v0.8.29
                "3bcee3a38c3e56f1f82db5bb3b401ca13105e63a554ce93f3918e2cfc8c6a92c", // v0.8.28
                "f10268dcf2dcfaf3c74c5b11cf9d453c627e4ff57d4100ae6ec445df80a5e3d3", // v0.8.27
                "4d5f35ee9deef8d698ec7d056422ae8e858dc088db434932f8032e8c6766ce7a", // v0.8.25
                "7ca199ae00a05b27313d08ab2220b8a1c47911c22b2257a2795bd28acb47bf58", // v0.8.24
                "c938fc051f6c8f5c190a874b7e38d4ae369f974cc1056d693d0c758ece9652ab", // v0.8.23
                "55b76d3939d0c57fb89de23241527f4e5b8356f3a10afc51bc1a526fce148606", // v0.8.20
                "a8d8674b3a0c382cfda8970f097206473ad474577d30cbf3e8710ca21a187017", // v0.8.15
                "685b1182fe7a6226fb9f815008d26606bb3a007a02aa436a84051584197ddd38", // v0.8.13
                "6cc81f63014ed5665b69e93de14f97a96e68a3d6b4a7c06ecf9ffd7bd52cbcdf", // v0.8.12
                "e12f58bd5a8e3c48239abcb066782221e1f81abc50c4c488908582edc05ae32d", // v0.8.11
                "154d1c46fcfdd9478effec946259a77d6f73b8ea5441cec683004f17c45fa9b8", // v0.8.10
                "0987187a5761e65c4b09a9c791b393b5a8ad9ad9085082b83b5d12ccf4fa2d72", // v0.8.9
                "b4890277c13b0ab9d6e5b5d60933afa9841c16eef45a52122cf2a7813e22be0f", // v0.8.8
                "59779e7df1027f9c1c9afaafbd9a82ac08d2b0d69c66e78485cce148da6f6db3", // v0.8.6
                "afcde2039c988c60024b529086d4e7c5f0b5d395b11b8c05c639cb7f6b3bc685", // v0.8.5
                "b884dd7ec4bef0e9aa9418d60d57c3afdd1870ddb08073cd58b2941894e1236d", // v0.8.4
                "4291365521601629e9bf8e79a4826039b96f9606d267bbd49ac724f6059e79a5", // v0.8.3
                "7f32ec41ba659b2fa08021fa75990d7cc48df0a23b05f0bc9bb10bc264220d4d", // v0.8.2
                "66d3a4aec195120b9ebf989922da10fa53b0644d4c51cbcf8774e6f93cabc5fd", // v0.8.1
                "2259c0e9a82fa09c1162cef2735ba6659fb56ff12fbc46795b27c1799530a34b", // v0.8.0
                "1ae46697a2f55e5963b5fe7eacbb702af13b2202e684f8f81cda461b3160538a", // v0.7.2
                "bc8095e5c5850583da843aeb708a5657f721112b4d86b3ba349ad45e4357da94", // v0.7.1
                "89320815096407ab2efd9aee6ddc2cb2efc55b2e333cbd5cc063c9c8661fc092", // v0.7.0
                "801f811fdc57c1ccf2d682831acd856ff0d9397c5de342965ce9cd9aba78a5fb", // v0.6.12
                "ce5c6c0da86714aa7df28f5f78cb75c707fb891d7bf0a09d0c68ed1c30112564", // v0.6.11
                "c2c1b7826de0caa76f15998a0b06bd663f88c601eb24f3cd0a4443036efb7231", // v0.6.10
                "90776be4e17bdb47dd9f912e43d201a90e89906e8845c56f06dd49bf7c797b5e", // v0.6.9
                "e0546b739f17b4e5fdbe732801e695006b48c6019247f4fe0b51149163ec9a00", // v0.6.8
                "137a80127527d4cec89a93616cf94e072b437ed4d674b4a0fe27839be26ab6a0", // v0.6.7
                "fc9a592eb6cfa41d74f165e65cabe607712a06d546ba77bc3e3a93823ac9d3f3", // v0.6.6
                "ac0b6c10d27de1d908759c4cfbbb6062937edac3f712cc51b8c2f5d37e73bcaf", // v0.6.2
                "9b3354d3b0e5b91fa2cdcc1ce65e880426dea026671038329f44ec994fa52454", // v0.6.0
                "1cc42365ff5862f60328a0871c933aa353d5f5a14aa48f37655d7a0f5d199ef4", // v0.5.7
                "413134696606f8febb7113cbadf358fc395a0dae1882efcec7500422c3813baa", // v0.5.6
                "280369f0863a7261ff34d928df331b1baec57e3be0ff9973c416e8a7fdb84181", // v0.5.5
                "50a4934aa3adb7bd9e78ddea407f9125f605ebf85f0f1fb286718a0216b5140d", // v0.5.4
                "6217ae5ff00fac3997225e930576aa9ff58b8708d8a66a86163c2c555bb88ec5", // v0.5.3
                "112862f031cfc65656e282a61b0b156f8f3037a3d2f606df826fb7ed824d3d92", // v0.5.2
            },
            [CrispAsr.WindowsCpuExecutable] = new[]
            {
                "7936da651e3fc83e56fc4e503e4e553f624c8b5493225abae56a51e86b919ee3", // v0.8.61 (current download URL)
                "b6a30c801a5eb282d3896bbc8a7f64d70514b5e257f995dcceb98a22f739af82", // v0.8.60
                "8a6d224a2ba50ca311f2a1107fc18e6dcfe9c8c31417e027334076036fc422f9", // v0.8.59
                "3f5da72c48082bf8a320fea2e4dc7a8634a7c50295a955a3344a618022dc7666", // v0.8.58
                "79a95ecf88b1c8b9e038547033ae1be6ed3b15cce9e9368ac55b0d7d6725ffb1", // v0.8.57
                "4463e717978211821ac8a18485372b1fcebca2a3744298da1df44bb032709b76", // v0.8.56
                "d7e1109e956e98bbcc82eef6edbe27715b839a84cd6d83855ab294e4c803ca6c", // v0.8.55
                "c6fbfc485dd38d544e3331b6f0c5da9fc898d461b86af74c5e2d6a1772b4d492", // v0.8.54
                "1aa6f1ecacb1a6f1178c7bc42984b9802ab150643d9b4eaaef4edb14036bc859", // v0.8.53
                "d1880a6b414635b8a80ae97453293981624fe88796b38f868cddf034f8335559", // v0.8.50
                "0ef4018b1aca16e5abae09c52fe4b8a3bf0b3915218a9d817d02024c08afecdb", // v0.8.48
                "11065972c400933da7f42b0a9f46b15ef3e9bcc2d652de00425fbaafde3b5b64", // v0.8.46
                "c9e6c7e51276165e2a63ce383f35652139466a359671e0af8b037f15cfb66d8a", // v0.8.43
                "9ea7f63ae35adceaa19d76e5be9dff34eb5c970375905103d1488c15af1469ca", // v0.8.42
                "1e4301169b6167baa23fbcc2b02e1802c3a2b2d5d5c9e756e4c99afbbd57b53a", // v0.8.41
                "caa2e879531fac922616dcf09bf5cca34bd8b4d7e6af71c589ff5e1ed28e259e", // v0.8.40
                "d1ad0b70dcf0c1deb17b79080303bea3d2aa16b06aa2106969fb5b2122547a7a", // v0.8.39
                "7cf93233a1e52568769a831b68838a4658c3868ba5175fee1cec59432fa27a49", // v0.8.38
                "b8f53a343ca9517d6d4060db220d3d8ee2c7e128d67f89dcd556cacdd090a71d", // v0.8.37
                "0deaa2fa9170e540aa9db814552e184c3a20695ba8e30c7b8cf61e8a7960869c", // v0.8.36
                "2906260e8fcb5b8e65e6c64efbbe233c355039b5ded22a9a040b651b80c1da56", // v0.8.34
                "ee54eb5aafdcd7c2340d2e34eba14b33b8d766158ae423c4e7f4019f643e8da0", // v0.8.33
                "79f8531f0007cbfa966c1ef4a86b8590edf54f53446cdda7c8cab34d321d1ceb", // v0.8.32
                "65a0f5f8c79c304d714a9cefdb6eeb49ea23df20537f767add6ce2ba0f8223de", // v0.8.31
                "5c6950b3bf8d6df985eefdd6320ad2654607bb54d512d2f2ca03db97078e310a", // v0.8.30
                "774b93fdebd71a31987c3962c1b8101196926a1f3aaea446a2bafd2003258afe", // v0.8.29
                "94924871e6e7af89eac097adaa9d031e7633806217b161a78ae420daa4acfbef", // v0.8.28
                "7682b316d04e4d554e68ebcfdc58f3557132d2c156cb8e40e15fbac09fe32b31", // v0.8.27
                "775ce2a860bac8ba988cc0016d6224f0f8a453684244bd4fd7ab73e559df1df1", // v0.8.25
                "5a2ccf43197211d90690e96f121252287fbf28abd6d0f8a276fe2269ba3d6314", // v0.8.24
                "7276a38caab4d8440263d4e808b2adcc785596ffb2a5998cef9e28ec22fb389e", // v0.8.23
                "da33481ffc04bd418cca05a017a3fe6990eefc0438b0c1059fa3910468f32ac5", // v0.8.20
                "eaa950290b928f336db843482c8900543f92055b2137a2870b42ee07d70f2750", // v0.8.15
                "3426e1d1fc33883e7b4e59a46b424d811154e101c0a4f09807a0f51d362672a6", // v0.8.13
                "2ba6be52a0ab0554b584eadfbf39635fcb839a7eabf9aec6e37fde0f12ab8788", // v0.8.12
                "bc01019cd77664ab6ef065b2ce3745a9057aad2b7f42271e5a4f9c1deb4d5b81", // v0.8.11
                "e082abff64dd5b926e0c03c5b76d6985d3ee51523877670728a6610bec40fd24", // v0.8.10
                "6ac6269a7cb2e7fe24bef796509aff72cdcd5b0a30831894a688b2b04380ed9f", // v0.8.9
                "79822e312de93f1ac4e9682367aa9812bfeea3f0a28aa002c0ff9fbab8295f3b", // v0.8.8
                "49437abdaf52262d7319b2a38ef4dc8e7a517c438251f386cf9556fa88e25c41", // v0.8.6
                "393525b987addd2f819428924a34d631756b3a2bb03c178253f9579f36cb78ea", // v0.8.5
                "4d233682a3faa3a15d679099ab7fcee699f7f623c5e6ba0a7262f7539882c915", // v0.8.4
                "b7dad737cff4f2783cc5bb91d8dfb918c9e53c473d46fb487e997684155a4d80", // v0.8.3
                "ade8649d7ea6d055e3f8ac46e8b193b258eac500e3cf62d3ac73e52dc7ee815d", // v0.8.2
                "5d22e4794c882394feb19aade42727b84e5f152126b3c5bd518890bf6c9bbc15", // v0.8.1
                "25714fc77e1a09956ff1ecd6d92570d3e4ef462fdd86c7e79d75dc5f55982598", // v0.8.0
                "af1deed7ff25f3042f26dfe235f40f192aeea88f4710d8f58a284f4f148c92b0", // v0.7.2
                "b43338c0b9bd3c5f756e991c1734486e8c25cb97ac7194f04cff2c5cc25d0ba9", // v0.7.1
                "522988686e57cbf577998d4e695d9d3f64539b8a0fe1e84087c38f16f9f562ff", // v0.7.0
                "82d1fc1d5812fc9606f9958df655d3761969d9c39da40dc299b374b222c81b0f", // v0.6.12
                "3cacd6f6b1ca0de7c7420d33ffb5c0f162240a6278efcc81ae43f119f94314f0", // v0.6.11
                "1445a938cbd7d0e62b250a9333b81fdb53c609526d9706234f3fd6dadf7b903f", // v0.6.10
                "a9900bcc3c8bae6b092b940c9df210e5514c7faeecffa6f1d7c6bc85b4d02e6e", // v0.6.9
                "a528743af75665975bd7d2ca71cdd758fa7fb261b49755a6fdf7f0c113506ec4", // v0.6.7
                "69f01b93054cf0c359eaa31f80f6ff06452f52de5306588aa2c743c0a5a6c4f5", // v0.6.6
                "b63eb3a28ae7da8c0fcb486fa0f460a07ad85ace545359a338fc053bdea69dbf", // v0.6.2
                "28da4dcf6e72738b408400ebdef00203f8e70dccf392446ecee90a15c971e186", // v0.6.0 (first non-legacy CPU build SE has shipped)
            },
            [CrispAsr.WindowsCpuLegacyExecutable] = new[]
            {
                "bce57e0d7275286fffeadb2ae3f11a2207c0a7753f35526e53b24ce6b947febb", // v0.8.61 (current download URL)
                "83bc1de465ada6676960b897061d5a41422b419775f113ac5de2b780dfdab2df", // v0.8.60
                "128b05e7ee7e7c366b87a1c0bc4fce6684bcacf767ea3f5c731afc74bb933b7f", // v0.8.59
                "4e4049b1172cc03f53066265b43bf36ad8de51b87759ac6d77bdf4afcd92e90e", // v0.8.58
                "f3c75674912243ac7dcae395ea9973b2951c63061b9cf464d850f238af3a0f31", // v0.8.57
                "519411c2b1e88fba20f392f8a469fe4204a5b3565db0fcabb2255cf1be05509d", // v0.8.56
                "f2a9546fc74d771f3741fd7b93c900d28944fbb85848df1ba39e03938e1990b1", // v0.8.55
                "69cdd1f52587ca4ffe9472b7c7984a932cf652ec89db603a3a7ad0bc2687ff9a", // v0.8.54
                "390dcf9349ff6fe129e22f0f98bd336d1094ced6fdf207242b733a42bd822cd3", // v0.8.53
                "86a6486dd7919b889ca1d2682348b3183f0356ca94f6b7362db1433e086bedf6", // v0.8.50
                "5cc178a6603aa18622d29811ae7d10be436f4ba92148af3be29969b1215fb8c1", // v0.8.48
                "38de9d14e05e9310f57b40f917f2a88b3965dda405257d2d0b8aa934b0ec1f07", // v0.8.46
                "489f946035ed70e86ca4be16de4adc22a8f4a598619177c97f38bb51d7de3693", // v0.8.43
                "2f3c0038b5b90eb5f198eaa06837896c1788d67e96fd16abd7965b126f493680", // v0.8.42
                "098595f1b1b90b5469c1d539f972a5040281c60cb161f1598945148d4c5f60cb", // v0.8.41
                "0c996114aacb06cead199445084caa6afbf89acf954db1af402ab4aa0e28e691", // v0.8.40
                "b6a4b9c383819d94e93f6d5f6ed3929ec3cab88a5736ed6ff0b99b57fd8f21a7", // v0.8.39
                "b4ba9eb86f6856db533de9b8873d2802794d9dfca54fd489d1c12d0406a4ebfe", // v0.8.38
                "e61085d4eff85396e6bac6f26346a8984df31b72a827c2dd6cbd2c06a76cba1e", // v0.8.37
                "c80ffe3bfad3bab31a8c8d7df45fbfc4c9644bf0ff3cf454ca38d77fc90ad4e6", // v0.8.36
                "6caefac42e4da0c861a22c6d0da80347815729647c95a130f4ec126b7c130507", // v0.8.34
                "c73aecc06472dfcdc75464e760fa00b675c6b10a96d6f8d7346c77d73ddd0bc9", // v0.8.33
                "a41bf2acd0c505c099838dfc6008b3c0e5c6f9210b8f07f7b8982b1eb3c3e6bb", // v0.8.32
                "bfd295b1583b6c8287d7bdeb61e4468246985a204ad54e8ac9959818a75a04bd", // v0.8.31
                "09b71842c3df6470dcb73c380566669d7f087d9ac502191ff8aa9c23a8e108cd", // v0.8.30
                "a84fa61870f3c89816662de7db9b4dca2c4217fd7945e6443386bf3b818832e8", // v0.8.29
                "c2df5c9b4364cf5be47f0112ac28d22fcb7f5724ca4deda8fd6d04acb4abb97a", // v0.8.28
                "760034450019ee82c4fa383496014bef27fe455c584b3577387c1deec07b4f8c", // v0.8.27
                "58569b7845a6de2f359ae8125460aebe7cb46081571b24c5293728eb48909c63", // v0.8.25
                "11971927a6933e2e500a58f03bca22a07cc2d7c00c4b72bd71b4ed3e4c8df487", // v0.8.24
                "ee196ff0f596803531427bbece3e8480a91fdd67237158c69dfaedf977f82056", // v0.8.23
                "4be44ebb28222e7303c241d43129eebfe2a4aa6219f4c8dbdec54adeb4d99112", // v0.8.20
                "753922b46caf301ccbc76775ce12192245843b307104c3a8e638ac8b9d5e0bd0", // v0.8.15
                "7dd11cea38d1299e472c8a0cc892ba23e149a36aeb4d7efe49270b9a018fd9e0", // v0.8.13
                "9ed3e627931bf598f5abc0a4132027602c97e1240ea83a62a9a683fba71b7422", // v0.8.12
                "345a8951ff97d304d4647f068b20eb3aa7cfe2a19dc45f131581d6946e4bee13", // v0.8.11
                "97277329dfc64815fb6e678168e20699aa4a549eb80c598792756c2254ee2762", // v0.8.10
                "2509010640866d56f2baf7da15657cdf82332d06115bc27d3b3e102c360b8446", // v0.8.9
                "092b51a20d36d4c9d8a3b953f9b9a8feb88eb5aea74568fa1d171cd7e36514d1", // v0.8.8
                "2ee33fa40b6204ba68534dd32b62ffe0525d6ecdade4b916f6132f0a3f611060", // v0.8.6
                "b58258e213ec5fb7224f5d40aea075759753b4af87676a426c31a68b48c8c7ff", // v0.8.5
                "b3c490864720563c2847a2645a691af00dbfb841047f542428647ff0f0538d5d", // v0.8.4
                "be4b417eedd091462ee792926ca04290db4010bc7e699ad2d474c7da354ca7c9", // v0.8.3
                "d7d07875c681f48627e9c68f863a9ac7b30dfcbcb874a79f0b687abc2cf80139", // v0.8.2
                "785876de0dcf29f8ff6ce23fd9190379676841958302e088db72ebaf31e1f924", // v0.8.1
                "695ba3ea227eadc38fcb3cd615b7b3b35e98fb6ebfdb695e9c25d31a526233e2", // v0.8.0
                "54a16109c2e50f5b46749e5ca9fcaf1c79d78b3819c6329b57caed9a6e977812", // v0.7.2
                "d1229103eb719fea3a941afcdbe6634503b440047c9f9ed31cc682a64d1d7a0c", // v0.7.1
                "c089502fb6e05dfe68c74b4b47cdcae459728b010ee53e31d5c5ace403dc9fa7", // v0.7.0
                "c367916596b139868f1785e358ece9cc128ee4c8b264839a4e5a58ec8e56294d", // v0.6.12
                "8cf5e71fcbc774a1c691989c5f1a8419104edf66455ff98f80b91589aac453e6", // v0.6.11
                "c4f945b2b671de52652b2e331959a6695ac3605b7664b50cffe255f03fd5e065", // v0.6.10
                "2bb24c9e0f1d4d887622b492dc018ea690df1b59858b0aeb18152cd1cb9f6938", // v0.6.9
                "d049f9da2d5599e308cb3a6432f64271c46e8acd4989556e7b9b730c55508f64", // v0.6.7
                "352483e379cdeff5d42d2cd4f95c3c41f73f451986b26ee7a65843281cf4153c", // v0.6.6
                "089c35a3775292e3d13c200c00612d9c26709e1007f78e0139dca1466b9d644e", // v0.6.2
                "a399e96790cd170c95c354f152f88e9cd1dc44b4a6becb4f5eb2b7f203d8a184", // v0.6.0
                "44c6865ac7795c6e09b65a516b0111b9fd77e72758ab25d1e1768bbb75a3a0c8", // v0.5.7
                "f4dbf3f11245632c8f56872e1f8a56185d336c17a858fe97876fb12e76bbe2e1", // v0.5.6
                "057e7c642f2da1cf5ddb84ddac8d740234d8b84ddf33dadcb2bae91c06692956", // v0.5.5
                "07ae4e499abb68fd64987a617c69aa0a007753eb9409d379229a5a871584025f", // v0.5.4
                "e05962d3fb38336f340150b285aa6c78c31fbb7c63791748934e30d9aac81a25", // v0.5.3
                "07f8e26b7068f9af0ebe0fe2fe4d4335c9f5c2719e753620655ba9a0961a6fdc", // v0.5.2
            },
            [CrispAsr.LinuxExecutable] = new[]
            {
                "40edb412c2eef0bf29632082aa5aaf6d1bf5b932afd9e6baf8b68ee513ea05cc", // v0.8.61 (current download URL)
                "2721f04fbf72ee5c65fdbaa441e6a1e826fc31a93fd3bf424e8adea80a1e9294", // v0.8.60
                "17774a3f0155d5e4c858feb40530ad3e17065607990023c5aef0b186b6e3454e", // v0.8.59
                "0f6cfebaff2a3674d81baa5d0fd925f3d97eb5ce3392efa876601b8d05087795", // v0.8.58
                "4d29d4c23777ac9de64f2e122a1b575cb0ffb9eff224029f23d7cc3cb5d05f3b", // v0.8.57
                "eb1cde8aeddc568287543d8580a6cb208a2f704d037a4b363d28f39faa2acf40", // v0.8.56
                "1c218ab76bf4687e286b2e7225eb653d7d82fc30cd46729c4ebeee8ba0a49f36", // v0.8.55
                "83dd3e3008da6493b8cbde56cfde32c6ddeb8dde52de68a3c6268b88bac396bd", // v0.8.54
                "949c869f0c0b1b733930dd46bd906528a98eb0fd9d4fd20d253a6eb34eb5b1ce", // v0.8.53
                "e9e4d09651b0923adef3903df02d01b2179c54ecd2f8a4253e8100af71970449", // v0.8.50
                "1ca6034b84fcbde5b9c4b355e8eff8ec4b270b201f5e937b5982be72dfc1695a", // v0.8.48
                "ece0a2508f42415902e347e14ebbab6201c6bfb0dc329c4a1639827432bf46f1", // v0.8.46
                "7081edc80d7948007ae4bb8fa5572c4f8ef24d347cc6620f4963c8010ffc6691", // v0.8.43
                "7fee41d3399787277ce420d61907e7bf673778394254c3cbf4bae37863ff9953", // v0.8.42
                "52d6ba9e9cb23b4f3baa6835b29910807108077455ba7ee67a93200b88b256ae", // v0.8.41
                "146ca7f8f2aeea4f135a3dc35eefcf049b90eef017efec45de409781e9e243fa", // v0.8.40
                "eb95f74bd3ee6782347f11ce29a85b36a14d98b25d600d8a58df20740e29a34f", // v0.8.39
                "ad630cdfccd8856957a7ced76667ebde220fa5c0a1d663003b93547c304176f3", // v0.8.38
                "09ef54439353de965a40704a92cea39e5cccbb22f2a58b16afce6beffad33a12", // v0.8.37
                "2fc36dabbf288920114e622b94d4747a75832b2bf9f64b9bec6a1484009afcd8", // v0.8.36
                "df7e1496c0fe28c1658be39cab805682799585ce7a711394d8dbd94fc80d766b", // v0.8.34
                "b55cbd2a8f83d28c34da6dbaf1dd88fa2bf47d321c5765e29cc7b11c308561ff", // v0.8.33
                "c9f5327753e2e8d09b74514a748defd7ac518a3032533d9478c2942334ff47ca", // v0.8.32
                "85642de467426baf01394ca0aee75c750a8ac341a3321d6d8b5bb05de8afa5b7", // v0.8.31
                "87da5064cfe790be3344372332be925997a282f6c9c0d2fc5a0b2271d5c12b88", // v0.8.30
                "e59912f57a8b4489e76ff77d2b5c14e9cd51b1616b35275c0282d98a09ab15e0", // v0.8.29
                "a72982ace1b40ed146c4726ba8eeb29c92b4eea40f546292aed86fa5dc68c778", // v0.8.28
                "52b26893cc0e0b7d1433c254a721ef8e4bd5fce9e17886df9ef1d7c17e9c9865", // v0.8.27
                "497e8d5c4a57cac2517d0c4a5b1f25004af5b2c95052a07e0cf04b4d12435d91", // v0.8.25
                "e6b57f41d02d63bbbd7f558d66c53ae8197216309c1154efddfd910927990791", // v0.8.24
                "1373b0be0e499d8cac71b20ebf4d49b544fc8e9c70fb004e020afcf89c066671", // v0.8.23
                "0d37ad0b75a878ae42b5e88c379124340ff36b08515a8ccce7d6419e24916e84", // v0.8.20
                "04153e5ba883e68ecbe7a83465ed4381d3546615b7661db96fbe987a8918f166", // v0.8.15
                "20a8445c0b6735cbe743eeff8bfa882478f28acc4354b7ade2cde9e70e194a60", // v0.8.13
                "7415b2caee1a1cdc2236703c89edae50276095e94aff77bb7beae5f4907693f3", // v0.8.12
                "4938b4a1a27b3822c118fc945fbd925337ab7cbdf2fe0d368fbbebd4f90923ad", // v0.8.11
                "3061e84fd0098bf7b4c6545513477072b2a503628ab1bb888f830bfb40754efb", // v0.8.10
                "41c5bb60873b473667a0bc1973ecc99786e6f52127c03b5a9463203f93bb73d5", // v0.8.9
                "ddb40deb86a2b55ffe5fdd79e38ce48735fc78359ff811ca9148b01eb64a587e", // v0.8.8
                "e45e4d972922e03e0488105e31fae9a54860a6187043728cd5ff6d7b23391c1e", // v0.8.6
                "68485ea4fb556d7e50cd0ea4110be9728c9c0b17e305849336bd3651df7e3da2", // v0.8.5
                "0d6e32360d86fcc0d9ecd73579c1ad9f86784938e47ee492efad783430796e7e", // v0.8.4
                "6a5f7cdc1c2af06b88c8b951f18c3e69f8cf72c5837bc3cebcd47954a1c58da1", // v0.8.3
                "7c8bc80df3e097355f883dad1abd58a6d6aa6cc98160e9399d46d9275ca59753", // v0.8.2
                "522c2bdfff221ca00cef672c3c8704890cd6d7079a1f51b6711f0215778a266d", // v0.8.1
                "fe1bdd1a8ce68e6b7cfe2805af4d431a7f7b0a8584e4ed762cadeecd6278b5cc", // v0.8.0
                "369f950fc2e2a1ea78f5d53bdd52f1f742e8bff2c1efe5d93a656ee2e772a9ea", // v0.7.2
                "310476dc9a9205d86b3d645a5a8597566e3638b4118b10ab6e6c43e58b8a5278", // v0.7.1
                "5760a7ca0cb88c41ce934986a47541178c58e1ae0a5451b283bed8ea5c33dfec", // v0.7.0
                "c266cdaaa19acae0efdd7db3c1cefec3013d3bc3d376080f2923ba28517605b2", // v0.6.12
                "1ab580b274f2614c52462d2b5883ac62be11871db9926436d9915c1adbc99ed9", // v0.6.11
                "334e25029a409a340ec0727c88328fc53ffaa45af75fc42e59a47ace75232654", // v0.6.10
                "ee374d16df3fedf900b694f28f8b9500b415798444635ea8b967796dcfc2a1ee", // v0.6.9
                "6d2ae10f068cd152f2f0d49cb4de0fca39d7085a9b71e0ef2f514ded06e47627", // v0.6.8
                "425bbf26de4e6f742cb191c08eef1676a167c11a8f46cc47942b50551f929d32", // v0.6.7
                "31e955f45739471c5d1464d8e8c484704124715e13c944c27b6d47db6857ef06", // v0.6.6
                "32f23c42260c0f315b51818c674505b4e7c619af1b17d13f07ccad9a76a4aed0", // v0.6.2
                "ddc28fde90714947947f88867f45661d1e2a4a8ef578f1c2dd0c368acc2a4a44", // v0.6.0
                "4aff54e57adb62b40f8abf508147708262087ceef15a36b2732b0670d7947326", // v0.5.7
                "743ec20ddfeb0f182d3175080202f2b06636dc8f8da6514aec94e2ccdc5b33a2", // v0.5.6
                "467a599cd152e81706bb34f945e2a68bed09ca78f28ea3a875bbdd58c44996fd", // v0.5.5
                "d33905a3afb3372e0f8173eba8c65469db6dfafaa4786034a88fd7da2bbb2931", // v0.5.4
                "2733a81f64c742981bc0a7cf3dff51dc16fbaf028b10f481fb908178b49ba627", // v0.5.3
                "a6ef3181657f417d9fadbfae343110b42ae788d053de5e3f48407cae8da8f9d2", // v0.5.2
            },
            [CrispAsr.MacOsX64Executable] = new[]
            {
                "f434323e69f7054afd9e07191c96619f307664d7e9b4e95e275b27589c7e2716", // v0.8.61 (current download URL)
                "7fa2ee3230388f4106d2ed26d37534cfee25ce4e10fe0d2f4f3a8a66ae0e765c", // v0.8.60
                "11f8303be9634b3361b3f2f9ee05deabe388827ee3714c85bdb577ca09417ecf", // v0.8.59
                "b3d68a160e87d6f64e750b2181eccba2c9c2f4062789625e0c6840c69a33fa3d", // v0.8.58
                "83b553f4cf21e6b23dfe43bb39d824fdd358b285555dc5a4e48fd44bfe6ab75a", // v0.8.57
                "2d78ef4ad630084f46efe695a5d3f8497e5cd2e4be1e986e2f92065c7b671180", // v0.8.56
                "295eaf0ddc4895fc3bbce7002d52057db49b735e17e270b465504eae8ede57ac", // v0.8.55
                "d26828428c51e7a1ce58e42b3469518ac7ca96cd895453b986a99fe50b677887", // v0.8.54
                "98f3eba389b88c9eeac41ddb4d9af2181e4ee9e85a2447e265866c29f073e426", // v0.8.53
                "0b7f5792814cca501e205c0225728083fe9d6001918abfb266ae38014dba2b8e", // v0.8.50
                "8d20161dab766cbf8f82dda1405c4c10790f02633c5091860e47682b56b0d357", // v0.8.48
                "5f99af7c1ad05379cdc6278c5fffa82833ccf818c0f73fe79f70f04f636efeec", // v0.8.46
                "499bd7ff0b06db88e55c3626b4ed9e7167f12d403910a0a145a85c9a660f63e0", // v0.8.43
                "9bb13b784a14d4dfd6e154e945d6040a1b75b5bb127d58436c30d3f10109c282", // v0.8.42
                "8cc5c25827a7a07b969ea45035bc22674547789d59c09f9c8ffaded8637aa898", // v0.8.41
                "6381c15e83e0679e531ecc4e76a7a764ef960d526879231f98bbfe9380f072ab", // v0.8.40
                "8135cbe3f294c3a44d74deecec887742a80baaa63cd732b69c5cf0030f7f7686", // v0.8.39
                "52793aab9c7e4fbc003ad3bb637fbda448de6d59ec74150a1f8b64361562bca9", // v0.8.38
                "97a4ee2443fc1ccf1d1ecc15ab0ac792fa5a68d9399c7d3d902c8094f4b5de9c", // v0.8.37
                "35292c65f86f2b8a1bd86aa71b9a3d3bf98a6fce605e6813d169c52ff93691d8", // v0.8.36
                "52c09aa17360b1ffdc16f0725f291a818758603c99532a13765268c9548fce4c", // v0.8.34
                "13d6371dd37b05ff154c89fcfea42c65c5fcc37e5a8898efbc5d4206b066f7e5", // v0.8.33
                "d3bd5416e5c59b410f1671b1efe19d74894c9a6a668c3738f9d732621cd9f6db", // v0.8.32
                "3f09562abe72bfb7b0bc697a046171fd058754868db81896da4b632aa7be3acb", // v0.8.31
                "4dc7534c7a8196f5894c5ab685e1f407ae479ed5538340d457d1e668a3fdf580", // v0.8.30
                "64d488a7b304d14e03ba353a3763b281fa2b55e067182f90ae5ba626ebaf3250", // v0.8.29
            },
            // Older rows are the MacOsX64 executables, so an install without a sidecar on a machine that now
            // resolves to the legacy key still reads as "update available" rather than unknown.
            [CrispAsr.MacOsX64LegacyExecutable] = new[]
            {
                "e607e0d124d2a41a4ff582fca84cb5e8689f1028e1cdc8512924107e3c646350", // v0.8.61 (current download URL)
                "481962df7a196bd2d2a0c9331dbdb8f527bcd2d80c9c4d754633211df3050121", // v0.8.60
                "f14ccd9af00ec262569ffa09070fda2742e3944e9e87ea939eff2800a9d71d24", // v0.8.59
                "a6e8a6f9163fdeab4eb3b791655f8409439b2fe1e22785e2b5da0c482da79a78", // v0.8.58
                "9bddb89bcead8701597f8356ac47f69273da3c937f73ed7f641551a43cec749b", // v0.8.57
                "ec63a044c878d46f425983b8d7af4f425314e3c6163bfb7ea0b5c7f74706e9f9", // v0.8.56
                "c658533c18267c310b8a4063b9a835f592e95c6811601defcbaebd718d5063c1", // v0.8.55
                "9dacfa843bcdd39ecd31b9f639f85db4a9bd100631ea506b567d087d61268d46", // v0.8.54
                "26e81fe9c19e6a666cceb0059c17a06cbdfe04d5ed2471ee1ddf365a4aed0411", // v0.8.53
                "e8a5f8f55496215787af3ccd6621f7fa4948696bdac0892911d37bd48867e6cd", // v0.8.50
                "b96f4b0394d57cbcb8aac8d4824086edaf9234d87e414fdbd8d1d85a9ec3e380", // v0.8.48
                "2296b1ae90bd946088f7f52fc03cc48089489fc5760ac1479072afa71f4ec1f2", // v0.8.46
                "862b3b059a8c77a278362354748a43dc6779255cf17197bf036cf8a3e6670b56", // v0.8.43
                "2c6251ec39e0d6eba1f786effe9d66a3c59a9a4a5e848f3a53ae7bb35ea62dc2", // v0.8.42
                "484011c22bdfa8494cd6e075210aad495cf20acb8d6e52dd58ad4849cd86b917", // v0.8.41
                "40a314e7e29c4cde69f91abe5b871f68fcf56590fb375d562fc70692999f8281", // v0.8.40
                "8135cbe3f294c3a44d74deecec887742a80baaa63cd732b69c5cf0030f7f7686", // v0.8.39
                "52793aab9c7e4fbc003ad3bb637fbda448de6d59ec74150a1f8b64361562bca9", // v0.8.38
                "97a4ee2443fc1ccf1d1ecc15ab0ac792fa5a68d9399c7d3d902c8094f4b5de9c", // v0.8.37
                "35292c65f86f2b8a1bd86aa71b9a3d3bf98a6fce605e6813d169c52ff93691d8", // v0.8.36
                "52c09aa17360b1ffdc16f0725f291a818758603c99532a13765268c9548fce4c", // v0.8.34
                "13d6371dd37b05ff154c89fcfea42c65c5fcc37e5a8898efbc5d4206b066f7e5", // v0.8.33
                "d3bd5416e5c59b410f1671b1efe19d74894c9a6a668c3738f9d732621cd9f6db", // v0.8.32
                "3f09562abe72bfb7b0bc697a046171fd058754868db81896da4b632aa7be3acb", // v0.8.31
                "4dc7534c7a8196f5894c5ab685e1f407ae479ed5538340d457d1e668a3fdf580", // v0.8.30
                "64d488a7b304d14e03ba353a3763b281fa2b55e067182f90ae5ba626ebaf3250", // v0.8.29
            },
            [CrispAsr.MacOsExecutable] = new[]
            {
                "e85ed13df956efbcd1bc748be41073d5700823eb5c4a680e46168e6dba28865d", // v0.8.61 (current download URL)
                "bb1369150d67ebe40566809551f58bb88d864a0c0004605e412e2da1e1bc295b", // v0.8.60
                "82783b626ff07907a2c9c5fe23a422d35e6eb40588402da411619426716d2b86", // v0.8.59
                "5224c67bd7a2e920f13e266dca38d6309e13aeaf6218f77eef37197d719c2802", // v0.8.58
                "7f03e1563e685012d80a0078a46badfb507589d96f0bad266d1de26293e68f74", // v0.8.57
                "91b00d4cc0e14087b6295679adee78181563927a6e89cf6368a332a821619e23", // v0.8.56
                "3994f8e6e31991b13845b43596bb6f0783e92a9ed4a893ec146da6d74d5af6fd", // v0.8.55
                "89cdb449b94e062065b842a2bfad65c3598665f627d99b2feeebee31e0564007", // v0.8.54
                "446eee4fd94ac36ec794061c4c4d15ceccc2ab00cbcfef9094404f376e498933", // v0.8.53
                "f8eeb61cc0728c7fbcf18de41fa905ff821a5a0279dbee0ab30154db1c0307ba", // v0.8.50
                "3a058a333ba24636f3dfe01c4a38bacdf3d4719cff805b90256fc0f52bda5361", // v0.8.48
                "eea2bf1f71fade7b8ae425e35df28b025b0dc80da55674271d469da53928cdb1", // v0.8.46
                "3e3babb8b1b88602713a2574156b66339d6b0a1988aff164e830d5edadb9d4bd", // v0.8.43
                "cadf8b5603128651d5828ab86206390377c4b703b6a26d35b6af97c5942c62ec", // v0.8.42
                "be4b837c3534eae81e84482666045b3d7778689ae86da3fc7df5f20d9ed79cbc", // v0.8.41
                "d6c42473a61daab13f61f0d8b5912e1728e9b36d55d966367cb5581a7451a94c", // v0.8.40
                "3df6bf45ccb38fa58eb1dee607a6dc2e5141c6de03122c8e6c869dcca8bd7eeb", // v0.8.39
                "2e3420f5bfb28c28661a9d41ef1630ffbbdb9747615c29a8fc4832a0dc69cbfe", // v0.8.38
                "037b124b2522752bc92f4c4110a06fea90f1d6b9a1acf8d4b64b91ca5711d182", // v0.8.37
                "7d26cb3f09a31994f44cd0f5fe175ac8b6e44b27df38f8979f6f34aa1fca61fb", // v0.8.36
                "695bde5b54da155eef836fc2e5a89b5b2f291ef73c211e2ff898f602ef3f721b", // v0.8.34
                "657a16c30630b5b29c91de09f5a15d60ea8cc944afe85978a1c517551b4d7e16", // v0.8.33
                "15ddd89139389f0ffc3cf90ec259173ef308ff1563b678a4dee0a998e33a40ad", // v0.8.32
                "00e2f8456143989f6477432f1f488b27376689bcbe13b7fa04e46c4e77c2f5a9", // v0.8.31
                "f0c6d2ff575295bdfb74814908f8b2bfc1ed0e38f25a3984269dc7f24d47ca0b", // v0.8.30
                "8f01526037dac3696caaec59735d9d1a39fceb4b60dfeca8a405e6633f402980", // v0.8.29
                "d4e404c21b1a3acd32350d620bab9f000547a69eeffe37debe846b91c4d96d2d", // v0.8.28
                "02aa64ca43c0ebf094a2cda841eebfbe02bc5a0a1e50967b994e908a625c3b1d", // v0.8.27
                "bcac974bd9a7dfddc4f4194d86dc1b6d42dc622ca161855fe5a498fd73a31701", // v0.8.25
                "4adb49598710f728220501b60b278187d174f51784e7ac553b2879ea41729a26", // v0.8.24
                "4b896543778678ed2f3997b2c0276b0f1cad182dd9de5b4a7e619beca35fc8a6", // v0.8.23
                "26cf44c6293a5d0281bc6a918b1e087b4021e7f4afd2890c4f67eee8ac329a0f", // v0.8.20
                "10ff8bc07c6c9f2151278f093350d3bab4b9659440c968024ec1588c90da9bec", // v0.8.15
                "11fb0c4c2d6c9d6abb20a09c2517c6599516387e2b3344dcb99c1bd5f49663d6", // v0.8.13
                "e6e9cb008e9f2cd73747c88c27f3da3628cd5cd214d885f01a7a682d26b3b821", // v0.8.12
                "7adc14432cf93c5c8d9a798527f3b3c12134b2129f8df3a72ffaacae6288edb3", // v0.8.11
                "fb0990c85de0a4e1993303842d7ac09fcc08bf26bdb032ba427477d6c4fdf091", // v0.8.10
                "1d3d045d6e25efc3ea78d17f15871df23a11d5aaa08c1ccbce59fae5f737ba43", // v0.8.9
                "92e14c503952fc558ab7ab670367208313ba1229cd4df79a6545cc2a4846bdd9", // v0.8.8
                "7c39668d20f35b156063e721dfda37a73e2388a1cb4e696bb75ec419411b8643", // v0.8.6
                "ed1b023fbd3613e55da05128d37a9d4422a44f2dab7497a9f8d8d4575a6e0749", // v0.8.5
                "e9367e03ad11a7799f1927e6a03758a5da73d3a00e38944c3250c5de4bb4038a", // v0.8.4
                "2aa0c14a7137510ee1e99b8c38c7fe6a1ba76b01358b397c1894bf4f55f138df", // v0.8.3
                "92627b20bce787969332d394f9685a5b91cdd8ea6ded86fbff393793cb7884ec", // v0.8.2
                "a84c8bf5eb4f070cbd78b0b7e8b242347fd8a81b0de3b19804f970b8a86403ba", // v0.8.1
                "60d4f5dc66455ef03d9fe219ab77303d523445c916f64ce8b2cc2c1f0ea4d5ce", // v0.8.0
                "fbda96914c712a96799b5fcc451faaed3837f1ab6765e023bc74b8ddd9945762", // v0.7.2
                "d73a7550a2df0ce246bc4422d0d86db53dc3acd690f06f6d20eac4435a707897", // v0.7.1
                "d33b29909b2401c7b55856b64afdab4eca71f98a4dd73cd3198f6d0b4acdc35a", // v0.7.0
                "ebed4020d36539d78cc609bf414601e31cc9669a3fc00d509f597d0d4d1175e7", // v0.6.12
                "16b5bea6f9a012dfb67d39009972c25ba5c408414feae4cf8a20b1018f52df67", // v0.6.11
                "08a3f25d2ee29be87f9f6c1ed60fe48d21033dda71183088d7c4442fce8b04b0", // v0.6.10
                "3e0d5398091bb7af2d492bf0fdb34ea4664e1b781183c5a0f1ae0c9d7989fb9f", // v0.6.9
                "552421500735de8ccf15565e8e2bf5556c5ceb7b2f6c41609e3f91ce1f138a03", // v0.6.8
                "7d2edd77f31882885a41956fb7c5d8e8345c5532361c98180af26cea1a2ae1b6", // v0.6.7
                "abfb92985fed2b69e25473b7dd6a39b637f7e3025d7b379077a762d7cf8df8de", // v0.6.6
                "fc60809052f50622663ae4912088f9f547023e4b6d528e902aa0e1a6619fe387", // v0.6.2
                "63b6a4197e74f5ddbd873f7db1e9e962fddd4a35b0fbc42eb7c898b5c9c1d964", // v0.6.0
                "96e3db2930ab3b46687711ee3744499c186d5e9eff1858e10137fbdf3b4a3614", // v0.5.7
                "34c9d121d96113015b2e2ba75faf268afa123d9bc847f32e819e3bc987beec47", // v0.5.6
                "380239b91448bcc2ce95ebb2179f3b8f5c4168d2f30f1a2c43e5f4d81d2bc79d", // v0.5.5
                "7ea6e45b16f396c5cfee8447b0245e872399e504b6dc3d8bb81c3a3c262acbb5", // v0.5.4
                "a92723269e7e16b93184aadadef3868396e75994665066b817218a0d208c1d2e", // v0.5.3
                "b99c7d6f51652f7bcddfb6b5bd73f11c541f9947256f040758a20bd1c7ad6591", // v0.5.2
            },
            [CrispAsr.LinuxCudaExecutable] = new[]
            {
                "786c71c84095e21f4f6f64d616c6a9904f57367150fda4f672a3a64905a5f8f9", // v0.8.61 (current download URL)
                "4f402a908771e092938c47c3c698a44ab058c48fc694a4fbca12c502be29d5a6", // v0.8.60
                "b71cdaff23a79f0d39eae8ed7ad34ceb9b1c2140104e72e2a8f691326733356c", // v0.8.59
                "d4c5ea0c304b849a69e32e2db9c3aee6186c34c871dbc9b87241edcfc713d383", // v0.8.58
                "9a7db4ff46c8827db49f677d589c18d2c89962628f0fe213cfa3b0d33cd51718", // v0.8.57
                "12de52b3671b9cdd5e51f399cfd18b9f1c3a5309322609de80cb95e8993ad5bc", // v0.8.56
                "44510761289c7ce26d970b2860764acc437a631926384e03107e1810e65ff18c", // v0.8.55
                "5cf7e8a7a2511ec2781fb8ace8d82b7fda9b4fd090ec9b8b6477b130e39398a0", // v0.8.54
                "4bc158f58ec9b24f9256463d7d4f4c7bc2419d0bbe9fb39737cfb301d919c656", // v0.8.53
                "8cbbd12454825f7519fedf7c5e3d36a214b63af5a1ff5b74893c4811b062ef7a", // v0.8.50
                "d629f1c5875a5b7a30e637ddb37f718907b5c40d22452e471587add0751aa957", // v0.8.48
                "9a29536b3ce4de412950c245f4faaedeb2277e9a7ddf6c5d0df3f3222ea7d035", // v0.8.46
                "b543ccb012bfbd2689d1cc253dccc0d971109e79c75c2520f867652c41d9761b", // v0.8.43
                "30418d8d6388a8d10acc83c67becdabb54ed18db4315746ecdbf19a0edf2d2a9", // v0.8.42
                "5701c0722d6e82de68fbeece519f40567b8c09fc058f85a0752f584d79a0bbf2", // v0.8.41
                "f186b5215ebb958d3b408fbee52e83a9f2f8f639e4986ea8dccb4459b169e8a2", // v0.8.40
                "5f2c5ad1ee5a657b4d66904b42f78b8fde72dc362d35023718fe6d1a79de4e54", // v0.8.39
                "88c153139130b854ac4b7944170345df06024ff5ddf82297f16610425537a46a", // v0.8.38
                "5f3d8953c72ed2e6267eaaa42d5d5d8d48187d7722f5b95f55a32333b6034a00", // v0.8.37
                "ef9bd0954eed914549dbc9826cbb317479b0af1341ecc60fb11a577ad3212bb2", // v0.8.36
                "01e373c187c98af74582a252eeb5df850dbd9511e8d7b3092003e0dd55510cdd", // v0.8.34
                "851eb6fc2e05b7557d2f2cca60cfeacf2a36e137e7b5d0482c9445460f2de908", // v0.8.32
                "c70bdf375493d9ac9ba9972720f26f0d5a2fb2aecac3c809164d259a64da3719", // v0.8.31
                "5ebddf4ab2ba282427fb66f3e3a636514ec02e93da698e61b06e5e38cca4b9d2", // v0.8.30
                "0b369ba41bbfc00eec48020b45185cb97a5a27946b157870afc01987feac53eb", // v0.8.29
                "c2413af7d5e70a166b74fe96f5afb6d7463f1414a5ac2dea7cd982da9f83f827", // v0.8.28
                "271c213589b739a45743b6ae12075a4e30c97f1fe49929dfdff4b0a2fad5e124", // v0.8.27
                "403804c5d2a438d43f2da984a8f351eb36600aa164214b4737691e0ea5950b4b", // v0.8.25
                "4438849bdf545df69ac272a73bdef19d11f04f4ca02b9350e49fe3d39dfcf8b6", // v0.8.24
                "a06560cea1fd11cac3e8253d2288c11908984be01641309a4e51ade6cee8978f", // v0.8.23
                "5ab1ad8a37fca03d963c3fc1f3b6b7ace541c078df3e3f371a46737ebdfc6b45", // v0.8.20
                "f526b0c2cdd7bfc8205f658aee976ced1a2afe70a4a31aa25b1ef6cb48175496", // v0.8.15
                "7e1370bc422be5b087022ac59913ee4b74a1058cea20685c3c1ad2142a324efa", // v0.8.13
                "ac9015b0c1608869416b3a14d0bf263a862b8d1b7cf2a599dcb5ccd3d7d82f29", // v0.8.12
                "fec843fc44c9d1f575e096e0b3e790d7ead12a3b36ee4cd327d9714e6d7d9372", // v0.8.11
                "90cc2bcb31668de0f7c0d348f28d6ba94f440b562f9b7b604e85ebf2554c17cb", // v0.8.10
                "abcc4706407df51f8d10cf81ad8bfddeebd8a9b9a8ff6f8682de467c686ab23e", // v0.8.9
                "228a82d47c37bb21e95997af6f5453b8d0df4032e3718f79da9657bbe30ea076", // v0.8.8
                "7bfd14a80207a1e2735f03b974fad603978e914fc643cbe2f8bd6d5ca9de795a", // v0.8.6
                "79c4939e6a3a848a8b674ac171363c3b10ff0e25a9eadc93b29caf42fe5defbf", // v0.8.5
                "6f8cca2f07b56831f5a20afa414564bc8908a7f6cc9bf4ccbd72b1066351cbe0", // v0.8.4
                "9f8ff377b8f28649773f9aa25a8b55cb054bdd55ac02b9455c467f8982f01da7", // v0.8.3
                "111eae8a0fdec57aed0dd7f3a359e2b18e55d17bed458394acd84fa5618a7e62", // v0.8.2
                "9f174ec93decc1852130b7950c773af9e11b1ef629f2a030b6ddf34df8eb315b", // v0.8.1
                "cfc2646db15b031c1ea103709470e222e634b087d6c46e5b67bf035b80b70642", // v0.8.0
                "384546277f648d93bbc4d6c6af63416e6959944a067eed4d9c03e1ff02581a92", // v0.7.2
                "a58bb06cce6c20749c24fa32327a57a5966db6eb54711e2ba9b837a414ca489e", // v0.7.1
                "9356a878cfb263084c46edfbd75837683a871177db87f44f5370eceac08db1b5", // v0.7.0
                "59c3b50ae6ae5fa6f2cac4f7c7581c464a716d877a76f413cb913205e02ef74f", // v0.6.12
                "f5e36703104feead8bc51953c29dae372e27848e135fff5d973c8c456a8cd31b", // v0.6.11
                "308c45c232f9d6e7f96840f43ceb786c5ff159b7e9de22af4485444d54a65e4a", // v0.6.10
                "6ae31308ff2856a42bc13de16470e95c5cc03a26ee117e3386005364ee384c75", // v0.6.9
                "363864a0f41e7f61a930c8f070e1b1357dc9b86063f747b719651890b446d0a7", // v0.6.8
                "6af1d3dace190fd7047ce90634764c80bf2fb6d64094e2a5821afe8e0c74bb65", // v0.6.7 (first SE-tracked Linux CUDA build)
            },
            [CrispAsr.LinuxCuda13Executable] = new[]
            {
                "614f195e912413d5342b5490296ea954ddf853145e13de7df8fb12ca645ebc76", // v0.8.61 (current download URL)
                "a8170982276ab363feb900232e03c60becf1b5fdc83f7850a7381f31d9de7274", // v0.8.60
                "84a4248abbc11c3c247719388f0cdea0072794835e1973a483aa3228306ab4ce", // v0.8.59
                "54f9bd27fe6d1d64cd4fd4ab44eee312546f4c3d100bed19952bc247a46eb7ce", // v0.8.58
                "d8e117d5ee90a7f545c8cb244fe2369eeb53c7e77a51a96edc2a65193770905c", // v0.8.57
                "3e2f022e5b9ed57c8bd0417fa34c22bfeb62b6f305ec25e46d190f3b9ddc5da5", // v0.8.56
                "f52f7f439d750afe9323a3887f75b32da9b4e83f2b1ee0c9ca7ae44742c17440", // v0.8.55
                "2c8913d2a75ef017e0576c43d34a4978aa50d51851134a7baee37970d7c85a78", // v0.8.54
                "d1364c4f6c88af24c33551fa3e6a913b38f645a82b48c92c675224cbc6828a5c", // v0.8.53
                "2e56ae223ede48498da6d1718ad5d694793d9a4d3ee26e190fce61361a8eecf9", // v0.8.50
                "3f4fb44a0292f036ec8eb2ed04905b377f93f62185841924e142b5e849a2d7d9", // v0.8.48
                "019a9e075e221472c53b56bce2f14dd3ad3f29708517bceed35c8a3623a263b4", // v0.8.46
                "df6d8fcaba0871b9d3dca1d650a4011d21efd2e4ba5012ac26b78fc61f61a813", // v0.8.43
                "5cb8ea4ef6a2b2c5c306118e222dffafce4358ca682374ae7fe79b80d0c2db4b", // v0.8.42
                "c7ce5998d96948be463a5b9cef74a273ca21af6c02078530f1a7d5204133a954", // v0.8.41
                "bae51531c305a999db4cbefb27380a6c3137133e53aa99fd26afc6d80d8ba568", // v0.8.40
                "2b59d5c8305b240f16ff5b24568d1953b57bac6b12909974042a66fc77a63e74", // v0.8.39
                "a0663d16205a5b242747b66cd95f7737314b196078774b71f98d57cb7f1d65aa", // v0.8.38
                "c04cf4e1992e597ddbbd6f3a5476aa0a7c4146160a05de331b6da5b43a3031e2", // v0.8.37
                "49ff121fd97b767c2d57bdc3577f4a054287c8cd10f7c31b42819395118efadb", // v0.8.36
                "46007395cf527501bc53d2d8e0304fea7e8c8c4acb678bd1697795b0e800366a", // v0.8.34
                "140101e745015b0323e04dbdbbc62765e80a28575e936821021e4c4db723424d", // v0.8.32
                "75e382247ca984583d2229332c2799294e88d853783191cec9b9df8343543205", // v0.8.31
                "b282745f56f8d3a039c23bd4077a8c2766aa5896a10847f2d3beae84d3ab7b22", // v0.8.30
                "61fb50caad1352fe254d8a4290d6c3fa8f82c56da689abc5ceffe438448708c2", // v0.8.29
                "f6263c9ce4de91af07cc92fbdb858f594539181555b750a5f5007c4ad3aac0d5", // v0.8.28
                "562edbada8ac18413c6e0e503181180269bb8de74a4d2e04e624da478564fe18", // v0.8.27
                "a1ece1aeb9896c5550a45f4af7c9502c0a76b78a0de9ff00078b5730a28ec7c5", // v0.8.25
                "5c6707ac3e8e1b565bf3fb7df50e72add250a0b8f41bfe9b439de7da1d1ef03d", // v0.8.24
                "06276e933645e3504ed3c522231993c658cbee60a2624ca762c339cc5e70a948", // v0.8.23
                "d82fd05883f37fbf75878c14629b8d3d388f1586d64b52cbe2eeda3472f736c3", // v0.8.20 (first SE-tracked build)
            },
            [CrispAsr.LinuxVulkanExecutable] = new[]
            {
                "144a58d9f9293420c4c1117f55bec02de0439c676f80f9b673151c50a82c8046", // v0.8.61 (current download URL)
                "5110f1430f065c906f8107c9170db0db42263284233a4249225dc708635397ee", // v0.8.60
                "594a15d2851df249ad313b671582158a50d2c9c49850a0a86418abff07595b12", // v0.8.59
                "0b48b4c53a9726bce067465579f851d455f5b7e8dfe64ce484f9587f8827a147", // v0.8.58
                "5c9ccc5196550de05ba005b2d87367b56a0c47c26849c54d473de972d34a4544", // v0.8.57
                "35a75d1b8fb4031291b5e96228cfa9cacb30b7e6ab533154c633bbf37f8691c7", // v0.8.56
                "881e78b6eb5408c5d5f69e77bc14bd3d8a1042efe1b45c658a8d2a1d547bfb6d", // v0.8.55
                "7b48cf7bd298a0f38f130ab88e4942101b562f471236382864967755a11175de", // v0.8.54
                "3adb019477ca5e6737f125bcaf45579039eb1cccc8b25ef2dde16bb236f36019", // v0.8.53
                "c88a773bb45047036ea38c2d7c3018aa31eb204b1e4700000e38313695e2a4eb", // v0.8.50
                "1801e8dd2e253a19c41ba9b25e464498b9fc97b5e4de46c52a3e0c2fed5ee79b", // v0.8.48
                "9204933c2f25b55b1d8fb68458a59dc15bd1699a555294b7d9d08d05e24033b3", // v0.8.46
                "00d9393f999f83b500e5f6e9d35b33e8e54326ee2420a179c8a29c8ce52851d3", // v0.8.43
                "c3072ac68c64ba1eacb36f922b272cd5254af036fb2b605c0b4bf370d46e02b1", // v0.8.42
                "83557a13547933a67d96b6b3b137d6d391b6d85924384647e77eed28a3c58ca6", // v0.8.41
                "2cb84ade75b43876955bda113b574bd1bf14f73483f11efed36f821e289b90e9", // v0.8.40
                "41f310bced1222ed35e752373ef11b6866fc3b8cc7bcb80d7c645f00267d1c6e", // v0.8.39
                "e310264d5d7f34d2d263358a21087eac36f92d93ea83e77b87582a42f4484477", // v0.8.38
                "7f026b791b6e332730aeae0fabce983a46388ac35e6721a31125be22de316097", // v0.8.37
                "03d2593755efa51b2c4e3b1fab2cd6e3b0234777c4ef4d30cbe9636de8844949", // v0.8.36
                "0dda4990bb0a5b845ed8cd18566a25f52ad93a0071a78d16f174e3775377c7da", // v0.8.34
                "92d72e8d03b2cb6a499dc8cc9855ccdc251ad83aaf45f7f13344c9a8af5f2064", // v0.8.33
                "a0e76d94f7da34b0e86fe484ecf886639f6d139603d9f714a49b056e61edcd48", // v0.8.32
                "67a820daef26d1ac65d502c34fa57e597bb416c3010062d5aef6799f501f3276", // v0.8.31
                "f1ef9466c43adda45fae229cf801de3178b8cb45ee3b0f4fdbc169c4fdc37f17", // v0.8.30
                "9d7b6e840ba9330efe15c04bee9575fcb0bf21a75ef13b9f3ea9c4ec8fe34e36", // v0.8.29
                "e25960acb27f307adeaec80555391307a9d42c8698af1ac3f44658f0efb7c510", // v0.8.28
                "79365abfbfb6f87380220f496415e3b7fa247ef5cc7fd9da013d208a088ce62c", // v0.8.27
                "204b9becbb783ca70f64d72652911ed360369a6201b3e16982a5535391c9f372", // v0.8.25
                "16a11dff29deb05974bfd4a5ba8ec304163b577eb8ec941e9e599e78f034f695", // v0.8.24
                "bda8c75712f57f4020e5d3db348d9f114042f77d75ecab3a34b503f699ff34b6", // v0.8.23
                "ac97955896cb5bdad91a109e771cc7dee351b4d8aea57eedfed76896836fc914", // v0.8.20 (first SE-tracked build)
            },
            [CrispAsr.LinuxHipExecutable] = new[]
            {
                "6d6e15a444554834ae505905d64ff8a4f70eab045018d23ba7f5b8c622c25815", // v0.8.61 (current download URL)
                "0e2a84b092b0c1ec1c914f409902191e9e017fa163afe48bb0e553ee0c531cc0", // v0.8.60
                "ede74a4cd9f213cc310d9fdb38eeee13e0fe1753d572b11279cd1cd8bcfddedb", // v0.8.59
                "5a07b66d7442e5e95075d947e28f7f04ad67bbf454335e402fe365299186352a", // v0.8.58
                "9ef609eca779b01707a6539d0ed7de2e2a50368e29829153c0be4b93ef7311cc", // v0.8.57
                "1fedf79d8a529246f4603ba3f6e3b74c2ba519224284487717f450b9ee59c915", // v0.8.56
                "30aec153d417fb9f478c01404f5c5262566519bcf40ab82b3b0b456ab59c667a", // v0.8.55
                "07776c55857d9712dae8268499c1154be74658b9b1afc5321ac62b0f5a014fa9", // v0.8.54
                "a085355bdd763aebf0e2a5d8b7aeef294632223d679ebd5ed3e972fd901afa60", // v0.8.53
                "d0278531e438c9ed3bc98aa8a3a038dce7167a43a6ff0d4521c2a39a9e16d187", // v0.8.50
                "8d0d195c557ef06084b416f49f1bc629c4803b922ead5132442fa554d820dfa2", // v0.8.48
                "35d0131e053c1126df589a8d2fab3660a9e0bc36df7dc01c4548754155d08aa5", // v0.8.46
                "1d46b7b631e52a6acf13efc3a6b8d7d9daed8ea05302984713c97ee353080f0d", // v0.8.43
                "b30e13cf7202b1ba5c11d49d72ccd5c0b2a7c73c8887fdfaa91e5017bb5dc46a", // v0.8.42
                "f03b0fc63758076f3db377846026c79a68aba965d2fbab1306e88d2524df3015", // v0.8.41
                "6ac6f669ba782328ca7f0683eb65967557ab8885632d6329979e536421cd0e71", // v0.8.40
                "5927b18920b614fc6daa86bb14c3ce1784ec9073e9720b0167f8d381c435dade", // v0.8.39
                "5eea1ee429dd52ffa6bbf1ddd7472799a24b35985690cdc48f2566ce515d94fb", // v0.8.38
                "093029fff9001d2322fd6951f26e8f059505e8cc49de9d74abbb689f32f74954", // v0.8.37
                "28e104c2e0a3b3ade4851accd8e5e28277f0b754688e7476edd6a96696219831", // v0.8.36
                "079e4319ebd2f5f7ce9c34817a70f963194098772e1231f04807cab1cbfb7c82", // v0.8.34
                "ade383cf239be48e29c2bf51c281ff95e5a3f6f08932314029c8b9897ae18f44", // v0.8.33
                "d207790c0cefeb9cad89d833a593b9f3239a7ab94c7d8c2a27791b2761f7f1f5", // v0.8.32
                "7f7421f1efe6e45cc3efa3d1579ce5b16d6a14ec7cef3decc66d6e810269ce68", // v0.8.31
                "3d22ba76b6e994aae253a4439a1aefe24830f11e453914e8e7bb7abb34258d91", // v0.8.30
                "608f3face2afb02817ac1b0e6a647d89a74cee0104a3e1d5417fcd6658a8dd08", // v0.8.29
                "0c6fd42a98cb900e42816502ce20943a1516d0d3a896786391ba17989ecedd59", // v0.8.28
                "2a5504fb5ed295a6ca9689b5f8657af0346425ffa1263f137659dfba24082b9a", // v0.8.25
                "d4ceff3e5096fa566f4fff21a664969efd484ccc0463df3789536dc91dc82d77", // v0.8.24
                "d976c5705241ede03b1d1b9e20d4a79caa669cc51eeda1061472a6eed5c0df08", // v0.8.23
                "7075f1581bdf1542ba25b9fa9119a1ebe58fda8f5423aeb68344c6b587ac9101", // v0.8.20 (first SE-tracked build)
            },
            [CrispAsr.LinuxArmExecutable] = new[]
            {
                "d5a621e379d1310f075027ba5cf186712e83cc798260803fd669ffeb7a54298d", // v0.8.61 (current download URL)
                "be3eeac1a2c0952a20b783eb3fe05977998f68dbf11eefd0fd2f8ff43b9a3b91", // v0.8.60
                "d675f08bc76e763d64fe877fc31f181b180c03346ad92422ce9fb7a69ea2559e", // v0.8.59
                "2ce92833400a3af64bf4a5a06bb8bde6aa572af5ad720dc4191c3feb65f0c3f3", // v0.8.58
                "e52d0f6665c4b78b7d3fa7b8cab5f7e569fa9b21242398bdb1b3c80eb9d02c64", // v0.8.57
                "7e61122712caf8d01dc2b018251f47ca6b9ff6862e88f45553c7e539f6313473", // v0.8.56
                "7e9865843dd3df359d61af4a12a2ef56a16bd4b40de520a066648decd115335f", // v0.8.55
                "fc5949155592a0a72b767a9a154fb5e64d5f196f818d729b88bb0ca059faf78a", // v0.8.54
                "19271f2f21edbbf65f2af94d9e712bee4316e65c478fede133702d2f5af48daf", // v0.8.53
                "41e1e91b5890cd3e863354481b4c98300b363defb94a987a9533adfd6e8de577", // v0.8.50
                "9fdd852e1d346709dfdb36941f58c5e99a67cea4c427890bda936a6984e0088b", // v0.8.48
                "1b92507e69d265672c99206bce15dd3a3243d4ae1c11a7b6a8f04ed0dfde993e", // v0.8.46
                "ea0297684bb5a8a5bdf4f57520654015d5fc828b27547dd761388dd2997aeca4", // v0.8.43
                "d93d17a2a92e7f3079ea32570e752905dc967f4ea0a56b58e2abc7756961a3cc", // v0.8.42
                "2e70e488f8f1ba06fffb28d622bafa70971171d72f31e5e1f49e0c101259b9ad", // v0.8.41
                "c3bb8b3dec08b636a3aa63b38b9acd285f25d344a925f76f5e16d8921ba46b13", // v0.8.40
                "99849607a624b0d66a6abef7efed91498afc17a1d40cfc3384357f114fc84de8", // v0.8.39
                "8c5268160217c984ef29daa8112a56d224ebc603cae601ea259954be2436238a", // v0.8.38
                "93b2fc41994754afad6d8f021454d76edfca3ed447f27fc9d5071c61a03c26dd", // v0.8.37
                "d2c3557fa634b628b5bb9418cb980553b186952ae80527436108fe15b8ba8e6b", // v0.8.36
                "e4f49bd710a42c027bc3d7de674623779440d5edcd9d4f07231d9078b7e99de6", // v0.8.34
                "d54035b580972fc4ed76bbeef00d9255edca850baf187e373d030baee3a9ba54", // v0.8.33
                "36488fdebaf9b7dbc2eb8752196acad33da0b09c1bc39d80bd51b4f66bd13547", // v0.8.32
                "c2c95d76cb57884702a2fa29e2ea0e1879e29320f94d71fab965e71c9978b5eb", // v0.8.31
                "0fcf64241d3fc7a0a6c18eccaa706a03f67f09ba1c79f209a8160ce2f1cd1305", // v0.8.30
                "cbbd59c8822d261ff45cede17cb4d99cfa5e23a4849090d44fa5931106fe9bb5", // v0.8.29
                "61bb8362fd25eb349aa80f2931087171ad8286810e2488cc96e0c2083963fdf1", // v0.8.28
                "ae98804c62bad77062780288e3426933bb5ae6d81ed59dfb79a5054966106d1c", // v0.8.27
                "29b0aa5ab51fc12f29ea9b705f2fedfd2d5d640a333404f8a64e62eeabf4f943", // v0.8.25
                "3e237d35e89517ea0070ecba1e09d8e872dd5f329bbdef04a9f00c7d147d39b3", // v0.8.24
                "b7f1b4181257949e849989b908ac5bff3c57b16298ef0e4dac69f06db1305100", // v0.8.23
                "f7cf43213ebbb298d373f67573a9e38a6445924804afa36d724cedf74251f9c7", // v0.8.20
                "8af30ea0fb610ea5b7a7bcd767070469f6daa74f3b86be45f53dd9e3cb3c5176", // v0.8.15
                "36457053e4b96f36a26ac2aa809f484521924f4be31e14a5f0c05fc1c9790149", // v0.8.13 (v0.8.11/v0.8.12 shipped no linux-arm64 build)
                "6acb44b3838020b5ad1a544b59b9649712bc91e8117c8299bcc9cb8b9b40b40e", // v0.8.10
                "1097775f68dbccfdf8c01fb04ed9f6ea4c880c521cab619bd2f971beffdcf5fd", // v0.8.9
                "b94519186ce7aef93a00c2afccaac2b6902b3d8f8b414d7d2621fca5981b30db", // v0.8.8
                "c75922ed56e952dd408730e0b93e46c4acdd890f8748b86daadb8c5d708da162", // v0.8.6
                "f9a2cac20b4b4186fc9a083584745b2b8b8163b9d57de1c5eb5cfa7d38b93c0c", // v0.8.5
                "7765f76fc3c647088f07d517fc471d4afeed064e7c9f077504c4c45e674de6e8", // v0.8.4
                "d293687eb328b6468139f7eed202192e4b553ebf10179fceace5fb52111e4ac1", // v0.8.3
                "8ce27f60b9cd7cce6ab6c733e09c9bcceb3bcde51e488363bcc7275f7e59cc6c", // v0.8.2
                "95dcc73b8c7fc3a70a46ecbb3fcea9ee2b8e8734de761661cd463ae51396941a", // v0.8.1
                "f8deefd487521777fec12ffc726a68fa0d260b88b067358b6f3dfd8ce0b4f4cc", // v0.8.0
                "30c792990ade65df166f428c18ca15579b99cbf9623c2ab854eb329f08b8be9d", // v0.7.2
                "3e11a09569f030bc087cef797423a0d812037e748bb99080a03eb0d1a483539e", // v0.7.1
                "ffe4f2dd10e81e6208332bde9a3c8a9426ed73cea6ad137c98d303aff5345ef9", // v0.7.0
                "b20341886758536748f1cda560b74245d1a262b6fe178a7b975276f8bcb65705", // v0.6.12
                "051c3f6fa9ccabc8cd8d914d6a9504c6e559e7d4e6634bc93fc9bc1a51293538", // v0.6.11
                "b6eefd3d111d138000c3e04e83976358e80fdb72e9555bf20a7267d17bf21fe3", // v0.6.10
                "865b215977eb67035af8cd51bf17a657de5a69c8d076fa287652d27e69bac8c0", // v0.6.9 (first SE-tracked Linux ARM64 build)
            },

            // llama.cpp — https://github.com/ggml-org/llama.cpp/releases
            // Index 0 must match LlamaCppDownloadService.PlatformReleaseTag for each platform,
            // otherwise users will be prompted to "update" to the same version they just got.
            [LlamaCpp.WindowsCpu] = new[]
            {
                "9fe68e75a869bed73bbd422e30f0aeede5653278928f08082b75d05e5e11556a", // b13866 (current download URL)
                "2623467740c065b615f2632c3a93070618eb891d316ddfc3dd1ebd5fb372f2e2", // b13801
                "227b0c48d9f150eaa96b9fe5f62cd58809cb7075fe365225db90bdf5d8e51159", // b13580
                "60d3182c9ef369847771545e47a28904823e3309ca5c36044f1ab503c00acf9f", // b13494
                "a3e2427a5b3ad338328836e5a1567b3b93a0ac03a80551a3dc129255c45e5a8a", // b13269
                "1c61e1b217253870cd32b1f8b066c8d9873776b30a3f26720f33468361dd78f8", // b12977
                "bc362be03528651701e6218672bb0cbf48b55ba7acad0eb5006449567f4cf821", // b12675
                "eae1726047e0eaa707b1302929d196c999b96c2f243b21aea6e93bcebacc4e17", // b12360
                "98901e327c252875accaf2d1bf364e10e868843b0b63468baad1aa945cdc5da2", // b12110
                "454afb20f6d1259d219b3a7198eefd4e9afcadbc371ee285abbac3e1ee8a27c5", // b11968
                "5b1d1648f176d981a22e45e069eb52732437f824ea6a6159ca78e4a4bf792b07", // b11553
                "61ad965cd5e17f5026a05b7258d346cb309e7752490c7e11fbedf332e2040db5", // b11425
                "d1cb5f9ef7bbb7068954b4c9767d5b5309e20bcefeb61d4aafc47f9581f38752", // b11149
                "2d3b273933027469a6c02529ab6b8dfb09b0357395227ecc1ae9a6277705fbda", // b11070
                "7063dfc6b874e7eee0ddf601bdf8e70e6f4a3d708926641ffad046ec51e8e30b", // b10840
                "ed409470580a35501b48396b0b6a6d75f7835fa9741b39af668fc94952c37e98", // b10760
                "7047937dfbc372f9a9c41426f74c034529539bcc17fc4dd6e797013f2ad61fe2", // b10625
                "778a3588dd634ac43b088b96b24da35ab83d68562fb921499b0ecdf831d6552d", // b10507
                "bb9cded3135a013d4b4a015920b8601be61555de77e3422f6263c9421277a386", // b10310
                "53f2e78056250a85aeff3e92f5081436f68a88e3e6b0b74f3642ddc2e0cf6b40", // b10256
                "ca78df53654be907193f2615f590c51960f0a009c09285d1d1a5efa8b84d69b9", // b10216
                "6fa98eff21e990ab40672f162e419ee744143d727d9b05bfb3f2b2c01c8557f8", // b10142
                "cb06b6a0505ddf451a873e49dc3cf4aca08e286e4f2bbbd80d3d9a74667cc0cc", // b10103
                "5c8283ee37017ea10f90a4d486e3a921fc6bf767883213eaf366e4f85ec6c270", // b10035
                "5f777d3850a5d9babad3a808b603c70fa4c7139310c54df58630bd305296b613", // b9993
                "091a1389d0485e947439c37844e3e0c56c3677d4ca66e49f7baa7c439e98545c", // b9833
                "e9e8207067fda14779cc2fb93b247ebc6b957ae9e91a93ac0e3d02327ad9041f", // b9631
                "ea7f96855a08c3ad2597d45808cd7304ef00607d99654b76cdf0e7bc37b18633", // b9297
                "15739e9a11aa587d8232d2bc473a7dd7b3ac7f2f2384276309bc91474084ab1e", // b9174
                "8e2266646ede106a112023340adc25a2c2150243826e9dfe4bd9f7ed30f8e042", // b9145
            },
            [LlamaCpp.WindowsVulkan] = new[]
            {
                "614f8117ead56112ba0477da39c6bd27530b65537a510ec38400de77aca94bf3", // b13866 (current download URL)
                "302b14a070213d5d51ffa39feb1ca55e1036f3a86ca02278d364af42b5b481a1", // b13801
                "e2bae246029461e57577ca994cb8f97f0c28fbd65d27d6bfa61439826c809e8f", // b13580
                "8f818781ad7e71cd4456761a57a8dde9b070dc4ec925d8aa76fc5ba84985452f", // b13494
                "54d8616d3d0578d1244d015a2a8c3402da8acff10c6e5be25f439ba4f4ff48d9", // b13269
                "7eb25d19b6279242eadcd6bca45a1ffb2660b7de7fe074014ae6e2dc739c511f", // b12977
                "b3285ef7e298fb292b971b79c3bad9a50ea79c470b1e83721dd0ebf4783d71a5", // b12675
                "42a6f9df608b99c1c83fcaf77284a516e3f167b32a4690f4e4e364c377547055", // b12360
                "9732a5e48887ca54d0bfe4af4324dc85fd56cd8cda19b52df3542fa6ebe6874f", // b12110
                "06cf0664dff78d1ccda03cb5bd652bedf1ae3ad728b842ca8a5706edbfa40797", // b11968
                "fd9b554903bf55d696f60c86e259027608cb67ebd2f632c3684cdcda044d7380", // b11553
                "a3287ac487ab5d128aefddc507db31c087f2a41c6e03b01f37fbe0bc45e8717d", // b11425
                "ca432b775c5dcb5af85bbdcf22b06b6e2dca792f30334b19ef4a45ee4a512446", // b11149
                "91487bd1d145dafb58d7b83fc45b72dc8fae771323191b995daddde984a2e099", // b11070
                "a435eeaa106e4861559457fe5532aa1422f0877e7cd2bd6934c085d1d1388731", // b10840
                "34dfb5aab953a1e69faf0fc185edda10ff08e515f5607f7b8cdda740b1ed88cb", // b10760
                "322b8da9a596200ef323c1b3a6f95feea088845896309710b0817403f494be5e", // b10625
                "c6e5b1885a47eb6a5ec9a77f9eefbbdb7364b39ed953032bf9d051be4af716e6", // b10507
                "7fcd045b9bf91c341e28abb10336cd618c4d1b35b6f74f632fce856506d31492", // b10310
                "ea787c151309a80b908809a04b6f71d44da41de0ea4b2794114567b67df861f6", // b10256
                "ec2d403113c9e55994f8def7c0f47d019b13bc3e07a63cd4342698238926a3f7", // b10216
                "56b43aaa47d204bcb77fa0216378eec9ce024b2114a8ac7362c41022b1d8d00a", // b10142
                "3e3aa22631fa7d6cded90219e6e0d4d929b035280f5a9f209e535662e60eb33f", // b10103
                "183c4ddaee0530b666b2931f2ab486ab92736d2aa43e1855d92bee91a949cbdf", // b10035
                "0dc3ae661d4a73cbfc31e7cd281ba317e974e484e467fd04f14bd76f468241cf", // b9993
                "ba8daa5b0040484c28abde620695437548f69f5cfe8900cdbac198f7bf76de6e", // b9833
                "1a83d4a49dfdefa7dff73abfead4f2f8971525722bb175936e6957c5a5f44bcd", // b9631
                "533bfc014a28941b624b70ac177ada2d463e1b64b6ddaf4dfebfe4aef6ef931e", // b9297
                "120b9c822f1c55e7e6f05d77743ebfb53a8c622fa8d34fc57847fdb9f628cb7a", // b9174
                "5b54c452458bf6ad06d030a18458c484848b9def4d56b7b94171ff464e670d66", // b9145
            },
            [LlamaCpp.WindowsCuda] = new[]
            {
                "295fa03ca5633dbc8a4753300ce8651b0ab27cbedbb09b86c39fc180b5fd6549", // b13866 (current download URL)
                "3c9c1847ab90f22840be910fd59c313d2a8d2ba9de843df6ac5fd22135194c06", // b13801
                "5fca68d97dca57d267a615b299eef90f10c1350ee08b289b3ef91b4e7ff01afb", // b13580
                "cd37e242e9178fedc64b9f8adf44efa64ff1ff1d6956834aa794ef4afc8d99c8", // b13494
                "ed10ef113d381b33a4aa66efdfacf762e43c47030b986d100893683ac771887b", // b13269
                "0a95aeee1a1289fb88b982f40885d9a404a5d924d127c8f8b75e6242a24a9591", // b12977
                "8eea9d965dc82d8f5ef151b4140e5c85d203ed378804b1d8eb37bca4449ad515", // b12675
                "70c0a244acf39f2f3fd8975a8447884e03fd35f499bf7dc284113845e894c382", // b12360
                "1ce755bc3a061889234048f88e33328e17971eaad73c4666cfeb26026b317fee", // b12110
                "10edd9e2c0d6481750340931f37a31e8d60b5275897253b9d406e8feaf956fcd", // b11968
                "2696e34b159ffe5640452d4e37bb6c063307b3c611e0e549aa55b63f2a157d42", // b11553
                "0d2984647bb9864d8f5a28495605c68f27824e5faf8ad99768fc8b7597745698", // b11425
                "d3140fe21ab2e665a706ca27923b27ca264f1c564b5837abea4566cc49c16096", // b11149
                "a092b7455a7a856f8e25542e49189e50bf7edf045d4926df26b5210b4f6a043d", // b11070
                "8cf247aeebf5f1c9d06e9476279a9c93cfaee71d112eb7bebd68966af8a7c9bc", // b10840
                "e9dd9eed1fc920cd5f9ff803730c32e0f831823f6c6294024fe7b1093e33e2fc", // b10760
                "0f4bc27e978b973f6074ae241aeeb799924b1fe3b173a3337e94c2e23e6f34bb", // b10625
                "94c88d8ae80fc9f599ee487ca4e36cbea0ec1e43ad8d1e8d71e3a6e786a61e2f", // b10507
                "469d0f07a45688869f50706e9526722ad1f866a6481be9688fa00832a7b534de", // b10310
                "229db8cd65b161e0b817bd516ca014d5df21e57fd65e56263c4882e1dcacd0c0", // b10256
                "bbb6855aa89e091c87f9c5eaf1afcd9c06d90da94435d538463308d16c077670", // b10216
                "b0d9e893f130ab7a7267aaa21d8dd16c95cf5ce7c55e9a1048cc5ab030c2d126", // b10142
                "b8fec4fc6114faee6f3d6910c87333c86d578218db926fd8122f978b4da3c753", // b10103
                "15ccdd6539f5527acb0b1c03c958f55a065db50ac2836b15fa1923380430de8d", // b10035
                "a9ee6c9b0caf286cf52ea95e4fb478fc931b406df2fb6fce8df969bb4a0e4558", // b9993
                "a39441da11a3fd420a149f74ecac42eb918ea73b84dbf6764044df80e40c0cd3", // b9833
                "7e87a20889f0a6988b7c6d566264d5dc88bdce031bbc62dff57b6792838100af", // b9631
                "ad58f4d4e19874c6588d430f6241ccf884cf08eb22c76fde61e76f7d959a4206", // b9297
                "edbdcb670f04f6fac0da35cffeff1fa9ae22319cce327074d19b39f98b6c4838", // b9174
                "a323ccfa87aaa31c47d62be75181799f16f2fe4636786c09bd8beeb6ac722266", // b9145
            },
            // The CUDA 13 build (13.5 from b12360, 13.4 from b11070, 13.3 before), offered alongside CUDA 12.4 from
            // b10142 on (the first release SE ships it from), so the list stops there rather than
            // going back to b9145.
            [LlamaCpp.WindowsCuda13] = new[]
            {
                "264032e907008e611cb29b7ad4ccd99ba047bdeabd097e1254bdf54ca747ec55", // b13866 (current download URL)
                "f59ecfd8383207abbb2a3cc9e92fbf24560ff190c35dc9365fcdb3b116e6e89d", // b13801
                "b5abfa1ddd5087f58cfbcc8df3980b91ed4e805bf3ab0f05419a85674bfdbac0", // b13580
                "6021d84d70431d4be9ab5690adf2e79644d9a91ca5f5a4c01edc8565607cbc8b", // b13494
                "7a5ccd3a7567f2d49ba5d9bc312e6a170e07185bf3ca5afd9001f863e8471772", // b13269
                "9498ee96fc0f1864422d0d9cc82edb0d5e604e3dc1b4dc80560d356a5d623a6e", // b12977
                "eb9ffd7b7d4bd702eb813b8b4e118c15f343eaf200180ed7aa75276852ced469", // b12675
                "aa6a78dea72b14335249175da1765fef63ae30e9d9920e8457a2783dce8654a9", // b12360
                "dc910a969190b5d42e189afd73117f6bbdd8dd8ed6586342c5e0b82cab62c673", // b12110
                "7395bd57f60c7ed3ced59c6b79e3ed937ce0ae91250b85936b03605aa05b7124", // b11968
                "3f1e149ec3cbcfe75a542f4063f50b29d689ed0abcaea0f3a00021eec5a8b7db", // b11553
                "039da91a2ddb9d99d7d235416eb895943d58040830c7c8bd075f88924bf732d1", // b11425
                "24fa117fa4d34e24d121e13d7d1a542adbfc0fca24c96409e0824e9b5666072c", // b11149
                "a87b75f6e4db0c5b946566fcb40483744d7e06ff498658bc1f39b9d5747149d8", // b11070
                "3e3e8c463d1d92beddca6f69d60956cdd5fad7b4d7a589ea0aecf00b51f54fbe", // b10840
                "92c4baffec8d3fda30c3c4712771254303d0b5c1a2aea94c2017178e0a81acea", // b10760
                "81b22343bb3137334e87181cef6152c0716c4a93af003483b49916a315357962", // b10625
                "59de660ae24ff021bf5df7c5db914b2902e3d42b21e23397aea3b65220bb355e", // b10507
                "1c4fae4bb4293af9d12801eb225201d80aa631ee6f3bec99bc8fffa52439ccf1", // b10310
                "41b18a6d8807e63529babe7a5e0cb0692b10288acf98ef37cdcd064a92c594a1", // b10256
                "d6743bc4b02cab1fe466c5265d9aa8c9fd5d9382f0e53604e8011e71277ee659", // b10216
                "301efc78280f250ecc8cb1b5e7950f3843e61259e18d32918e7fc985e129a154", // b10142
            },
            [LlamaCpp.WindowsCudaRuntime] = new[]
            {
                // Identical bytes to b9297 — the CUDA 12.4 redistributable is unchanged across releases.
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b13866 (current download URL)
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b12360
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b12110
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b11968
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b11553
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b11425
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b11149
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b11070
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10840
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10760
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10625
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10507
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10310
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10256
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10216
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10142
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10103
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b10035
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b9993
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b9833
                "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6", // b9631
            },
            [LlamaCpp.WindowsCuda13Runtime] = new[]
            {
                "c2bf4cc202bfbaaa7a0b75f5082457c3811326947bb216059b72839d844e9cba", // b13866 (current download URL)
                "c2bf4cc202bfbaaa7a0b75f5082457c3811326947bb216059b72839d844e9cba", // b12360 - upstream moved to the CUDA 13.5 redistributable
                // Identical bytes to b11070 — the CUDA 13.4 redistributable is unchanged across these releases.
                "738f8c251ac22b70c3ae6f83a10cf222725df0395246a2cf58f32bdb85fbe668", // b12110
                "738f8c251ac22b70c3ae6f83a10cf222725df0395246a2cf58f32bdb85fbe668", // b11968
                "738f8c251ac22b70c3ae6f83a10cf222725df0395246a2cf58f32bdb85fbe668", // b11553
                "738f8c251ac22b70c3ae6f83a10cf222725df0395246a2cf58f32bdb85fbe668", // b11425
                "738f8c251ac22b70c3ae6f83a10cf222725df0395246a2cf58f32bdb85fbe668", // b11149
                "738f8c251ac22b70c3ae6f83a10cf222725df0395246a2cf58f32bdb85fbe668", // b11070 - upstream moved to the CUDA 13.4 redistributable
                // Identical bytes to b10142 — the CUDA 13.3 redistributable is unchanged across these releases.
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10840
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10760
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10625
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10507
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10310
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10256
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10216
                "1462a050eb4c684921ba51dcc4cc488a036674c3e73e9945ee705b854808d03e", // b10142
            },
            [LlamaCpp.LinuxCpu] = new[]
            {
                "d08b17a5361a6588b59d56caddc4d4677d2cb86c7857328612577e095db7e243", // b13866 (current download URL)
                "55a4deab44cd11f9543c1f081e48155137dcc11d4a887116a86aa85b0e85b48f", // b13801
                "5efec2ff414a3d3ff1755a158a8332442ebd272bcf3e50a6995298c33d4fa05d", // b13580
                "915b07b75f909bde5609a7632738b19c3beff3f802b0af9cf014d39669248cb1", // b13494
                "b959b714177c61bd86e0bb227c930513e592ca2d27b84b35dbc81bf879e02bd4", // b13269
                "59087e9af2e630a53bc41949c297b69a34d8c2b5aa6b60e1aa1fe11804d0a76b", // b12977
                "c4f5ff106835e3ec8a68509bac07286318c884238cec72de4ee0753e80d35157", // b12675
                "b60dc211e4ba206bb04bbc9eb06294364c43d0aab8fc308c44a361477466ba4c", // b12360
                "368227edcc229be5f9bed16a2223d79b5e41d0ac2e19bcf5825e82291c060e55", // b12110
                "6f9e44cafe6d185e993741de35e2b24a2333132f980dadb378b09ded78a19f2f", // b11968
                "1fd58faf9f3740dad350fdba21b1afd4a393f9140d9ed8d68c6279820a4d25e3", // b11553
                "6a47856d08ecc4030b2fa8b8bf761c96d142d689567f69a0f75e42de430dc34c", // b11425
                "214b9e26677221df9b6c84d396f236839c716a10acaf3eff8dde01fb26fbcd2c", // b11149
                "dc1b0479392ffd35733f9271da3617ef1ba9cdc7a0273ae35b1696bc58ccb704", // b11070
                "f19a877b0d2b16cfcf19612319d06194687e9310b19b23e35abb046f55903f67", // b10840
                "00cfac8189ebec8d5576c2a5acfcd7bff230ec2aa4b8454a8f2fa77548b4cc15", // b10760
                "7624160036a3045b388b6115190f24b8c53b4f1066919bffea0276b1e28ca93a", // b10625
                "f7035274bb6a50c7eda05e21929ab9dbd5fdc1cc37915a9b510c34951491f3ae", // b10507
                "3082c73e7485542865d429436e06af6255aca13506c32a21b7c4ea7424fac6c0", // b10310
                "aae348ab1d00c6724e299c1ee23645dfd363a6636655429c09b3eff0004a1484", // b10256
                "4edc67163cac10b82fa0f63b813accce40e9f01490b700b49a34b86510ad6afe", // b10216
                "4ddb95c5c16fab30d92ed58687d2ae610c59b239c922ae8ecf1f58a83ad53599", // b10142
                "3a7298fa558c967ce8928e1011b2794eacceefdc988d7eee91a4d0936ab8d749", // b10103
                "14f94135e3bd8b4ead20f1e36bc95f9c9bf025a5ac5b1b49a7d1750d82fcdd84", // b10035
                "22a31432554976c6ad4462e5768c6a78805add83bbe467fc367374eaaf1ca334", // b9993
                "871a3eac58b758a2ffeb7698851285af8ebe5f1179eb7673414d901e9db6ec42", // b9833
                "50310eb22203feea9555a397c7a4cdf8a5e56992fced78fb42f4e01998a10e9a", // b9631
                "7abf0249c7d73d100770779bf3a189ed7dcdfb42b13d3d4012a063c9954798ac", // b9297
                "94325e296a4561cb95161321b546685a6821513b4fab1a7cb28f76d4003c56d1", // b9174
                "4cb45bdbf358bc15c77acb84e83e311a3f2c9247b9980f4f1886ebe3bd7e46d0", // b9145
            },
            [LlamaCpp.LinuxVulkan] = new[]
            {
                "81a8968c3823f06df0c6d9976f1bd7c9bca3fd4c128b329541ee2d1b7efa8857", // b13866 (current download URL)
                "163c73481223e4cb03243e6f400a6804cd2dad6e31dda3dad72433a76a788fe4", // b13801
                "734c16fcccfa7fd6f5c991cf888489b32b2c868fb657b1c9110c3e8b62d2d23c", // b13580
                "02f80114263ec5af6f4f63a2d981d592a878aba49e28a331ba198afcb650f2a2", // b13494
                "465c994ed7210f3ed7ab4d79e7469e60dca1adb2bb48bbdb3cc7605629699ebc", // b13269
                "0c594d3959fc30b3bec61f7a6a488552bc78d97f3793ebd9e96400a4c168381a", // b12977
                "ccefdd9d7c5ff33deb483d34c33c2bb1c24d1a5fd70013eca0b47908f0b351f3", // b12675
                "2133682fba36e101ec1059ee646287bd1768916d3d0479fa4d6135f40f02e309", // b12360
                "a5d741940956ec62e8783aee7e5a4c7c761af867d6f027c3277a51e1a3ac59b0", // b12110
                "1995045eec05c222004ea7170cf24ba9e2e57ebe69bf137f72045ecccbe4a02c", // b11968
                "273828882608741a3ec065443176b5ed4922406744077d9da03821966cf7d496", // b11553
                "5507e7e8b111874a72c3906bb662227a1735ef60c6a5b20e2ffd5287304fb9ea", // b11425
                "d93606c124863e26750f0fa02daba8ae73aa39395507534fcbb57f5e7bbe7b55", // b11149
                "11d15f94a8a8e5d57787c51b65d2d159165df278d980b2de62d57e1ebf34e128", // b11070
                "1ed6791cfe5921f8050b7af763d82aa0cb637bf97580aa4413b1b64d08eae06d", // b10840
                "da708714681a23f97d072abe9e23457972a8e0870205ca4acf125b005e70f4d3", // b10760
                "8941d79d1c5f7cbb069a043e6303ab102e080be5790fea10de718d8dca5da5e5", // b10625
                "ce89da3d0b91166b4fc92717279d476db3115de802efd1d09aeb338efd395dc0", // b10507
                "09c0a14ca3a55671a49485161f3e39ec0e216441393b04ec0db4d4b79823edc2", // b10310
                "75acc88a11e0aa811a8700dfc430a5cc2a32cc18f7b1f675400dc0b1d53ba20f", // b10256
                "43793a565c0cfe1fdec430050950d6eed3e87aa7d14ebba8517125d78da15d79", // b10216
                "93ddfe5d87117629f91240a1d6990ee2763cc41c19a44bebda19597a48bc4e97", // b10142
                "ca2c3db8aa2787b2e49655460787190d0619caeeff259ffa1bf909fe5133264d", // b10103
                "c36cadc8b5fe7e0cfb0557482865194b9afa75c77b71b3ccb5364a0d8039aa8d", // b10035
                "0c0488f1e2834bd65d157241d6a6ffb0f8cc841727134caf4033097fd8c4affd", // b9993
                "f37ef04feab464864b76bfbe68492e4d18de6a4678710be5f7f5b4f08a551b15", // b9833
                "1231ece844b6244a7c5d0848351829e0e498c04a7c9d76f2320673b745bb601a", // b9631
                "f50222f987a431561c843c42cdb6d384bb40fd63a1c88cb2e63b85094bdb0f7e", // b9297
                "d5787fa775220b3c0f896947885fa0f3dedddbb5388bd68603376a2a97252e72", // b9174
                "b4a28b06d973f662b9465b6e0e786d8991cdab4d24101f5d88b0b8f688a97aea", // b9145
            },
            [LlamaCpp.LinuxArm64Cpu] = new[]
            {
                "a36a03a45353c92db906cf050c51ae81d1be896090db8d8d63c9096c8a566110", // b13866 (current download URL)
                "de787e8dc48bbc6d9b8028c11e8655ee61226196d49beff1e78ab97c3df8e2d6", // b13801
                "768226ce05d43b33d074f520ae238a123acd815e2cd9c99f58290777fb7ee836", // b13580
                "179c2aaeb235d3831b5f15a227c6a8adefcece5e9a95059697d8b1503719ce4e", // b13494
                "45320ecbf1ace1bc87180f19fde7ee93c3b098a6cad04eaaa88909e3d31c9a53", // b13269
                "529eec8ca95e3efda5bfe0adc5d9b14ea034dfeb43d6916028f75e74aa071b8d", // b12977
                "f7ac9f2621a7ab1193b2a3d6f80fb0a21d9da51d556c76712c63177379e90799", // b12675
                "a8e2783d74e3e77c4f5e31fbe88e6365c98dffbeb203a1031737121764b62a2a", // b12360
                "4758b51335e37b4346251f2687d64841ff1c07ecb27fc46323945bb2ec9c44d2", // b12110
                "558f0dc9e8596deaa6d74ab9daf256a61c94bb5d8f3ef92d83bea184e11abb6e", // b11968
                "2f79bfc785f7284434dd5506470d12055b24ccc34707cdbabe1b1733aa8f83c1", // b11553
                "82b9804017436f624c1751f54a74469a879b16c8edcb721c4d68ef88d472af12", // b11425
                "7a4ca8a91014a399dacb987efbd408621634e9079974f5a4fec80152d65b5e5b", // b11149
                "4a75bdeb1337f7cd9221128b40f254817b3f9b53ac575fb66610f5016185980c", // b11070
                "301b201d85cf7e76bbf7fef5e0569bb9166325c78635ad8893c57585216c8b3b", // b10840
                "ea26ba267c3a81e014bc1342fb3310cfeaab29e96c831b211bde9770078e666f", // b10760
                "a94a0c358b13bece77123f4529d590ae5378ea6232a8b26ffe86f9b378184e87", // b10625
                "8021c17258bb10946a312df2d7096a9930261b1a7bb3a4cac09fd57fad8fbb83", // b10507
                "2be4e4454e8f9f5a0465ee8d02683ec4c47bc2d6405203a2097d80004b5a45ae", // b10310
                "45dfdcb064af6356f6026b4e03270c50dadbb8eff2cbf545e9edce26485b61e7", // b10256
                "a66b83e36d2591b2a65a6179a8173db450dad4f3e6238efb40cf837f5ef08b06", // b10216
                "d7ea75ef2efeb4a00a793a23f788e240a3444a78d21c733718a2dd8c6dac26e3", // b10142
                "1eb45309c24de8cf83bb7eb642681834ea48078624650b0dc1ed7c5f9878fa37", // b10103
                "580f79e64d43a3761c62f43abb8b54381476151ed2409481d23bffac99bc0f32", // b10035
                "ff73a0cc2e4dce9861a5ea2fc9c417140de8ba0fc8f83132388c1c770ea2ec7b", // b9993
                "8f2f745a8ff201869273fe3c4e37c64dde8257e047124b1af15204a2f2420e9e", // b9833
                "75375d17ad786b8fec6e3174addae1bbbe38146c516a84edb935d705232d8a29", // b9631
                "cd067ee2921a5b8c825d163d622947c2c554dbcc1d43ddeebedc7ecd5ca2a518", // b9297
                "7ad708abbb58a6dd5a148eed24d9d2ccf155f57cde8cf3c0e44f73d0d2b95c6d", // b9174
            },
            [LlamaCpp.LinuxArm64Vulkan] = new[]
            {
                "515a0fb80bd20f4cd648cf1e55c10c9864ea9c72d77b5aeab9d706eb4e053928", // b13866 (current download URL)
                "de922563608e3c12673d33d459301d82f6c330599676eac44fe370d94f5fca8a", // b13801
                "7865e187300c87cc275c2bf4dee65f2f8aa97c54a7129479a2e2181f3e9cf723", // b13580
                "52319e4a8e89c91e90c314a7c5daac521d016ef74fb9172c6470ccd6a94c00ec", // b13494
                "0620af12c13d4c417b3a73e2175952a166acc5ecc2590b874fec3ab7d07d1a37", // b13269
                "de471cf4f19b56cf41e08ea224ab821977a5d04073e493719e1b37fea0148611", // b12977
                "9362514da1052ac7b35ecdc71ab9aa75c45c426ae60f249991631bf89f837313", // b12675
                "e475abf45095ebf3db483c0bfe1a7e258881dee5c1efc8ec767158653bce459c", // b12360
                "1c68bf23d35230cc607e3d30f8d447d21fef500d9fa8d65e15520dfa3619ad73", // b12110
                "4022bc4727ea7398fc8605c05f4f4eeba28d8581e45d1d14004ddf95eb825fdc", // b11968
                "b455cbef1595ff6026f64a3887e7008f7907ca89a74e8e8a7d00f2ecefb70161", // b11553
                "bea75091c4500e649f85b31cdf390ab97194b626766c035b68b4f6a3595c6c75", // b11425
                "83ee53735830ab2650cbf71c931f4d038e5ea345c2c3c4a2350a1dc8abc646a5", // b11149
                "a99d02bb083c9ef8e0355648f8072d1ce39c6518e8bad944eaef64e8bffbdedd", // b11070
                "d198a87a93142299359e4117b7447b49372cd62073e8b165cd79f6cee3f2e10f", // b10840
                "2447915dfcaa66cd5492d73e1fba0bafaba171fbdc8e9e254a837629d247736f", // b10760
                "b9950553353886410f8e8fe9a55d0494dcc6e9a3f9998b2c7b454256d19f2f8c", // b10625
                "02b08d4b8f1360b230e72e02c900afadb5a31913e8731cb4ef3437fff9645a48", // b10507
                "a1608f0b9a40334968dc7814e3c0270a3255a0e33ed86a505345a4f16432bf77", // b10310
                "dffdb284ec9bfa0bcb529f1862cde9bab1aae27af428a0a768d03eb4eb9eb998", // b10256
                "d91755c9e503379ab976efae476e81e44288c4e0b83087526f350febd461e217", // b10216
                "18c6c4316824b65c1d9dbf8f08bb6a248d09cd700eb20b2ff600c3f91e2794d8", // b10142
                "01ec80f7567e432394e47483903bdaa4d7f58aeadccddede1888c317a01f5261", // b10103
                "6d9b45d72ed779380f9f9e1e59d1074df8f8f29d3658129485d111f31ecf440c", // b10035
                "677a8c53ca5ed9ffa06b411aef7102277798062240f94872c0ae55a07e29450e", // b9993
                "5693ae4c92a6d5f3a4902d19d4ec4ffe262373b1728b8dcaa45a304cf13aab2c", // b9833
                "22f07bbc77ac644375bd624387bb7de2f5f2a3064f473948c4dbc403d2ce3a4e", // b9631
                "78995ef0a75f3ffd7eacddb07bc214ab100c1503be7eab1efc3514e1b8c80969", // b9297
                "84adac128b781f495804fb84d0c27d27e21cde6da03338b9ce0931ee324304f2", // b9174
            },
            [LlamaCpp.MacOsArm64] = new[]
            {
                "b6934f411c173c08ce5cb22e11a28b39244d634f21f6c655e1d47da88724575f", // b13866 (current download URL)
                "b528a0c51f007101cc419bc9141da0a6e1149ad2e063e29138359c977c344183", // b13801
                "710cc6cd717256036c851746625bb401e9caa31cd598a3775ef5adf242ca3f82", // b13580
                "053381b49aa55299ff5027523268c7b7f9ead1b5be71856a2ba221b5f4ee2318", // b13494
                "49f83d844a8cdeb0466e40c6abc5cc3c360c890643d8836b3b6c498f55344aaf", // b13269
                "3eca6041c3a4e1a42c56136c34b88c55f5dc52028b8947f3e688548de1d7b1c9", // b12977
                "70c8f63d7b56477f950b12071d6ea2ef1a0d39a416779359dbb80a1d98da1626", // b12675
                "e815561e9621c606388d4538101d56fcf317cdec6ce8f2bbd1bf14f0df29925e", // b12360
                "4f5b8de12e0b9516658ca6a5764c6ffb3d7c659c3dd538556b1413c7b4050662", // b12110
                "74b7034262407e60acdc507508f260ba50fcba0cdf6a42fe74b21fb8b5088fa6", // b11968
                "95ba87421fd1fa0b494b84a2fc92e4a22e4caa86b4f5ce4d8c6f9d4e9c363e12", // b11553
                "14811f683abf2f32c62df48fcc36dbe4f0da307094080095eebb2b3906e705e4", // b11425
                "791eb0200a7c846ca925b6274fc21f0f21f537fda2924cc5a47402655816f56e", // b11149
                "a398187d867fea5595de57bbec1ed464292f28b491f2d6063bd756bc453bd99f", // b11070
                "848b6cc2817aa09e615fed0813b01fc3abbc43cd4d4773cc4aff4d7ef5733784", // b10840
                "4451e74e6f6d76838b6a10be8c0224d74f0fe2b2c9c23e9a4ff46c33855dd782", // b10760
                "f13c74d104c1ff2e37a14ecb2025afe5c9c4c148064badfd8116376018dd5159", // b10625
                "40acf05610d56a39552116cd8e3749b8a43023c318f31f179feb49e3cfda5d7b", // b10507
                "fdec9afcb2ee389dee74cc7c5f86c7f270b0f88fb248f0a7d1e5956fa61f100b", // b10310
                "e5cf39e8fef6edcdf81da4748095737d5a2cf8dc20c79e073b4d8606fbdfe7fa", // b10256
                "d03b61e1ec9a4abb62d63f16f33574a2a4832de1885a7537035476886f8efe50", // b10216
                "496696a75da480b80c4cc26c112e00f55e99567c386bd6cf51a8d914ae68373f", // b10142
                "1c07a23cf98d80b6349860b6d30f9e15548a7fd91a4b44b15e749f377b6f6246", // b10103
                "2de1b6065e33e1ef2773853b28c2c2a4b2f61f41c1812b98917fd2b18e210c47", // b10035
                "43a1e3b8d45d98cf62983bdac67d58a9d24894799df9f985a3fa9a50743c10bf", // b9993
                "8cd735284dd16ec652c46510279814d5bf527b9df838fa2d083eae3d64b7ac41", // b9833
                "b7854a7b018ead1ced816f5b14c03fe01ccdab92165a979d7aa62060a0bdb33c", // b9631
                "059658804b94007659364677192c451440429d39aac2443325b6320b9a244b0f", // b9297
                "39406deaac6083000446530e68194b77bb64c64ecf0533040a49d8e7cfceb363", // b9174
                "3c0cef9bcf8898c3bd169e94fa2acec249b8ebc94d8fade2c165b6d6a01e2693", // b9145
            },
            [LlamaCpp.MacOsX64] = new[]
            {
                "bae9cd399cb4d676a85c736edbc7c0ef4e186a5be615efd0b8d17bdaaff04b86", // b13171 (current download URL)
                "3c8fd1a9910907f13bb47481499222bad2ad47d23772347cb1c16663ace83a0f", // b12977
                "bb7990a00684d6029804c9a37f8752e02d88b71b365882929b7588d6d3165390", // b12675
                "ed329ff7f4048dbfbc401909926a6c6f49114fc7cb7860ed9c7976fadcc11a34", // b12360
                "c8094268b6bf62f4998f0e45656fd9f5e2d4afb6b1cd0044d761db64be1dd47d", // b12110
                "3ed880633f734dfc03d4d8ae61af43e5fa896a47e0383ab2a723852a564bccc8", // b11968
                "d75640a019922a38121b0f2b00cbdf7ee91a8f1edeb1c61b8f225509ee344e46", // b11553
                "92743f79583a262832f80de0baf3dfcbb65a36f33e0fe2672db2ddacd32f57ad", // b11425
                "32f38e33825c2013c0ac9c0c9bdd9d5d6a4a96b3260a7e9b0ed3fc6679a1c270", // b11149
                "f53f24e297d813a5073e91ddb06aadc06fa893ebe3b4e71c40808edd3a5db1d2", // b11070
                "980f239850ddb6d27e35bc973fcbfa1912c744a6770dbb376669ec91168e26ce", // b10840
                "909188c4feef3519a4f5e95001b41dd35f07319b81ee4965fcbb524e7bc8e3a9", // b10760
                "80fe3c556749fdfc23eae27560e8d95c4ca6d3d7039982ce0c493109d70b471b", // b10625
                "84feb84165647a9b4e02a115f32f7f7973989a404a8071eb020c486a238e27bb", // b10507
                "550157dde57e2b0f4b7405cd1b6f910fd998a1a376c490d231a97c23dedbb759", // b10310
                "b90b0e5f2976fc3f20c075fc0bfe1084a7d6c64075f64f154dedfc9470136c79", // b10256
                "f296d166297768dba4f8dc717b85258f096f545cf4592fc8adf4e68dfa64bc2f", // b10216
                "449466145589d80f4062e7a26f223eb96e1f145188b57e980d94e50ba6700418", // b10142
                "00ed1494253e5f97bfebd956458fc33c5c1b4b7567fc8cffbdaf54834f06d00b", // b10103
                "a4ce7e15f3f107595c1040f71b133cff1a190a30fc4c075dd461f695025faaeb", // b10035
                "da408d613a1cbd43c43bd06e284efd5c270e397e33e1dbacc6ca0a193cc6ac6c", // b9993
                "b97cf34765ae0c64d739c37aa196d5d1da0f26b67595b9473ce1a0dbebc35a26", // b9833
                "a36772608ce75ff836a1a0f383ee5a5226c1fb822ff73aa5babf4ee08f2a67d0", // b9631
                "7f179110941b3e82a24b8274c77b5cb90a7ae60dbbfd9587ceddea3a8eacce0e", // b9297
                "f4040d729027dbc4352023ed32cbc5157a12a740223ec0d93d42032817554c6b", // b9174
                "0391b2dfe4a4f384916ebf98c33bfe1205443cde8bffec7563b73671d3060149", // b9145
            },

            // SHA-256 of llama-server / llama-server.exe extracted from each archive above.
            // The Windows hash is the same across CPU / Vulkan / CUDA variants because all
            // three ship the identical dispatcher EXE that dynamically loads the backend DLLs.
            [LlamaCpp.WindowsExecutable] = new[]
            {
                "8fc64bc99b5ece9bdb05a28fffffe30050c02b2196434eee2e47929bcab43fbd", // b13866 (current download URL)
                "64325313feb3fe79111479291a20026969a052500458abcf33fa3bed220fff55", // b13801
                "00869600adac8e119989df1b0a92a8c4359ab975e899503ba0e327f4aba588b4", // b13580
                "b714cd757417b45d1a1f000fdf5846e8a6db426705e8de958c96209d78ceb743", // b13494
                "51c54d87c7daa1a74fb5a4704ff1ce0b8f11f964f49e41b8df97e7c8e337e68c", // b13269
                "7398415776427543d9c123a8473f20890f310d72cf6cc7500cf54266c6558ff6", // b12977
                "d2000e5a50364b36c7127ca39933986d09da95b81c8b0912d4b76ee2001d23ce", // b12675
                "558a42d78ed9b4c48a4206f3f4127a3534cfead091b10c401eca96804cd03056", // b12360
                "00d50686815af38249d0218c91558fbd0e9093ac8c074bac86196907f4305e31", // b12110
                "e339d7a3aad4bb0be10267a447e125db1f0a7db501eca08cddd8e4adcbadce08", // b11968
                "cfc47f2e3b903af314158f4d19ec6ac728a86de823677163c58823795756583e", // b11553
                "4fdc1a67a8c1333429ea82186087a77db202fb588c2442dcdfa442b2182d0306", // b11425
                "36e2803d3bc1c87ff21180dc1f1be1e53c6f04c515e91b46a480c1e1285471b4", // b11149
                "48a4910c52b0ee302b9fe9d0c60fedb812cfa1cd8417323af9a343a84d831363", // b11070
                "5f165219676fb9a6a2613d27a63ff344e2cf17b70b3bae815515a9c6380d3d96", // b10840
                "4d2f56c46859a3679fbfa35cc0fbad405ac239a7a35f64e9f2ff613407be0963", // b10760
                "0a057010f95ef1609bdc731d587c296b8d30d8eba36d48f98a84b8f3392f21d8", // b10625
                "061da4d787ddcba37b3a2fac606a1df529f481a1b36b2ca4188b37597b7a81d7", // b10507
                "65969537ed80578fc70c358e963c54123ca2d1488eab7cf1a8814f63efc6d390", // b10310
                "57ac5133e847dc0666fdd16834b5c0dc0e75acecb89f581d6d4afd83a18b31c0", // b10256
                "dcc76b45556b0252b353a4693e84376c8a04d2eb44b5bf153efc18a5556c54e6", // b10216
                "262b12eb23bd46ab1900cc1bd4ff716af1cb9572caf09dc593fb01d2593c67d4", // b10142
                "9c9422f1e16efd5cef8c506aa66fb3a34ce107d878b39e82e1af2309921e521c", // b10103
                "ae08b5374f85344bf103e33924d16519efba10a32a3c3bd6e4fb25057b1a027e", // b10035
                "baa448eb388cd5b4e83489fd68b98c3b0341c761c28b9f9981b9138ca8b82d4e", // b9993
                "435962e26ae9ea0dcd0843fef9f8b1ec4043d1bc490cfee1b2dfff8caf15b111", // b9833
                "2aabaee3c3d99cf35d55c0644bb37e52b5055a3088a98743fbd444b1ce619210", // b9631
                "fd70ce6fc227cc2c5b284ad57b90e130e223bd3ef6efc0f1467a004a818dbf74", // b9297
                "569a751e9e95c8b52683ce640120997fe684d2b629e40552cf8945032a082569", // b9174
                "528ff8471ff7072ac75494a80467a0fced073ec11dcbf96a0e1c3ec0334b9dd0", // b9145
            },
            [LlamaCpp.LinuxExecutable] = new[]
            {
                "364cb40ff678d3b46e972fef8ef25abbe53b7e922b6ce6c6982a6eec0cdaa5af", // b13866 (current download URL)
                "01ed103d1ebe08996293d0115a069ad6b07074b99365c0156cd56deea842e68e", // b13801
                "38057cb2abadd6e563f198bde12e5d4e2e2b928dab1bf9392dc172201ba0fa9e", // b13580
                "bc9fb120c4c7d5e28e3cfdd5f6aac8dd3a0d4b10e2b8e646900c9585596083c0", // b13494
                "2fce041f67c4bd2e51c5128e0fc8d8a5a2f264049defd0314d9e75f0c8d24ef2", // b13269
                "fda6b60b616156b6a8c8b1c151de6388121932b241bbd18f47e2fcfdbd9de141", // b12977
                "c805b24c04635bf9ffabc09c725a6379840b9956d9aeb6eb46789da9b5b40702", // b12675
                "75303dcfcc25a00e04e6dffeb19f209f1d2ab0377c8309096f91f1a910e7e997", // b12360
                "eaf9c1c664cc0ae1f4dea4b171bb91aac8409fcfea0574c9b6bcc93792ce2400", // b12110
                "b806f39364f8dd0e2c8db992f65d6ae60a849d94aba5248a935a6d64a7d5bdbd", // b11968
                "3f2085bf150f3517940705cbe02a4eb68a01334bb890d6a7613a44fe7a6f6fb4", // b11553
                "c2788c13127c56c3e62b269240ae649712baacebd94af6d2136d0c54b296fdf3", // b11425
                "3675c087e54b23dd8e444989c978796d5093f8307719dec44da128fff81089fe", // b11149
                "1f6b77fb5d1f4f0a3de2b2aad4d3a321466c19da9af2da73d1415982adcc10d3", // b11070
                "a47aeb3ea2c61454e7f3209c43546e17192359121485daed67328968927c73b6", // b10840
                "64af3e80bdbf635bc3be71e42b53a3f2fec9be3206701684beeca76d08efa30a", // b10760
                "c61f5be8dcbd8031ec7fb6acd8f2aa369b8d73628e2e5c94d3521878d21c95a5", // b10625
                "c5aabbf808bab4029ac7fcdb382fe3ab0806a1abe1b036ad2bf160e8742320f5", // b10507
                "5827bd0feb25d8f2bcd0fd6f07d5be63e927d66bee663d2f00a6e954ab9495ed", // b10310
                "8ba862116a13643cab341d5eb821a538ceeaeaaaf0981698d19d0429bdd63e35", // b10256
                "9c5ac295714edfd3ed85898f31a3b8e7aff4d0922890364e9983b36f19506b7f", // b10216
                "6502da3f15f71a62f98e5b087f96062e565cec658e43f9851a293bba463966f6", // b10142
                "270001a6706131c92531546510a546615563fafb9b90b575b92d45338aea6fd1", // b10103
                "436c7e4193c07242d708911b5ea5861a30198886bb8afeea5bd5589312e0f361", // b10035
                "3390f97216ba65a29d54566fdf5c8ef399462e14a9253b00e98110b0cc8dc81f", // b9993
                "802b4f6d625507e6294175fcbe43118483232447e6df201b9405b38727b51c0a", // b9833
                "9e12439debc07405411843d16fdf12adc32a843e33c1d1f0173af77ac41a22fc", // b9631
                "3484ef2c04f19e01bd65121f28bb137b6e18558418d1e7fcdd77e88f92766d87", // b9297
                "fc6322995eafb9146db0454acb2b2d3f14244fa3eecb62ba742c129f8b4f5de1", // b9174
                "855bd9540073d9f020b9b77ad5866ea3ea74ca570ea3fac486da8676f0eb6933", // b9145
            },
            [LlamaCpp.LinuxArm64Executable] = new[]
            {
                "8e06c0717c01dc575796c9063564ebf3655898a294472ee823eda4ffbbbbf272", // b13866 (current download URL)
                "388dd4faecdf9da184a4820a99dbf3f945e733673925a59762235301be621dbd", // b13801
                "52253a7cef94dafcf34c7e7516231ac98a82b14b6805924f0b6fe0ebd16825b8", // b13580
                "047d408e09c67e1479608dca3bbc0f6a37eb1e8ebc9ef836fa1d6131d15a60e9", // b13494
                "1c47ecb8eb76d1610da91fe3764424f7b693c61bacc356e11e8793574b8d8164", // b13269
                "b1aed91e979b545f1c2698b6a803f1dd552a62cbe2944c29a9559b8c9ad2d140", // b12977
                "c54f840cd186845aee07a676c98f6f7854424d29332bb581bba03a74512752d9", // b12675
                "04c6cea1d90bcbad312270d76a7eeb7be088d2a91a353cead218b0ed4b77cfcf", // b12360
                "4eafcc5400649f84beefbdc396f55286f4808df894104a7bb7885888cd462b63", // b12110
                "68e499efa596b06c8a5db05298291892b978093600313dbc6cb68b31cb0f275a", // b11968
                "7fa45323bb0df00ee7262cd5d641c67ed04926fe3119bdf5b326e07e21a22c18", // b11553
                "032ed1a8833ce31fab084d2a9c0e07745f8f88d7494cc726856bd71f00cd0269", // b11425
                "feaaa4a94c8e154ce5d9ab1ad96b418e2bcd50d2b13b0ab83bc5b57c8f938efb", // b11149
                "4b44bc06a662c3fdc20a7b8f7ad887a8869fbb4b62d9a8e2d274eca6b5b8bf5e", // b11070
                "50ce1afaa23ad46f83cf1522b8b88ce90fe21f9bcafcfaacde1303fc34915805", // b10840
                "ef54bfa150a9ca9d0a6dc018a64abb37f34abce1057f896a26aaef6ec54e22cd", // b10760
                "0535902f7db6f4d0c4bfa7df65f4e773ba3be34b4c4e1e6cf5b7c914f2044954", // b10625
                "32838ffe45a59a54379ef57189dda95f8c98cd05e105f06df23060c6af5237dd", // b10507
                "2812284b1630b7789ae681a776e07e1a2e550c379b0d1d416b33a79115d0cf28", // b10310
                "835a34179cc24fcbfac93f2cefdfc2162382bfac50fe9e6fc3131ed2a58eb221", // b10256
                "f6234f84afbb7f8d4a17c5ae4791e5085abac2e83e7a8382ae45c16293dffd32", // b10216
                "5821258f21db86e876a9b49cb016495ae95383bd452d5a4fcfcb5b9d72195eea", // b10142
                "609672f5a4ba792453ddee51cf34c0a0747e1b9c9f1a6fa83eeba447c066380b", // b10103
                "4aef3d62cb152d60e3e0f534b0176206eb6d1ee055005343bc46a8d1f31cb650", // b10035
                "1dee3bb8d49fb2f29b8d159ffa5618f0fe0485ddcdfd7cf3ce67537f18ef78fb", // b9993
                "9da9cd6bcb62316a3605a909834fd1bfef03a207bae4b120256c3a0a1dc6d090", // b9833
                "628de7902c32c83cd47ac9b01fbf098c6f3c4846c976a6f3677225c75c2c30ab", // b9631
                "95770e0b72f77f1d2e726365dd65dbd720a15b871378f77104b2e963edda1a89", // b9297
                "a39b9d8200591e3e16f14b933f97ba0856e464097e0ba79cd3fb101313bdde96", // b9174
            },
            [LlamaCpp.MacOsArm64Executable] = new[]
            {
                "f72e3b8568b4feb24582ab06738f0483492f741310879916a167d5568209b1e7", // b13866 (current download URL)
                "b98ac18a32c1f421253cdf26b304884469a9f40f585d1bab8579544ca3a3108f", // b13801
                "4f93ed7028b726f0df2db407d81621d939c7afff92625abd48ae1bba8f74bed6", // b13269 (identical to b12977)
                "685941b8df982e4e205fd20492f9aaa9418f2d1224ba3d311a686abd0edb0439", // b12675
                "685941b8df982e4e205fd20492f9aaa9418f2d1224ba3d311a686abd0edb0439", // b12360
                "e7e3c60a5e612460d095bfd219047040d6bb9d0b56466aae30a480980b676959", // b12110
                "3d81b7997317e5ffd13ed3ba32436658e0f4067172cea3674b4215b39d4635be", // b11968
                "1bf5602a2be50097c44282a6ecc63234d94ee8f96d39fd45fed6eff4e74b6b41", // b11553
                "6a072f8bf308ea28144476441d25760ee01b84ed102f86be4662d21ace8d72a6", // b11425
                "41df13c126456f8e5fab2057c86a790067a85ea1dfd8fbc0071cc45fbba56262", // b11149
                "4216ddf73348bd30d4ced17e510ee57edf597181ca009635d33a0bf26b33b5d2", // b11070
                "d707b6db4c1397a7383176fba12d339e5b33c7513669d74c8fbc2a76f6979a72", // b10840
                // Identical bytes to b10625 — the macOS ARM64 llama-server is unchanged since then.
                "c32a2010dec561243448447599b7c13789022052ed59a336005758fbacf03639", // b10760
                "c32a2010dec561243448447599b7c13789022052ed59a336005758fbacf03639", // b10625
                "d0878274b8d6bd3c8ea26a78eb66cd1ffd943d007c62b9dff31c8aa99922d713", // b10507
                "02723fc39fbeebd9849ce4c9ca3799649df3cf91f101c2cd56b8756e1db54d28", // b10310
                // Identical bytes to b10216 — the macOS ARM64 llama-server is unchanged since then.
                "ff0e2445d93e2d6305c44cce6386db1020385194261dc184deaf0f37c7148d85", // b10256
                "ff0e2445d93e2d6305c44cce6386db1020385194261dc184deaf0f37c7148d85", // b10216
                "a4998768a70ba2be02617ec9d8773accc2952516f4f5a8f38f621ece54cbf04b", // b10142
                "a4998768a70ba2be02617ec9d8773accc2952516f4f5a8f38f621ece54cbf04b", // b10103
                "af7f9fbdfc9b2187188b646e8b51db121bb90e574c08e510ce4ad0b4ac21c648", // b10035
                "af7f9fbdfc9b2187188b646e8b51db121bb90e574c08e510ce4ad0b4ac21c648", // b9993
                "12df97ffa9d48545e96cd3237a71f78efd1cc0222f971cbd65f7ab57e793b128", // b9833
                "c68b4016e18701e8293e3730a8f13272d8d2d6c10139c8b00421332604b06347", // b9631
                "6dcf6d0ac4df68f51953699a3c0c40d7e18ce6417379fef23d104c017be3bcf1", // b9297
                "1ebdcadd5939620f1cdd9e5d2d6c7ba2902e85301f0f2ba15f51cb5beb8b4fcc", // b9174
                "61b18501af97dce62cb7e1c019981734d7b0e1003122079ac212edaeb86a36e4", // b9145
            },
            [LlamaCpp.MacOsX64Executable] = new[]
            {
                // Identical bytes to b12977 — the macOS x64 llama-server is unchanged since then.
                "83e211eeb61dc75f459b0e0f1b95af286ecf7eca054471201a71f341a6fd618c", // b13171 (current download URL)
                "cd361b0b72ac997347217d92fee1a67adf8a8259c9e5085f0c4c285279c3fb30", // b12675
                "cd361b0b72ac997347217d92fee1a67adf8a8259c9e5085f0c4c285279c3fb30", // b12360
                "55364f57dea886f675fe240eaf2a3efd1700805447b24fef535f33b74a3d8941", // b12110
                "3947d5af3bab3e16b7e32e915a831b91e58d95e971b3dd0a3f67f8c0d07d6dfd", // b11968
                "cdf2d31e4b75714ebad37ffeb8f3d51e9a7be45daa6fd884a6a360abaee04091", // b11553
                "b4b04e4ebd969ad0a920b544c4a7bd8c193861aa20a42d5280c9fdd48b107693", // b11425
                "093b980ef4079cefd543ff1b00cecf264f468b0877a54461ef39d4b5fd0bb471", // b11149
                "1d4fab1d895c8e594bb53909f467e56461be32949118ff706c1b25f5c37b0ac7", // b11070
                "6a8e01dc4a888709308eb30fe8aad78b238ee90c10fd48705c1e2d6113e6f1a7", // b10840
                // Identical bytes to b10625 — the macOS x64 llama-server is unchanged since then.
                "62754700882ef81d9c0511593222a8f70fe46269ddf1e67c399d31fe1ed51107", // b10760
                "62754700882ef81d9c0511593222a8f70fe46269ddf1e67c399d31fe1ed51107", // b10625
                "f3136584b712d052374aa14765bea077721dc886af647228483ce79e2d838964", // b10507
                "721790e96eb2660278d308f8d31a6eece6bc2173f86e33b34b0e7080ee06aa3c", // b10310
                // Identical bytes to b10216 — the macOS x64 llama-server is unchanged since then.
                "58a29482e3273083944d964528a17bc6629ac46d4cf0d152e0fcb6e5c0835e01", // b10256
                "58a29482e3273083944d964528a17bc6629ac46d4cf0d152e0fcb6e5c0835e01", // b10216
                "4abdfa5b9349d4aa5df35ac3f4e86653cedeadc5f18bc81517ea62513e1380ce", // b10142
                "4abdfa5b9349d4aa5df35ac3f4e86653cedeadc5f18bc81517ea62513e1380ce", // b10103
                "500a2155104cff0cf315a68b26c79695050b50e95e2c9361f1d2124b641b60e3", // b10035
                "500a2155104cff0cf315a68b26c79695050b50e95e2c9361f1d2124b641b60e3", // b9993
                "7c1502821385a4fcdf1355b6fcb58729befdb6d199fc3b1fb54b5c838dbe7f5d", // b9833
                "d762020bad249d1c74bb6883b7cee178db8ebb48e1872b626280dd1eebb07c39", // b9631
                "b0af61933b55b1c8b9c2ec2dfb56963fbbe8d107e659305dc2f79b4efc3d3152", // b9297
                "a63265bf5136200b2a8c2f86404151975090a58dae24df934a6054b52348aa1c", // b9174
                "c33c8f47da7d7751cd07c9ab32e77c84b3f5ac56b56299016f62b2d184fe3dfb", // b9145
            },

            // OmniVoice — https://github.com/niksedk/omnivoice.cpp/releases
            // Index 0 must match whatever release OmniVoiceDownloadService.cs is pinned to,
            // otherwise users will be prompted to "update" to the same version they just got.
            [OmniVoice.WindowsCpu] = new[]
            {
                "8e5333b6cd00989613c21d45551ee640437f49fd0925b64dd5851ab8dfe92f65", // omnivoice-2026-12-30 (current download URL)
                "8f7d78f72cfc69c904eb702497a27f9e760dcfff435d8e6acdee34cbf40a39aa", // omnivoice-2026-08-04 (rebuild of the same sources as 2026-08-03)
                "e4e301a9c03db62a3f0d8d15b34584c49407c43f3e59dd9eae4a90121ad7f012", // omnivoice-2026-08-03 (upstream sync + ggml bump)
                "ba1606c39987ea541e55db53f8925ed3c4f8301447e4f590aca800ccd52cef52", // omnivoice-2026-06-18 (portable AVX2 baseline, GGML_NATIVE=OFF)
                "4af38bcb264ef34d7d39a7c76af00993e32f731a17253b7e82a9b8a6140a736b", // omnivoice-2026-05-22
                "ea1f0c6032f5a0333103ccffa7d7478c5ee00a35867776c277d717512587766c", // omnivoice-2026-05-17
            },
            [OmniVoice.WindowsVulkan] = new[]
            {
                "45e83182ab8ea58a0332ed98cc0e0c705757a5c114b513c28bd1c5c332fc99f6", // omnivoice-2026-12-30 (current download URL)
                "a0172efa536e230c647ebfe7e0491a9f37be26622f792bcd1ff247310af9558b", // omnivoice-2026-08-04 (rebuild of the same sources as 2026-08-03)
                "f2123650b1f17a8b2cb9c8b8ff25b0cbc5a9064cb359294f1c0da6ac5246d4d3", // omnivoice-2026-08-03 (upstream sync + ggml bump)
                "0f1e33fe67c78835991ccd787da68d265142f07e95f17b1c0b89e4d0c1fc6811", // omnivoice-2026-06-18 (portable AVX2 baseline, GGML_NATIVE=OFF)
                "ff90f8eb8c36ea64d46bd1d245e109ef80cadf234417bdc2c78b7420ab8f9a43", // omnivoice-2026-05-22
                "b461b8535892b3e6979aec79eff4d6a0109a31184008b778b6848d7d36ea9901", // omnivoice-2026-05-17
            },
            [OmniVoice.WindowsCuda] = new[]
            {
                "b7b4ec58bdff5879afb4374f37ee0f2b04e4dc4c07955f79c7e29426d83449c9", // omnivoice-2026-12-30 (current download URL)
                "02042cedf07e43915c24ddd14f4989648e334e0270cada8ff8074f39fa91209a", // omnivoice-2026-08-04 (bundles the CUDA redistributables cudart64_12/cublas64_12/cublasLt64_12; fixes #13196)
                "7cc4ab9f4bec88468747e9e2f049ea6392a52d79da37e25504460de4b868c800", // omnivoice-2026-08-03 (adds Pascal sm_61 + Volta sm_70 kernels; fixes #13061 no-kernel-image crash)
                "1d3109d67e4a3e3e83bce83791fa4af5c825f2fd60806593fda0539091bf49e6", // omnivoice-2026-06-18 (portable AVX2 baseline, GGML_NATIVE=OFF; fixes #11677 illegal-instruction crash)
                "735d5672507b3796138cecabcde6512e6a1e60bc9e6e86efd0fa6ce13a361fa1", // omnivoice-2026-05-22
                "79308e79bb47df9f2bd2d31c6a60fe5672b74f43c3caf9b0a09566408894789e", // omnivoice-2026-05-17
            },
            [OmniVoice.MacOs] = new[]
            {
                "46c534d938f62e4004fcc1394a7511ad2035b38e8704719831860bd71a272484", // omnivoice-2026-12-30 (current download URL)
                "d398d77684277824d5ff83e252fc9b7c518563b930a1dd717afc540f71100c00", // omnivoice-2026-08-04 (rebuild of the same sources as 2026-08-03)
                "54888cc0ab4c30be4a0393406ce0d6642d8dae6d8f1eed13ad9cf849a615c26d", // omnivoice-2026-08-03 (upstream sync + ggml bump)
                "1063bf7f481bf1ecd296ba480a5655c68d12f392794504916fa542a2792da903", // omnivoice-2026-06-18
                "d5ce6807adc50e6e1f1f92235828bad7c139c50042090a5361d0506e069ad1ba", // omnivoice-2026-05-22 (RPATH fix)
                "bbe354cdf8995641074c46d02d7f8b9353fa4803452cb45a762de10e899aca8e", // omnivoice-2026-05-17
            },
            [OmniVoice.LinuxX64] = new[]
            {
                "a456d39fdbb08ab5c276cfa8fd7681961e83590ef7bf75d0c68d0097d49057b9", // omnivoice-2026-12-30 (current download URL)
                "cc063f669a742a443866611b3f752528693e1426cf4dec0c023c1ccda86e5966", // omnivoice-2026-08-04 (rebuild of the same sources as 2026-08-03)
                "1d4898fab4d4cd8fef2331d1cc70ff98f5abce13cd1062e11ddf45e05ab7ba82", // omnivoice-2026-08-03 (upstream sync + ggml bump)
                "698156714d03fadc503e4ebe01e47295b47c64df6d6496df48ed6c4128147214", // omnivoice-2026-06-18 (portable AVX2 baseline, GGML_NATIVE=OFF)
                "c8eec5e66b362ddd3504658021a890a8acd4d2c092ba51a847fce1e80f4807e9", // omnivoice-2026-05-22 (RPATH fix)
                "198046721ebcbe49ded959fd832ec4a091d899be49e2a26b549723e32b82daba", // omnivoice-2026-05-17
            },
            [OmniVoice.LinuxArm64] = new[]
            {
                "1d7dcf7d4f67e9fd6f3448fbb1d0d78f75de48d1fa468ef1bcdd16e2b8f91c77", // omnivoice-2026-12-30 (current download URL)
                "ca193e791973bb0016703e3b1798d1dea049cafcdb2ad8abd05ee99c14285b02", // omnivoice-2026-08-04 (rebuild of the same sources as 2026-08-03)
                "95ea0aafb123ba6210ba29e6942eaa28c57924af9d63a3f218d65a7d3f4a28c4", // omnivoice-2026-08-03 (upstream sync + ggml bump)
                "7ad6a7ca9484b14b4b1ec25fdec4e67b2750d7a27b86d5937676f143aa95eaeb", // omnivoice-2026-06-18
                "a46029c360398fc8775d6a4d703df158fa6f3ee6576e6efd3be0b7be424e5276", // omnivoice-2026-05-22 (RPATH fix)
                "3802d4136a6ffdc37cce72b286ab7c17422d55964fec13d4e3eb36f26e6ae1fe", // omnivoice-2026-05-17
            },
            [OmniVoice.Voices] = new[]
            {
                "5d252eb78e8f4891279a36fa5127ea5ab80be35057eeaa5fadb49baeacd0c773", // omnivoice-2026-12-30 (current download URL — byte-identical since 2026-06-18; support-files/omnivoice-26-06 copy)
            },

            // Qwen3 TTS — https://github.com/niksedk/qwen3-tts.cpp/releases
            // Index 0 must match whatever release Qwen3TtsCppDownloadService.cs is pinned to,
            // otherwise users will be prompted to "update" to the same version they just got.
            [Qwen3TtsCpp.WindowsVulkan] = new[]
            {
                "13d07b7b0f784c5e663594b3fb65ea7b4d5bd8c56f395d976ffc794c56456299", // v0.4.7 (current download URL)
                "08fad701e80340e6b073f292303a0242589260672f341c459572fe3a20742941", // v0.4.6
                "84bc6bfa5edeadecf969acc00f5798b12eb33a3c0b884143eafb942c2b0f6dd1", // v0.4.5
                "697b4871b803172ef2d30682e099008c646591e59835e655c598d275163723c8", // v0.4.4
                "42dff2cb2e921a337c588e5331b5ea963b777751303729a66bf0124be242297d", // v0.4.3
            },
            [Qwen3TtsCpp.WindowsCpu] = new[]
            {
                "5e2aa928a5a1f87a32dfc63c6538f18835fe4624a8fabe955b64687dbc7e676c", // v0.4.7 (current download URL)
                "df785c1cf96a7e960a91f98e589d602b387dbada8d441ab0825efba190498377", // v0.4.6
                "9018c49f4d154ac0b1a0bc946a0689a75a6d1383c788ef4e70760609124f58c4", // v0.4.5
                "e09875f4d329b1c7623af2e7ea5fae2c838c1bd880712415220323f969370975", // v0.4.4
                "afa9fef938ddd8d22a0f5c955b5c3a2e402f49a6d1ddc587da2d07d6993f4120", // v0.4.3
            },
            [Qwen3TtsCpp.WindowsCuda] = new[]
            {
                "7429910a9f6f8ce78d8d2df4c9a9e73e74d0ae6293ec76e03432701253699513", // v0.4.7 (current download URL)
                "e2897a1910781f8ad789d75c498fbcaea4fb0e619a1c92a6b1dbc648fba78c1e", // v0.4.6
                "e4a3f185cd5952ac9e9a092a2b490fdd3088d070681db46d98c5e2d6cd8303b1", // v0.4.5
                "cb53effe905d05e60e61f8dcadda00544d6d427d567be017c7ed4bea2148acb2", // v0.4.4
            },
            [Qwen3TtsCpp.MacOs] = new[]
            {
                "c1d30ddf77c46eadccd2994e8d3b530a16ac8a840c05d0b7f72b3b372b462eb9", // v0.4.7 (current download URL)
                "ec98eaa8613310b77142530f0f7a29070b8995f28a53a9a9ca947ee69f6af374", // v0.4.6
                "95421febb5bf04d1807e1bd6a56cf47e9b8ce2a421922a9e13103771b0fbfa6c", // v0.4.5
                "faecc2b93d9586f8d7bdf2601343c5a14f8d6bd2546578ed2559a0e2d191412c", // v0.4.4
                "625f32817ff9e5cacea48db24ad8ae1149406e382a7e58068fc87182238baa07", // v0.4.3
            },
            [Qwen3TtsCpp.LinuxX64] = new[]
            {
                "688399e9fdefec7f62dc4f712fb74fb8a711ceab3cda8be3c2ed48070cd075bb", // v0.4.7 (current download URL)
                "ad0ad2aa49534c88b71bf8a4c9ef7ded5d663cb80658f49d4f723bae8ab8ee03", // v0.4.6
                "cb5d3f137394688bd985835a45fd0fadabff4f450091f61f0a96423c0a21471a", // v0.4.5
                "c9ecec169ebed93909ac72b65e0acbb8958047f08c8b9cf4f5d07d0e3bfc2844", // v0.4.4
                "4456b19fa62ac52c6ef6302f36effc1336d559be0fde200222be302746dd2579", // v0.4.3
            },
            [Qwen3TtsCpp.LinuxArm64] = new[]
            {
                "9bed651a5b40bd5fa51ae11c4d77c2c7044e79d644db3487ed0174b6e85d1977", // v0.4.7 (current download URL)
                "60bd97d3c7008fdb093238296c1f801ee011fabccdf224f47d9e3e39ba0c2030", // v0.4.6
                "30d9e1ed411a67d300eb72ae8c7069e344aa662c1cc10d41b0b37e2ca558b84b", // v0.4.5
                "bba376f4ead8356a496a48d37572e6c56d66161d52026f502e74afd050654f41", // v0.4.4
                "3e9bdc9d176ea13a109d8e8a813009e110df003a988d10dc317e58572517d014", // v0.4.3
            },
            [Qwen3TtsCpp.Voices] = new[]
            {
                "8935dcb18c71fe261e95c0e7c8e4f6cbca153c76109bb946ba4dfe1f115fcada", // qwen3-tts-cpp-2026-5 (current download URL) — voices.zip with real transcripts
                "ace389f8326e23dc65c22c081d13efb28b9ee5a78e8586bc259d1148f7346e05", // qwen3-tts-cpp-2026-4
            },

            // Qwen3 TTS (CrispASR): CustomVoiceTalker is intentionally absent — its hash hasn't
            // been verified locally. VerifyFile skips when GetLatestKnownHash returns null, so
            // the download still works; integrity check just doesn't gate it yet.
            [Qwen3TtsCrispAsr.VoiceDesignTalker] = new[]
            {
                "ce9c6d69146891f7854ac46be3bf4e40f803fbebbfe7cdbd12ae3a4b24777295", // qwen3-tts-12hz-1.7b-voicedesign-q8_0.gguf
            },
            // HF LFS oid (= SHA-256) for cstr/qwen3-tts-1.7b-base-GGUF.
            [Qwen3TtsCrispAsr.BaseTalker] = new[]
            {
                "bbb93ab1f4a3f771f94fc6f68404b2b969bdf3b14c6303473dbf64c63011520d", // qwen3-tts-12hz-1.7b-base-q8_0.gguf
            },
            [Qwen3TtsCrispAsr.Codec] = new[]
            {
                "70dc95dbfdd9aa5d9d406236ff771d061bf17b0cda02a72513953355606e719b", // qwen3-tts-tokenizer-12hz.gguf
            },

            // VibeVoice (CrispASR) — cstr/vibevoice-1.5b-GGUF on HuggingFace.
            // Hashes are HF LFS oid (= SHA-256). Q8_0/Q4_K re-uploaded upstream 2026-07-03 (full-precision
            // diffusion head); F16 unchanged.
            [VibeVoiceCrispAsr.TalkerQ4K] = new[]
            {
                "7c10b41322d43b423930af8076fa1f23af4f1fad4b0972c2a80e39c38e122f34", // vibevoice-1.5b-tts-q4_k.gguf
            },
            [VibeVoiceCrispAsr.TalkerQ8_0] = new[]
            {
                "b52e2e2559c399fdbe7c5e221f05cdb7f1da2dd98e157394d2ca8c1c4801801f", // vibevoice-1.5b-tts-q8_0.gguf
            },
            [VibeVoiceCrispAsr.TalkerF16] = new[]
            {
                "64dface8a1080ae268191286ebd8033c18184af0ab8be6cc36038841bdba1405", // vibevoice-1.5b-tts-f16.gguf
            },

            // IndexTTS (CrispASR) — cstr/indextts-1.5-GGUF on HuggingFace.
            // Q8_0 and codec verified by local sha256sum; Q4_K and F16 pulled from HF API.
            [IndexTtsCrispAsr.TalkerQ4K] = new[]
            {
                "35a56e7a1c7c49c45586e6eb4b9c55df7711dcb07968f84d43fc7d71e079056e", // indextts-gpt-q4_k.gguf
            },
            [IndexTtsCrispAsr.TalkerQ8_0] = new[]
            {
                "9bd7edbfc9ecf9705ccc7fa08407f88e87fc0a3d7e7b7efc0195a8a335bea4b0", // indextts-gpt-q8_0.gguf
            },
            [IndexTtsCrispAsr.TalkerF16] = new[]
            {
                "37fb043a674feb045424ba2711d8d86a21705d3f85fd43a7bafd73b3ca5e76ce", // indextts-gpt.gguf (F16)
            },
            [IndexTtsCrispAsr.Codec] = new[]
            {
                "fcba9a322d80ef318da8a17c01e8a5e7f299ccdf881c62a43abf62cb3c104268", // indextts-bigvgan.gguf
            },
            [SupertonicCrispAsr.ModelF16] = new[]
            {
                "46d3fed1cfd60bd631cdd9f618426c5c072f92b8fed3b0c3fdedf6e43869ceff", // supertonic3-f16.gguf
            },
            [PocketTtsCrispAsr.EnglishF16] = new[]
            {
                "66d16cef2b59e51003be1a025a8df2fea5f878dcf9434ca72aab5f13a48a2603", // pocket-tts-english-f16.gguf
            },
            [PocketTtsCrispAsr.EnglishQ8_0] = new[]
            {
                "fc80ece425f647b93174860ef279b877e5ad3454bbba3ec4fc76f535942c12c4", // pocket-tts-english-q8_0.gguf
            },
            [PocketTtsCrispAsr.GermanQ8_0] = new[]
            {
                "dfd58f89a443991b2ee538a9e0595a1c41728907a0b086441b0bff99ba7b28c1", // pocket-tts-german-q8_0.gguf
            },
            [PocketTtsCrispAsr.SpanishQ8_0] = new[]
            {
                "9f53d588fc8564f8aa0de2b8f17493a56b834202bf200744b87d3e0cd8c0dd66", // pocket-tts-spanish-q8_0.gguf
            },
            [PocketTtsCrispAsr.ItalianQ8_0] = new[]
            {
                "73c36a7e00779fb45b92ab90f613ffe040ee418408990958e69103e6a5820b98", // pocket-tts-italian-q8_0.gguf
            },
            [PocketTtsCrispAsr.PortugueseQ8_0] = new[]
            {
                "02f28b603e1e3b2a9c6bf51c93688b151203f387f50f09e89fb02329ab787e81", // pocket-tts-portuguese-q8_0.gguf
            },
            [PocketTtsCrispAsr.FrenchQ8_0] = new[]
            {
                "9fe5ca8c8797c03b83ce081124037cfa9970fc5db92972b57def6ef5f3a31cff", // pocket-tts-french_24l-q8_0.gguf
            },

            // dots.tts SOAR weights, from cstr/dots-tts-soar-GGUF.
            [DotsTtsCrispAsr.CoreQ4K] = new[]
            {
                "9f6bb49d456df154083fa21244657e7a7aa1c775d94bb24edec6977e68b7cb95", // dots-tts-soar-q4_k.gguf
            },
            [DotsTtsCrispAsr.CoreQ8_0] = new[]
            {
                "d13578498e54c77fde118ce2541903e4c38f595ed1aea26b55d89f87dfb11bba", // dots-tts-soar-q8_0.gguf
            },
            [DotsTtsCrispAsr.CoreF16] = new[]
            {
                "9811ab16ac4ecc6cb42bdd9e031cbade42b1eb50c6ff920bd1f1e9621fb44988", // dots-tts-soar-f16.gguf
            },
            [DotsTtsCrispAsr.Vocoder] = new[]
            {
                "10e9990e126165d9eac1a6e90178296b46ae039230d2d18d650336ad627ccec7", // dots-tts-soar-vocoder-f16.gguf
            },
            [DotsTtsCrispAsr.SpeakerEncoder] = new[]
            {
                "6f6d41f1394273b0da5a7a9be8f15f0e59d3b4d5983cab7d1fac08630b912e7f", // dots-tts-soar-spk-f16.gguf
            },

            // Confucius4-TTS weights, from cstr/confucius4-tts-GGUF. Q8_0 pair, vocoder and w2v
            // confirmed by local sha256sum of the downloaded files; T2S/S2A F16 are the HF LFS oids.
            [Confucius4TtsCrispAsr.T2sQ8_0] = new[]
            {
                "c1ed6026f8959d6cbc639ae97ef450ed7b1399159af753e69e54c6d7aac5e9e0", // confucius4-tts-t2s-q8_0.gguf
            },
            [Confucius4TtsCrispAsr.T2sF16] = new[]
            {
                "b7dc5fdad32d90f5e303da226b69aa04eafe5331e93be6a0334e47e4ea534691", // confucius4-tts-t2s-f16.gguf
            },
            [Confucius4TtsCrispAsr.S2aQ8_0] = new[]
            {
                "55be5d58d1b7443af01ec7b3b96f347c3978728215346bd162753c36885ca7d3", // confucius4-tts-s2a-q8_0.gguf
            },
            [Confucius4TtsCrispAsr.S2aF16] = new[]
            {
                "ea259809ebafdff7bf7fd3955b68e0d0722a0ad792b8428d48fbfbdd1e361d0d", // confucius4-tts-s2a-f16.gguf
            },
            [Confucius4TtsCrispAsr.Vocoder] = new[]
            {
                "353d37d41f01152796e3a3b21d3740b0e38d7b0ba486a8df82744028d69dae69", // confucius4-tts-bigvgan-22k-f16.gguf
            },
            [Confucius4TtsCrispAsr.W2v] = new[]
            {
                "02ea34b6a0bc1f027f9c4325186368ddac8d51ded3dc6a90f565dce90a26c0ac", // confucius4-tts-w2v-f16.gguf
            },

            // IndexTTS-2.5 weights, from audio-cpp/audio.cpp-gguf. Q8_0 confirmed by local
            // sha256sum of the downloaded file; F16 is the HF LFS oid.
            [IndexTts25AudioCpp.ModelQ8_0] = new[]
            {
                "d1ab7b5c3f5ecf2bcd285753be76c7290b0a54939a76b7c39e8f886f80cf6b5c", // index-tts2_5-q8_0.gguf (rev 6f45df32, 2026-10-19)
                "5e827b2072042e4a1b21ccf24a5cb4f71cb1011403067a0a9b039311d8b38628", // index-tts2_5-q8_0.gguf (before 2026-10-19)
            },
            [IndexTts25AudioCpp.ModelF16] = new[]
            {
                "505f896d83aa5d309a3180e5e72f95a9b192c95930d6d9d534b93c0ca8b42e73", // index-tts2_5-f16.gguf (rev 6f45df32, 2026-10-19)
                "87bed9b82fc8f22119a1a1042332091016c28e37f29b0e93343ccdbfa76ef66a", // index-tts2_5-f16.gguf (before 2026-10-19)
            },

            // Higgs Audio v3 TTS 4B weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [HiggsTtsAudioCpp.ModelQ8_0] = new[]
            {
                "cfa5cc01adcd199dfcf1baf0f610aa474cda83418fd1802aa6defa82d956a0e4", // higgs-audio-v3-tts-4b-q8_0.gguf (rev 6f45df32, 2026-10-19)
                "79746822045b5bf8f9ab2bda87b16cd3f8ea3d9e319cbcf887a87aa1b537a74a", // higgs-audio-v3-tts-4b-q8_0.gguf (before 2026-10-19)
            },
            [HiggsTtsAudioCpp.ModelBf16] = new[]
            {
                "d9fc55bee3e0d1e84eb9ffec779355c870190487bdaa4a2d26b99c1b1f40c12b", // higgs-audio-v3-tts-4b-bf16.gguf (rev 6f45df32, 2026-10-19)
                "2c04410d9ae6af9a48ce989c1b6d7dfaa0320c8e09ff7da8d3e04b8d9b0669dc", // higgs-audio-v3-tts-4b-bf16.gguf (before 2026-10-19)
            },

            // Fish Audio S2 Pro weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [FishTtsAudioCpp.ModelQ8_0] = new[]
            {
                "4f051347079cfb61f9ef2996f67057229e486fefce31374721b5690940dfc34a", // fish-audio-s2-pro-q8_0.gguf (rev 6f45df32, 2026-10-19)
                "4ffc169447b7a26df8bf49e8637adb4000bfa763a22c018b6c03968564259d0b", // fish-audio-s2-pro-q8_0.gguf (before 2026-10-19)
            },
            [FishTtsAudioCpp.ModelBf16] = new[]
            {
                "b938ecf9968fc0a432c04d2b05cc6f729663017d1b1c0a079c90e3c504750447", // fish-audio-s2-pro-bf16.gguf (rev 6f45df32, 2026-10-19)
                "781fdece3ff837838c48f7d5a7b37e37c4d661a6416416ad57fe92fed47d96ff", // fish-audio-s2-pro-bf16.gguf (before 2026-10-19)
            },

            // ACE-Step 1.5 Turbo music weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [AceStepAudioCpp.ModelQ8_0] = new[]
            {
                "1f0015f81c10a1182531e6207c7aeaa060b8cad3470a2f88daa3cb74ed636e63", // ace-step-1.5-turbo-q8_0.gguf (rev 6f45df32, 2026-10-19)
                "cd7bf272588f548d4a253f57483132ef0f8f54a549f26471b09caa72c654270b", // ace-step-1.5-turbo-q8_0.gguf (before 2026-10-19)
            },

            // Sidon v0.1 speech restoration weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [SidonAudioCpp.ModelF32] = new[]
            {
                "5af689683a8142764dd69c956a87455c34f8b685cce90ac4bcb722037bc8e360", // sidon-v0.1-f32.gguf
            },

            // FireRedTTS3-Base weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [FireRedTts3AudioCpp.ModelQ8_0] = new[]
            {
                "936b7c8f717e734d2f4333060c3ff905c0eee03d83d80b0038548a461251aafa", // fireredtts3-base-q8_0.gguf (rev 6f45df32, 2026-10-19)
                "68acd5bce0d87a53bb5b88255c65e19df4cbc6017b4bab0824e96f1e2351c3a7", // fireredtts3-base-q8_0.gguf (before 2026-10-19)
            },
            [FireRedTts3AudioCpp.ModelOrig] = new[]
            {
                "6702457ded13b49ae7c5bfe1e783bb2f88cc06872d4bb11dd4860cc25d04167b", // fireredtts3-base-orig.gguf (rev 6f45df32, 2026-10-19)
                "1af06f341044121ddebb389c1e6e5181a43f65e2591f77c7eda2ca5810e484c8", // fireredtts3-base-orig.gguf (before 2026-10-19)
            },

            // Breeze TTS 2 weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [BreezeTtsAudioCpp.ModelQ8_0] = new[]
            {
                "b17b89b1c21107c44e8d556ab0a856d7acd06bdd0c914e68e0e57f6e33f555a3", // breeze-tts-2-q8_0.gguf (rev 6f45df32, 2026-10-19)
                "0de52d61560f9f6b2dfeca79f9100f8fce0c2b17c52ec30622e23e150df1ad88", // breeze-tts-2-q8_0.gguf (before 2026-10-19)
            },
            [BreezeTtsAudioCpp.ModelBf16] = new[]
            {
                "5620623371e2011e9bb22389f12252d3969061adad139b3cdda6b1473a82a0d5", // breeze-tts-2-bf16.gguf (rev 6f45df32, 2026-10-19)
                "a00c9f678b4c5ae03d1dcd228f636b329352cda200823faef4e01d3bd97c0a89", // breeze-tts-2-bf16.gguf (before 2026-10-19)
            },

            // KugelAudio-0-Open weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [KugelAudioAudioCpp.ModelQ4_K] = new[]
            {
                "38a79cf4ffdcdeed69dc05d6350fc88042f951f952924799f59a0b93bc3895e9", // kugelaudio-0-open-q4_k.gguf
            },
            [KugelAudioAudioCpp.ModelQ8_0] = new[]
            {
                "9cff404eeafed33ac419f855002fa5fc6f6ef719f160b6fe333095b9cfb5be52", // kugelaudio-0-open-q8_0.gguf
            },
            [KugelAudioAudioCpp.ReferenceEncoder] = new[]
            {
                "aec3494983e18c1de073696275e5e6f400d479d05940a17888e57c8aae49baef", // kugelaudio-0-open-acoustic-encoder.safetensors (support-files kugelaudio-encoder-2026-11-15)
            },
            [KugelAudioAudioCpp.ModelSpec] = new[]
            {
                "91179f778880d9364c580fade64814c1e9a65272af15358ee87c84124cc5c923", // kugelaudio-model-spec.json (audio.cpp v0.9.5 model_specs/kugelaudio.json)
            },

            // Voxtral-4B-TTS-2603 weights, from audio-cpp/audio.cpp-gguf (HF LFS oid).
            [VoxtralTtsAudioCpp.ModelQ8_0] = new[]
            {
                "46eca2bfc66c89c415b66995d3544e91dea3320c93765ec0596f5c616354972d", // voxtral-4b-tts-2603-q8_0.gguf
            },
            [VoxtralTtsAudioCpp.ModelBf16] = new[]
            {
                "883f53bc9e54412110649f2725819c2453d871cc0f02d9dde1aaec495960081d", // voxtral-4b-tts-2603-bf16.gguf
            },

            // audio.cpp engine archives we build in SubtitleEdit/support-files
            // (audiocpp-indextts25-2026-12-09). Newest first — index 0 is the pinned release,
            // so anything older prompts an update instead of being treated as current.
            [IndexTts25AudioCpp.EngineMacArm64] = new[]
            {
                "93b7444b7538f8d9b6cd8837c2c1d4cfa5ad614e82f297d3b6f55b218cd33f96", // audiocpp-indextts25-macos-arm64.tar.gz (2026-12-22, upstream v0.9.9 488cdc6f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "f5e2169b7ab665bdd07f1c19bd36a2c4808490a2d25426a1a429351ba2706b2e", // audiocpp-indextts25-macos-arm64.tar.gz (2026-12-14, upstream v0.9.8-mr3-acemusic d6b1e19f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "90e06674e578b83a5a96ca0ffd90faee3ef612cf78b5589e3141ee5428fc4120", // audiocpp-indextts25-macos-arm64.tar.gz (2026-12-09, upstream v0.9.8 423d43fc + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "0caea05b7e855678a0f63fa9f949796f4ac8741385a74ea4ec9dd4d5cedb901a", // audiocpp-indextts25-macos-arm64.tar.gz (2026-11-30, upstream v0.9.7 b913f2e4 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "8cc43b343ddd249c9621a658f0ad697f81455a3e07cb4ef4f88b0c376aaaf3bf", // audiocpp-indextts25-macos-arm64.tar.gz (2026-11-21, upstream v0.9.6 04a37f2e + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "d4f13c80334c32181fc5b49965de1c1b67e854d99a61d0c65328071ce043ea84", // audiocpp-indextts25-macos-arm64.tar.gz (2026-11-15, upstream v0.9.5 61c7838b + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "1073af10aeedad3c3251e6ed74869ec4678b05acb669f607016ffb1921873e65", // audiocpp-indextts25-macos-arm64.tar.gz (2026-11-05, upstream v0.9.4 f7ac446f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "91285cb27a42a67f152d1c52097e7a2b0c5bbf0e654ac94193ace5bf2dac680b", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-28, upstream v0.9.3 41c1f8ff + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "6148393da7d35fbc30762f382357a00e132e98dbbf7e197886f6cb0e15274a6c", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-19, upstream v0.9.2-drama3-base-small 50749561 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "fb88d4e3b1985fc56f3c4112a53b6e35ba115c689d7d3db1588b7e77e123c099", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-16b, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "fcc138881e64bcee5c4d130d87a2ff6ec89b7c951d26f84d705eccef415955d6", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-16, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "a1481228f53e4b2e9cd765894fdffdfebaec559eca0b03a1e61c0edfe50c212c", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-13, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "29f75844449b9e41afeb41e77d2dc7e4136dd950f93d85bd16903ded8a86c470", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-08b, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon)
                "6b4fc8a20f1a9e4986cce074a3c69343d5096b7b571f59c566de26e3f606defc", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-08, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "4ac231614a13a5e9c50900b7f43c6e85c9ae451077139e79612370ade84c3de9", // audiocpp-indextts25-macos-arm64.tar.gz (2026-10-04, upstream main d3ab9df2 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "a3b613afb759d63e98d6fd3404f248b1a91cdf8724e51ca17b3bd57f34b3f5a5", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-30, upstream v0.9.0 795c45fb + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "09b2a34feb9328850b3916a74b24c50e5a5d51cd562e7a2bf0b94ff293101e71", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-25, upstream v0.8.2-audio8-perf-hotfix ac16661d + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "011eeafcef75a6fe88577e997544fb52efcbe1081b83062c1fe5c613e8954750", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-17b, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "fa5b4a9d6ee70475539cd463ec006485401fc640364b32cb9528fe31a5031e91", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-17, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "9c710294a00f9f6b34377de909f511fa8648e85c00a7591062a85559613874a6", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-06, upstream main b0757573 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "97586f22f059c64e5c566064361ce14a21f5d45b72b7cc5c5a81c6743ac29fe8", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-05, upstream main a8fccb47 + Higgs #454 tail fix + higgs_audio_tts + fish_audio)
                "54697920bdbc009d15a9e23a205c366e9137cf206258e0c97c8536ce6a2e78f7", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-04, upstream main ad4bd574 + higgs_audio_tts + fish_audio)
                "b9fe7380a54f4c3021061448dbb2eefc2d6248cd82f4bad7eae4201571d4070d", // audiocpp-indextts25-macos-arm64.tar.gz (2026-09-01, upstream v0.7.1 + higgs_audio_tts + fish_audio)
                "9b8d3e5be13e97a80964356be090c684f555ea41bc02583fc4ea5d82d1a42cdc", // audiocpp-indextts25-macos-arm64.tar.gz (2026-08-18)
                "7c23622c3d7d75efe3cec61fff542aab0de5c37a8bdef2be23c55b83cfba967a", // audiocpp-indextts25-macos-arm64.tar.gz (2026-08-16-r4)
            },
            [IndexTts25AudioCpp.EngineWindowsCpu] = new[]
            {
                "5033b5f4860c653bbeb06c6e63770b683dfd8901a0f2b0acd0b1b1c953dfe275", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-12-22, upstream v0.9.9 488cdc6f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "35cded35f79e3268d6db2c9e7e95cab7820c69aa4bb3ad5a079cd0b91e6da7d6", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-12-14, upstream v0.9.8-mr3-acemusic d6b1e19f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "774af8c93731d4b072b81668291a2c63628a7f9dcb116f7f976bf5c1708fc06a", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-12-09, upstream v0.9.8 423d43fc + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "9316ce14ac95e0178bcac1680df109ac3543461cd5d06ee4ccd810cf653d9b36", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-11-30, upstream v0.9.7 b913f2e4 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "4b00287c895041204cea23b44ee48ff4e0d7e0023de9024cd229370239a98dd1", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-11-21, upstream v0.9.6 04a37f2e + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "c47d0d360697ce204c64239af8f764f3388ed11ba6ee151d41ad24bc4c66e96d", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-11-15, upstream v0.9.5 61c7838b + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "0eb04e64b47b2b40b720ca3e7d48b2096000a931ee737d23cf0df737477e0720", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-11-05, upstream v0.9.4 f7ac446f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "880983098de1a2fad3032571e554fb41d2b540d1f630b4d423db1ee22030f531", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-28, upstream v0.9.3 41c1f8ff + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "115ade8db6e215245b0e6eafbc977acd132c3b1d93cca04467203d4480ad6957", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-19, upstream v0.9.2-drama3-base-small 50749561 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "7001cc8fb3da2654f7c92a4e985f1123b033cb57cd8748309017b53e3f016045", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-16b, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "f6c0403a574c59322db0fb6377bc58e0569e89aa8cdcb8e63059ce409c2e4a8f", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-16, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "2d5d3ffdb9e95c816f214ecdfdb40697ccce8d24dfd742befc05ac79fde93daf", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-13, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "96a43e292dd761e02e7e42f579c5f7f72a86c98603db94ade3772aea960666c7", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-08b, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon)
                "6e4545c005948a249f1d737759ac70dba5d886c2bc274bb50cea7828b2be7c00", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-08, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "0ef62caffc352d5c3f42474223ccddd4bd6dc1e6841155d8d3e3175c3c03d1bd", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-10-04, upstream main d3ab9df2 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "647f7c0052cd6fb757d818c590ec6803a501d8438443bbe768cfb34a89bfbe78", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-30, upstream v0.9.0 795c45fb + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "b2930df587f356ffc54fc8009f2cd3b9dafede0053af0f39184c70f582cb17a9", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-25, upstream v0.8.2-audio8-perf-hotfix ac16661d + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "8381ce0ed02e66b4f31a221eb97c8fa43775c9ca0001881a04abed3938c3b167", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-17b, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "52933de276d9c518b87f29c8045899c934b18b9d3c24b7a94772709662c2e7a1", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-17, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "6a1ca661819eaa68cc7f48af490da2afd46c3f56df8d8c59b6738dcbe3c32907", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-06, upstream main b0757573 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "9455171707020cb8a8122f1589d39538405d2736af9b50ce812e1dedf97598d4", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-05, upstream main a8fccb47 + Higgs #454 tail fix + higgs_audio_tts + fish_audio)
                "19e91cd7164a44c1ebf6e0f63283865af470b249ea642287309200c3beae5958", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-04, upstream main ad4bd574 + higgs_audio_tts + fish_audio)
                "f4bbf0a5fa5e263abf05aa1e2597b9f4e36055ca1d0a6243a959734f912e9d15", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-09-01, upstream v0.7.1 + higgs_audio_tts + fish_audio)
                "7ab8239cd64b87a0dbf072dbbd252361018e21697369c2a6ecbb9df9887d9381", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-08-18)
                "6b843f9cb5ae8e35f5928a4b49ba95419b3083c6c478e0a5006efe9679f25a72", // audiocpp-indextts25-windows-x86_64-cpu.zip (2026-08-16-r4)
            },
            [IndexTts25AudioCpp.EngineWindowsVulkan] = new[]
            {
                "1b13e8487ae9dd7e016acb752aa05f87e3d060c161564b2eb064e2c08b775efe", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-12-22, upstream v0.9.9 488cdc6f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "62769001ed931fd93b221c73404a5cc03ae54a9697ef118f7da8d28537067ef1", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-12-14, upstream v0.9.8-mr3-acemusic d6b1e19f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "d353e9a75a9456b05ee70a57126ef4ab62cd9c1cf9beb79c12d478166d513275", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-12-09, upstream v0.9.8 423d43fc + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "c22cdc2072026cc08ed977699112e5016806bdccaceb8efa6ea7a3f90702d1db", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-11-30, upstream v0.9.7 b913f2e4 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "f3351445f929a9fe59f01d95b0ce5b59c504a90f12832a3d837f01a2dbf18d47", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-11-21, upstream v0.9.6 04a37f2e + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "4be74aeb06df28404a8539b000759d87630eb9ed331cc6b2a4f8c6d67555eb58", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-11-15, upstream v0.9.5 61c7838b + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "b291e630839759545e20ee077a6b01926db549fdbaa3cf83e65ece68ad520df0", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-11-05, upstream v0.9.4 f7ac446f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "d1cdda73de332092e37c77277aee18e4a06e92cd845f07c8134ed3d0cac64f3e", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-28, upstream v0.9.3 41c1f8ff + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "54a7a09a64d311586efe292803493f54850825a2534c0f009c52092fae938da6", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-19, upstream v0.9.2-drama3-base-small 50749561 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "dc4614c369673812818c1927bdca4ae9e17d5d09a7ee74080588eb602a3f388a", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-16b, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "ba0d5f83519ef2bc4ef47d3e0d09b242938c956297ad059e8f844931e7b878dc", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-16, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "d79517505418d4cbdf0d1d266a99cb983515920ec81b45891c50abe6a8202a48", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-13, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "23c7aabf2df7b3c8513e3b39f9fb7069007a7a0ac12ac0982bc984754f475ba1", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-08b, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon)
                "7c47845bcadaa007ec2b77c15b95a55b09f183a1f4afe60633ae8dabb6bd957e", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-08, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "c1ab6720ef637afd79467d39384411a8aea7a869cc0a4527e56a6ed1590cd5ba", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-10-04, upstream main d3ab9df2 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "2b965374f8ed68086492435677c8fe52852abae7f8af5b4965a76ac882417051", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-30, upstream v0.9.0 795c45fb + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "7e82dbb2eddbd5eafa84c4f10c584e36722d86ededff008687b7197d26b761b2", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-25, upstream v0.8.2-audio8-perf-hotfix ac16661d + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "9d0dcfb39befea36847a7a3c9e88abe0f39fe4e63c86ee9a8d0202c22a633d17", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-17b, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "1c0286570d0632b9789d2ddb4e70d9961925528ef3b4496a907534f75c468755", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-17, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "4f5e1bef273404021b5ea0f270798fe36368d536dcc433d8bec75ac803c6b7fa", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-06, upstream main b0757573 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "95e1be5d681d8d02f32f4bf5ee9b9b89854f321de89b687bd8159e2f5a61ccbc", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-05, upstream main a8fccb47 + Higgs #454 tail fix + higgs_audio_tts + fish_audio)
                "99890ad2458e225b86dc70a9a1c734164380ca08d9e769a8e1956d6620a3d1b0", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-04, upstream main ad4bd574 + higgs_audio_tts + fish_audio)
                "e67342b0b6953f268030da3c0d382498897e72dff8de729aab3680e7ed2dbd0d", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-09-01, upstream v0.7.1 + higgs_audio_tts + fish_audio)
                "f8a265995037c143db13255d4035fe2381e5226546d1c2e9aefc03fdf32f5204", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-08-18)
                "25452a065fa525831436d9934d0e4196d1078f780ff32ac5cd74edb0112d556e", // audiocpp-indextts25-windows-x86_64-vulkan.zip (2026-08-16-r4)
            },
            [IndexTts25AudioCpp.EngineWindowsCuda] = new[]
            {
                "a7ee50abed2f930a9217bb0eb426e2a44977144911a814a65382582791a82409", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-12-22, upstream v0.9.9 488cdc6f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "ad216cd48cc96448f1d6aa2854b6f9250e4c568de7efc56d10d21deb791c46d6", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-12-14, upstream v0.9.8-mr3-acemusic d6b1e19f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "823aad63f2408b5a16ca21f926a86a79a4fdbfd78757906b6e4e1ad2b911fafd", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-12-09, upstream v0.9.8 423d43fc + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "da967dc611e874dc6b275a8e4b757555d9b5acaef682387bd2a698403ea56e60", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-11-30, upstream v0.9.7 b913f2e4 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "1b0e0d34ef33e188fa688d057aee79582471614955c48b2b78a353c4a334ae35", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-11-21, upstream v0.9.6 04a37f2e + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "b19246bb6562a9e2f3d21ccfe74cfbca4f32d28ef9d20b1f368b88346214afba", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-11-15, upstream v0.9.5 61c7838b + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "113b97aee3702bb8bf7584967bb8cc1fc48ba700274dff33292d1cf6ad9fe7d7", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-11-05, upstream v0.9.4 f7ac446f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "ca10b7073c2818b53feb5a47fa956ada89ee88dab1553111a52655209a319ed5", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-28, upstream v0.9.3 41c1f8ff + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "b29730bd79a176453cf72d571411892fa05bc5ce531c4830fb78fd31fed7e80b", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-19, upstream v0.9.2-drama3-base-small 50749561 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "25ad9d61f6f3a8ab0de2a9a354950898a2f2e85e7af1ed550f66c290ce4443bd", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-16b, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "ad3fdb88027c96852810c51b346bc6ce9cce8c982fadbb512a9b184b2e398b22", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-16, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "bcb0cc492fedb356398ca1a10708ca92ec4e5f8cbda439b6eee40c5ad820b0a4", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-13, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "6b6544b231449b44cb94ef5319b64601abd7d0b32105b3e62b7af1a4c8ad34dd", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-08b, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon)
                "29990fbd2f74241005cbdc2568cbf523dd32a0cd1361bf495ece3f2a7d1de106", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-08, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "686733a0f015f9cb38f724aaa539233e5df50ccfd28a10ef0e9aca4daac8d2c0", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-10-04, upstream main d3ab9df2 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "2de77f11a93e98a92fc412f2bad11f4480922d563776e3c2770b70222862ca7b", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-30, upstream v0.9.0 795c45fb + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "df0bceb2dcbfaf5e80d6cc118fde1f16e84dae8a5962c54276112c52ad710a81", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-25, upstream v0.8.2-audio8-perf-hotfix ac16661d + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "1c89df2714507604664f8d4de28a16ba1ba2d155d0ca4b2aaafa32da0a1c6c14", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-17b, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "753f6a890dcde42095edc141ca3ae854853e01d9aa325fd892ccdd029ce5fe32", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-17, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "722545859b460e8959792798c37f0503fb6d86d616d78ba8f178249b3af2fecc", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-06, upstream main b0757573 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "9ffa37e2244e84d21ecda0c23aa7986a6af9a702a21d74ab9196e810bd8159b1", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-05, upstream main a8fccb47 + Higgs #454 tail fix + higgs_audio_tts + fish_audio)
                "3ab763e9b79b1487fddfd914883418b2b716591f3e0c1a48785fae0a712414c1", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-04, upstream main ad4bd574 + higgs_audio_tts + fish_audio)
                "408f40079277e48974389ce2bbe941b8a2a93f799ee07fdee37642b978208f41", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-09-01, upstream v0.7.1 + higgs_audio_tts + fish_audio)
                "8b18e790a2a60503af58ee427c86bf388124daac2a6a9aa48ba21eb587548fca", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-08-18)
                "af3c6c105ae08951d5cf48ffb0b4dc622831e2794b58dd682f23aeeef2724374", // audiocpp-indextts25-windows-x86_64-cuda.zip (2026-08-16-r4)
            },
            [IndexTts25AudioCpp.EngineLinuxCpu] = new[]
            {
                "247c27992207bc3e572130f92fed0ff480723683c513cd554bcc4495d0a27791", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-12-22, upstream v0.9.9 488cdc6f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "cba1bda7cc8d92d41f4957f8eed68a4c5f7a3ae4e21cf7e2354fda426a8e4cad", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-12-14, upstream v0.9.8-mr3-acemusic d6b1e19f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "e98804fcb700510bd4b3df62ba8d1b822d73d8faffc09ff73932b6f15444893d", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-12-09, upstream v0.9.8 423d43fc + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "2ff161124e47e8b69dc521111225f71f4988f56ec3bc77f5bb91e8bccb97c420", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-11-30, upstream v0.9.7 b913f2e4 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "f3e9cd13f409d930176c760d71e521952238023f83538d108bfd5f19bb248896", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-11-21, upstream v0.9.6 04a37f2e + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "ab4f5d664e098ee6399caef762ec5683d98598cc82b27b22a9dc92884c4eafe0", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-11-15, upstream v0.9.5 61c7838b + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "bcfc213bad96729106c2a3f6908cef51d13ac42d29a25aa6bfb9dc5da5e84951", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-11-05, upstream v0.9.4 f7ac446f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "5d0e09bbe27b7939df508c403279503540ce4ff46d95f9f886c05427792ac4a9", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-28, upstream v0.9.3 41c1f8ff + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "de2b836a420db137a79a4fc48dda3d5a436cdb8e755b306ffeab7aac738a63e7", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-19, upstream v0.9.2-drama3-base-small 50749561 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "0237f6f7b72503096e77177b699653d53fbe00928870bd1133204a1b6a7d611c", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-16b, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "e09584fc98c0e52aaa8cb79305838d062e0ee4723022ddb3e7406674bfac4ea0", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-16, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "b43a004bf850b6b8b6f58bfdada8d0d38586f5c9b20666e9dc0acec1d0f5d316", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-13, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "f9d6686c63014e2aebb3313fb34a19bd1785a7ba3410cb42c9573c437bbb55f1", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-08b, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon)
                "3e11910f574356c185c5403821ceea5ea740094f84691fb4207252e26edfe0c7", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-08, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "cbc6bf9dbc9751299c9aa9844622ce2e6f88f58cab0f73a6917630119895f651", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-10-04, upstream main d3ab9df2 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "f371549585a42fb498983647eb18ba8d3a24e5a2f085e640c792c2ece23d0e87", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-30, upstream v0.9.0 795c45fb + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "207af659514525cf72b859d643c9eaf4d27f8b17a1d42c44c3b2c708c246131e", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-25, upstream v0.8.2-audio8-perf-hotfix ac16661d + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "867b576f3b6a4dcdd5f279a1dce4b224f94dff5e60ef3de1ebadd356e4e4fbc9", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-17b, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "8ecf2a34bdfc0bbefe7e2540d4adc68a1f498c53b7879ad7da54505c1f3f1b92", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-17, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "13b5b0b2490a1655e90b33166baab2be4e07cc0e317b07d4b055605b5e3a5c87", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-06, upstream main b0757573 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "61df314331118549ca45919392bf18b6b393741d8908e497c2e9b09e45cb0eaf", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-05, upstream main a8fccb47 + Higgs #454 tail fix + higgs_audio_tts + fish_audio)
                "640ba3986d751742ea5ef74e38f5d4e45d097a10f6540491f314baf106a1c465", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-04, upstream main ad4bd574 + higgs_audio_tts + fish_audio)
                "29838ffe5b96ee3850e8c6ea9ed14d964b4144e2fa45a09552b39f404fd8682d", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-09-01, upstream v0.7.1 + higgs_audio_tts + fish_audio)
                "3e0a4ed8eb5eadfbebf6f3b6fb7060326bd3971cc541abe7a2862efeb4f736d1", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-08-18)
                "c9a061f7f0682787ca0b4d0a12f882a027d0db29cb3acbf1dbc9ff0a423ce78a", // audiocpp-indextts25-linux-x86_64.tar.gz (2026-08-16-r4)
            },
            [IndexTts25AudioCpp.EngineLinuxVulkan] = new[]
            {
                "19700b776e3bbf8e775f6fa0a00187c4cad6174484294062e16628038e36f1d4", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-12-22, upstream v0.9.9 488cdc6f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "03f9b2cf78de146a4e5f15782ddbbfb6effc852bd909bba3dc4b3bd168d9cc65", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-12-14, upstream v0.9.8-mr3-acemusic d6b1e19f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "c57845b38a94f819ae189c1822f99170226504ea86bbc61d083f65f16b36f729", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-12-09, upstream v0.9.8 423d43fc + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "3eaabec7b9ca154a1525a7c6b3be870c0da4166584ed10b99ab78d5e13056c09", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-11-30, upstream v0.9.7 b913f2e4 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "6938503d926d9cf9850c74de62f1204ad995812dcfc22c0a13f3d153bc751e33", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-11-21, upstream v0.9.6 04a37f2e + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "566dc666b414f9ffeb8f5e1c42461692571373fdcb58881e6577e7a10ee94468", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-11-15, upstream v0.9.5 61c7838b + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "90594df691e94605d34031257284f75bb55e252bf8b89865e1a816db145b28f2", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-11-05, upstream v0.9.4 f7ac446f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "4757086e0c16c929f1022b137b6c02396c1c4d23a34dddc379abc87ef86b6834", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-28, upstream v0.9.3 41c1f8ff + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "5cb6b602e895374958872ea03bb7c7c08f715b4a293f2fcddfa79d641c8b83eb", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-19, upstream v0.9.2-drama3-base-small 50749561 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "ebf97c7443d5324300406b442298555cd0fedf36036f5b257edf6c11fd5a09d2", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-16b, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "2b1f3734347623b0e4157a9f0ea495ef7f9b3820e06a632dbe0f62f8b8dd9b36", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-16, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "c438fb2def4f83b8bf10260254ba43c4749979227621d5b82b8e445db8392737", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-13, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "45e567e6df3d81ebb465307bf19f3bc782b9a8f8ad50978e7de79c635f658207", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-08b, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon)
                "7106206e6cd72ee6576fc3a2b184d75927d6906dbd2140c0a434fcb3b1946a48", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-08, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "aec391dc5bcd277565e8a600de847014726c32760022aa752687b1250fb976c3", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-10-04, upstream main d3ab9df2 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "78db02818a95e46e0f972806cb25d8cb68e9fa626b06f05599d5c3e9d20d4df9", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-30, upstream v0.9.0 795c45fb + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "065a3dd2bbc0cb73570fb7244234d06607b4195a894d8f800eb9689260774c44", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-25, upstream v0.8.2-audio8-perf-hotfix ac16661d + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "30b869a3c4d62e236b35187f937593a98b19a85f75f572b8e35a22606930c8ea", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-17b, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "f3423ef7ef5b0408b84e59e48708d4183fb6eb6b7e4ef43a52f0af957a9876b1", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-17, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "133d4155df0a6867f69df221335fc84624ba40263b1d0852e4c789e986e56329", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-06, upstream main b0757573 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "06cba9ccc9784bb5c7fe284dd7e76f4965d0f30c5ce1193e48bcb58e6e259592", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-05, upstream main a8fccb47 + Higgs #454 tail fix + higgs_audio_tts + fish_audio)
                "1380909fcb8f3c6e32e249417dc4d99372efff0ba94fa3ce4b7c0d15223caa14", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-04, upstream main ad4bd574 + higgs_audio_tts + fish_audio)
                "c7af9df012bf551e35420f678b85caac2c0a358d050d7ab69b2fbd7e1641cfbc", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-09-01, upstream v0.7.1 + higgs_audio_tts + fish_audio)
                "cf85c85859777082f8c789d177e04316eead0bd25a729badaf0a4139a472f47e", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-08-18)
                "742263d8173030a3e6cf4603eb255791d73ea1c4a7b30c5886402a48ef49ed8d", // audiocpp-indextts25-linux-x86_64-vulkan.tar.gz (2026-08-16-r4)
            },
            [IndexTts25AudioCpp.EngineLinuxCuda] = new[]
            {
                "ac7496e781cfe6dc936de0e6e8f41e7758f7bf1c3f7c19ac8d92bebe638a0a9c", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-12-22, upstream v0.9.9 488cdc6f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "19d63a8625f6e0d7938c33e3e770a69513949b10922e17d1b67011600d6956bb", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-12-14, upstream v0.9.8-mr3-acemusic d6b1e19f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "7d8751d7836f78ee0ecf49d6b75963115ef01fe42ebb8ad6e6ee5e66f90444ff", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-12-09, upstream v0.9.8 423d43fc + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "a74a37758624acf98df19fb3c1c598f7e25e57d5727bf4bcd0af3a8ac0ff3663", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-11-30, upstream v0.9.7 b913f2e4 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "58f08034c53e0c6c5e3efe74e8a14e613eae9094481ebb362e4b8a89435bd0e2", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-11-21, upstream v0.9.6 04a37f2e + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "926e379be1bc32e427c9662ef5a0d18baa18eb8b1b3d36fd4c0723e808b80144", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-11-15, upstream v0.9.5 61c7838b + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "9ac213952eb0fdae2ea2bde2878b8625c85f82a426b07a6065573d88affd2576", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-11-05, upstream v0.9.4 f7ac446f + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "40032c0ece6a1ec7b697319dd8ad749bedc525986d473443fb981cc163017e4d", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-28, upstream v0.9.3 41c1f8ff + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "2353a96166b52a41efff0327b7a384b71bdd4b0a28448517de241a7131477d26", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-19, upstream v0.9.2-drama3-base-small 50749561 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "d52e0091a8d0ef24e47cd532c85016d6cf54205522c4407f095e00eba11e472c", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-16b, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts + voxtral_tts)
                "c7144cd682bed5f5122d3200a897293ab97e44f1e9058c4de4b7398b9cfe9621", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-16, upstream v0.9.2 0097d365 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "2838ccee80719d30de5b53f3acbd11cb00bd9740ef4a029938007d248d68c10a", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-13, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon + breeze_tts)
                "92dff4c562f3842e83b94cf562e79c15e1fafa2239576b0ff62089b74f9f26d1", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-08b, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio + sidon)
                "ef6385905fe3d9d2ae1c9d81e9c70b9afe6a1623782864a4cf726d259fcb4838", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-08, upstream v0.9.1 f04de8ec + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "6f330a710af530490e92590beadc98fad537b2f4e0638b59fa438b3149b58667", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-10-04, upstream main d3ab9df2 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step + kugelaudio)
                "bb54300fe4b84a021196e6b64ab7fac1d05af451d5e25e4dfcdf1a1d3fc02f0c", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-30, upstream v0.9.0 795c45fb + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "de61d65b997d0af7b4501c12ea1fd3fc0bd18d8318b798f6bbe7ac7c91d82330", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-25, upstream v0.8.2-audio8-perf-hotfix ac16661d + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "31117dfbf5b76f8fb64efb09a61288b80e2443b478368f76f15497bae20487ac", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-17b, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3 + ace_step)
                "730aebc923a8675c2e273f7a75620411220a19933192d338ccb654e410290ed6", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-17, upstream v0.8.0 4af14322 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "68e85ab307ce54461fe6d7f088d8483d5a7418fc3ed865973292c39cb0d98706", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-06, upstream main b0757573 + index_tts2 + higgs_audio_tts + fish_audio + fireredtts3)
                "80f200fddcde367693a499fab02169d80ec46215ec54744b3169126cd1adb7ec", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-05, upstream main a8fccb47 + Higgs #454 tail fix + higgs_audio_tts + fish_audio)
                "77becce1f2174f161232fdb0df0b1ba37e6b810e1b951aac178b2092607360ca", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-04, upstream main ad4bd574 + higgs_audio_tts + fish_audio)
                "ad0392bd6ab8d95c9114def0629193650cd21530036a66af39b7f6b8845afc07", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-09-01, upstream v0.7.1 + higgs_audio_tts + fish_audio)
                "03f686900535ce27d15b1377a1009f279d306ce8515fb2515c56aa50906888aa", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-08-18)
                "4d5839e622c532d8bee9f7a9dcde0d40697009fa0698d27ea4142cea19cf0bcf", // audiocpp-indextts25-linux-x86_64-cuda.tar.gz (2026-08-16-r4)
            },

            // Zonos TTS (CrispASR) — Zyphra/ZONOS3-Mini gguf/ at ZonosTtsCrispAsr.RepoRevision.
            // Hashes are HF LFS oid (= SHA-256) pulled from the tree API.
            [ZonosTtsCrispAsr.Backbone] = new[]
            {
                "66fceb6d73a8c30bde80249e4112bb308380ab7f3384fa11c8e4048115e4ceec", // backbone-ptq.gguf
            },
            [ZonosTtsCrispAsr.Codec] = new[]
            {
                "834e5b70b88294afc3c702a478487e0664dcc6b574c16fc6167d72444aabeafd", // zac-keep2.gguf
            },

            // CosyVoice3 (CrispASR) — cstr/cosyvoice3-0.5b-2512-GGUF on HuggingFace.
            // Hashes are HF LFS oid (= SHA-256) pulled from the tree API. Every file is staged
            // by SE, so each gets an integrity check.
            [CosyVoice3CrispAsr.LlmQ4K] = new[]
            {
                "33d899490108bce896c3448bca40ebd994daa125ce0b118e6267f6b84fc09530", // cosyvoice3-llm-q4_k.gguf
            },
            [CosyVoice3CrispAsr.LlmF16] = new[]
            {
                "f13149e1f695d79dcc707de45b3df58ccaf2ab7eba1dad4168ae2c778efe4e67", // cosyvoice3-llm-f16.gguf
            },
            // The RL talkers (upstream llm.rl.pt), uploaded 2026-08-05. Same size as the non-RL
            // pair, so the hash is the only thing that tells a mixed-up download apart.
            [CosyVoice3CrispAsr.LlmRlQ4K] = new[]
            {
                "6f70770750c3f302a6b1732fc9a02d97f33d86aa77282e46237cff3c55510d60", // cosyvoice3-llm-rl-q4_k.gguf
            },
            [CosyVoice3CrispAsr.LlmRlF16] = new[]
            {
                "f7d5ace0dde950dc0f0dd53e347d51e6f4304f8181d6ed657d11288b09ca2497", // cosyvoice3-llm-rl-f16.gguf
            },
            [CosyVoice3CrispAsr.FlowF16] = new[]
            {
                "689566f06437567f764bfb50d3c06461c79bab97914ab8889b735e35498bd5f6", // cosyvoice3-flow-f16.gguf
            },
            [CosyVoice3CrispAsr.HiftF16] = new[]
            {
                "6df249e52901714f30f9bb163ff47cedfa56f6df3385567b657610eeb8b8cfd3", // cosyvoice3-hift-f16.gguf
            },
            [CosyVoice3CrispAsr.S3TokF16] = new[]
            {
                "12d6b5761e9d2efbc905f8b5ddecc6dc34371c928fbbe30cf52d900c0fb27f7e", // cosyvoice3-s3tok-f16.gguf
            },
            [CosyVoice3CrispAsr.CampPlusF16] = new[]
            {
                "f3243551ace3dd0cc73844e2edfd94feea89d2668dad79bcfc9f5800b376c334", // cosyvoice3-campplus-f16.gguf
            },
            [CosyVoice3CrispAsr.VoicesGguf] = new[]
            {
                "73b5cac894d8e715d418d0228d2878ad6e836a809ccb85799ff08ae5f63ac6a2", // cosyvoice3-voices.gguf
            },

            // F5-TTS (CrispASR) — cstr/f5-tts-GGUF on HuggingFace.
            [F5TtsCrispAsr.TalkerF16] = new[]
            {
                "25a4d273048dad072774ff139cf19b96fe442bebda8392c08009d73256cf1e81", // f5-tts-v1-base-f16.gguf
            },

            // VoxCPM2 (CrispASR) — cstr/voxcpm2-GGUF on HuggingFace.
            [VoxCPM2CrispAsr.ModelQ4K] = new[]
            {
                "502efe74f6a59c370b3abf5a3fcfd7c3955ca6c167b411c8aee3977e9e46c079", // voxcpm2-q4_k.gguf
            },
            [VoxCPM2CrispAsr.ModelF16] = new[]
            {
                "08a11148711ca5df89795f0b8c3e8c17ee3aa81982598c1b90f86d52480e4381", // voxcpm2-f16.gguf
            },
            [VoxCPM2CrispAsr.Ref] = new[]
            {
                "9b024ef9a109075aa8ac7219c097a1b1b1bed23d3230b33a902e162c2c10c5f8", // voxcpm2-ref.gguf
            },

            // OmniVoice (CrispASR) — cstr/omnivoice-GGUF on HuggingFace. Only the F16 tokenizer
            // is listed: omnivoice-tokenizer-q8_0.gguf loads, but its encoder tensors cannot be
            // read back as f32, so cloning a reference voice yields noise (see OmniVoiceCrispAsr).
            [OmniVoiceCrispAsr.ModelQ4K] = new[]
            {
                "a1a9c6fcf0253143581ecaa2ab3dd7084abf1378bec7986da3523e358273dda3", // omnivoice-q4_k.gguf
            },
            [OmniVoiceCrispAsr.ModelQ8_0] = new[]
            {
                "9d8835c80d50cce6ba66bed60c31e94836a7f990c40d2e22496c0b6710c98bb5", // omnivoice-q8_0.gguf
            },
            [OmniVoiceCrispAsr.ModelF16] = new[]
            {
                "670592a520713f036c1f10fdaa2839d3fb473144c06a772d7e715f7fb813d666", // omnivoice-f16.gguf
            },
            [OmniVoiceCrispAsr.TokenizerF16] = new[]
            {
                "710ef610e1f2845c6b7333d5432376b24f2d20d2c54a8cec9bc118d183ecea63", // omnivoice-tokenizer-f16.gguf
            },

            // MOSS-TTS (CrispASR) — cstr/moss-tts-v1.5-GGUF on HuggingFace.
            [MossTtsCrispAsr.ModelQ4K] = new[]
            {
                "9e7fb9ed28339be5327dce16f9bd53c67220cbf119a9c767f513d28d1fa80547", // moss-tts-v1.5-q4_k.gguf
            },
            [MossTtsCrispAsr.ModelQ6K] = new[]
            {
                "5004d550a08c6d39aba1efdf72459a9da90b25e67c1ce62d6b08ef3ea22b85e8", // moss-tts-v1.5-q6_k.gguf
            },
            [MossTtsCrispAsr.ModelQ8] = new[]
            {
                "25a69f762ad67b3dee2191b2f3fa8d3fdb3433d6f2938aaae0efc23921408ba4", // moss-tts-v1.5-q8_0.gguf
            },
            [MossTtsCrispAsr.ModelF16] = new[]
            {
                "6da9920aae627b308e8c111a3ab3cbd0456fe79c6e0cec3b49ab92ce8642938a", // moss-tts-v1.5-f16.gguf
            },
            [MossTtsCrispAsr.Codec] = new[]
            {
                "9cb5aa788dfb8fb0d46323898fb8dba57fb85d9c1f615019949c7f00a4bd5382", // moss-tts-v1.5-codec.gguf
            },

            // Kokoro TTS — https://github.com/niksedk/kokoro.cpp/releases
            // Index 0 must match whatever release KokoroTtsCppDownloadService.cs is pinned to.
            [KokoroTtsCpp.Windows] = new[]
            {
                "d3e7242083edbb2a4422abaf726591341e95d9298bbe2bc6ffb692f527847b11", // v0.1.3 (current download URL)
                "560014a5f82ccb2df2dc54b7701adfbad7d23d154783d70530c86a577a9ab918", // v0.1.2
            },
            [KokoroTtsCpp.MacOs] = new[]
            {
                "c346a9601c3865c035b8525e484f2cc0a876ac47148af2af5acbb32b3fe60195", // v0.1.3 (current download URL)
                "39a1b4e15b48b364862ba29cf923507ee759f37d420de42bd41d333cd4dcc0ab", // v0.1.2
            },
            [KokoroTtsCpp.LinuxX64] = new[]
            {
                "6aca91ad1b3fdd54fc703390167a4e1735672eb723b762705437a47e8393d126", // v0.1.3 (current download URL)
                "3383a9154a1d34f227ea4e8a1d5aff5dd60adf4061a3b14bf93e1ad8582eddf9", // v0.1.2
            },
            [KokoroTtsCpp.LinuxArm64] = new[]
            {
                "76e1b7002eb0abb63035b594e4c18dc7ddddac94cfcdc51f029f0dfdb0e86b7e", // v0.1.3 (current download URL)
                "673f49ffd2c0653b195a57f566038c05b2a962defc3e1c9c2664c8306d09352d", // v0.1.2
            },

            // Piper archives from SubtitleEdit/support-files. Index 0 is the active download.
            [Piper.Windows] = new[]
            {
                "812bcb9dff82a1d8515693c2da1705e62e8b9d89cd94cfc538944855b9923982", // 1.9.3
                "8cdbb3c0ecf2b3cd8a278d5687bce498f74e321bb148b5d91d3019336afd37a4", // 1.9.2
                "bf524aad0601aaaa68e63d14fcc8c07646996649f11df37450e859610cc19e61", // 1.8.0-r3
                "6ce21bef25004232bb88b3ca3d2ec3bcf1ff8d0a28da7db6ea36dd15e4ea398d", // 1.8.0-r2
                "1433b59740768c4e02b230b549c0cd27a3a30514e98395c1c9cd51458aa63b41", // 1.8.0
                "f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea", // 2023.11.14-2
            },
            [Piper.LinuxX64] = new[]
            {
                "ee5b6c1a43f33e96d7b60630f6db220f8564813e0662536f5fa420c35e7c0e2c", // 1.9.3
                "6dfb312603198e386df52503ac57038989073eb16e3e63a32f9c5223561428ce", // 1.9.2
                "d88228f74b1e099002d6a8b7ebaa03eb5d55795ace6e498f1a036201bf6dfc13", // 1.8.0-r3
                "6460b42a1c54f5fffa9a2c6a1d12cbaafda1eb61bc3401e9c1e5e00f273b0c10", // 1.8.0-r2
                "f686ebf635e0924102ce135684d3d7d0ecc7d82ec6ce41525439ec1538fcb59f", // 1.8.0
                "a50cb45f355b7af1f6d758c1b360717877ba0a398cc8cbe6d2a7a3a26e225992", // 2023.11.14-2
            },
            [Piper.LinuxArm64] = new[]
            {
                "a871340254feb386be01dd8e91c828c56b221cab1ec9b61636597e339e12b2a9", // 1.9.3
                "39c23791892284ece77b0d7aa2f21c6be981a37d6e19416505d7580bfef90473", // 1.9.2
                "07c98e7bc6c3756e7787ee84aff4f8433436383023c669c07fa451ee0e7d7a4d", // 1.8.0-r3
                "4a98cf33028c73556fa8292bd3341a11995f41dedcb48b78695ef632c24d64ec", // 1.8.0-r2
                "161ed7057e898cc749cab25526c5f209bffec22815513c2c33a47f21a2bb7fe7", // 1.8.0
                "fea0fd2d87c54dbc7078d0f878289f404bd4d6eea6e7444a77835d1537ab88eb", // 2023.11.14-2
            },
            [Piper.MacOs] = new[]
            {
                "a2595d6e5e3a697bd25527ece3055d5d0e19333476f7eddb72fd2746bdadbf08", // 1.9.3
                "3d4cbd25632b999c0b3a47fcb0891140ae3af1be686819553acc9c9ea3aca764", // 1.9.2
                "30d5d2b7e36e735a956ae24e79fc28d3db9f563ac70d18656413ddb49da295e9", // 1.8.0-r3
                "52b8f58f86a6b31b9c4010e66f7c9cb62891403d894e38b1f652fa9ffe18c5fc", // 1.8.0-r2
                "1017ca0e09d7fe0464bfde9ee234cc4cac55ddb1ca4de5e6a25a59b6e6034c05", // 1.8.0
                "ced85c0a3df13945b1e623b878a48fdc2854d5c485b4b67f62857cf551deaf8b", // 2023.11.14-2
            },
            [Piper.MacOsArm64] = new[]
            {
                "b3b71fdabc4972f7eca9d515d3fe71714980390ab4cee76e294fb0f1e6c0e7b4", // 1.9.3
                "72e6279f3205ad0ebddeb76dde2d1f4ab7f4f68b552b364e8d29e8a1108c0a62", // 1.9.2
                "789984069133f9a136d0d1e22e6a93d7ef75077ce7fa8cc208f6545e8c8740b9", // 1.8.0-r3
                "c2f3ebfca7735ed835d770bc8bd978f3c15077b4298dd9a0e580a4091734656e", // 1.8.0-r2
                "675df7e535d18c4eab784fcd1c1e1ef1a9b0b421bc1d654d69984b987996c929", // 1.8.0
            },

            // whisper.cpp — https://github.com/ggml-org/whisper.cpp/releases (and SE-repackaged builds
            // under https://github.com/SubtitleEdit/support-files/releases). Index 0 must match
            // whatever URL WhisperDownloadService.cs is pinned to.
            [WhisperCpp.WindowsBlas] = new[]
            {
                "98a4691eb23a3a2afe91b0773bea5b2b4bcd5e7432a49e588724e84268711f11", // b5907 / v1.9.6 (current download URL — fetched directly from ggml-org/whisper.cpp)
                "b1158bd10edf92c9799149a6fc5d3e58da3f495241d6fb3423088130e88ffbf3", // b5454 / v1.9.5
                "55c06d09e8b9b6cfb2b0b47ddedc71803054f0e48be1f41848b3141c06c703a9", // b5130 / v1.9.4
                "78568aa80b361382cb303438a7be3b05669651f2ca8258910394679e049d26ea", // b4938 / v1.9.3
                "ffe5b47ca8e53a7677949f23a9c4641bbec4eee8a5714c3d14b67bb8d7b24a78", // v1.9.2
                "3c319eab3e87f85883e1ff3d14426c0a1986c661c5eb5985e8af431ed9c4f71f", // v1.9.1
                "eb4a51548a65c58cb22890066145dfe1026d5bd597c52ef0ccb0477e83159c91", // whispercpp-186 / v1.8.6
                "4a8a07e14c035bd6c1bcd55dedba5925f982f122d6bc05034f9bbe7e55f5c4b0", // whispercpp-185 / v1.8.5
                "5f8d6b1bcdf86edf898d21379468ae8329bb783803dab9c5dbc1fa65e7f2da6c", // whispercpp-184 / v1.8.4
            },
            [WhisperCpp.WindowsCuBlas] = new[]
            {
                "34f872ce724ca1ff0a4afca481853e5ee74250f8cb22153e499f953562846039", // b5907 / v1.9.6 (whisper-bin-win-cuda-12.4.0-x64.zip) (current download URL — fetched directly from ggml-org/whisper.cpp)
                "afef0b881c500958921c3f5523b50e59ee2ec9b6f5cbd25b324c51ed308a957a", // b5454 / v1.9.5 (whisper-bin-win-cuda-12.4.0-x64.zip)
                "af520ddd034d985b55dfeea3e465ed93653ba2aee1a55e865033edc548c272a7", // b5130 / v1.9.4 (whisper-cublas-12.4.0-bin-x64.zip)
                "c1b17166e1e31a91cc8e9c1f910d3785e3ce757bb2958bf9dce13fdb4880005f", // b4938 / v1.9.3
                "443110ddaad70d4290ab2e77179e31cf712035bbc4fad56bb4519a90c917b39c", // v1.9.2
                "106a2030eff8998e4ef320fe72e263a78449e9040386ee27c41ea80b001b601b", // v1.9.1
                "63b70c91fe2fd7449865c45f6422ab628439eacc6985d8309c77bfb65cc68a19", // v1.8.6 (fetched directly from ggml-org/whisper.cpp)
                "ff50101f85a6026d39053771c25b42f5752ac05d5be9ee2e5d2632541adef231", // v1.8.5
                "b07cff4e59831b227896018facbb6334907bf324a342c84597c44f087823d252", // v1.8.4
            },
            [WhisperCpp.WindowsVulkan] = new[]
            {
                "5cb0a2545a51bc2a48804164fbef4d7f1709c5de4764712c68d9940d1e9823ea", // whispercpp-197 / v1.9.6 (b5907) (current download URL — runtime CPU variants, #17252)
                "9882d767f33b195cea5e43e6c87de93e0963d58e421feefc12e30bd9791f13cf", // whispercpp-196 / v1.9.6 (b5907) (AVX-512-only ggml-cpu.dll)
                "89f2c36455939ad42e08b2107bd6b47105b6d9c1a2b0916cbb500ec27deb520a", // whispercpp-195 / v1.9.5
                "b576bd3cc7282478ad49b32692416f02c0987b7cbc736b3b63cd39207a7a57af", // whispercpp-194 / v1.9.4
                "2b3829c69c64b3bbd117ef3fa3ae1de2574cab36a4a572199bf3c291404ff1cc", // whispercpp-193 / v1.9.3
                "a220f2063bf60c18406beb37d2001d7da6cfd2253d5b38b4c78719a56bedd2c0", // whispercpp-192 / v1.9.2
                "3e70fccfab278c7bb7c78efd7d101ba6e507b668ceccf3610b2d1c54d6d9f119", // whispercpp-191 / v1.9.1
                "27a7e9612a930355e801d7ae45cd926b079bd215ce0527c219d7bd6a5acd4ada", // whispercpp-186 / v1.8.6
                "8a993d86fbad6cfacf3123be615a692f17e9a19957ddfa6e071c751deaf8df42", // whispercpp-185 / v1.8.5
                "42f90548f551f525666b96bd734f4ee23e58f82dcc2a1b68c4eba5e453ba7080", // whispercpp-184 / v1.8.4
            },
            [WhisperCpp.MacOs] = new[]
            {
                "5f953e17d1bcaf45c938ca312c51591951629e734f79e4a9ab45a56255bcaf2d", // whispercpp-196 / v1.9.6 (b5907) (current download URL)
                "c82560aee982a1f48bdec7d0e749ec65d1ba295ac9c2619d22bcbeb849ef601b", // whispercpp-195b / v1.9.5 macOS 12+ build
                "ee9ff7613cf67dab2096073e64ced125845e13202240c70dce3b0b1dae3a733b", // whispercpp-195 / v1.9.5 (needs macOS 26)
                "185f78870a9495813714a0a515add589f19f1a51a67b4376f2e6f8795d7cf773", // whispercpp-194 / v1.9.4
                "dc6371c8f039705aef24b1eb70aa20cbc3058045e1690cc0302badd35f165ac9", // whispercpp-193 / v1.9.3
                "6654f5b628f59efb04a0ef6e6b8ece06595df1f2acf7635609d32052e7b6c906", // whispercpp-192 / v1.9.2
                "3bbeed3e91cf07657e0d59c38de0cea15a276d59cd07e630951ef42927474983", // whispercpp-191 / v1.9.1
                "9e7fb79d310a17cf992baa883fe1acfec693d2e72aadace784a3b8ac77eb2768", // whispercpp-186 / v1.8.6
                "49ef4acfaef0b4989885c258f22eb1355592c5f343897508899a2b598cd683bf", // whispercpp-185 / v1.8.5
                "81dbd530f21a6daf10b1c9cece61d7e56d774e3bcb3d21af4d17299caa532a4d", // whispercpp-184 / v1.8.4
            },
            // whispercpp-184 through -191 shipped whisper-cli without the libwhisper.so.1 /
            // libggml.so.0 it links against, so every one of those installs is broken and the
            // user needs a newer build (issue #13680; first fixed in whispercpp-191-r2). They stay
            // listed so an existing install is still identified rather than reported as unknown.
            [WhisperCpp.LinuxVulkan] = new[]
            {
                "17ee0038f93ce8dbc5c26416c275fcab6bd77bedc8da58fded038ab0ede00477", // whispercpp-196 / v1.9.6 (b5907) (current download URL)
                "64d5d302b40c40d9573066ba20a5e17cffc62024f613d67c424ce93e67860344", // whispercpp-195 / v1.9.5
                "bee7c18bbeb0bad00c2092338656e2591bf4bdbe884b74543ce477d910b4c86e", // whispercpp-194 / v1.9.4
                "14555fa34fff496f69252e2761dfe8c8fb710863d0213c9e5c3f294490775af3", // whispercpp-193 / v1.9.3
                "ef74909722eca7e422e21ef41a0060d38efadd055398697c17ce12d80c41d467", // whispercpp-192 / v1.9.2
                "0943f97f58ca98aafa26659e7c4d8d87f474c74f966f0d9ae91491989a32cf2b", // whispercpp-191-r2 / v1.9.1
                "7969c5a0ba912d0b0d8aaa2bdf911ca7896ef97a89e293d2596a96022c839e80", // whispercpp-191 / v1.9.1 (missing shared libraries)
                "10aed3a2b28e5ad40fee8267d554f0824943e50e75bfe7bceb7c16b6e3fe8a45", // whispercpp-186 / v1.8.6 (missing shared libraries)
                "c385a01228f85764cfd9b6072e078d03e44f151d71ab145e912425e5cc9a7c8e", // whispercpp-185 / v1.8.5 (missing shared libraries)
                "7a7d131b5fbb605fef6a8d39b6f2480480d8a26ec8a1dbec3b3740485023158d", // whispercpp-184 / v1.8.4 (missing shared libraries)
            },
            [WhisperCpp.LinuxCuda] = new[]
            {
                "156776a8b273368a1762d30a358b12a39b39579f20e4565727c9e03f2a99726c", // whispercpp-196 / v1.9.6 (b5907) (current download URL)
                "a2c71e97f2e90a449cb261bfdd969e0182c5b15e9023b777dd882d32dcefd9a2", // whispercpp-195 / v1.9.5
                "c42ca4652796be5aff451c64f55c74c7aca17e5902cd47924f752e99b3ce32c7", // whispercpp-194 / v1.9.4
                "f63bdee178d45121cd6b6d754914fb58e3cb71fcd6a493a9724aa200e83dc425", // whispercpp-193 / v1.9.3
                "dcf676854f473e9e3f0622b4725fa7123f18313e772002b1d3bb31efe4dc98b9", // whispercpp-192 / v1.9.2
                "02129bac653d00d85ef110c24c37eb56d5470d4fee432a09f55ac9fbc63ff768", // whispercpp-191-r2 / v1.9.1
                "19a232255838c77c9bcddf220292d96dfb62b9a8da1e66ed402961f6a41b1661", // whispercpp-191 / v1.9.1 (missing shared libraries)
                "b8922f7fc25ff4f602c887655882c4114c005177017335f39181cc0417f0cb03", // whispercpp-186 / v1.8.6 (missing shared libraries)
                "1aee5fddee30f8486275d3b2bd1d568e92615e7b1b063d46c635cb9f44d7d13b", // whispercpp-185 / v1.8.5 (missing shared libraries)
                "708ea1c502ac5082d4eb9afc86c8adb9d67d76da25e70fd81cb6fae2cfcf00ce", // whispercpp-184 / v1.8.4 (missing shared libraries)
            },

            // SHA-256 of whisper-cli / whisper-cli.exe extracted from each archive above.
            [WhisperCpp.WindowsBlasExecutable] = new[]
            {
                "aa108b3ebe9e9e867c7cb9a3b99387f7269f3c4456bdcac3f27093b4d82b5c4c", // b5907 / v1.9.6 (current download URL — fetched directly from ggml-org/whisper.cpp)
                "4e2940cf2dc6b41eac8d0ccc0274062d2bf9f6b6aca597416dc5e849e6a6f6d0", // b5454 / v1.9.5
                "98d0df798385cc7ba713b56b2bdb7ffb5b3133cc1cfa63506fa2152d8b4d7f50", // b5130 / v1.9.4
                "b6b27a4b7ce9543382344ba273ea82bac35f821ca4317cf16710e16b26791e0f", // b4938 / v1.9.3
                "225aa686b74010c0259e8d28763aa89a078a0141091f525779fae6892e8e6097", // v1.9.2
                "254ee898dd8c3b16fa87583113320dad3f8e3787e15d8f14e245fcb3b487fc39", // v1.9.1
                "c3ba7358316559cf80ae88e783daeb2f346d617d8074a0bd054998912cde979a", // whispercpp-186 / v1.8.6
                "6a2e5cbd090c1dacc43461d1fac543e4b13881210f181c6d1e95267ec8c64c64", // whispercpp-185 / v1.8.5
                "80865086479dfedb0ce8d0c03f061629dd83e9d1e86b14343e5cf9fd01927098", // whispercpp-184 / v1.8.4
            },
            [WhisperCpp.WindowsCuBlasExecutable] = new[]
            {
                "93c50a282a7d332d4f832d37333f9dbdf3c8e9291ba1c1029a37ead035961e0c", // b5907 / v1.9.6 (current download URL — fetched directly from ggml-org/whisper.cpp)
                "6535f1d390f28565c70c0be4867088413494cfc4a59b645708354833081c9926", // b5454 / v1.9.5
                "2360ff153d9ab40254b9b5497a0f30ec7c5ef97d96d4b10a9521fa9b98e08c3a", // b5130 / v1.9.4
                "41a586cac5863ebfc198cdc8ffb1642795543c1a4506c6be974e55adf301dccb", // b4938 / v1.9.3
                "92205834c7e2dfa35fac242fb438c285f70bcf942474f80f7dcf5fdac0d7a6dc", // v1.9.2
                "789fddb0f05c0c28043b3c4f3bcf15a0ae839df24292c60f90c4edb8d02a5ab5", // v1.9.1
                "ae283f6938fbe27aa12ad83bbfa0b4ca772dee21ffb54348eeb87c65eaf88b8a", // v1.8.6
                "304eef3b9fc30b0b0d74f4ab756b6e5efe7b2f6f88813f79205631d1ebba448d", // v1.8.5
                "03947f51efb42abc82a0208cb0ead74822eff8e88a41df4c1f4536f6b78188ae", // v1.8.4
            },
            [WhisperCpp.WindowsVulkanExecutable] = new[]
            {
                "59824f37b87224ddf1075a1a54664614881c6d4c5e58762fb264f3be5d46d266", // whispercpp-197 / v1.9.6 (b5907) (current download URL — runtime CPU variants, #17252)
                "274753613138916340cd6d1a282251829d7e9ea6b5306928a49150bcba3e7842", // whispercpp-196 / v1.9.6 (b5907) (AVX-512-only ggml-cpu.dll)
                "1ef8f16edf2f8df429e7e1d18c9af073f66d594813e9aae739e5bdf015a61985", // whispercpp-195 / v1.9.5
                "26a64c217a57e23da96c56a38f4fb35a3a27c9488631086f799a4e32fd1331e1", // whispercpp-194 / v1.9.4
                "a99280f4497f867bb17d4e4e138b3694c930a42a897609974a19dc5b651ac2c5", // whispercpp-193 / v1.9.3
                "d003f2229418e8fd59c1e0aee62d7f996a768ad7ebda3da502bbfca2063b84a7", // whispercpp-192 / v1.9.2
                "011d5f4d5d58eb2d3d0cafe64fd22d377bc066b2e6d2d91fd5d58c95be0b7244", // whispercpp-191 / v1.9.1
                "fe6afff595b1c3a08a129c2a9047e6b9d10107acd3964a29f54b5459f6795bd4", // whispercpp-186 / v1.8.6
                "3d43e45f7b575dcc127d5a1c30bdb9f9f1650576007a31d955917027794672bd", // whispercpp-185 / v1.8.5
                "69a270fb42b98fc4927e6e9a79bda16ec7bf152825e2af68df09ff99f43479e6", // whispercpp-184 / v1.8.4
            },
            [WhisperCpp.MacOsExecutable] = new[]
            {
                "cbad86de470c7ecaf7c97bc6ec57d567925145b123156f3fff53cfa53028df7b", // whispercpp-196 / v1.9.6 (b5907) (current download URL)
                "828ae1890718b4414754913c5f0578b33a0c3dfdd024f36df9d8b371b12a37b2", // whispercpp-195b / v1.9.5 macOS 12+ build
                "8ca31bad4acaa925a7e199e487bcc39f1c8db97962f2b53b8679e47b6948ee9d", // whispercpp-195 / v1.9.5 (needs macOS 26)
                "bc42d7bdde6ab5f318872a00e8a853ac07e7d70c14c7e5b59618428a200aac96", // whispercpp-194 / v1.9.4
                "fa5843c03ab0ae86771e5cadea81b5c34ef04d5a37a068b4b386ed46f9442fd6", // whispercpp-193 / v1.9.3
                "ebaf5389eb619a376023e1ad9684409596dedc16869a59a3234191bb440a96fd", // whispercpp-192 / v1.9.2
                "278e45caa50d4dc2e92d04e7fa9c19d3439350a7bd0c6bc40cc91b41d5cc72a5", // whispercpp-191 / v1.9.1
                "0b9f4894727ece186163e15e07795b70a333c5834e2916c6032ae04e57d3e1e8", // whispercpp-186 / v1.8.6
                "0fd752e0384484eb3a72ce644135f20963879e80624b23f7f739eda187a23359", // whispercpp-185 / v1.8.5
                "11d902af004d1e79538f8f801b4a42ac3a21094370c9063f67d885d04dccdd96", // whispercpp-184 / v1.8.4
            },

            // The v1.8.4 hash is the same in both Linux lists on purpose - that release shipped a
            // single whisper-cli for both backends. See the note on LinuxVulkanExecutable.
            [WhisperCpp.LinuxVulkanExecutable] = new[]
            {
                "f04293964609cf60fd5aa1eb3afc406db0aae856fe48fdebb70d24bc32c5bfd5", // whispercpp-196 / v1.9.6 (b5907) (current download URL)
                "7cac3ce34947b128bdc129d303cf95ec27a454fc51dd04920d3b87f7efe82766", // whispercpp-195 / v1.9.5
                // whisper-cli in whispercpp-194 is byte-identical to the -192 one (the v1.9.4 changes
                // live in libwhisper.so.1 / libggml-vulkan.so), so the archive hash above is what
                // tells those two apart.
                "3e142b4a8c99a4d5cf00cdd4e15fb77c2a842dd0bd83f647675fe1d303e91a03", // whispercpp-194 / v1.9.4 and whispercpp-192 / v1.9.2
                "f57c4dbd4478f73720533f477311e354dc04ac818ca558e5c9855d5978075894", // whispercpp-193 / v1.9.3
                "da61c0c1910c103cf8dea855855f072249689ee2310f375e2b79615cbd012c05", // whispercpp-191-r2 / v1.9.1
                "782fac61b9bcfe8f6db22564bb5a2cda2c22550b9ef38064ec5f188bc86dfe79", // whispercpp-191 / v1.9.1 (missing shared libraries)
                "5a2343777fe57327c8956d836d1515ac422d2e7f9fd33ce4e7e62cfe4cd33cbd", // whispercpp-186 / v1.8.6 (missing shared libraries)
                "e9d5318d513f9dc23ae9fe35cd2783e8def5c66642079dc6a5074b9e5f0cd61c", // whispercpp-185 / v1.8.5 (missing shared libraries)
                "315f46514fc09a4fefe2f7b6ae95cfac5441a03b8be04eed1b5f567d5ccc38de", // whispercpp-184 / v1.8.4 (missing shared libraries)
            },
            [WhisperCpp.LinuxCudaExecutable] = new[]
            {
                // whisper-cli was byte-identical in whispercpp-192, -193 and -194; the per-release changes
                // live in libggml-cuda.so, so the archive hash above is what tells them apart.
                "b08106a3eadcba413fd7ef2e89ecd5c6e80b92c698ac4898c222a0506e2cfc82", // whispercpp-196 / v1.9.6 (b5907) (current download URL)
                "683be7436dee6784c62a23dc02472ab959d72a31285b7293f1406a8a09ad8287", // whispercpp-195 / v1.9.5
                "9c93f819e170d0f00a08c256ac2299f819a8e94f3a6f116bac2657c6ab8de62a", // whispercpp-194 / v1.9.4 and whispercpp-193 / v1.9.3 and whispercpp-192 / v1.9.2
                "3a4d717745c2d8cf19ca7a954c29c0349a7f158d93a6597bb86e155f0735474a", // whispercpp-191-r2 / v1.9.1
                "16a838ae67e248020b9bc65b8584fcc113cf18167c9cfc0a2d98e194fa52cf95", // whispercpp-191 / v1.9.1 (missing shared libraries)
                "330ff60cbabd8e77137000d05905cabca90e299c455a3282948c9edddf28bcd7", // whispercpp-186 / v1.8.6 (missing shared libraries)
                "33bad46e07f0d9bb64fc03ca8c7047b212482c1f45536290f80bb0fe716c9775", // whispercpp-185 / v1.8.5 (missing shared libraries)
                "315f46514fc09a4fefe2f7b6ae95cfac5441a03b8be04eed1b5f567d5ccc38de", // whispercpp-184 / v1.8.4 (missing shared libraries)
            },

            // Purfview Faster-Whisper-XXL — https://github.com/Purfview/whisper-standalone-win/releases
            // Everything upstream publishes lives under the single rolling "Faster-Whisper-XXL" tag,
            // so index 0 is the archive whose file name WhisperDownloadService.cs is pinned to.
            [PurfviewFasterWhisperXxl.Windows] = new[]
            {
                "237dee23939cdabfc96ef859fc5e584b842c3a5557e0d2ca744e1f87c14c5844", // r245.4 (current download URL)
            },
            [PurfviewFasterWhisperXxl.Linux] = new[]
            {
                "510ee48ed73a7d4779fa8a7531437513ae109a76d934e983cbdaea3fc248c4f4", // r245.4 (current download URL)
            },

            // whisper-ctranslate2 — SE-repackaged builds under
            // https://github.com/SubtitleEdit/support-files/releases
            [WhisperCTranslate2.Windows] = new[]
            {
                "a076c16b184ee1a8b8c87e7765db77d345a30c504a8e98c77b2cf5b069562ccb", // whispercpp-183 (current download URL)
            },
            [WhisperCTranslate2.MacArm64] = new[]
            {
                "f1c67d47be9216e9998df53d32a59fdaa0310f3e576fa4d9135aa1d579a71f86", // whispercpp-183 (current download URL)
            },
            [WhisperCTranslate2.LinuxX64] = new[]
            {
                "02c6c1b738a10b8f72fbd581febbbc4f4e60abe96ad1fab76e1b432e2cce041b", // whispercpp-183 (current download URL)
            },

            // Const-me/Whisper — https://github.com/Const-me/Whisper/releases
            [WhisperConstMe.Windows] = new[]
            {
                "baa9b70c824e50fe91f1858006a24b870b7637135659f17fc42beb1af57bd447", // 1.12.0 (current download URL)
            },

            // WhisperX standalone — SE builds under
            // https://github.com/SubtitleEdit/support-files/releases (build-whisperx-standalone-release.yml)
            [WhisperX.Windows] = new[]
            {
                "ec1d0e9eff0c2abfbb7331ee321618823b247190323d38aa577f228262c9254d", // whisperx-standalone-103 / v1.0.1 + prelude + migrated VAD checkpoint, #15170 (current download URL)
                "43c83f731389f1d84fd1f03e311c9a1a7ed8f08b1fa295a1264570ef41db2ccd", // whisperx-standalone-102 / v1.0.1 + output prelude, #15096
                "439776243a3040693e9a2767a3efb4b8dd7549244bb6695ce0ef7209e5456bf3", // whisperx-standalone-101 / v1.0.1
            },
            [WhisperX.MacArm64] = new[]
            {
                "02b413559216fff54c810f971badc42f9891be18587ebb6ab70687ba0e391ca1", // whisperx-standalone-103 / v1.0.1 + prelude + migrated VAD checkpoint, #15170 (current download URL)
                "bd8b18786896f1cd0e3bff3cce9ca55017eced8a4e3b540ec38e73d340fb3b9c", // whisperx-standalone-102 / v1.0.1 + output prelude, #15096
                "89ff2f2dd120c8a2ab51c21e6be34a16c954965d4646ecdff77d0911ac6a2c27", // whisperx-standalone-101 / v1.0.1
            },
            [WhisperX.LinuxX64] = new[]
            {
                "c1606bf40acc058ec0b63f1e044e1a43b7a7b3ecb6f1f82634cce96340454a04", // whisperx-standalone-104 / restore FFmpeg library path, #18360 (current download URL)
                "1ef965a48910a6e0a921cf1a442c04914eb73e9dc34b771ce90b262959a5f5a9", // whisperx-standalone-103 / v1.0.1 + prelude + migrated VAD checkpoint, #15170
                "31d90c9ca7c465eea831507d8aa675a8a412fc209c96c1f95fb3284e271b38fe", // whisperx-standalone-102 / v1.0.1 + output prelude, #15096
                "46070b23bfa7c152c259264ac2a135406b4462b2b979ea126510a9c6f44f80e2", // whisperx-standalone-101 / v1.0.1
            },
        };

    /// <summary>
    /// Returns the update status of a hash relative to the known set for <paramref name="key"/>.
    /// Returns <see cref="UpdateStatus.Unknown"/> when the key or hash is not recognized,
    /// so callers will not prompt the user about updates for unfamiliar files.
    /// </summary>
    public static UpdateStatus GetStatus(string key, string? sha256Hash)
    {
        if (string.IsNullOrWhiteSpace(sha256Hash))
        {
            return UpdateStatus.Unknown;
        }

        if (!KnownHashes.TryGetValue(key, out var hashes) || hashes.Count == 0)
        {
            return UpdateStatus.Unknown;
        }

        if (hashes[0].Equals(sha256Hash, StringComparison.OrdinalIgnoreCase))
        {
            return UpdateStatus.UpToDate;
        }

        for (var i = 1; i < hashes.Count; i++)
        {
            if (hashes[i].Equals(sha256Hash, StringComparison.OrdinalIgnoreCase))
            {
                return UpdateStatus.UpdateAvailable;
            }
        }

        return UpdateStatus.Unknown;
    }

    /// <summary>
    /// Reads the <c>.installed.sha256</c> sidecar in <paramref name="installFolder"/> and returns
    /// the update status of the recorded build. Returns <see cref="UpdateStatus.Unknown"/> when the
    /// sidecar is missing or unreadable (e.g. installs predating hash tracking). Cheap - no file
    /// hashing - so it is safe to call while populating a combo box.
    /// </summary>
    public static UpdateStatus GetSidecarStatus(string installFolder)
    {
        var sidecar = TryReadSidecar(installFolder);
        return sidecar == null
            ? UpdateStatus.Unknown
            : GetStatus(sidecar.Value.Key, sidecar.Value.Hash);
    }

    /// <summary>
    /// Reads the <c>.installed.sha256</c> sidecar in <paramref name="installFolder"/> and returns
    /// the recorded hash key and archive hash, or null when the sidecar is missing or malformed.
    /// Use this when the caller needs the key itself (e.g. to derive the install variant);
    /// <see cref="GetSidecarStatus"/> is the shortcut when only the update status is needed.
    /// </summary>
    public static (string Key, string Hash)? TryReadSidecar(string installFolder)
    {
        try
        {
            var sidecar = Path.Combine(installFolder, ".installed.sha256");
            if (!File.Exists(sidecar))
            {
                return null;
            }

            var lines = File.ReadAllLines(sidecar);
            if (lines.Length < 2)
            {
                return null;
            }

            return (lines[0].Trim(), lines[1].Trim());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the <c>.installed.sha256</c> sidecar for a freshly downloaded release archive:
    /// first line the hash key, second line the archive's SHA-256. Rewinds and hashes
    /// <paramref name="archiveStream"/>. Best-effort - failures are swallowed since the sidecar
    /// only powers update detection.
    /// </summary>
    public static void WriteSidecar(string installFolder, string? key, Stream archiveStream)
    {
        try
        {
            if (string.IsNullOrEmpty(key) || archiveStream.Length == 0)
            {
                return;
            }

            archiveStream.Position = 0;
            var hash = Sha256Util.ComputeSha256(archiveStream);

            var sidecar = Path.Combine(installFolder, ".installed.sha256");
            File.WriteAllText(sidecar, key + Environment.NewLine + hash);
        }
        catch
        {
            // ignore — hash side-car is best-effort
        }
    }

    /// <summary>
    /// Writes the <c>.installed.sha256</c> sidecar for a release archive that was downloaded to a
    /// file instead of to memory — Faster-Whisper-XXL is ~1.5 GB, so it is streamed to disk.
    /// Same format as the stream overload: hash key on the first line, archive SHA-256 on the
    /// second. Best-effort — failures are swallowed since the sidecar only powers update detection.
    /// </summary>
    public static void WriteSidecar(string installFolder, string? key, string archiveFilePath)
    {
        try
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            var hash = Sha256Util.ComputeSha256(archiveFilePath);
            if (string.IsNullOrEmpty(hash))
            {
                return;
            }

            var sidecar = Path.Combine(installFolder, ".installed.sha256");
            File.WriteAllText(sidecar, key + Environment.NewLine + hash);
        }
        catch
        {
            // ignore — hash side-car is best-effort
        }
    }

    /// <summary>
    /// Returns the latest known SHA-256 hash for <paramref name="key"/>, or null if the key is unknown.
    /// </summary>
    public static string? GetLatestKnownHash(string key)
    {
        return KnownHashes.TryGetValue(key, out var hashes) && hashes.Count > 0
            ? hashes[0]
            : null;
    }

    /// <summary>
    /// Compares a downloaded archive (in memory) against the latest known SHA-256 for
    /// <paramref name="key"/> and throws on mismatch, so the download dialog shows
    /// "Download failed" instead of unpacking a truncated or tampered file. No-op when the key
    /// has no known hash. Leaves the stream at position 0. An empty stream throws too: skipping
    /// it left every caller to remember its own "no data" check before unpacking.
    /// </summary>
    public static async Task VerifyDownloadAsync(Stream stream, string? key, string label, CancellationToken cancellationToken)
    {
        var expected = string.IsNullOrEmpty(key) ? null : GetLatestKnownHash(key);
        if (string.IsNullOrEmpty(expected))
        {
            return;
        }

        if (stream.Length == 0)
        {
            throw new IOException(Se.Language.General.NoDataReceived);
        }

        stream.Position = 0;
        var actual = await Sha256Util.ComputeSha256Async(stream, cancellationToken);
        stream.Position = 0;
        ThrowIfMismatch(expected, actual, label);
    }

    /// <summary>
    /// File overload of <see cref="VerifyDownloadAsync(Stream, string?, string, CancellationToken)"/>
    /// for archives downloaded to disk. The caller owns (and should delete) the file on failure.
    /// </summary>
    public static async Task VerifyDownloadAsync(string filePath, string? key, string label, CancellationToken cancellationToken)
    {
        var expected = string.IsNullOrEmpty(key) ? null : GetLatestKnownHash(key);
        if (string.IsNullOrEmpty(expected))
        {
            return;
        }

        if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
        {
            throw new IOException(Se.Language.General.NoDataReceived);
        }

        var actual = await Sha256Util.ComputeSha256Async(filePath, cancellationToken);
        ThrowIfMismatch(expected, actual, label);
    }

    private static void ThrowIfMismatch(string expected, string? actual, string label)
    {
        if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException(
                $"{label} download failed integrity check (expected SHA-256 {expected}, got {actual}).");
        }
    }

    /// <summary>
    /// Returns all known SHA-256 hashes for <paramref name="key"/> in newest-first order.
    /// </summary>
    public static IReadOnlyList<string> GetKnownHashes(string key)
    {
        return KnownHashes.TryGetValue(key, out var hashes)
            ? hashes
            : Array.Empty<string>();
    }

    /// <summary>
    /// Resolves the CrispASR hash key for the current OS and variant.
    /// On Windows the variant selects between cuda, vulkan, cpu, and cpu-legacy.
    /// On Linux x86_64 the variant selects between cuda, cuda13, vulkan, hip, and the default CPU build.
    /// On Linux ARM64 the variant is ignored (only one build).
    /// On macOS the variant is ignored too, but arm64, Intel and Intel legacy (no AVX2/FMA) are
    /// separate archives, so they get separate keys.
    /// Returns null if the platform / variant combination is unknown.
    /// </summary>
    public static string? ResolveCrispAsrKey(string? variant)
    {
        if (OperatingSystem.IsLinux())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return CrispAsr.LinuxArm;
            }
            return variant switch
            {
                "cuda" => CrispAsr.LinuxCuda,
                "cuda13" => CrispAsr.LinuxCuda13,
                "vulkan" => CrispAsr.LinuxVulkan,
                "hip" => CrispAsr.LinuxHip,
                _ => CrispAsr.Linux,
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return CrispAsr.MacOs;
            }
            return CrispAsrDownloadService.MacIntelUseLegacy ? CrispAsr.MacOsX64Legacy : CrispAsr.MacOsX64;
        }

        if (OperatingSystem.IsWindows())
        {
            return variant switch
            {
                "cuda" => CrispAsr.WindowsCuda,
                "cuda13" => CrispAsr.WindowsCuda13,
                "cpu" => CrispAsr.WindowsCpu,
                "cpu-legacy" => CrispAsr.WindowsCpuLegacy,
                "vulkan" => CrispAsr.WindowsVulkan,
                _ => null,
            };
        }

        return null;
    }

    /// <summary>
    /// Reverse of <see cref="ResolveCrispAsrKey"/> — returns the variant string matching the
    /// given hash key. For Windows: "cuda" / "cuda13" / "vulkan" / "cpu" / "cpu-legacy". For Linux x86_64:
    /// "cuda" / "cuda13" / "vulkan" / "hip" for the GPU builds, empty string for the default CPU
    /// build. Returns null otherwise.
    /// </summary>
    public static string? GetCrispAsrVariant(string key)
    {
        return key switch
        {
            CrispAsr.WindowsCuda or CrispAsr.WindowsCudaExecutable => "cuda",
            CrispAsr.WindowsCuda13 or CrispAsr.WindowsCuda13Executable => "cuda13",
            CrispAsr.WindowsVulkan or CrispAsr.WindowsVulkanExecutable => "vulkan",
            CrispAsr.WindowsCpu or CrispAsr.WindowsCpuExecutable => "cpu",
            CrispAsr.WindowsCpuLegacy or CrispAsr.WindowsCpuLegacyExecutable => "cpu-legacy",
            CrispAsr.LinuxCuda or CrispAsr.LinuxCudaExecutable => "cuda",
            CrispAsr.LinuxCuda13 or CrispAsr.LinuxCuda13Executable => "cuda13",
            CrispAsr.LinuxVulkan or CrispAsr.LinuxVulkanExecutable => "vulkan",
            CrispAsr.LinuxHip or CrispAsr.LinuxHipExecutable => "hip",
            CrispAsr.Linux or CrispAsr.LinuxExecutable => string.Empty,
            CrispAsr.LinuxArm or CrispAsr.LinuxArmExecutable => string.Empty,
            _ => null,
        };
    }

    /// <summary>
    /// Resolves the Qwen3 ASR CPP archive hash key for the current OS. <paramref name="useVulkan"/>
    /// picks the Vulkan build where one exists (win64 and linux-x64); it is ignored elsewhere.
    /// Returns null on unknown platforms.
    /// </summary>
    public static string? ResolveQwen3AsrCppKey(bool useVulkan)
    {
        if (OperatingSystem.IsWindows())
        {
            return useVulkan ? Qwen3AsrCpp.WindowsVulkan : Qwen3AsrCpp.Windows;
        }

        if (OperatingSystem.IsLinux())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return Qwen3AsrCpp.LinuxArm64;
            }

            return useVulkan ? Qwen3AsrCpp.LinuxVulkan : Qwen3AsrCpp.Linux;
        }

        if (OperatingSystem.IsMacOS())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? Qwen3AsrCpp.MacArm64 : Qwen3AsrCpp.MacX64;
        }

        return null;
    }

    /// <summary>
    /// Executable-hash counterpart of <see cref="ResolveQwen3AsrCppKey"/>, for installs
    /// without a sidecar.
    /// </summary>
    public static string? ResolveQwen3AsrCppExecutableKey(bool useVulkan)
    {
        return ResolveQwen3AsrCppKey(useVulkan) switch
        {
            Qwen3AsrCpp.Windows => Qwen3AsrCpp.WindowsExecutable,
            Qwen3AsrCpp.WindowsVulkan => Qwen3AsrCpp.WindowsVulkanExecutable,
            Qwen3AsrCpp.MacArm64 => Qwen3AsrCpp.MacArm64Executable,
            Qwen3AsrCpp.MacX64 => Qwen3AsrCpp.MacX64Executable,
            Qwen3AsrCpp.Linux => Qwen3AsrCpp.LinuxExecutable,
            Qwen3AsrCpp.LinuxVulkan => Qwen3AsrCpp.LinuxVulkanExecutable,
            Qwen3AsrCpp.LinuxArm64 => Qwen3AsrCpp.LinuxArm64Executable,
            _ => null,
        };
    }

    /// <summary>
    /// True when the Qwen3 ASR CPP install in <paramref name="installFolder"/> is a Vulkan build —
    /// those ship a ggml Vulkan backend library (ggml-vulkan.dll / libggml-vulkan.so.*) that the
    /// CPU builds do not.
    /// </summary>
    public static bool IsQwen3AsrCppVulkanInstall(string installFolder)
    {
        try
        {
            if (!Directory.Exists(installFolder))
            {
                return false;
            }

            if (File.Exists(Path.Combine(installFolder, "ggml-vulkan.dll")))
            {
                return true;
            }

            return Directory.GetFiles(installFolder, "libggml-vulkan.so*", SearchOption.TopDirectoryOnly).Length > 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Resolves the CrispEmbed hash key for the current OS and variant.
    /// On Windows the variant selects between cuda, vulkan, and cpu.
    /// On Linux x86_64 the variant selects between cuda and the default CPU build.
    /// On Linux ARM64 and macOS the variant is ignored (only one build each).
    /// Returns null if the platform / variant combination is unknown.
    /// </summary>
    public static string? ResolveCrispEmbedKey(string? variant)
    {
        if (OperatingSystem.IsLinux())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return CrispEmbed.LinuxArm;
            }
            if (variant == "cuda")
            {
                return CrispEmbed.LinuxCuda;
            }
            return CrispEmbed.Linux;
        }

        if (OperatingSystem.IsMacOS())
        {
            return CrispEmbed.MacOs;
        }

        if (OperatingSystem.IsWindows())
        {
            return variant switch
            {
                "cuda" => CrispEmbed.WindowsCuda,
                "cpu" => CrispEmbed.WindowsCpu,
                "vulkan" => CrispEmbed.WindowsVulkan,
                _ => null,
            };
        }

        return null;
    }

    /// <summary>
    /// Reverse of <see cref="ResolveCrispEmbedKey"/> — returns the variant string matching the
    /// given hash key. For Windows: "cuda" / "vulkan" / "cpu". For Linux x86_64: "cuda" for the
    /// CUDA build, empty string for the default CPU build. Returns null otherwise.
    /// </summary>
    public static string? GetCrispEmbedVariant(string key)
    {
        return key switch
        {
            CrispEmbed.WindowsCuda => "cuda",
            CrispEmbed.WindowsVulkan => "vulkan",
            CrispEmbed.WindowsCpu => "cpu",
            CrispEmbed.LinuxCuda => "cuda",
            CrispEmbed.Linux => string.Empty,
            CrispEmbed.LinuxArm => string.Empty,
            CrispEmbed.MacOs => string.Empty,
            _ => null,
        };
    }

    /// <summary>
    /// Kept for backwards compatibility with callers that only handle Windows variants.
    /// Prefer <see cref="GetCrispAsrVariant"/> for new code.
    /// </summary>
    public static string? GetCrispAsrWindowsVariant(string key)
    {
        return key switch
        {
            CrispAsr.WindowsCuda or CrispAsr.WindowsCudaExecutable => "cuda",
            CrispAsr.WindowsCuda13 or CrispAsr.WindowsCuda13Executable => "cuda13",
            CrispAsr.WindowsVulkan or CrispAsr.WindowsVulkanExecutable => "vulkan",
            CrispAsr.WindowsCpu or CrispAsr.WindowsCpuExecutable => "cpu",
            CrispAsr.WindowsCpuLegacy or CrispAsr.WindowsCpuLegacyExecutable => "cpu-legacy",
            _ => null,
        };
    }

    /// <summary>
    /// Resolves the CrispASR executable-hash key for the current OS and variant.
    /// Used as a fallback when no sidecar hash exists alongside the install.
    /// </summary>
    public static string? ResolveCrispAsrExecutableKey(string? variant)
    {
        if (OperatingSystem.IsLinux())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return CrispAsr.LinuxArmExecutable;
            }
            return variant switch
            {
                "cuda" => CrispAsr.LinuxCudaExecutable,
                "cuda13" => CrispAsr.LinuxCuda13Executable,
                "vulkan" => CrispAsr.LinuxVulkanExecutable,
                "hip" => CrispAsr.LinuxHipExecutable,
                _ => CrispAsr.LinuxExecutable,
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return CrispAsr.MacOsExecutable;
            }
            return CrispAsrDownloadService.MacIntelUseLegacy ? CrispAsr.MacOsX64LegacyExecutable : CrispAsr.MacOsX64Executable;
        }

        if (OperatingSystem.IsWindows())
        {
            return variant switch
            {
                "cuda" => CrispAsr.WindowsCudaExecutable,
                "cuda13" => CrispAsr.WindowsCuda13Executable,
                "vulkan" => CrispAsr.WindowsVulkanExecutable,
                "cpu" => CrispAsr.WindowsCpuExecutable,
                "cpu-legacy" => CrispAsr.WindowsCpuLegacyExecutable,
                _ => null,
            };
        }

        return null;
    }

    /// <summary>
    /// Detects which Windows CrispASR variant is installed.
    /// Returns "cuda" / "cuda13" / "vulkan" / "cpu" / "cpu-legacy", or null if the folder doesn't
    /// look like a CrispASR install. CUDA and Vulkan are identified by their backend DLLs; the
    /// CUDA major version and CPU vs CPU-legacy are decided by sidecar or executable-hash match
    /// (CPU-legacy is the AVX2-less fallback).
    /// </summary>
    public static string? DetectCrispAsrWindowsVariant(string installFolder)
    {
        if (string.IsNullOrEmpty(installFolder) || !Directory.Exists(installFolder))
        {
            return null;
        }

        if (File.Exists(Path.Combine(installFolder, "ggml-cuda.dll")))
        {
            // Upstream added a CUDA 13 build beside the CUDA 12 one in v0.8.31 and both ship the
            // same ggml-cuda.dll name, so returning "cuda" for either would re-download the CUDA
            // 12 archive over a CUDA 13 install (TtsVoiceInstaller re-downloads "the variant the
            // user originally picked"). The sidecar written at install time is the direct answer;
            // an install made before CUDA 13 existed has none, and is told apart by the cudart
            // redistributable bundled alongside - the same discriminator
            // DetectLlamaCppWindowsVariant uses. RemoveStaleCrispAsrBinaries wipes the binaries
            // before every unpack, so no stale _13 runtime can be left behind by an earlier build.
            var cudaSidecarKey = TryReadInstalledKey(installFolder);
            if (cudaSidecarKey == CrispAsr.WindowsCuda13)
            {
                return "cuda13";
            }

            if (cudaSidecarKey == CrispAsr.WindowsCuda)
            {
                return "cuda";
            }

            return File.Exists(Path.Combine(installFolder, "cudart64_13.dll")) ? "cuda13" : "cuda";
        }

        if (File.Exists(Path.Combine(installFolder, "ggml-vulkan.dll")))
        {
            return "vulkan";
        }

        var exe = Path.Combine(installFolder, "crispasr.exe");
        if (!File.Exists(exe))
        {
            return null;
        }

        var sidecarKey = TryReadInstalledKey(installFolder);
        if (sidecarKey == CrispAsr.WindowsCpuLegacy)
        {
            return "cpu-legacy";
        }
        if (sidecarKey == CrispAsr.WindowsCpu)
        {
            return "cpu";
        }

        // No usable sidecar — match the EXE against known CPU-legacy hashes so older
        // installs (made before the sidecar existed) are still recognised as legacy.
        var exeHash = Sha256Util.ComputeSha256(exe);
        if (exeHash != null)
        {
            foreach (var legacy in GetKnownHashes(CrispAsr.WindowsCpuLegacyExecutable))
            {
                if (legacy.Equals(exeHash, StringComparison.OrdinalIgnoreCase))
                {
                    return "cpu-legacy";
                }
            }
        }

        return "cpu";
    }

    /// <summary>
    /// Detects which Linux CrispASR variant is installed.
    /// Returns "cuda" / "cuda13" / "vulkan" / "hip" for the GPU builds, or null for the default
    /// CPU build. Every Linux archive ships just crispasr + crispasr-quantize with the backend
    /// linked in, so there is no backend .so to detect by filename — we use the .installed.sha256
    /// sidecar, falling back to matching the crispasr binary against the known GPU executable hashes.
    /// </summary>
    public static string? DetectCrispAsrLinuxVariant(string installFolder)
    {
        if (string.IsNullOrEmpty(installFolder) || !Directory.Exists(installFolder))
        {
            return null;
        }

        var gpuVariants = new[]
        {
            (Key: CrispAsr.LinuxCuda, ExecutableKey: CrispAsr.LinuxCudaExecutable, Variant: "cuda"),
            (Key: CrispAsr.LinuxCuda13, ExecutableKey: CrispAsr.LinuxCuda13Executable, Variant: "cuda13"),
            (Key: CrispAsr.LinuxVulkan, ExecutableKey: CrispAsr.LinuxVulkanExecutable, Variant: "vulkan"),
            (Key: CrispAsr.LinuxHip, ExecutableKey: CrispAsr.LinuxHipExecutable, Variant: "hip"),
        };

        var sidecarKey = TryReadInstalledKey(installFolder);
        if (sidecarKey != null)
        {
            if (sidecarKey == CrispAsr.Linux)
            {
                return null;
            }

            foreach (var gpu in gpuVariants)
            {
                if (sidecarKey == gpu.Key)
                {
                    return gpu.Variant;
                }
            }
        }

        var exe = Path.Combine(installFolder, "crispasr");
        if (!File.Exists(exe))
        {
            return null;
        }

        var exeHash = Sha256Util.ComputeSha256(exe);
        if (exeHash != null)
        {
            foreach (var gpu in gpuVariants)
            {
                foreach (var known in GetKnownHashes(gpu.ExecutableKey))
                {
                    if (known.Equals(exeHash, StringComparison.OrdinalIgnoreCase))
                    {
                        return gpu.Variant;
                    }
                }
            }
        }

        return null;
    }

    private static string? TryReadInstalledKey(string installFolder)
    {
        try
        {
            var sidecar = Path.Combine(installFolder, ".installed.sha256");
            if (!File.Exists(sidecar))
            {
                return null;
            }
            var firstLine = File.ReadLines(sidecar).FirstOrDefault();
            return string.IsNullOrWhiteSpace(firstLine) ? null : firstLine.Trim();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves the WhisperCpp archive hash key for the given engine choice on the current OS.
    /// <paramref name="whisperChoice"/> is one of the <c>WhisperChoice</c> constants (Cpp / CppCuBlas / CppVulkan).
    /// Returns null when the platform / choice combination is unsupported or unknown.
    /// </summary>
    public static string? ResolveWhisperCppKey(string? whisperChoice)
    {
        if (string.IsNullOrEmpty(whisperChoice))
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            return whisperChoice switch
            {
                WhisperChoice.Cpp => WhisperCpp.WindowsBlas,
                WhisperChoice.CppCuBlas => WhisperCpp.WindowsCuBlas,
                WhisperChoice.CppVulkan => WhisperCpp.WindowsVulkan,
                _ => null,
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            return whisperChoice == WhisperChoice.Cpp ? WhisperCpp.MacOs : null;
        }

        if (OperatingSystem.IsLinux())
        {
            return whisperChoice switch
            {
                WhisperChoice.Cpp => WhisperCpp.LinuxVulkan,        // SE-packaged Linux build for the default Cpp backend uses Vulkan.
                WhisperChoice.CppCuBlas => WhisperCpp.LinuxCuda,
                _ => null,
            };
        }

        return null;
    }

    /// <summary>
    /// Resolves the WhisperCpp executable-hash key for the given engine choice on the current OS.
    /// Used as a fallback when no sidecar hash exists alongside the install - without it a Linux
    /// install predating the sidecar reports Unknown, so the user is never told their engine is
    /// outdated. That mattered for issue #13680, where every Linux build from v1.8.4 to v1.9.1 is
    /// broken and the update prompt is how affected users learn to re-download.
    /// </summary>
    public static string? ResolveWhisperCppExecutableKey(string? whisperChoice)
    {
        if (string.IsNullOrEmpty(whisperChoice))
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            return whisperChoice switch
            {
                WhisperChoice.Cpp => WhisperCpp.WindowsBlasExecutable,
                WhisperChoice.CppCuBlas => WhisperCpp.WindowsCuBlasExecutable,
                WhisperChoice.CppVulkan => WhisperCpp.WindowsVulkanExecutable,
                _ => null,
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            return whisperChoice == WhisperChoice.Cpp ? WhisperCpp.MacOsExecutable : null;
        }

        if (OperatingSystem.IsLinux())
        {
            // Same mapping as ResolveWhisperCppKey: the default Cpp backend on Linux is the
            // SE-packaged Vulkan build.
            return whisperChoice switch
            {
                WhisperChoice.Cpp => WhisperCpp.LinuxVulkanExecutable,
                WhisperChoice.CppCuBlas => WhisperCpp.LinuxCudaExecutable,
                _ => null,
            };
        }

        return null;
    }

    /// <summary>
    /// Resolves the Purfview Faster-Whisper-XXL archive hash key for the current OS. Mirrors the
    /// platform rules in <see cref="WhisperDownloadService"/>: Windows x64 and Linux x64 only.
    /// Returns null elsewhere (macOS and Linux ARM64 have no build to download).
    /// </summary>
    public static string? ResolvePurfviewFasterWhisperXxlKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return PurfviewFasterWhisperXxl.Windows;
        }

        if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            return PurfviewFasterWhisperXxl.Linux;
        }

        return null;
    }

    /// <summary>
    /// Resolves the whisper-ctranslate2 archive hash key for the current OS and architecture.
    /// Mirrors the platform rules in <see cref="WhisperDownloadService"/>: Windows, macOS ARM64
    /// and Linux x64 are the only combinations with a download.
    /// </summary>
    public static string? ResolveWhisperCTranslate2Key()
    {
        if (OperatingSystem.IsWindows())
        {
            return WhisperCTranslate2.Windows;
        }

        if (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            return WhisperCTranslate2.MacArm64;
        }

        if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            return WhisperCTranslate2.LinuxX64;
        }

        return null;
    }

    /// <summary>
    /// Resolves the Const-me Whisper archive hash key. Windows-only engine (it is built on
    /// Direct3D 11), so every other platform returns null.
    /// </summary>
    public static string? ResolveWhisperConstMeKey()
    {
        return OperatingSystem.IsWindows() ? WhisperConstMe.Windows : null;
    }

    /// <summary>
    /// Resolves the WhisperX standalone archive hash key for the current OS and architecture.
    /// Mirrors the platform rules in <see cref="WhisperDownloadService"/>: Windows x64,
    /// macOS ARM64 and Linux x64 are the only combinations with a download.
    /// </summary>
    public static string? ResolveWhisperXKey()
    {
        if (OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            return WhisperX.Windows;
        }

        if (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            return WhisperX.MacArm64;
        }

        if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            return WhisperX.LinuxX64;
        }

        return null;
    }

    /// <summary>
    /// Resolves the llama.cpp archive hash key for the current OS, architecture and (Windows/Linux)
    /// variant ("cpu" / "vulkan" / "cuda" / "cuda13"). Returns null when the combination is unknown.
    /// </summary>
    public static string? ResolveLlamaCppKey(string? variant)
    {
        if (OperatingSystem.IsWindows())
        {
            return variant switch
            {
                "cuda" => LlamaCpp.WindowsCuda,
                "cuda13" => LlamaCpp.WindowsCuda13,
                "vulkan" => LlamaCpp.WindowsVulkan,
                "cpu" => LlamaCpp.WindowsCpu,
                _ => null,
            };
        }

        if (OperatingSystem.IsLinux())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return variant == "vulkan" ? LlamaCpp.LinuxArm64Vulkan : LlamaCpp.LinuxArm64Cpu;
            }

            return variant == "vulkan" ? LlamaCpp.LinuxVulkan : LlamaCpp.LinuxCpu;
        }

        if (OperatingSystem.IsMacOS())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? LlamaCpp.MacOsArm64
                : LlamaCpp.MacOsX64;
        }

        return null;
    }

    /// <summary>
    /// Reverse of <see cref="ResolveLlamaCppKey"/> for Windows variants only:
    /// returns "cuda" / "cuda13" / "vulkan" / "cpu" matching the given archive key, or null otherwise.
    /// </summary>
    public static string? GetLlamaCppWindowsVariant(string key)
    {
        return key switch
        {
            LlamaCpp.WindowsCuda => "cuda",
            LlamaCpp.WindowsCuda13 => "cuda13",
            LlamaCpp.WindowsVulkan => "vulkan",
            LlamaCpp.WindowsCpu => "cpu",
            _ => null,
        };
    }

    /// <summary>
    /// Resolves the llama.cpp executable-hash key for the current OS and architecture.
    /// Used as a fallback when no sidecar hash exists alongside the install. The Windows
    /// CPU/Vulkan/CUDA builds (and the two Linux builds) share an identical llama-server
    /// binary, so there is a single key per OS, plus per-arch on macOS.
    /// </summary>
    public static string? ResolveLlamaCppExecutableKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return LlamaCpp.WindowsExecutable;
        }

        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? LlamaCpp.LinuxArm64Executable
                : LlamaCpp.LinuxExecutable;
        }

        if (OperatingSystem.IsMacOS())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? LlamaCpp.MacOsArm64Executable
                : LlamaCpp.MacOsX64Executable;
        }

        return null;
    }

    /// <summary>
    /// Resolves the OmniVoice archive hash key for the current OS, architecture and
    /// (Windows-only) variant ("cpu" / "vulkan" / "cuda"). Returns null when the
    /// combination is unknown.
    /// </summary>
    /// <summary>
    /// Hash key for the audio.cpp archive that backs IndexTTS 2.5, picked from the platform
    /// and the backend the user chose at install time. macOS has a single arm64 Metal archive.
    /// </summary>
    public static string? ResolveIndexTts25AudioCppKey(string? backend)
    {
        if (OperatingSystem.IsMacOS())
        {
            return IndexTts25AudioCpp.EngineMacArm64;
        }

        if (OperatingSystem.IsWindows())
        {
            return backend switch
            {
                "cuda" => IndexTts25AudioCpp.EngineWindowsCuda,
                "vulkan" => IndexTts25AudioCpp.EngineWindowsVulkan,
                _ => IndexTts25AudioCpp.EngineWindowsCpu,
            };
        }

        if (OperatingSystem.IsLinux())
        {
            return backend switch
            {
                "cuda" => IndexTts25AudioCpp.EngineLinuxCuda,
                "vulkan" => IndexTts25AudioCpp.EngineLinuxVulkan,
                _ => IndexTts25AudioCpp.EngineLinuxCpu,
            };
        }

        return null;
    }

    public static string? ResolveOmniVoiceKey(string? windowsVariant)
    {
        if (OperatingSystem.IsWindows())
        {
            return windowsVariant switch
            {
                "cuda" => OmniVoice.WindowsCuda,
                "vulkan" => OmniVoice.WindowsVulkan,
                "cpu" => OmniVoice.WindowsCpu,
                _ => OmniVoice.WindowsVulkan, // Vulkan is the recommended default on Windows.
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            return OmniVoice.MacOs;
        }

        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? OmniVoice.LinuxArm64
                : OmniVoice.LinuxX64;
        }

        return null;
    }

    /// <summary>
    /// Resolves the Qwen3 TTS archive hash key for the current OS, architecture and
    /// (Windows-only) variant ("cpu" / "vulkan" / "cuda"). Returns null when the combination is unknown.
    /// </summary>
    public static string? ResolveQwen3TtsCppKey(string? windowsVariant)
    {
        if (OperatingSystem.IsWindows())
        {
            return windowsVariant switch
            {
                "cpu" => Qwen3TtsCpp.WindowsCpu,
                "vulkan" => Qwen3TtsCpp.WindowsVulkan,
                "cuda" => Qwen3TtsCpp.WindowsCuda,
                _ => Qwen3TtsCpp.WindowsVulkan, // Vulkan is the recommended default on Windows.
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            return Qwen3TtsCpp.MacOs;
        }

        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? Qwen3TtsCpp.LinuxArm64
                : Qwen3TtsCpp.LinuxX64;
        }

        return null;
    }

    /// <summary>
    /// Resolves the Kokoro TTS archive hash key for the current OS and architecture.
    /// Returns null when the platform is unsupported.
    /// </summary>
    public static string? ResolveKokoroTtsCppKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return KokoroTtsCpp.Windows;
        }

        if (OperatingSystem.IsMacOS())
        {
            return KokoroTtsCpp.MacOs;
        }

        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? KokoroTtsCpp.LinuxArm64
                : KokoroTtsCpp.LinuxX64;
        }

        return null;
    }

    /// <summary>
    /// Resolves the <see cref="Piper"/> archive key for the current OS/arch, matching the URL
    /// <c>TtsDownloadService</c> downloads. Returns null on an unsupported platform.
    /// </summary>
    public static string? ResolvePiperKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return Piper.Windows;
        }

        if (OperatingSystem.IsMacOS())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? Piper.MacOsArm64 : Piper.MacOs;
        }

        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? Piper.LinuxArm64
                : Piper.LinuxX64;
        }

        return null;
    }

    /// <summary>
    /// Detects which Windows llama.cpp variant is installed from its backend DLLs.
    /// Returns "cuda" / "cuda13" / "vulkan" / "cpu", or null if the folder doesn't look like a
    /// llama.cpp install.
    /// </summary>
    public static string? DetectLlamaCppWindowsVariant(string installFolder)
    {
        if (string.IsNullOrEmpty(installFolder) || !Directory.Exists(installFolder))
        {
            return null;
        }

        if (!File.Exists(Path.Combine(installFolder, "llama-server.exe")))
        {
            return null;
        }

        if (File.Exists(Path.Combine(installFolder, "ggml-cuda.dll")))
        {
            // Both CUDA builds ship the same ggml-cuda.dll name, so the CUDA major version is told
            // apart by the cudart redistributable unpacked alongside it (cudart64_12 vs cudart64_13).
            return File.Exists(Path.Combine(installFolder, "cudart64_13.dll")) ? "cuda13" : "cuda";
        }

        if (File.Exists(Path.Combine(installFolder, "ggml-vulkan.dll")))
        {
            return "vulkan";
        }

        return "cpu";
    }

    /// <summary>
    /// Detects which Linux llama.cpp variant is installed: the Vulkan archive only adds
    /// libggml-vulkan.so (llama-server itself is identical in both builds).
    /// Returns "vulkan" / "cpu", or null if the folder doesn't look like a llama.cpp install.
    /// </summary>
    public static string? DetectLlamaCppLinuxVariant(string installFolder)
    {
        if (string.IsNullOrEmpty(installFolder) || !File.Exists(Path.Combine(installFolder, "llama-server")))
        {
            return null;
        }

        return File.Exists(Path.Combine(installFolder, "libggml-vulkan.so")) ? "vulkan" : "cpu";
    }
}
