using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.BatchConvert;

internal static class BatchTimeCodeAlignment
{
    public static async Task RunAsync(Subtitle subtitle, string video, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var engine = new CrispAsrParakeet();
        var l = Se.Language.Tools.BatchConvert;
        if (!File.Exists(engine.GetExecutable()))
        {
            throw new InvalidOperationException(string.Format(l.ImproveTimeCodesNotInstalledX, engine.Name));
        }

        var settings = Se.Settings.Tools.ImproveTimeCodes;
        var language = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(subtitle);
        var ranked = ImproveTimeCodesAligners.Rank(language);
        var aligner = ranked.FirstOrDefault(a => a.Choice == settings.Aligner && File.Exists(engine.GetModelForCmdLine(a.FileName)))
                      ?? ranked.First();
        var check = settings.CheckWithSpeechToText && ImproveTimeCodesAligners.CanCheckWithSpeechToText(language)
            ? ImproveTimeCodesAligners.PickSpeechToTextModel(engine, language, m => File.Exists(engine.GetModelForCmdLine(m.Name)))
            : null;
        var models = ImproveTimeCodesService.IsolationModels;
        (WhisperModel Model, string DisplayName)? isolation = settings.IsolateSpeech
            ? models.FirstOrDefault(m => m.Model.Name == settings.SpeechIsolationModelFileName, models[0])
            : null;
        if (isolation?.Model.Name == InworldVoiceIsolatorModel.FileName)
        {
            var installed = CrispAsrVersion.TryGet(engine.GetExecutable());
            var minimum = InworldVoiceIsolatorModel.MinimumRuntimeVersion;
            if (!CrispAsrVersion.IsAtLeast(installed, minimum))
            {
                throw new InvalidOperationException(string.Format(Se.Language.Video.AudioToText.XNeedsNewerCrispAsr,
                    InworldVoiceIsolatorModel.DisplayName, minimum, installed));
            }
        }

        var missing = ImproveTimeCodesService.MissingModels(engine, aligner, check, isolation);
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(string.Format(l.ImproveTimeCodesModelsMissingX,
                string.Join(", ", missing.Select(m => m.DisplayName))));
        }

        var service = new ImproveTimeCodesService(engine, video, -1, language,
            Math.Clamp(settings.MaxShiftSeconds, 0.1, 10.0), settings.AdjustStart, settings.AdjustEnd);
        var paragraphs = subtitle.Paragraphs.OrderBy(p => p.StartTime.TotalMilliseconds).ToList();
        var lines = paragraphs.Select(p => new SubtitleRetimer.Line(p.IsComment ? string.Empty : p.Text,
            p.StartTime.TotalSeconds, p.EndTime.TotalSeconds)).ToList();
        var result = await service.AlignAsync(lines, aligner, check, isolation, cancellationToken);
        // The window can show a warning and let the user review a degraded result.
        // An unattended run must not silently save it as a successful conversion.
        if (result.IsolationFailed || result.SpeechToTextFailed)
        {
            var messages = Se.Language.Tools.ImproveTimeCodes;
            throw new InvalidOperationException(result.IsolationFailed ? messages.IsolateSpeechFailed : messages.SpeechToTextFailed);
        }

        var placements = SubtitleRetimer.DefaultPlacements(lines, result.Lines);
        var shots = settings.SnapToShotChanges ? ShotChangesHelper.FromDisk(video) : null;
        ImproveTimeCodesService.Settle(lines, placements, shots,
            () => WaveFileExtractor.GetTimelineOffsetMilliseconds(video) / 1000.0);

        cancellationToken.ThrowIfCancellationRequested();
        for (var i = 0; i < paragraphs.Count; i++)
        {
            paragraphs[i].StartTime = new TimeCode(Math.Round(placements[i].StartSeconds * 1000));
            paragraphs[i].EndTime = new TimeCode(Math.Round(placements[i].EndSeconds * 1000));
        }
    }
}
