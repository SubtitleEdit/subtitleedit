using System;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

public static class WhisperEngineFactory
{
    /// <summary>
    /// Return WhisperEngine based on StaticName.
    /// </summary>
    /// <param name="staticName">StaticName property.</param>
    /// <returns>Whisper engine.</returns>
    /// <exception cref="NotImplementedException">If StaticName is not known.</exception>
    public static ISpeechToTextEngine MakeEngineFromStaticName(string staticName)
    {
        if (staticName == WhisperEngineCpp.StaticName)
        {
            return new WhisperEngineCpp();
        }

        if (staticName == WhisperEngineCppCuBlas.StaticName)
        {
            return new WhisperEngineCppCuBlas();
        }

        if (staticName == WhisperEngineCppVulkan.StaticName)
        {
            return new WhisperEngineCppVulkan();
        }

        if (staticName == WhisperEngineConstMe.StaticName)
        {
            return new WhisperEngineConstMe();
        }

        if (staticName == WhisperEngineOpenAi.StaticName)
        {
            return new WhisperEngineOpenAi();
        }

        if (staticName == WhisperEnginePurfviewFasterWhisperXxl.StaticName)
        {
            return new WhisperEnginePurfviewFasterWhisperXxl();
        }

        if (staticName == WhisperEngineWhisperX.StaticName)
        {
            return new WhisperEngineWhisperX();
        }

        if (staticName == Qwen3AsrCppEngine.StaticName)
        {
            return new Qwen3AsrCppEngine();
        }

        if (staticName == OpenAiCompatibleSttEngine.StaticName)
        {
            return new OpenAiCompatibleSttEngine();
        }

        if (staticName == OpenRouterSttEngine.StaticName)
        {
            return new OpenRouterSttEngine();
        }

        if (staticName == DashScopeQwen3SttEngine.StaticName)
        {
            return new DashScopeQwen3SttEngine();
        }

        if (staticName == GoogleCloudSttEngine.StaticName)
        {
            return new GoogleCloudSttEngine();
        }

        if (staticName == AzureSttEngine.StaticName)
        {
            return new AzureSttEngine();
        }

        throw new NotImplementedException();
    }
}
