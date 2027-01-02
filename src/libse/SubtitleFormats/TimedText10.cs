using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    /// <summary>
    /// See http://www.w3.org/TR/ttaf1-dfxp/
    /// Timed Text Markup Language (TTML) 1.0
    /// W3C Recommendation 18 November 2010
    /// </summary>
    public class TimedText10 : SubtitleFormat
    {
        public override string Extension => Configuration.Settings.SubtitleSettings.TimedText10FileExtension;

        public const string NameOfFormat = "Timed Text 1.0";

        public override string Name => NameOfFormat;

        public override double MaxTimeCodeTotalMilliseconds => TimeCode.MaxSupportedTotalMilliseconds; // 3+ digit hours (#16937)

        // Carries the region of every paragraph, and the regions themselves in the header.
        public override bool HasPositionSupport => true;

        public static string TtmlNamespace => "http://www.w3.org/ns/ttml";
        public static string TtmlParameterNamespace => "http://www.w3.org/ns/ttml#parameter";
        public static string TtmlStylingNamespace => "http://www.w3.org/ns/ttml#styling";
        public static string TtmlMetadataNamespace => "http://www.w3.org/ns/ttml#metadata";

        public override bool IsMine(List<string> lines, string fileName)
        {
            var xmlAsString = JoinLinesTrimmed(lines);

            if (xmlAsString.Contains("xmlns:tts=\"http://www.w3.org/2006/04"))
            {
                return false;
            }

            if (xmlAsString.Contains("<rosetta:format>imsc-rosetta</rosetta:format>", StringComparison.Ordinal))
            {
                return false;
            }

            if (xmlAsString.Contains("http://www.w3.org/ns/ttml"))
            {
                xmlAsString = xmlAsString.RemoveControlCharactersButWhiteSpace();

                if (xmlAsString.Contains("profile/imsc1"))
                {
                    var f = new TimedTextImsc11();
                    if (f.IsMine(lines, fileName))
                    {
                        return false;
                    }
                }

                var xml = new XmlDocument { XmlResolver = null };
                try
                {
                    xml.LoadXml(xmlAsString);
                    var nsmgr = new XmlNamespaceManager(xml.NameTable);
                    nsmgr.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
                    var nds = xml.DocumentElement.SelectSingleNode("ttml:body", nsmgr);
                    var paragraphs = nds.SelectNodes("//ttml:p", nsmgr);
                    return paragraphs != null && paragraphs.Count > 0;
                }
                catch
                {
                    try
                    {
                        xml.LoadXml(FixBadXml(xmlAsString));
                        var nsmgr = new XmlNamespaceManager(xml.NameTable);
                        nsmgr.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
                        var nds = xml.DocumentElement.SelectSingleNode("ttml:body", nsmgr);
                        var paragraphs = nds.SelectNodes("//ttml:p", nsmgr);

                        // Leave the repaired file to the more specific format. Check the marker, not that
                        // format's IsMine: it calls this method again, which ran into this branch again
                        // and recursed until a stack overflow killed the app (a bare '&' was enough).
                        var isSpecificFormat = this is NetflixTimedText || this is SmpteTt2052;
                        if (!isSpecificFormat && paragraphs != null && paragraphs.Count > 0 &&
                            (NetflixTimedText.HasNetflixMarker(lines, fileName) || SmpteTt2052.HasSmpteTt2052Marker(lines, fileName)))
                        {
                            return false;
                        }

                        return paragraphs != null && paragraphs.Count > 0;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex.Message);
                    }
                }
            }

            return false;
        }

        private static readonly Regex UnsupportedAngleBracketRegex = new Regex(@"<(?!(/?(i|b|u)>|font[ >]|/font>|br\s*/?>))", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Escapes '&lt;' characters that do not open a known markup tag, so literal angle
        /// brackets in subtitle text (e.g. "3 &lt; 5") survive the XML parse instead of making
        /// it fail - which would strip all brackets from the paragraph.
        /// </summary>
        internal static string EscapeUnsupportedAngleBrackets(string text)
        {
            return UnsupportedAngleBracketRegex.Replace(text, "&lt;");
        }

        // Used when a file has no ttp:tickRate, as Subtitle Edit writes its own ticks without one.
        private const long DefaultTickRate = TimeSpan.TicksPerSecond;

        /// <summary>Ticks per second of "t" time codes, from the document's ttp:tickRate.</summary>
        internal static long GetTickRate(XmlDocument xml)
        {
            var root = xml.DocumentElement;
            var attribute = root.Attributes["tickRate", TtmlParameterNamespace] ?? root.Attributes["ttp:tickRate"];
            return attribute != null && long.TryParse(attribute.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tickRate) && tickRate > 0
                ? tickRate
                : DefaultTickRate;
        }

        // Frame offsets (108000f) count frames from zero. On the media clock they
        // use the effective rate even when the editor displays non-drop time codes.
        private static double FrameOffsetClockRate(XmlDocument xml, double rate)
        {
            var timeBase = xml?.DocumentElement?.GetAttribute("timeBase", TtmlParameterNamespace);
            return xml == null || timeBase == "smpte" || timeBase == "clock"
                ? GetTimeCodeFrameRate(rate)
                : GetFrameForCalculation(rate);
        }

        private static double GetFrameOffsetRate(XmlDocument xml)
        {
            var root = xml.DocumentElement;
            if (!int.TryParse(root.GetAttribute("frameRate", TtmlParameterNamespace), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rate) || rate <= 0)
            {
                // A new TTML document may not declare a frame rate yet.
                var fps = Configuration.Settings.General.CurrentFrameRate;
                rate = (int)Math.Round(fps, MidpointRounding.AwayFromZero);
                root.SetAttribute("frameRate", TtmlParameterNamespace, rate.ToString(CultureInfo.InvariantCulture));
                if (Math.Abs(fps - rate * 1000.0 / 1001) < 0.001)
                {
                    root.SetAttribute("frameRateMultiplier", TtmlParameterNamespace, "1000 1001");
                }
            }

            return ApplyFrameRateMultiplier(root, rate);
        }

        internal static double? GetDeclaredFrameRate(XmlDocument xml)
        {
            var root = xml.DocumentElement;
            var attribute = root.Attributes["frameRate", TtmlParameterNamespace] ?? root.Attributes["ttp:frameRate"];
            if (!double.TryParse(attribute?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate))
            {
                return null;
            }

            var effective = ApplyFrameRateMultiplier(root, rate);
            // Keep the familiar editor rates for NTSC. Frame conversions use the exact fractions.
            if (Math.Abs(effective - 23.976) < 0.001)
            {
                return 23.976;
            }

            if (Math.Abs(effective - 29.97) < 0.001)
            {
                return 29.97;
            }

            // The editor accepts rates up to 1000 fps, including animation and high
            // frame rate video. A bad multiplier should not discard a usable base rate.
            if (effective >= 0.001 && effective <= 1000)
            {
                return effective;
            }

            return rate >= 0.001 && rate <= 1000 ? rate : (double?)null;
        }

        private static double ApplyFrameRateMultiplier(XmlElement root, double rate)
        {
            var attribute = root.Attributes["frameRateMultiplier", TtmlParameterNamespace] ?? root.Attributes["ttp:frameRateMultiplier"];
            if (attribute == null)
            {
                return rate;
            }

            var multiplier = attribute.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (multiplier.Length == 2 &&
                int.TryParse(multiplier[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var numerator) && numerator > 0 &&
                int.TryParse(multiplier[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var denominator) && denominator > 0)
            {
                return rate * (double)numerator / denominator;
            }

            return rate;
        }

        internal static string ConvertToTimeString(TimeCode time, XmlDocument xml, string timeCodeFormat = null)
        {
            timeCodeFormat ??= Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormat;
            timeCodeFormat = timeCodeFormat.Trim().ToLowerInvariant();
            if (timeCodeFormat == "source" && !string.IsNullOrWhiteSpace(Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource))
            {
                timeCodeFormat = Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource.Trim().ToLowerInvariant();
            }

            switch (timeCodeFormat)
            {
                case "source":
                case "seconds":
                    return string.Format(CultureInfo.InvariantCulture, "{0:0.0##}s", time.TotalSeconds);
                case "milliseconds":
                    return string.Format(CultureInfo.InvariantCulture, "{0}ms", time.TotalMilliseconds);
                case "frames":
                    var rate = FrameOffsetClockRate(xml, GetFrameOffsetRate(xml));
                    var frames = (int)Math.Round(time.TotalMilliseconds / (TimeCode.BaseUnit / rate), MidpointRounding.AwayFromZero);
                    return frames.ToString(CultureInfo.InvariantCulture) + "f";
                case "ticks":
                    // At low tick rates rounding to whole ticks can collapse a short cue.
                    // TTML allows fractional ticks, but not exponential notation.
                    return (time.TotalSeconds * GetTickRate(xml)).ToString("0.#########", CultureInfo.InvariantCulture) + "t";
                case "hh:mm:ss.ms":
                    return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}.{3:000}", time.Hours, time.Minutes, time.Seconds, time.Milliseconds);
                case "hh:mm:ss.ms-two-digits":
                    {
                        // round on the total so 995-999 ms carries into the second instead of
                        // writing a three-digit ".100" that reloads 0.9 s early
                        var hundredths = new TimeCode(Math.Round(time.TotalMilliseconds / 10.0) * 10.0);
                        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}.{3:00}", hundredths.Hours, hundredths.Minutes, hundredths.Seconds, hundredths.Milliseconds / 10);
                    }
                case "hh:mm:ss,ms":
                    return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00},{3:000}", time.Hours, time.Minutes, time.Seconds, time.Milliseconds);
                default:
                    return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}:{3:00}", time.Hours, time.Minutes, time.Seconds, MillisecondsToFramesMaxFrameRate(time.Milliseconds));
            }
        }

        public static void AddStyleToXml(XmlDocument xml, XmlNode head, XmlNamespaceManager nsmgr, string name, string fontFamily, string fontWeight, string fontStyle, string color, string fontSize)
        {
            var styleNode = xml.CreateNode(XmlNodeType.Element, string.Empty, "style", nsmgr.LookupNamespace("ttml"));

            XmlAttribute attr = xml.CreateAttribute("xml:id", TtmlStylingNamespace);
            attr.InnerText = name;
            styleNode.Attributes.Append(attr);

            attr = xml.CreateAttribute("tts:fontFamily", TtmlStylingNamespace);
            attr.InnerText = fontFamily;
            styleNode.Attributes.Append(attr);

            attr = xml.CreateAttribute("tts:fontWeight", TtmlStylingNamespace);
            attr.InnerText = fontWeight;
            styleNode.Attributes.Append(attr);

            attr = xml.CreateAttribute("tts:fontStyle", TtmlStylingNamespace);
            attr.InnerText = fontStyle;
            styleNode.Attributes.Append(attr);

            attr = xml.CreateAttribute("tts:color", TtmlStylingNamespace);
            attr.InnerText = color;
            styleNode.Attributes.Append(attr);

            attr = xml.CreateAttribute("tts:fontSize", TtmlStylingNamespace);
            attr.InnerText = fontSize;
            styleNode.Attributes.Append(attr);

            foreach (XmlNode innerNode in head.ChildNodes)
            {
                if (innerNode.Name == "styling")
                {
                    innerNode.AppendChild(styleNode);
                    break;
                }
            }
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            bool hasStyleHead = false;
            bool convertedFromSubStationAlpha = false;
            if (subtitle.Header != null)
            {
                try
                {
                    var x = new XmlDocument();
                    x.LoadXml(subtitle.Header);
                    var xnsmgr = new XmlNamespaceManager(x.NameTable);
                    xnsmgr.AddNamespace("ttml", TtmlNamespace);
                    hasStyleHead = x.DocumentElement.SelectSingleNode("ttml:head", xnsmgr) != null;
                }
                catch
                {
                    // ignore
                }
                if (!hasStyleHead && (subtitle.Header.Contains("[V4+ Styles]") || subtitle.Header.Contains("[V4 Styles]")))
                {
                    subtitle.Header = SubStationAlphaHeaderToTimedText(subtitle); // save new xml with styles in header
                    convertedFromSubStationAlpha = true;
                    hasStyleHead = true;
                }
            }

            var xml = new XmlDocument();
            var nsmgr = new XmlNamespaceManager(xml.NameTable);
            nsmgr.AddNamespace("ttml", TtmlNamespace);
            nsmgr.AddNamespace("ttp", TtmlParameterNamespace);
            nsmgr.AddNamespace("tts", TtmlStylingNamespace);
            nsmgr.AddNamespace("ttm", TtmlMetadataNamespace);
            string xmlStructure = "<?xml version=\"1.0\" encoding=\"utf-8\" ?>" + Environment.NewLine +
            "<tt xmlns=\"" + TtmlNamespace + "\" xmlns:ttp=\"" + TtmlParameterNamespace + "\" ttp:timeBase=\"media\" xmlns:tts=\"" + TtmlStylingNamespace + "\" xml:lang=\"en\" xmlns:ttm=\"" + TtmlMetadataNamespace + "\">" + Environment.NewLine +
            "   <head>" + Environment.NewLine +
            "       <metadata>" + Environment.NewLine +
            "           <ttm:title></ttm:title>" + Environment.NewLine +
            "      </metadata>" + Environment.NewLine +
            "       <styling>" + Environment.NewLine +
            "         <style xml:id=\"s0\" tts:backgroundColor=\"black\" tts:fontStyle=\"normal\" tts:fontSize=\"16px\" tts:fontFamily=\"sansSerif\" tts:color=\"white\" />" + Environment.NewLine +
            "      </styling>" + Environment.NewLine +
            "       <layout>" + Environment.NewLine +
            // Left column
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 10%\" tts:displayAlign=\"before\" tts:textAlign=\"start\" xml:id=\"topLeft\" />" + Environment.NewLine +
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 30%\" tts:displayAlign=\"center\" tts:textAlign=\"start\" xml:id=\"centerLeft\" />" + Environment.NewLine +
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 50%\" tts:displayAlign=\"after\" tts:textAlign=\"start\" xml:id=\"bottomLeft\" />" + Environment.NewLine +
            // Middle column
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 10%\" tts:displayAlign=\"before\" tts:textAlign=\"center\" xml:id=\"topCenter\" />" + Environment.NewLine +
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 30%\" tts:displayAlign=\"center\" tts:textAlign=\"center\" xml:id=\"centerCenter\" />" + Environment.NewLine +
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 50%\" tts:displayAlign=\"after\" tts:textAlign=\"center\" xml:id=\"bottomCenter\" />" + Environment.NewLine +
            // Right column
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 10%\" tts:displayAlign=\"before\" tts:textAlign=\"end\" xml:id=\"topRight\" />" + Environment.NewLine +
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 30%\" tts:displayAlign=\"center\" tts:textAlign=\"end\" xml:id=\"centerRight\" />" + Environment.NewLine +
            "           <region tts:extent=\"80% 40%\" tts:origin=\"10% 50%\" tts:displayAlign=\"after\" tts:textAlign=\"end\" xml:id=\"bottomRight\" />" + Environment.NewLine +
            "       </layout>" + Environment.NewLine +
            "   </head>" + Environment.NewLine +
            "   <body style=\"s0\">" + Environment.NewLine +
            "       <div />" + Environment.NewLine +
            "   </body>" + Environment.NewLine +
            "</tt>";
            if (!hasStyleHead || string.IsNullOrEmpty(subtitle.Header))
            {
                xml.LoadXml(xmlStructure);
            }
            else
            {
                xml.LoadXml(subtitle.Header);
                XmlNode bodyNode = xml.DocumentElement.SelectSingleNode("//ttml:body", nsmgr);
                XmlNode divNode = null;
                if (bodyNode != null)
                {
                    divNode = bodyNode.SelectSingleNode("ttml:div", nsmgr);
                }

                if (divNode == null)
                {
                    divNode = xml.DocumentElement.SelectSingleNode("//ttml:body", nsmgr).FirstChild;
                }

                if (divNode != null)
                {
                    // Remove all but first div
                    var innerNodeCount = 0;
                    var innerNodeList = new List<XmlNode>();
                    foreach (XmlNode innerNode in bodyNode.SelectNodes("ttml:div", nsmgr))
                    {
                        if (innerNodeCount > 0)
                        {
                            innerNodeList.Add(innerNode);
                        }

                        innerNodeCount++;
                    }
                    foreach (XmlNode child in innerNodeList)
                    {
                        bodyNode.RemoveChild(child);
                    }

                    var lst = new List<XmlNode>();
                    foreach (XmlNode child in divNode.ChildNodes)
                    {
                        lst.Add(child);
                    }

                    foreach (XmlNode child in lst)
                    {
                        divNode.RemoveChild(child);
                    }
                }
                else if (bodyNode == null)  // Don't reload xml if body node exists, otherwise we rewrite header edited by styling form
                {
                    xml.LoadXml(xmlStructure);
                }
            }

            // Declare namespaces in the root node if not declared
            xml.DocumentElement.SetAttribute("xmlns", TtmlNamespace);
            xml.DocumentElement.SetAttribute("xmlns:ttp", TtmlParameterNamespace);
            xml.DocumentElement.SetAttribute("xmlns:tts", TtmlStylingNamespace);
            xml.DocumentElement.SetAttribute("xmlns:ttm", TtmlMetadataNamespace);

            XmlNode body = xml.DocumentElement.SelectSingleNode("ttml:body", nsmgr);
            string defaultStyle = Guid.NewGuid().ToString();
            if (body.Attributes["style"] != null)
            {
                defaultStyle = body.Attributes["style"].InnerText;
            }

            XmlNode div = xml.DocumentElement.SelectSingleNode("//ttml:body", nsmgr).SelectSingleNode("ttml:div", nsmgr);
            if (div == null)
            {
                div = xml.DocumentElement.SelectSingleNode("//ttml:body", nsmgr).FirstChild;
            }

            if (div == null)
            {
                div = xml.CreateElement("div");
                body.AppendChild(div);
            }

            var no = 0;
            var headerStyles = GetStylesFromHeader(xml);
            var regions = GetRegionsFromHeader(xml);
            var regionsCache = new TopBottomRegionsCache();
            var languages = GetUsedLanguages(subtitle);
            if (languages.Count > 0)
            {
                var divParentNode = div.ParentNode;
                foreach (var p in subtitle.Paragraphs)
                {
                    if (p.Language == null)
                    {
                        if (p.NewSection)
                        {
                            div = xml.CreateElement("div", TtmlNamespace);
                            divParentNode.AppendChild(div);
                        }
                        XmlNode paragraph = MakeParagraph(subtitle, xml, defaultStyle, no, headerStyles, regions, regionsCache, p);
                        div.AppendChild(paragraph);
                        no++;
                    }
                }

                foreach (var language in languages)
                {
                    div = xml.CreateElement("div", TtmlNamespace);
                    XmlAttribute attr = xml.CreateAttribute("xml:lang", "http://www.w3.org/XML/1998/namespace");
                    attr.Value = language;
                    div.Attributes.Append(attr);
                    divParentNode.AppendChild(div);
                    var firstParagraph = true;
                    foreach (var p in subtitle.Paragraphs)
                    {
                        if (p.Language != null && p.Language.Equals(language, StringComparison.OrdinalIgnoreCase))
                        {
                            if (p.NewSection && !firstParagraph)
                            {
                                div = xml.CreateElement("div", TtmlNamespace);
                                attr = xml.CreateAttribute("xml:lang", "http://www.w3.org/XML/1998/namespace");
                                attr.Value = language;
                                div.Attributes.Append(attr);
                                divParentNode.AppendChild(div);
                            }
                            firstParagraph = false;
                            XmlNode paragraph = MakeParagraph(subtitle, xml, defaultStyle, no, headerStyles, regions, regionsCache, p);
                            div.AppendChild(paragraph);
                            no++;
                        }
                    }
                }

                if (divParentNode != null && divParentNode.HasChildNodes && !divParentNode.FirstChild.HasChildNodes)
                {
                    divParentNode.RemoveChild(divParentNode.FirstChild);
                }
            }
            else
            {
                var divParentNode = div.ParentNode;
                foreach (var p in subtitle.Paragraphs)
                {
                    if (p.NewSection)
                    {
                        div = xml.CreateElement("div", TtmlNamespace);
                        divParentNode.AppendChild(div);
                    }
                    if (convertedFromSubStationAlpha && string.IsNullOrEmpty(p.Style))
                    {
                        p.Style = p.Extra;
                    }

                    XmlNode paragraph = MakeParagraph(subtitle, xml, defaultStyle, no, headerStyles, regions, regionsCache, p);
                    div.AppendChild(paragraph);
                    no++;
                }

                if (divParentNode != null && divParentNode.HasChildNodes && !divParentNode.FirstChild.HasChildNodes)
                {
                    divParentNode.RemoveChild(divParentNode.FirstChild);
                }
            }

            return ToUtf8XmlString(xml).Replace(" xmlns=\"\"", string.Empty).Replace(" xmlns:tts=\"http://www.w3.org/ns/10/ttml#style\">", ">");
        }

        public static string SubStationAlphaHeaderToTimedText(Subtitle subtitle)
        {
            var x = new XmlDocument();
            x.LoadXml(new TimedText10().ToText(new Subtitle(), "tt")); // load default xml
            var xnsmgr = new XmlNamespaceManager(x.NameTable);
            xnsmgr.AddNamespace("ttml", TtmlNamespace);
            var styleHead = x.DocumentElement.SelectSingleNode("ttml:head", xnsmgr);
            styleHead.SelectSingleNode("ttml:styling", xnsmgr).RemoveAll();
            foreach (string styleName in AdvancedSubStationAlpha.GetStylesFromHeader(subtitle.Header))
            {
                try
                {
                    var ssaStyle = AdvancedSubStationAlpha.GetSsaStyle(styleName, subtitle.Header);
                    if (ssaStyle != null)
                    {
                        string fontStyle = "normal";
                        if (ssaStyle.Italic)
                        {
                            fontStyle = "italic";
                        }

                        string fontWeight = "normal";
                        if (ssaStyle.Bold)
                        {
                            fontWeight = "bold";
                        }

                        AddStyleToXml(x, styleHead, xnsmgr, ssaStyle.Name, ssaStyle.FontName, fontWeight, fontStyle, Utilities.ColorToHex(ssaStyle.Primary), ssaStyle.FontSize.ToString(CultureInfo.InvariantCulture));
                    }
                }
                catch
                {
                    // ignored
                }
            }
            return x.OuterXml;
        }

        // In ASS alignment order, from {\an1} through {\an9}.
        private static readonly string[] BuiltInRegions =
        {
            "bottomLeft", "bottomCenter", "bottomRight",
            "centerLeft", "centerCenter", "centerRight",
            "topLeft", "topCenter", "topRight"
        };

        // Scan the header at most once per direction per save. Only built-in regions
        // are added during serialization, so the custom candidates stay valid.
        private sealed class TopBottomRegionsCache
        {
            private List<string> _top;
            private List<string> _bottom;

            public List<string> Top(XmlDocument xml) =>
                _top ??= GetRegionsTopFromHeader(xml).Except(BuiltInRegions).ToList();

            public List<string> Bottom(XmlDocument xml) =>
                _bottom ??= GetRegionsBottomFromHeader(xml).Except(BuiltInRegions).ToList();
        }

        private static string ResolveRegion(XmlDocument xml, List<string> regions, TopBottomRegionsCache cache, Paragraph p, string text)
        {
            var region = !string.IsNullOrEmpty(p.Region) && regions.Contains(p.Region) ? p.Region : GetEffect(p, "region");
            int alignment;
            if (text.Length >= 6 && text.StartsWith(@"{\an", StringComparison.Ordinal) &&
                text[4] >= '1' && text[4] <= '9' && text[5] == '}')
            {
                alignment = text[4] - '0';
            }
            else
            {
                // Loading adds a tag for built-in positions and custom top regions.
                // Other custom regions have no tag, so leave them alone on save.
                if (string.IsNullOrEmpty(region) || region == "bottomCenter" || text.Contains(@"{\an") ||
                    (!BuiltInRegions.Contains(region) && !cache.Top(xml).Contains(region)))
                {
                    return region;
                }

                alignment = 2;
            }

            var target = BuiltInRegions[alignment - 1];
            if (region == target)
            {
                return region;
            }

            if (alignment == 2 || alignment == 8)
            {
                var candidates = alignment == 8 ? cache.Top(xml) : cache.Bottom(xml);
                if (candidates.Contains(region))
                {
                    return region;
                }

                var name = alignment == 8 ? "top" : "bottom";
                var custom = candidates.Count == 1 ? candidates[0] :
                    candidates.FirstOrDefault(r => string.Equals(r, name, StringComparison.OrdinalIgnoreCase));
                if (custom != null)
                {
                    return custom;
                }
            }

            if (!regions.Contains(target) && AddDefaultRegionIfNotExists(xml, target))
            {
                regions.Add(target);
            }

            return regions.Contains(target) ? target : region;
        }

        private static XmlNode MakeParagraph(Subtitle subtitle, XmlDocument xml, string defaultStyle, int no, List<string> headerStyles, List<string> regions, TopBottomRegionsCache regionsCache, Paragraph p)
        {
            XmlNode paragraph = xml.CreateElement("p", "http://www.w3.org/ns/ttml");
            string text = p.Text.RemoveControlCharactersButWhiteSpace();

            var region = ResolveRegion(xml, regions, regionsCache, p, text);
            text = Utilities.RemoveSsaTags(text);
            text = HtmlUtil.FixInvalidItalicTags(text);

            // Trying to parse and convert paragraph content
            try
            {
                text = string.Join("<br/>", text.SplitToLines());
                var paragraphContent = new XmlDocument { PreserveWhitespace = true };

                try
                {
                    paragraphContent.LoadXml($"<root>{text.Replace("&", "&amp;")}</root>");
                }
                catch
                {
                    var guid = Guid.NewGuid().ToString();
                    var tempText = text.Replace("&amp;", guid);
                    tempText = tempText.Replace("&", "&amp;");
                    tempText = tempText.Replace(guid, "&amp;");
                    paragraphContent.LoadXml($"<root>{tempText}</root>");
                }

                ConvertParagraphNodeToTtmlNode(paragraphContent.DocumentElement, xml, paragraph);
            }
            catch  // Wrong markup (e.g. a literal "5 < 6" in the text): keep the words and line breaks, drop the tags
            {
                // Stripping every < and > turned "<i>Two</i> lines<br/>here 5 < 6" into
                // "iTwo/i linesbr/here 5 6" - the tags became text and the line break was lost.
                var fallbackLines = text.Split(new[] { "<br/>" }, StringSplitOptions.None);
                for (var i = 0; i < fallbackLines.Length; i++)
                {
                    if (i > 0)
                    {
                        paragraph.AppendChild(xml.CreateElement("br"));
                    }

                    paragraph.AppendChild(xml.CreateTextNode(HtmlUtil.RemoveHtmlTags(fallbackLines[i], true)));
                }
            }

            XmlAttribute start = xml.CreateAttribute("begin");
            start.InnerText = ConvertToTimeString(p.StartTime, xml);
            paragraph.Attributes.Append(start);

            XmlAttribute id = xml.CreateAttribute("xml:id");
            id.InnerText = "p" + no;
            paragraph.Attributes.Append(id);

            XmlAttribute end = xml.CreateAttribute("end");
            end.InnerText = ConvertToTimeString(p.EndTime, xml);
            paragraph.Attributes.Append(end);

            if (!string.IsNullOrEmpty(region))
            {
                XmlAttribute regionAttribute = xml.CreateAttribute("region");
                regionAttribute.InnerText = region;
                paragraph.Attributes.Append(regionAttribute);
            }

            string xmlSpace = GetEffect(p, "xml:space");
            if (!string.IsNullOrEmpty(xmlSpace))
            {
                XmlAttribute xmlSpaceAttribute = xml.CreateAttribute("xml:space");
                xmlSpaceAttribute.InnerText = xmlSpace;
                paragraph.Attributes.Append(xmlSpaceAttribute);
            }

            string ttsFontSize = GetEffect(p, "tts:fontSize");
            if (!string.IsNullOrEmpty(ttsFontSize))
            {
                XmlAttribute ttsFontSizeAttribute = xml.CreateAttribute("tts:fontSize", TtmlStylingNamespace);
                ttsFontSizeAttribute.InnerText = ttsFontSize;
                paragraph.Attributes.Append(ttsFontSizeAttribute);
            }

            string ttsFontFamily = GetEffect(p, "tts:fontFamily");
            if (!string.IsNullOrEmpty(ttsFontFamily))
            {
                XmlAttribute ttsFontFamilyAttribute = xml.CreateAttribute("tts:fontFamily", TtmlStylingNamespace);
                ttsFontFamilyAttribute.InnerText = ttsFontFamily;
                paragraph.Attributes.Append(ttsFontFamilyAttribute);
            }

            string ttsBackgroundColor = GetEffect(p, "tts:backgroundColor");
            if (!string.IsNullOrEmpty(ttsBackgroundColor))
            {
                XmlAttribute ttsBackgroundColorAttribute = xml.CreateAttribute("tts:backgroundColor", TtmlStylingNamespace);
                ttsBackgroundColorAttribute.InnerText = ttsBackgroundColor;
                paragraph.Attributes.Append(ttsBackgroundColorAttribute);
            }

            string ttsOrigin = GetEffect(p, "tts:origin");
            if (!string.IsNullOrEmpty(ttsOrigin))
            {
                XmlAttribute ttsOriginAttribute = xml.CreateAttribute("tts:origin", TtmlStylingNamespace);
                ttsOriginAttribute.InnerText = ttsOrigin;
                paragraph.Attributes.Append(ttsOriginAttribute);
            }

            string ttsExtent = GetEffect(p, "tts:extent");
            if (!string.IsNullOrEmpty(ttsExtent))
            {
                XmlAttribute ttsExtentAttribute = xml.CreateAttribute("tts:extent", TtmlStylingNamespace);
                ttsExtentAttribute.InnerText = ttsExtent;
                paragraph.Attributes.Append(ttsExtentAttribute);
            }

            string ttsTextAlign = GetEffect(p, "tts:textAlign");
            if (!string.IsNullOrEmpty(ttsTextAlign))
            {
                XmlAttribute ttsTextAlignAttribute = xml.CreateAttribute("tts:textAlign", TtmlStylingNamespace);
                ttsTextAlignAttribute.InnerText = ttsTextAlign;
                paragraph.Attributes.Append(ttsTextAlignAttribute);
            }

            if (subtitle.Header != null && p.Style != null && headerStyles.Contains(p.Style))
            {
                if (p.Style != defaultStyle)
                {
                    XmlAttribute styleAttr = xml.CreateAttribute("style");
                    styleAttr.InnerText = p.Style;
                    paragraph.Attributes.Append(styleAttr);
                }
            }
            return paragraph;
        }

        internal static void ConvertParagraphNodeToTtmlNode(XmlNode node, XmlDocument ttmlXml, XmlNode ttmlNode)
        {
            foreach (XmlNode child in node.ChildNodes)
            {
                if (child is XmlText || child is XmlWhitespace || child is XmlSignificantWhitespace)
                {
                    ttmlNode.AppendChild(ttmlXml.CreateTextNode(child.Value));
                }
                else if (child.Name == "br")
                {
                    XmlNode br = ttmlXml.CreateElement("br");
                    ttmlNode.AppendChild(br);

                    ConvertParagraphNodeToTtmlNode(child, ttmlXml, br);
                }
                else if (child.Name == "i")
                {
                    XmlNode span = ttmlXml.CreateElement("span");
                    XmlAttribute attr = ttmlXml.CreateAttribute("tts:fontStyle", TtmlStylingNamespace);
                    attr.InnerText = "italic";
                    span.Attributes.Append(attr);
                    ttmlNode.AppendChild(span);

                    ConvertParagraphNodeToTtmlNode(child, ttmlXml, span);
                }
                else if (child.Name == "b")
                {
                    XmlNode span = ttmlXml.CreateElement("span");
                    XmlAttribute attr = ttmlXml.CreateAttribute("tts:fontWeight", TtmlStylingNamespace);
                    attr.InnerText = "bold";
                    span.Attributes.Append(attr);
                    ttmlNode.AppendChild(span);

                    ConvertParagraphNodeToTtmlNode(child, ttmlXml, span);
                }
                else if (child.Name == "u")
                {
                    XmlNode span = ttmlXml.CreateElement("span");
                    XmlAttribute attr = ttmlXml.CreateAttribute("tts:textDecoration", TtmlStylingNamespace);
                    attr.InnerText = "underline";
                    span.Attributes.Append(attr);
                    ttmlNode.AppendChild(span);

                    ConvertParagraphNodeToTtmlNode(child, ttmlXml, span);
                }
                else if (child.Name == "font")
                {
                    XmlNode span = ttmlXml.CreateElement("span");

                    if (child.Attributes["face"] != null)
                    {
                        XmlAttribute attr = ttmlXml.CreateAttribute("tts:fontFamily", TtmlStylingNamespace);
                        attr.InnerText = child.Attributes["face"].Value;
                        span.Attributes.Append(attr);
                    }

                    if (child.Attributes["color"] != null)
                    {
                        XmlAttribute attr = ttmlXml.CreateAttribute("tts:color", TtmlStylingNamespace);
                        attr.InnerText = child.Attributes["color"].Value;
                        span.Attributes.Append(attr);
                    }

                    ttmlNode.AppendChild(span);

                    ConvertParagraphNodeToTtmlNode(child, ttmlXml, span);
                }
                else if (child.Name.StartsWith("bouten-", StringComparison.Ordinal) || child.Name == "horizontalDigit" || child.Name.StartsWith("ruby-", StringComparison.Ordinal))
                {
                    var span = ttmlXml.CreateElement("span");
                    var attr = ttmlXml.CreateAttribute("style");
                    attr.InnerText = child.Name;
                    span.Attributes.Append(attr);
                    ttmlNode.AppendChild(span);
                    ConvertParagraphNodeToTtmlNode(child, ttmlXml, span);
                }
                else // Default - skip node
                {
                    ConvertParagraphNodeToTtmlNode(child, ttmlXml, ttmlNode);
                }
            }
        }

        public static bool AddDefaultRegionIfNotExists(XmlDocument xml, string region)
        {
            XmlNamespaceManager nsmgr = new XmlNamespaceManager(xml.NameTable);
            nsmgr.AddNamespace("ttml", TtmlNamespace);

            if (xml.DocumentElement.SelectSingleNode(string.Format("ttml:head//ttml:region[@xml:id='{0}']", region), nsmgr) != null)
            {
                return true;
            }

            XmlDocument defaultXml = new XmlDocument();
            defaultXml.LoadXml(new TimedText10().ToText(new Subtitle(), "tt"));

            XmlNode regionNode = defaultXml.DocumentElement.SelectSingleNode(string.Format("ttml:head//ttml:region[@xml:id='{0}']", region), nsmgr);

            if (regionNode == null)
            {
                return false;
            }

            XmlNode importedRegionNode = xml.ImportNode(regionNode, true);
            XmlNode layoutNode = xml.DocumentElement.SelectSingleNode("ttml:head/ttml:layout", nsmgr);

            if (layoutNode == null)
            {
                return false;
            }

            layoutNode.AppendChild(importedRegionNode);

            return true;
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;
            ResetLoadFrameRate();

            var xmlText = JoinLines(lines).RemoveControlCharactersButWhiteSpace().Trim();
            var xml = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
            try
            {
                xml.LoadXml(xmlText);
            }
            catch (XmlException)
            {
                xml.LoadXml(FixBadXml(xmlText));
            }

            const string ns = "http://www.w3.org/ns/ttml";
            var nsmgr = new XmlNamespaceManager(xml.NameTable);
            nsmgr.AddNamespace("ttml", ns);
            XmlNode body = xml.DocumentElement.SelectSingleNode("ttml:body", nsmgr);
            if (body == null)
            {
                return;
            }

            var frameRate = BatchSourceFrameRate ?? GetDeclaredFrameRate(xml);
            if (frameRate.HasValue)
            {
                SetLoadFrameRate(frameRate.Value);
            }

            Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = null;
            subtitle.Header = JoinLines(lines);
            var styles = GetStylesFromHeader(subtitle.Header);
            var headIndex = TtmlHeadIndex.Build(xml);
            string defaultStyle = null;
            if (body.Attributes["style"] != null)
            {
                defaultStyle = body.Attributes["style"].InnerText;
            }

            var headerStyleNodes = new List<XmlNode>();
            try
            {
                XmlNode head = xml.DocumentElement.SelectSingleNode("ttml:head", nsmgr);
                foreach (XmlNode node in head.SelectNodes("//ttml:style", nsmgr))
                {
                    headerStyleNodes.Add(node);
                }
            }
            catch
            {
                // ignored
            }

            var topRegions = GetRegionsTopFromHeader(xml);
            XmlNode lastDiv = null;
            var pText = new StringBuilder();
            foreach (XmlNode node in body.SelectNodes("//ttml:p", nsmgr))
            {
                try
                {
                    // Parse and convert paragraph text
                    pText.Clear();
                    ReadParagraph(pText, node, styles, headIndex);

                    // Time codes
                    ExtractTimeCodes(node, subtitle, LoadFrameRate, out var begin, out var end);

                    // Style
                    var p = new Paragraph(begin, end, pText.ToString()) { Style = LookupForAttribute("style", node, nsmgr) };

                    // Lang
                    string lang = LookupForAttribute("xml:lang", node, nsmgr) ?? LookupForAttribute("lang", node, nsmgr);
                    if (lang != null)
                    {
                        p.Language = lang;
                    }

                    // Region
                    string regionP = LookupForAttribute("xml:region", node, nsmgr) ?? LookupForAttribute("region", node, nsmgr);
                    if (regionP != null)
                    {
                        p.Region = regionP;
                    }

                    // Saving attributes
                    var effectsToSave = new List<string>
                    {
                        "xml:space",
                        "tts:fontSize",
                        "tts:fontFamily",
                        "tts:backgroundColor",
                        "tts:origin",
                        "tts:extent",
                        "tts:textAlign"
                    };

                    foreach (var effect in effectsToSave)
                    {
                        var value = LookupForAttribute(effect, node, nsmgr);
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            SetEffect(p, effect, value);
                        }
                    }

                    // Convert region to {\an} tag or add it to effects
                    var region = LookupForAttribute("region", node, nsmgr);
                    if (!string.IsNullOrEmpty(region))
                    {
                        var index = Array.IndexOf(BuiltInRegions, region);
                        if (index >= 0)
                        {
                            p.Text = @"{\an" + (index + 1) + "}" + p.Text;
                        }
                        else
                        {
                            if (topRegions.Contains(region))
                            {
                                p.Text = "{\\an8}" + p.Text;
                            }

                            SetEffect(p, "region", region);
                        }
                    }

                    if (node.ParentNode.Name == "div")
                    {
                        // check language
                        if (node.ParentNode.Attributes["xml:lang"] != null)
                        {
                            p.Language = node.ParentNode.Attributes["xml:lang"].InnerText;
                        }
                        else if (node.ParentNode.Attributes["lang"] != null)
                        {
                            p.Language = node.ParentNode.Attributes["lang"].InnerText;
                        }

                        // check for new div
                        if (lastDiv != null && node.ParentNode != lastDiv)
                        {
                            p.NewSection = true;
                        }

                        lastDiv = node.ParentNode;
                    }

                    p.Extra = SetExtra(p);

                    p.Text = p.Text.Trim();
                    while (p.Text.Contains(Environment.NewLine + Environment.NewLine))
                    {
                        p.Text = p.Text.Replace(Environment.NewLine + Environment.NewLine, Environment.NewLine);
                    }

                    subtitle.Paragraphs.Add(p);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex.Message);
                    _errorCount++;
                }
            }

            // remove {\an2} as it's the default alignment
            foreach (var paragraph in subtitle.Paragraphs)
            {
                if (paragraph.Text.StartsWith("{\\an2}", StringComparison.Ordinal))
                {
                    paragraph.Text = paragraph.Text.Remove(0, "{\\an2}".Length);
                }
            }

            subtitle.Renumber();
        }

        /// <param name="paragraph">The TTML paragraph node.</param>
        /// <param name="subtitle">The subtitle being loaded.</param>
        /// <param name="frameRate">Frame rate for frame based time codes (the file's declared one while loading).</param>
        /// <param name="begin">The paragraph start time.</param>
        /// <param name="end">The paragraph end time.</param>
        internal static void ExtractTimeCodes(XmlNode paragraph, Subtitle subtitle, double frameRate, out TimeCode begin, out TimeCode end)
        {
            var beginAttr = TryGetAttribute(paragraph, "begin", TtmlNamespace);
            var endAttr = TryGetAttribute(paragraph, "end", TtmlNamespace);
            var durAttr = TryGetAttribute(paragraph, "dur", TtmlNamespace);

            if (string.IsNullOrEmpty(beginAttr) && string.IsNullOrEmpty(endAttr) && string.IsNullOrEmpty(durAttr) && paragraph.ParentNode.Name == "div")
            {
                beginAttr = TryGetAttribute(paragraph.ParentNode, "begin", TtmlNamespace);
                endAttr = TryGetAttribute(paragraph.ParentNode, "end", TtmlNamespace);
                durAttr = TryGetAttribute(paragraph.ParentNode, "dur", TtmlNamespace);
            }

            var tickRate = GetTickRate(paragraph.OwnerDocument);
            begin = new TimeCode();
            if (beginAttr.Length > 0)
            {
                begin = GetTimeCode(beginAttr, IsFrames(beginAttr), frameRate, tickRate, paragraph.OwnerDocument);
            }
            else if (subtitle.Paragraphs.Count > 0)
            {
                begin = new TimeCode(subtitle.Paragraphs[subtitle.Paragraphs.Count - 1].EndTime.TotalMilliseconds);
            }

            end = new TimeCode(begin.TotalMilliseconds + 3000);
            if (endAttr.Length > 0)
            {
                end = GetTimeCode(endAttr, IsFrames(endAttr), frameRate, tickRate, paragraph.OwnerDocument);
            }
            else if (durAttr.Length > 0)
            {
                end = new TimeCode(GetTimeCode(durAttr, IsFrames(durAttr), frameRate, tickRate, paragraph.OwnerDocument).TotalMilliseconds + begin.TotalMilliseconds);
            }
        }

        private static string TryGetAttribute(XmlNode node, string attr, string @namespace)
        {
            if (node.Attributes[attr, @namespace] != null)
            {
                return node.Attributes[attr, @namespace].InnerText;
            }
            else if (node.Attributes[attr] != null)
            {
                return node.Attributes[attr].InnerText;
            }

            return string.Empty;
        }

        private static string LookupForAttribute(string attr, XmlNode node, XmlNamespaceManager nsmgr)
        {
            XmlNode currentNode = node;

            while (currentNode != null && currentNode.NodeType != XmlNodeType.Document)
            {
                if (currentNode.Attributes[attr] != null)
                {
                    return currentNode.Attributes[attr].Value;
                }

                currentNode = currentNode.ParentNode;
            }

            return null;
        }

        private static void SetEffect(Paragraph paragraph, string tag, string value)
        {
            if (string.IsNullOrEmpty(paragraph.Effect))
            {
                paragraph.Effect = tag + "=" + value;
            }
            else
            {
                var list = paragraph.Effect.Split('|');
                var sb = new StringBuilder();
                bool found = false;
                foreach (var s in list)
                {
                    string addValue = s;
                    var arr = s.Split('=');
                    if (arr.Length == 2)
                    {
                        if (arr[0] == tag)
                        {
                            addValue = tag + "=" + value;
                            found = true;
                        }
                    }
                    sb.Append(addValue + "|");
                }
                if (!found)
                {
                    sb.Append(tag + "=" + value);
                }
                paragraph.Effect = sb.ToString().TrimEnd('|');
            }
        }

        private static string GetEffect(Paragraph paragraph, string tag)
        {
            if (paragraph?.Effect == null)
            {
                return string.Empty;
            }

            var list = paragraph.Effect.Split('|');
            foreach (var s in list)
            {
                var arr = s.Split('=');
                if (arr.Length == 2)
                {
                    if (arr[0] == tag)
                    {
                        return arr[1];
                    }
                }
            }
            return string.Empty;
        }

        private static readonly Regex _endsWithTreeDigits = new Regex(@"\d\d\d$");
        private static readonly Regex FixAmpersandRegex = new Regex("&(?!amp;)", RegexOptions.Compiled);
        private static readonly char[] FractionSeparators = { '.', ',' };
        private static readonly char[] TimePartSeparators = { ':', ';' };
        private static bool IsFrames(string timeCode)
        {
            var lastFractionSeparator = timeCode.LastIndexOfAny(FractionSeparators);
            if (lastFractionSeparator >= 0 && lastFractionSeparator > timeCode.LastIndexOfAny(TimePartSeparators))
            {
                return false; // '.'/',' after the last ':'/';' starts a fraction of a second, not a frame count - e.g. 00:00:08.292 or 00:00:01.5
            }

            if (_endsWithTreeDigits.IsMatch(timeCode))
            {
                return false; // e.g. 00:00:08:292 - last part is milliseconds
            }

            if (timeCode.Split(':', '.', ',', ';').Length < 4)
            {
                return false;
            }

            return true;
        }

        public static string SetExtra(Paragraph p)
        {
            string style = p.Style;
            if (string.IsNullOrEmpty(style))
            {
                style = "-";
            }

            string lang = p.Language;
            if (string.IsNullOrEmpty(lang))
            {
                lang = "-";
            }

            return $"{style} / {lang}";
        }

        /// <summary>
        /// Text styling in effect at a node - only changes against the inherited styling become tags,
        /// so a span using a style with the default color/font does not get a redundant font tag.
        /// </summary>
        private sealed class TtmlTextStyle
        {
            public bool Italic;
            public bool Bold;
            public bool Underline;
            public string FontFamily;
            public string Color;

            public TtmlTextStyle Clone() => (TtmlTextStyle)MemberwiseClone();
        }

        private static void ApplyTtmlTextStyle(TtmlTextStyle style, XmlNode node, List<string> styles, TtmlHeadIndex headIndex)
        {
            if (node?.Attributes == null)
            {
                return;
            }

            var styleAttribute = node.Attributes["style"];
            if (styleAttribute != null && headIndex.HasHead)
            {
                foreach (var styleName in styleAttribute.Value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!styles.Contains(styleName))
                    {
                        continue;
                    }

                    // Indexed once per load - this used to run a document-wide XPath per span.
                    foreach (var styleNode in headIndex.GetStyles(styleName))
                    {
                        ApplyTtmlTextStyleAttributes(style, styleNode);
                    }
                }
            }

            ApplyTtmlTextStyleAttributes(style, node);
        }

        private static void ApplyTtmlTextStyleAttributes(TtmlTextStyle style, XmlNode node)
        {
            var fontStyle = node.Attributes["tts:fontStyle"];
            if (fontStyle != null)
            {
                style.Italic = fontStyle.Value == "italic" || fontStyle.Value == "oblique";
            }

            var fontWeight = node.Attributes["tts:fontWeight"];
            if (fontWeight != null)
            {
                style.Bold = fontWeight.Value == "bold";
            }

            var textDecoration = node.Attributes["tts:textDecoration"];
            if (textDecoration != null)
            {
                style.Underline = textDecoration.Value == "underline";
            }

            var fontFamily = node.Attributes["tts:fontFamily"];
            if (fontFamily != null)
            {
                style.FontFamily = fontFamily.Value;
            }

            var color = node.Attributes["tts:color"];
            if (color != null)
            {
                style.Color = color.Value;
            }
        }

        private static readonly HashSet<string> TtmlGenericFontFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "default", "monospace", "sansSerif", "serif", "monospaceSansSerif", "monospaceSerif", "proportionalSansSerif", "proportionalSerif",
        };

        private static bool IsSameTtmlColor(string a, string b)
        {
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            {
                return false;
            }

            try
            {
                return ColorTranslator.FromHtml(a) == ColorTranslator.FromHtml(b);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Styling a paragraph inherits from body/div. Its color/font are the document default and are
        /// not written as tags; italic/bold/underline are (and are part of the returned style).
        /// </summary>
        private static TtmlTextStyle GetInheritedTtmlTextStyle(XmlNode paragraph, List<string> styles, TtmlHeadIndex headIndex)
        {
            var ancestors = new List<XmlNode>();
            for (var node = paragraph.ParentNode; node != null && node.NodeType == XmlNodeType.Element; node = node.ParentNode)
            {
                ancestors.Add(node);
                if (node.LocalName == "body")
                {
                    break;
                }
            }

            var style = new TtmlTextStyle { Color = "white" }; // players default to white text
            for (var i = ancestors.Count - 1; i >= 0; i--)
            {
                ApplyTtmlTextStyle(style, ancestors[i], styles, headIndex);
            }

            return style;
        }

        private static void ReadParagraph(StringBuilder pText, XmlNode node, List<string> styles, TtmlHeadIndex headIndex)
        {
            var inherited = GetInheritedTtmlTextStyle(node, styles, headIndex);
            var paragraphStyle = inherited.Clone();
            ApplyTtmlTextStyle(paragraphStyle, node, styles, headIndex);

            // italic/bold/underline in effect on the <p> (own or from body/div) become tags.
            // A tts:color set on the <p> itself becomes a font tag too - Final Cut Pro writes a
            // line that starts with a color as <p tts:color="x">colored<span tts:color="white">rest</span></p>,
            // which otherwise loaded as plain "colored" + a white font tag (#16989).
            string fontTag = null;
            if (node.Attributes?["tts:color"] != null &&
                !string.IsNullOrEmpty(paragraphStyle.Color) &&
                !IsSameTtmlColor(paragraphStyle.Color, inherited.Color))
            {
                fontTag = $"<font color=\"{paragraphStyle.Color}\">";
            }

            var openTags = new List<string>();
            var start = pText.Length;
            SetTtmlTextTags(pText, openTags, paragraphStyle.Italic, paragraphStyle.Bold, paragraphStyle.Underline, fontTag);
            ReadParagraphChildren(pText, node, styles, headIndex, paragraphStyle, openTags);
            CloseTtmlTags(pText, openTags, 0);
            RemoveEmptyTtmlTags(pText, start);
        }

        private static string GetCloseTag(string openTag)
        {
            return openTag.StartsWith("<font", StringComparison.Ordinal) ? "</font>" : "</" + openTag.Substring(1);
        }

        private static void CloseTtmlTags(StringBuilder pText, List<string> openTags, int count)
        {
            while (openTags.Count > count)
            {
                pText.Append(GetCloseTag(openTags[openTags.Count - 1]));
                openTags.RemoveAt(openTags.Count - 1);
            }
        }

        /// <summary>
        /// Makes italic/bold/underline match the given state and opens the optional font tag. A style that
        /// turns off closes its tag (and the tags opened inside it, which are reopened).
        /// </summary>
        private static void SetTtmlTextTags(StringBuilder pText, List<string> openTags, bool italic, bool bold, bool underline, string fontTag)
        {
            var keepCount = openTags.Count;
            for (var i = 0; i < openTags.Count; i++)
            {
                var tag = openTags[i];
                if ((tag == "<i>" && !italic) || (tag == "<b>" && !bold) || (tag == "<u>" && !underline))
                {
                    keepCount = i;
                    break;
                }
            }

            var reopen = new List<string>();
            for (var i = keepCount; i < openTags.Count; i++)
            {
                var tag = openTags[i];
                if (!((tag == "<i>" && !italic) || (tag == "<b>" && !bold) || (tag == "<u>" && !underline)))
                {
                    reopen.Add(tag);
                }
            }

            CloseTtmlTags(pText, openTags, keepCount);

            if (italic && !reopen.Contains("<i>") && !openTags.Contains("<i>"))
            {
                reopen.Add("<i>");
            }

            if (bold && !reopen.Contains("<b>") && !openTags.Contains("<b>"))
            {
                reopen.Add("<b>");
            }

            if (underline && !reopen.Contains("<u>") && !openTags.Contains("<u>"))
            {
                reopen.Add("<u>");
            }

            if (fontTag != null)
            {
                reopen.Add(fontTag);
            }

            foreach (var tag in reopen)
            {
                pText.Append(tag);
                openTags.Add(tag);
            }
        }

        private static readonly Regex EmptyFontTagRegex = new Regex("<font[^>]*></font>", RegexOptions.Compiled);

        private static void RemoveEmptyTtmlTags(StringBuilder pText, int start)
        {
            var text = pText.ToString(start, pText.Length - start);
            string old;
            do
            {
                old = text;
                text = EmptyFontTagRegex.Replace(text.Replace("<i></i>", string.Empty).Replace("<b></b>", string.Empty).Replace("<u></u>", string.Empty), string.Empty);
            } while (text != old);

            pText.Length = start;
            pText.Append(text);
        }

        internal static bool IsInlineWhitespace(XmlNode node)
        {
            // Keep spaces between spans, but ignore indentation and padding around forced breaks.
            // xml:space="preserve" produces XmlSignificantWhitespace, handled separately.
            return node.NodeType == XmlNodeType.Whitespace &&
                   !node.Value.Contains('\r') && !node.Value.Contains('\n') &&
                   node.PreviousSibling?.LocalName != "br" && node.NextSibling?.LocalName != "br";
        }

        private static void ReadParagraphChildren(StringBuilder pText, XmlNode node, List<string> styles, TtmlHeadIndex headIndex, TtmlTextStyle parentStyle, List<string> openTags)
        {
            foreach (XmlNode child in node.ChildNodes)
            {
                if (child.NodeType == XmlNodeType.Text)
                {
                    pText.Append(child.Value);
                }
                else if (child.Name == "br" || child.Name == "tt:br")
                {
                    pText.AppendLine();
                }
                else if (child.Name == "#significant-whitespace" || child.Name == "tt:#significant-whitespace")
                {
                    pText.Append(child.InnerText);
                }
                else if (IsInlineWhitespace(child))
                {
                    pText.Append(child.Value);
                }
                else if (child.Name == "span" || child.Name == "tt:span")
                {
                    if (!child.HasChildNodes)
                    {
                        continue; // an empty <span tts:fontStyle="italic"/> styles nothing
                    }

                    // Composing styles
                    var spanStyle = parentStyle.Clone();
                    ApplyTtmlTextStyle(spanStyle, child, styles, headIndex);

                    var fontFamily = !string.IsNullOrEmpty(spanStyle.FontFamily) && spanStyle.FontFamily != parentStyle.FontFamily &&
                                     !(parentStyle.FontFamily == null && TtmlGenericFontFamilies.Contains(spanStyle.FontFamily))
                        ? spanStyle.FontFamily
                        : null;
                    var color = !string.IsNullOrEmpty(spanStyle.Color) && !IsSameTtmlColor(spanStyle.Color, parentStyle.Color) ? spanStyle.Color : null;
                    string fontTag = null;
                    if (!string.IsNullOrEmpty(fontFamily) || !string.IsNullOrEmpty(color))
                    {
                        fontTag = "<font" +
                                  (string.IsNullOrEmpty(fontFamily) ? string.Empty : $" face=\"{fontFamily}\"") +
                                  (string.IsNullOrEmpty(color) ? string.Empty : $" color=\"{color}\"") +
                                  ">";
                    }

                    // Applying styles - tags turned off by the span are closed and reopened after it
                    var parentTags = new List<string>(openTags);
                    SetTtmlTextTags(pText, openTags, spanStyle.Italic, spanStyle.Bold, spanStyle.Underline, fontTag);
                    var spanTags = new List<string>(openTags);

                    ReadParagraphChildren(pText, child, styles, headIndex, spanStyle, openTags);

                    // restore the parent's tags, reusing the ones still open
                    var common = 0;
                    while (common < parentTags.Count && common < spanTags.Count && parentTags[common] == spanTags[common])
                    {
                        common++;
                    }

                    CloseTtmlTags(pText, openTags, common);
                    for (var i = common; i < parentTags.Count; i++)
                    {
                        pText.Append(parentTags[i]);
                        openTags.Add(parentTags[i]);
                    }
                }
            }
        }

        public static TimeCode GetTimeCode(string input, bool frames)
        {
            return GetTimeCode(input, frames, Configuration.Settings.General.CurrentFrameRate);
        }

        /// <param name="input">TTML time expression.</param>
        /// <param name="frames">Whether a fourth part is frames (not milliseconds).</param>
        /// <param name="frameRate">Frame rate for frame based time codes.</param>
        public static TimeCode GetTimeCode(string input, bool frames, double frameRate)
        {
            return GetTimeCode(input, frames, frameRate, DefaultTickRate);
        }

        internal static TimeCode GetTimeCode(string input, bool frames, double frameRate, long tickRate, XmlDocument xml = null)
        {
            var s = input;
            if (s.EndsWith("ms", StringComparison.Ordinal))
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "milliseconds";
                s = s.TrimEnd('s');
                s = s.TrimEnd('m');
                return new TimeCode(double.Parse(s.Replace(",", "."), CultureInfo.InvariantCulture));
            }

            if (s.EndsWith('s'))
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "seconds";
                s = s.TrimEnd('s');
                return TimeCode.FromSeconds(double.Parse(s.Replace(",", "."), CultureInfo.InvariantCulture));
            }

            if (s.EndsWith('t'))
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "ticks";
                var ticks = decimal.Parse(s.Remove(s.Length - 1), NumberStyles.Integer | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
                return new TimeCode((double)ticks * 1000.0 / tickRate);
            }

            if (s.EndsWith('h') || s.EndsWith('m'))
            {
                // No format to record: the writers have none for hours or minutes
                var secondsPerUnit = s.EndsWith('h') ? 3600 : 60;
                s = s.Remove(s.Length - 1);
                return TimeCode.FromSeconds(double.Parse(s.Replace(",", "."), CultureInfo.InvariantCulture) * secondsPerUnit);
            }

            if (s.EndsWith('f') && !s.Contains(':') && !s.Contains('.') && !s.Contains(','))
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "frames";
                s = s.TrimEnd('f');
                var totalFrames = long.Parse(s, CultureInfo.InvariantCulture);
                var rate = FrameOffsetClockRate(xml, frameRate);
                return new TimeCode(Math.Round(totalFrames * (TimeCode.BaseUnit / rate), MidpointRounding.AwayFromZero));
            }

            var parts = s.Split(':', '.', ',', ';');
            if (s.Length == 12 && s[2] == ':' && s[5] == ':' && s[8] == '.') // 00:01:39.946
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "hh:mm:ss.ms";
            }
            else if (s.Length == 12 && s[2] == ':' && s[5] == ':' && s[8] == ',') // 00:01:39,946
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "hh:mm:ss,ms";
            }
            else if (!frames && s.Length == 11 && s[2] == ':' && s[5] == ':' && s[8] == '.') // 00:01:39.96
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "hh:mm:ss.ms-two-digits";
                return new TimeCode(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]) * 10);
            }
            else if (s.Length == 8 && s[2] == ':' && s[5] == ':')
            {
                return new TimeCode(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), 0);
            }
            else if (parts.Length == 3)
            {
                return new TimeCode(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), 0);
            }

            if (frames)
            {
                Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = "hh:mm:ss:ff";
                return new TimeCode(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), FramesToMillisecondsMax999(int.Parse(parts[3]), frameRate));
            }

            var hours = int.Parse(parts[0]);
            if (hours > 9999) // TTML allows 2+ hour digits; beyond SE's 9999 hours is junk
            {
                hours = 0;
            }

            var milliseconds = 0;
            if (parts.Length > 3)
            {
                var fractionSeparatorIndex = s.LastIndexOfAny(FractionSeparators);
                if (fractionSeparatorIndex > s.LastIndexOfAny(TimePartSeparators))
                {
                    // '.'/',' starts a fraction of a second with any number of digits (TTML spec)
                    var fraction = double.Parse(parts[3], CultureInfo.InvariantCulture);
                    milliseconds = (int)Math.Round(fraction * Math.Pow(10, 3 - parts[3].Length));
                }
                else
                {
                    milliseconds = int.Parse(parts[3]); // legacy: 00:00:08:123 - last part is milliseconds
                }
            }

            return new TimeCode(hours, int.Parse(parts[1]), int.Parse(parts[2]), milliseconds);
        }

        public override List<string> AlternateExtensions => new List<string> { ".itt", ".dfxp", ".ttml" };

        public override bool HasStyleSupport => Configuration.Settings.SubtitleSettings.TimedText10ShowStyleAndLanguage;

        public static List<string> GetStylesFromHeader(string xmlAsString)
        {
            var xml = new XmlDocument();
            try
            {
                xml.LoadXml(xmlAsString);
            }
            catch
            {
                return new List<string>();
            }

            return GetStylesFromHeader(xml);
        }

        /// <summary>
        /// Same as <see cref="GetStylesFromHeader(string)"/> but reads the live document -
        /// the save path already has one, and serializing + re-parsing the whole document
        /// just to read the style ids was two full copies per call.
        /// </summary>
        public static List<string> GetStylesFromHeader(XmlDocument xml)
        {
            var list = new List<string>();
            try
            {
                var nsmgr = new XmlNamespaceManager(xml.NameTable);
                nsmgr.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
                XmlNode head = xml.DocumentElement.SelectSingleNode("ttml:head", nsmgr);
                if (head == null)
                {
                    head = xml.DocumentElement.SelectSingleNode("head", nsmgr);
                }

                if (head == null)
                {
                    return list;
                }

                foreach (XmlNode node in head.SelectNodes("//ttml:style", nsmgr))
                {
                    if (node.Attributes["xml:id"] != null)
                    {
                        list.Add(node.Attributes["xml:id"].Value);
                    }
                    else if (node.Attributes["id"] != null)
                    {
                        list.Add(node.Attributes["id"].Value);
                    }
                }
            }
            catch
            {
                // Ignore
            }

            return list;
        }

        public static List<string> GetRegionsFromHeader(string xmlAsString)
        {
            var xml = new XmlDocument();
            try
            {
                xml.LoadXml(xmlAsString);
            }
            catch
            {
                return new List<string>();
            }

            return GetRegionsFromHeader(xml);
        }

        /// <summary>
        /// Same as <see cref="GetRegionsFromHeader(string)"/> but reads the live document -
        /// see <see cref="GetStylesFromHeader(XmlDocument)"/>.
        /// </summary>
        public static List<string> GetRegionsFromHeader(XmlDocument xml)
        {
            var list = new List<string>();
            try
            {
                var nsmgr = new XmlNamespaceManager(xml.NameTable);
                nsmgr.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
                XmlNode head = xml.DocumentElement.SelectSingleNode("ttml:head", nsmgr);
                foreach (XmlNode node in head.SelectNodes("//ttml:region", nsmgr))
                {
                    if (node.Attributes["xml:id"] != null)
                    {
                        list.Add(node.Attributes["xml:id"].Value);
                    }
                    else if (node.Attributes["id"] != null)
                    {
                        list.Add(node.Attributes["id"].Value);
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        public static List<string> GetRegionsTopFromHeader(XmlDocument xml)
        {
            var list = new List<string>();
            try
            {
                var namespaceManager = new XmlNamespaceManager(xml.NameTable);
                namespaceManager.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
                var head = xml.DocumentElement.SelectSingleNode("ttml:head", namespaceManager);
                foreach (XmlNode node in head.SelectNodes("//ttml:region", namespaceManager))
                {
                    var top = false;
                    foreach (XmlNode styleNode in node.ChildNodes)
                    {
                        top = GetIfTopAligned(styleNode);
                        if (top)
                        {
                            break;
                        }
                    }

                    if (!top && node.Attributes != null)
                    {
                        top = GetIfTopAligned(node);
                    }

                    if (top)
                    {
                        if (node.Attributes["xml:id"] != null)
                        {
                            list.Add(node.Attributes["xml:id"].Value);
                        }
                        else if (node.Attributes["id"] != null)
                        {
                            list.Add(node.Attributes["id"].Value);
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            return list;
        }

        public static List<string> GetRegionsBottomFromHeader(XmlDocument xml)
        {
            var list = new List<string>();
            try
            {
                var nsmgr = new XmlNamespaceManager(xml.NameTable);
                nsmgr.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
                XmlNode head = xml.DocumentElement.SelectSingleNode("ttml:head", nsmgr);
                foreach (XmlNode node in head.SelectNodes("//ttml:region", nsmgr))
                {
                    bool top = false;
                    foreach (XmlNode styleNode in node.ChildNodes)
                    {
                        top = GetIfBottomAligned(styleNode);
                        if (top)
                        {
                            break;
                        }
                    }

                    if (!top && node.Attributes != null)
                    {
                        top = GetIfBottomAligned(node);
                    }

                    if (top)
                    {
                        if (node.Attributes["xml:id"] != null)
                        {
                            list.Add(node.Attributes["xml:id"].Value);
                        }
                        else if (node.Attributes["id"] != null)
                        {
                            list.Add(node.Attributes["id"].Value);
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            return list;
        }

        private static bool GetIfTopAligned(XmlNode styleNode)
        {
            if (styleNode?.Attributes == null)
            {
                return false;
            }

            var origin = string.Empty;
            if (styleNode.Attributes["tts:origin"] != null)
            {
                origin = styleNode.Attributes["tts:origin"].Value;
            }
            else if (styleNode.Attributes["origin"] != null)
            {
                origin = styleNode.Attributes["origin"].Value;
            }

            var originArr = origin.Split(' ');

            var extent = string.Empty;
            if (styleNode.Attributes["tts:extent"] != null)
            {
                extent = styleNode.Attributes["tts:extent"].Value;
            }
            else if (styleNode.Attributes["extent"] != null)
            {
                extent = styleNode.Attributes["extent"].Value;
            }

            var extentArr = extent.Split(' ');

            var displayAlign = string.Empty;
            if (styleNode.Attributes["tts:displayAlign"] != null)
            {
                displayAlign = styleNode.Attributes["tts:displayAlign"].Value;
            }
            else if (styleNode.Attributes["displayAlign"] != null)
            {
                displayAlign = styleNode.Attributes["displayAlign"].Value;
            }

            if (originArr.Length == 2 && originArr[0].EndsWith('%') && originArr[1].EndsWith('%') &&
                extentArr.Length == 2 && extentArr[0].EndsWith('%') && extentArr[1].EndsWith('%') &&
                !string.IsNullOrEmpty(displayAlign))
            {
                var yPos = Convert.ToDouble(originArr[1].TrimEnd('%'), CultureInfo.InvariantCulture);
                var yExtent = Convert.ToDouble(extentArr[1].TrimEnd('%'), CultureInfo.InvariantCulture);
                if (yPos <= 15 && yExtent < 40)
                {
                    return true;
                }

                if (yPos <= 25 && displayAlign == "before") // before = top align
                {
                    return true;
                }
            }
            else if (displayAlign == "before") // before = top align
            {
                return true;
            }

            return false;
        }

        private static bool GetIfBottomAligned(XmlNode styleNode)
        {
            if (styleNode?.Attributes == null)
            {
                return false;
            }

            var origin = string.Empty;
            if (styleNode.Attributes["tts:origin"] != null)
            {
                origin = styleNode.Attributes["tts:origin"].Value;
            }
            else if (styleNode.Attributes["origin"] != null)
            {
                origin = styleNode.Attributes["origin"].Value;
            }

            var originArr = origin.Split(' ');

            var extent = string.Empty;
            if (styleNode.Attributes["tts:extent"] != null)
            {
                extent = styleNode.Attributes["tts:extent"].Value;
            }
            else if (styleNode.Attributes["extent"] != null)
            {
                extent = styleNode.Attributes["extent"].Value;
            }

            var extentArr = extent.Split(' ');

            var displayAlign = string.Empty;
            if (styleNode.Attributes["tts:displayAlign"] != null)
            {
                displayAlign = styleNode.Attributes["tts:displayAlign"].Value;
            }
            else if (styleNode.Attributes["displayAlign"] != null)
            {
                displayAlign = styleNode.Attributes["displayAlign"].Value;
            }

            if (originArr.Length == 2 && originArr[0].EndsWith('%') && originArr[1].EndsWith('%') &&
                extentArr.Length == 2 && extentArr[0].EndsWith('%') && extentArr[1].EndsWith('%') &&
                !string.IsNullOrEmpty(displayAlign))
            {
                if (double.TryParse(originArr[1].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var yPos) &&
                    double.TryParse(extentArr[1].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var yExtent))
                {
                    var bottomEdge = Math.Min(100, yPos + yExtent);

                    if (displayAlign == "after" && bottomEdge > 75)
                    {
                        return true;
                    }

                    if (displayAlign == "center")
                    {
                        var centerAnchor = yPos + (bottomEdge - yPos) / 2;
                        if (centerAnchor >= 70)
                        {
                            return true;
                        }
                    }

                    if (displayAlign == "before" && yPos >= 70)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static List<string> GetUsedLanguages(Subtitle subtitle)
        {
            var list = new List<string>();
            foreach (Paragraph p in subtitle.Paragraphs)
            {
                if (p.Language != null)
                {
                    string l = p.Language.ToLowerInvariant().Trim();
                    if (!list.Contains(l))
                    {
                        list.Add(l);
                    }
                }
            }
            return list;
        }

        private static string FixBadXml(string xml)
        {
            if (string.IsNullOrEmpty(xml))
            {
                return xml;
            }

            var idx = xml.IndexOf('<');
            if (idx < 0)
            {
                return xml;
            }

            var result = xml;
            if (idx > 0)
            {
                result = result.Remove(0, idx);
            }

            return FixAmpersandRegex.Replace(result, "&amp;");
        }
    }
}
