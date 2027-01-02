using Nikse.SubtitleEdit.Features.Video.SpeechToText;

namespace UITests.Features.Video.SpeechToText;

public class ComputeDeviceDetectorTests
{
    [Theory]
    [InlineData("whisper_backend_init_gpu: using CUDA0 backend", "CUDA0")]
    [InlineData("whisper_backend_init_gpu: using Vulkan1 backend", "Vulkan1")]
    [InlineData("whisper_backend_init_gpu: using Metal backend", "Metal")]
    [InlineData("using device CUDA0", "CUDA0")]
    [InlineData("using device: CUDA0", "CUDA0")]
    [InlineData("whisper_backend_init_gpu: using device CUDA0", "CUDA0")]
    [InlineData("crispasr_init_gpu_backend: using preferred GPU backend: CUDA0", "CUDA0")]
    [InlineData("using preferred GPU backend: Vulkan1", "Vulkan1")]
    [InlineData("using backend: CPU", "CPU")]
    [InlineData("cohere: backend: ROCm0", "ROCm0")]
    [InlineData("running on: CUDA", "CUDA")]
    [InlineData("using cuBLAS", "cuBLAS")]
    [InlineData("Device: cuda:1", "CUDA1")]
    [InlineData(" device = cpu ", "CPU")]
    [InlineData("using CPU", "CPU")]
    [InlineData("cpu_only", "CPU")]
    [InlineData("whisper_backend_init_gpu: no GPU found", "CPU")]
    public void ReadsSelectedDevice(string line, string expected)
    {
        var detector = new ComputeDeviceDetector();
        detector.Observe(line);
        Assert.Equal(expected, detector.Device);
    }

    [Theory]
    [InlineData("ggml_cuda_init: found 1 CUDA devices:")]
    [InlineData("load_backend: loaded CUDA backend from /x/libggml-cuda.so")]
    [InlineData("Torch not compiled with CUDA enabled")]
    [InlineData("CUDA failed with error out of memory")]
    [InlineData("CUBLAS_STATUS_NOT_SUPPORTED")]
    [InlineData("processing 'Metal.wav'")]
    [InlineData("[00:00:01.000 --> 00:00:03.000] Heavy metal")]
    [InlineData("[00:00:01.000 --> 00:00:03.000] using CUDA")]
    [InlineData("speaker: using CUDA")]
    [InlineData("using CPU instructions")]
    [InlineData("device = cuda unavailable")]
    [InlineData("")]
    public void IgnoresNonSelectionOutput(string line)
    {
        var detector = new ComputeDeviceDetector();
        detector.Observe(line);
        Assert.Empty(detector.Device);
    }

    [Fact]
    public void FailedGpuInitializationClearsTheAttemptedDevice()
    {
        var detector = new ComputeDeviceDetector();
        detector.Observe("whisper_backend_init_gpu: using CUDA0 backend");
        detector.Observe("whisper_backend_init_gpu: failed to initialize CUDA0 backend");
        Assert.Empty(detector.Device);
        detector.Observe("using CPU");
        Assert.Equal("CPU", detector.Device);
    }

    [Fact]
    public void CrispAsrCudaBuildCanRunOnCpu()
    {
        var detector = new ComputeDeviceDetector();
        detector.Observe("crispasr 0.8.50 (git 5c96e552, Release) [backends: cpu,cuda]");
        detector.Observe("load_backend: loaded CPU backend from /x/libggml-cpu-haswell.so");
        Assert.Empty(detector.Device);
        detector.Observe("cohere: backend: CPU (CPU-only)");
        Assert.Equal("CPU", detector.Device);
    }

    [Fact]
    public void LaterFallbackOnlyChangesTheReportingProcess()
    {
        var first = new ComputeDeviceDetector();
        first.Observe("using CUDA0");
        var next = new ComputeDeviceDetector();
        Assert.Empty(next.Device);
        next.Observe("using Metal");
        first.Observe("falling back to CPU");
        Assert.Equal("CPU", first.Device);
        Assert.Equal("Metal", next.Device);
    }
}
