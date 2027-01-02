using System;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

// One per local engine process. Both output streams can report a selection, and a
// later explicit fallback must replace the initial device on the progress strip.
internal sealed partial class ComputeDeviceDetector
{
    private volatile string _device = string.Empty;

    public string Device => _device;

    // Match whole selection messages. A build banner, a loaded library, a device
    // inventory or a timestamped transcript can mention a GPU without using it.
    [GeneratedRegex(
        @"^(?:(?:whisper_backend_init(?:_gpu)?:\s*)?using\s+(?:device:?\s+)?" +
        @"|(?:[\w-]+:\s*)?(?:using\s+(?:preferred\s+GPU\s+)?)?backend:\s*" +
        @"|running on:\s*|device\s*[:=]\s*|falling back to\s+)" +
        @"(?<name>CUDA|Vulkan|ROCm|Metal|cuBLAS|CPU)(?::?(?<index>[0-9]+))?" +
        @"(?:\s+backend|\s+\(CPU-only\))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceSelection();

    public void Observe(string line)
    {
        line = line.Trim();
        // whisper.cpp announces the chosen GPU before trying to initialize it.
        // If that fails, don't keep advertising the attempted device.
        if (line.StartsWith("whisper_backend_init_gpu: failed to initialize ", StringComparison.OrdinalIgnoreCase))
        {
            _device = string.Empty;
            return;
        }

        if (line.Equals("cpu_only", StringComparison.OrdinalIgnoreCase) ||
            line.Equals("whisper_backend_init_gpu: no GPU found", StringComparison.OrdinalIgnoreCase))
        {
            _device = "CPU";
            return;
        }

        var match = DeviceSelection().Match(line);
        if (!match.Success)
        {
            return;
        }

        var name = match.Groups["name"].Value.ToUpperInvariant() switch
        {
            "VULKAN" => "Vulkan",
            "ROCM" => "ROCm",
            "METAL" => "Metal",
            "CUBLAS" => "cuBLAS",
            var other => other,
        };
        _device = name + match.Groups["index"].Value;
    }
}
