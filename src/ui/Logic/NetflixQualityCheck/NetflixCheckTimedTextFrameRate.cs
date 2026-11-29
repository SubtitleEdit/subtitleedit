using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;

namespace Nikse.SubtitleEdit.Logic.NetflixQualityCheck;

public class NetflixCheckTimedTextFrameRate : INetflixQualityChecker
{

    public string Name { get; set; }

    public NetflixCheckTimedTextFrameRate(string name)
    {
        Name = name;
    }

    public void Check(Subtitle subtitle, NetflixQualityController controller)
    {
        var header = subtitle?.Header;
        if (header == null || !header.Contains("frameRate", StringComparison.Ordinal))
        {
            return;
        }

        var xml = new XmlDocument { XmlResolver = null };
        try
        {
            xml.LoadXml(header);
        }
        catch (XmlException)
        {
            return;
        }

        var root = xml.DocumentElement;
        const string legacyParameterNamespace = "http://www.w3.org/2006/10/ttaf1#parameter";
        var frameRate = root?.GetAttributeNode("frameRate", TimedText10.TtmlParameterNamespace) ??
                        root?.GetAttributeNode("frameRate", legacyParameterNamespace);
        if (frameRate == null)
        {
            return;
        }

        if (!int.TryParse(frameRate.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rate) || rate <= 0)
        {
            controller.AddRecord(null, null, string.Format(Se.Language.Tools.NetflixCheckAndFix.FrameRateIsInvalidX, frameRate.Value));
            return;
        }

        var multiplier = root!.GetAttributeNode("frameRateMultiplier", frameRate.NamespaceURI);
        if (multiplier == null)
        {
            CheckFrameRate(rate, controller);
            return;
        }

        var parts = multiplier.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var numerator) || numerator <= 0 ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var denominator) || denominator <= 0)
        {
            controller.AddRecord(null, null, Se.Language.Tools.NetflixCheckAndFix.FrameRateIsInvalid);
            return;
        }

        CheckFrameRate((double)rate * numerator / denominator, controller);
    }

    private static readonly List<double> ValidFrameRates = new List<double>
        {
            23.98,
            24,
            25,
            29.97,
            30,
            50,
            59.94,
            60
        };

    private static void CheckFrameRate(double fr, NetflixQualityController controller)
    {
        foreach (var validFrameRate in ValidFrameRates)
        {
            if (Math.Abs(validFrameRate - fr) < 0.01)
            {
                return;
            }
        }
        controller.AddRecord(null, null, Se.Language.Tools.NetflixCheckAndFix.FrameRateIsInvalid);
    }
}
