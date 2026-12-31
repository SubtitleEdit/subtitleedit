using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Globalization;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    /// <summary>
    /// IMSC 1.1 Viewer: https://www.sandflow.com/imsc1_1/
    /// </summary>
    public class TimedTextImsc11 : SubtitleFormat
    {
        public override string Name => "Timed Text IMSC 1.1";

        // Carries the region of every paragraph, and the regions themselves in the header.
        public override bool HasPositionSupport => true;

        private static string GetXmlStructure()
        {
            return @"<?xml version='1.0' encoding='UTF-8'?>
<tt xml:lang='en' xmlns='http://www.w3.org/ns/ttml' xmlns:ttm='http://www.w3.org/ns/ttml#metadata' xmlns:tts='http://www.w3.org/ns/ttml#styling' xmlns:ttp='http://www.w3.org/ns/ttml#parameter' xmlns:ittp='http://www.w3.org/ns/ttml/profile/imsc1#parameter' xmlns:itts='http://www.w3.org/ns/ttml/profile/imsc1#styling' ttp:profile='http://www.w3.org/ns/ttml/profile/imsc1.1/text' ttp:contentProfiles='http://www.w3.org/ns/ttml/profile/imsc1.1/text' ttp:frameRate='[frameRate]' ttp:frameRateMultiplier='[frameRateMultiplier]' ttp:timeBase='media'>
  <head>
    <metadata>
      <ttm:title>[title]</ttm:title>
    </metadata>
    <styling>
      <style xml:id='style.center' tts:color='#ffffff' tts:opacity='1' tts:fontSize='100%' tts:fontFamily='default' tts:textAlign='center'/>
      <style xml:id='italic' tts:fontStyle='italic' tts:shear='16.6667%' tts:opacity='1' tts:fontSize='100%'/>
    </styling>
    <layout>
      <region xml:id='region.topLeft' tts:origin='10% 10%' tts:extent='80% 40%' tts:displayAlign='before' tts:textAlign='start'/>
      <region xml:id='region.topCenter' tts:origin='10% 10%' tts:extent='80% 40%' tts:displayAlign='before' tts:textAlign='center'/>
      <region xml:id='region.topRight' tts:origin='10% 10%' tts:extent='80% 40%' tts:displayAlign='before' tts:textAlign='end'/>
      <region xml:id='region.centerLeft' tts:origin='10% 30%' tts:extent='80% 40%' tts:displayAlign='center' tts:textAlign='start'/>
      <region xml:id='region.centerCenter' tts:origin='10% 30%' tts:extent='80% 40%' tts:displayAlign='center' tts:textAlign='center'/>
      <region xml:id='region.centerRight' tts:origin='10% 30%' tts:extent='80% 40%' tts:displayAlign='center' tts:textAlign='end'/>
      <region xml:id='region.bottomLeft' tts:origin='10% 50%' tts:extent='80% 40%' tts:displayAlign='after' tts:textAlign='start'/>
      <region xml:id='region.bottomCenter' tts:origin='10% 50%' tts:extent='80% 40%' tts:displayAlign='after' tts:textAlign='center'/>
      <region xml:id='region.bottomRight' tts:origin='10% 50%' tts:extent='80% 40%' tts:displayAlign='after' tts:textAlign='end'/>
    </layout>
  </head>
  <body>
    <div xml:id='d0' style='style.center'>
    </div>
  </body>
</tt>
".Replace('\'', '"');
        }

        public override string Extension => Configuration.Settings.SubtitleSettings.TimedTextImsc11FileExtension;

        public override bool IsMine(List<string> lines, string fileName)
        {
            // Accept every extension offered in the format properties, not only the one picked for
            // saving - otherwise a .ttml IMSC file fell through to the Timed Text 1.0 reader (#15289)
            if (fileName != null &&
                !(fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ||
                  fileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                  fileName.EndsWith(".ttml", StringComparison.OrdinalIgnoreCase) ||
                  fileName.EndsWith(".dfxp", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            var text = JoinLines(lines);
            if (text.Contains("lang=\"ja\"", StringComparison.Ordinal) && text.Contains("bouten-", StringComparison.Ordinal))
            {
                return false;
            }

            if (text.Contains("<rosetta:format>imsc-rosetta</rosetta:format>", StringComparison.Ordinal))
            {
                return false;
            }

            return text.Contains("profile/imsc1") && base.IsMine(lines, fileName);
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            var xml = new XmlDocument { XmlResolver = null };
            var xmlStructure = GetXmlStructure();
            var original = TryLoadOriginalHeader(subtitle.Header);
            xmlStructure = xmlStructure.Replace("[frameRate]", ((int)Math.Round(Configuration.Settings.General.CurrentFrameRate, MidpointRounding.AwayFromZero)).ToString());

            var frameDiff = Configuration.Settings.General.CurrentFrameRate % 1.0;
            if (frameDiff < 0.001)
            {
                xmlStructure = xmlStructure.Replace("[frameRateMultiplier]", "1 1");
            }
            else
            {
                xmlStructure = xmlStructure.Replace("[frameRateMultiplier]", "1000 1001");
            }

            if (original != null)
            {
                var namespaceManagerOriginal = new XmlNamespaceManager(original.NameTable);
                namespaceManagerOriginal.AddNamespace("ttml", TimedText10.TtmlNamespace);
                namespaceManagerOriginal.AddNamespace("ttp", TimedText10.TtmlParameterNamespace);
                namespaceManagerOriginal.AddNamespace("tts", TimedText10.TtmlStylingNamespace);
                namespaceManagerOriginal.AddNamespace("ttm", TimedText10.TtmlMetadataNamespace);

                var nodeTitle = original.DocumentElement.SelectSingleNode("ttml:head/ttml:metadata/ttm:title", namespaceManagerOriginal) ??
                                original.DocumentElement.SelectSingleNode("ttml:head/ttml:metadata/ttml:title", namespaceManagerOriginal);
                if (nodeTitle != null)
                {
                    xmlStructure = xmlStructure.Replace("[title]", nodeTitle.InnerXml);
                }

                var attr = original.DocumentElement.Attributes["ttp:timeBase"];
                if (attr?.Value != null && (attr.Value == "clock" || attr.Value == "smpte"))
                {
                    xmlStructure = xmlStructure.Replace("ttp:timeBase=\"media\"", $"ttp:timeBase=\"{attr.Value}\"");
                }
            }

            var xmlTitle = string.IsNullOrEmpty(subtitle.FileName) ? title : Path.GetFileNameWithoutExtension(subtitle.FileName);
            if (string.IsNullOrEmpty(xmlTitle))
            {
                xmlTitle = "Untitled";
            }

            var titleNode = xml.CreateElement("ttm", "title", TimedText10.TtmlMetadataNamespace);
            titleNode.InnerText = xmlTitle;
            xmlStructure = xmlStructure.Replace("[title]", titleNode.InnerXml);

            var language = LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle);
            xmlStructure = xmlStructure.Replace("lang=\"en\"", $"lang=\"{language}\"");
            xml.LoadXml(xmlStructure);
            var namespaceManager = new XmlNamespaceManager(xml.NameTable);
            namespaceManager.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
            namespaceManager.AddNamespace("ttp", TimedText10.TtmlParameterNamespace);
            namespaceManager.AddNamespace("tts", TimedText10.TtmlStylingNamespace);

            if (original != null)
            {
                ApplyHeaderProperties(xml, original, namespaceManager);
            }

            var div = xml.DocumentElement.SelectSingleNode("ttml:body", namespaceManager).SelectSingleNode("ttml:div", namespaceManager);
            var body = xml.DocumentElement.SelectSingleNode("ttml:body", namespaceManager);
            var headIndex = TtmlHeadIndex.Build(xml);
            var defaultRegion = body?.Attributes?["region"]?.Value;
            // Keep every authored region, including unused ones. An existing layout only
            // needs additional template regions when a cue or the body references them.
            HashSet<string> regionsToKeep = null;
            if (original?.DocumentElement.SelectSingleNode("ttml:head/ttml:layout", namespaceManager) is XmlNode layout)
            {
                regionsToKeep = new HashSet<string>(layout.SelectNodes("ttml:region", namespaceManager).Cast<XmlNode>().Select(GetXmlId));
                regionsToKeep.Add(defaultRegion);
            }

            foreach (var p in subtitle.Paragraphs)
            {
                var paragraphNode = MakeParagraph(xml, p, defaultRegion, headIndex);
                regionsToKeep?.Add(paragraphNode.Attributes["region"].Value);
                div.AppendChild(paragraphNode);
            }

            if (regionsToKeep != null)
            {
                var regions = xml.DocumentElement.SelectNodes("ttml:head/ttml:layout/ttml:region", namespaceManager);
                foreach (var region in regions.Cast<XmlNode>().ToList())
                {
                    if (!regionsToKeep.Contains(GetXmlId(region)))
                    {
                        region.ParentNode.RemoveChild(region);
                    }
                }
            }

            var xmlString = ToUtf8XmlString(xml).Replace(" xmlns=\"\"", string.Empty);
            subtitle.Header = xmlString;
            return xmlString;
        }

        private static XmlDocument TryLoadOriginalHeader(string header)
        {
            if (string.IsNullOrWhiteSpace(header))
            {
                return null;
            }

            try
            {
                var original = new XmlDocument { XmlResolver = null };
                original.LoadXml(header);
                return original;
            }
            catch
            {
                return null;
            }
        }

        private static void ApplyHeaderProperties(XmlDocument xml, XmlDocument original, XmlNamespaceManager namespaceManager)
        {
            CopyAttribute(original.DocumentElement, xml.DocumentElement, "xml:lang");
            CopyAttribute(original.DocumentElement, xml.DocumentElement, "ttp:timeBase");
            CopyAttribute(original.DocumentElement, xml.DocumentElement, "ttp:frameRate");
            // An omitted multiplier means 1:1, even if the editor's template uses an NTSC rate.
            if (original.DocumentElement.HasAttribute("ttp:frameRate") && !original.DocumentElement.HasAttribute("ttp:frameRateMultiplier"))
            {
                xml.DocumentElement.RemoveAttribute("ttp:frameRateMultiplier");
            }
            else
            {
                CopyAttribute(original.DocumentElement, xml.DocumentElement, "ttp:frameRateMultiplier");
            }

            CopyAttribute(original.DocumentElement, xml.DocumentElement, "ttp:dropMode");

            var originalNamespaceManager = new XmlNamespaceManager(original.NameTable);
            originalNamespaceManager.AddNamespace("ttml", TimedText10.TtmlNamespace);
            originalNamespaceManager.AddNamespace("ttp", TimedText10.TtmlParameterNamespace);
            originalNamespaceManager.AddNamespace("tts", TimedText10.TtmlStylingNamespace);

            var originalBody = original.DocumentElement.SelectSingleNode("ttml:body", originalNamespaceManager);
            var body = xml.DocumentElement.SelectSingleNode("ttml:body", namespaceManager);
            if (originalBody != null && body != null)
            {
                CopyAttribute(originalBody, body, "style");
                CopyAttribute(originalBody, body, "region");
            }

            CopyHeaderNodes(original, xml, originalNamespaceManager, namespaceManager, "ttml:head/ttml:styling", "ttml:style");
            CopyHeaderNodes(original, xml, originalNamespaceManager, namespaceManager, "ttml:head/ttml:layout", "ttml:region");
        }

        private static void CopyAttribute(XmlNode source, XmlNode target, string attributeName)
        {
            var sourceAttribute = source?.Attributes?[attributeName];
            if (sourceAttribute == null)
            {
                return;
            }

            var targetAttribute = target.Attributes?
                .Cast<XmlAttribute>()
                .FirstOrDefault(p => p.LocalName == sourceAttribute.LocalName && p.NamespaceURI == sourceAttribute.NamespaceURI);

            if (targetAttribute == null)
            {
                target.Attributes.Append((XmlAttribute)target.OwnerDocument.ImportNode(sourceAttribute, true));
            }
            else
            {
                targetAttribute.Value = sourceAttribute.Value;
            }
        }

        private static void CopyHeaderNodes(XmlDocument sourceDocument, XmlDocument targetDocument, XmlNamespaceManager sourceNamespaceManager, XmlNamespaceManager targetNamespaceManager, string parentPath, string childPath)
        {
            var sourceParent = sourceDocument.DocumentElement.SelectSingleNode(parentPath, sourceNamespaceManager);
            if (sourceParent == null)
            {
                return;
            }

            var targetParent = targetDocument.DocumentElement.SelectSingleNode(parentPath, targetNamespaceManager);
            if (targetParent == null)
            {
                return;
            }

            foreach (XmlNode sourceNode in sourceParent.SelectNodes(childPath, sourceNamespaceManager))
            {
                var id = GetXmlId(sourceNode);
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                var importedNode = targetDocument.ImportNode(sourceNode, true);
                var targetNode = FindChildWithId(targetParent, childPath, id, targetNamespaceManager);
                if (targetNode == null)
                {
                    targetParent.AppendChild(importedNode);
                }
                else
                {
                    targetParent.ReplaceChild(importedNode, targetNode);
                }
            }
        }

        private static XmlNode FindChildWithId(XmlNode parent, string childPath, string id, XmlNamespaceManager namespaceManager)
        {
            foreach (XmlNode node in parent.SelectNodes(childPath, namespaceManager))
            {
                if (GetXmlId(node) == id)
                {
                    return node;
                }
            }

            return null;
        }

        private static string GetXmlId(XmlNode node)
        {
            return node.Attributes?["xml:id"]?.Value ?? node.Attributes?["id"]?.Value ?? string.Empty;
        }

        private static XmlNode MakeParagraph(XmlDocument xml, Paragraph p, string defaultRegion, TtmlHeadIndex headIndex)
        {
            var timeCodeFormat = Configuration.Settings.SubtitleSettings.TimedTextImsc11TimeCodeFormat;
            if (string.IsNullOrEmpty(timeCodeFormat))
            {
                timeCodeFormat = "hh:mm:ss.ms";
            }

            XmlNode paragraph = xml.CreateElement("p", "http://www.w3.org/ns/ttml");
            var text = p.Text.RemoveControlCharactersButWhiteSpace();

            XmlAttribute start = xml.CreateAttribute("begin");
            start.InnerText = TimedText10.ConvertToTimeString(p.StartTime, xml, timeCodeFormat);
            paragraph.Attributes.Append(start);

            XmlAttribute end = xml.CreateAttribute("end");
            end.InnerText = TimedText10.ConvertToTimeString(p.EndTime, xml, timeCodeFormat);
            paragraph.Attributes.Append(end);

            XmlAttribute region = xml.CreateAttribute("region");
            // Loading approximates custom regions with alignment tags for editing. Keep
            // the exact ID while that alignment is unchanged, even after text edits.
            var alignment = GetRegionFromText(p.Text);
            region.InnerText = !string.IsNullOrEmpty(p.Region) && headIndex.GetRegions(p.Region).Count > 0 &&
                               alignment == GetRegionFromText(p.ImscImportedAlignment ?? GetAssStyleFromRegion(p.Region, headIndex))
                ? p.Region
                : alignment ?? (string.IsNullOrEmpty(defaultRegion) ? "region.bottomCenter" : defaultRegion);
            paragraph.Attributes.Append(region);

            // Trying to parse and convert paragraph content
            try
            {
                text = Utilities.RemoveSsaTags(text);
                text = string.Join("<br/>", text.SplitToLines());
                var paragraphContent = new XmlDocument { PreserveWhitespace = true };
                paragraphContent.LoadXml($"<root>{TimedText10.EscapeUnsupportedAngleBrackets(text.Replace("&", "&amp;"))}</root>");
                ConvertParagraphNodeToTtmlNode(paragraphContent.DocumentElement, xml, paragraph);
            }
            catch // Wrong markup (e.g. a literal "5 < 6"): keep the words and line breaks, drop the tags
            {
                // Stripping every < and > turned the tags into text and lost the line break (see TimedText10).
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
                    XmlAttribute attr = ttmlXml.CreateAttribute("style");
                    attr.InnerText = "italic";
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

        private static string GetRegionFromText(string text)
        {
            if (text.StartsWith(@"{\an7", StringComparison.Ordinal))
            {
                return "region.topLeft";
            }

            if (text.StartsWith(@"{\an8", StringComparison.Ordinal))
            {
                return "region.topCenter";
            }

            if (text.StartsWith(@"{\an9", StringComparison.Ordinal))
            {
                return "region.topRight";
            }


            if (text.StartsWith(@"{\an4", StringComparison.Ordinal))
            {
                return "region.centerLeft";
            }

            if (text.StartsWith(@"{\an5", StringComparison.Ordinal))
            {
                return "region.centerCenter";
            }

            if (text.StartsWith(@"{\an6", StringComparison.Ordinal))
            {
                return "region.centerRight";
            }


            if (text.StartsWith(@"{\an1", StringComparison.Ordinal))
            {
                return "region.bottomLeft";
            }

            if (text.StartsWith(@"{\an3", StringComparison.Ordinal))
            {
                return "region.bottomRight";
            }

            return text.StartsWith(@"{\an2", StringComparison.Ordinal) ? "region.bottomCenter" : null;
        }

        private static string GetAssStyleFromRegionName(string region)
        {
            switch (region)
            {
                case "region.topLeft": return @"{\an7}";
                case "region.topCenter": return @"{\an8}";
                case "region.topRight": return @"{\an9}";
                case "region.centerLeft": return @"{\an4}";
                case "region.centerCenter": return @"{\an5}";
                case "region.centerRight": return @"{\an6}";
                case "region.bottomLeft": return @"{\an1}";
                case "region.bottomRight": return @"{\an3}";
                default: return string.Empty;
            }
        }

        private static double? ParseRegionPercent(string value, bool useY)
        {
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            var parts = value.Split(' ');
            var index = useY ? 1 : 0;
            if (parts.Length > index)
            {
                var str = parts[index].TrimEnd('%');
                if (double.TryParse(str, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var result))
                {
                    return result;
                }
            }

            return null;
        }

        private static string GetAssStyleFromRegion(string regionId, TtmlHeadIndex headIndex)
        {
            var nameResult = GetAssStyleFromRegionName(regionId);
            if (!string.IsNullOrEmpty(nameResult))
            {
                return nameResult;
            }

            try
            {
                if (!headIndex.HasHead)
                {
                    return string.Empty;
                }

                foreach (var regionNode in headIndex.GetRegions(regionId))
                {
                    var displayAlign = regionNode.Attributes["tts:displayAlign"]?.Value ?? "after";
                    var textAlign = regionNode.Attributes["tts:textAlign"]?.Value ?? "center";
                    var originY = ParseRegionPercent(regionNode.Attributes["tts:origin"]?.Value, useY: true) ?? 10.0;
                    var extentY = ParseRegionPercent(regionNode.Attributes["tts:extent"]?.Value, useY: true) ?? 80.0;

                    // Compute the actual anchor Y and snap to screen thirds (same logic as TimedTextImscRosetta)
                    double anchorY;
                    switch (displayAlign)
                    {
                        case "before":
                            anchorY = originY;
                            break;
                        case "center":
                            anchorY = originY + extentY / 2.0;
                            break;
                        default: // after
                            anchorY = originY + extentY;
                            break;
                    }

                    string verticalPosition;
                    if (anchorY <= 33)
                    {
                        verticalPosition = "top";
                    }
                    else if (anchorY >= 66)
                    {
                        verticalPosition = "bottom";
                    }
                    else
                    {
                        verticalPosition = "middle";
                    }

                    string horizontalPosition;
                    if (textAlign == "left" || textAlign == "start")
                    {
                        horizontalPosition = "left";
                    }
                    else if (textAlign == "right" || textAlign == "end")
                    {
                        horizontalPosition = "right";
                    }
                    else
                    {
                        horizontalPosition = "center";
                    }

                    var anNumber = (verticalPosition, horizontalPosition) switch
                    {
                        ("bottom", "left") => 1,
                        ("bottom", "center") => 2,
                        ("bottom", "right") => 3,
                        ("middle", "left") => 4,
                        ("middle", "center") => 5,
                        ("middle", "right") => 6,
                        ("top", "left") => 7,
                        ("top", "center") => 8,
                        ("top", "right") => 9,
                        _ => 2
                    };

                    return anNumber == 2 ? string.Empty : $@"{{\an{anNumber}}}";
                }
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine(e);
            }

            return string.Empty;
        }


        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;
            ResetLoadFrameRate();

            var xml = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
            try
            {
                xml.LoadXml(JoinLines(lines).RemoveControlCharactersButWhiteSpace().Trim());
            }
            catch
            {
                try
                {
                    xml.LoadXml(JoinLines(lines).Replace(" & ", " &amp; ").Replace("Q&A", "Q&amp;A").RemoveControlCharactersButWhiteSpace().Trim());
                }
                catch (Exception exception)
                {
                    // The retry is the last chance to make sense of the file; a truncated or
                    // damaged one must read as "not mine", not throw out of the reader (and out
                    // of IsMine, which runs for every format when a file is opened).
                    System.Diagnostics.Debug.WriteLine(exception.Message);
                    _errorCount = 1;
                    return;
                }
            }

            var frameRateAttr = xml.DocumentElement.Attributes["ttp:frameRate"];
            if (frameRateAttr != null)
            {
                if (double.TryParse(frameRateAttr.Value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var fr))
                {
                    if (fr > 20 && fr < 100)
                    {
                        SetLoadFrameRate(fr);
                    }

                    var frameRateMultiplier = xml.DocumentElement.Attributes["ttp:frameRateMultiplier"];
                    if (frameRateMultiplier != null)
                    {
                        if ((frameRateMultiplier.InnerText == "999 1000" ||
                             frameRateMultiplier.InnerText == "1000 1001") && Math.Abs(fr - 30) < 0.01)
                        {
                            SetLoadFrameRate(29.97);
                        }
                        else if ((frameRateMultiplier.InnerText == "999 1000" ||
                                  frameRateMultiplier.InnerText == "1000 1001") && Math.Abs(fr - 24) < 0.01)
                        {
                            SetLoadFrameRate(23.976);
                        }
                        else
                        {
                            var arr = frameRateMultiplier.InnerText.Split();
                            if (arr.Length == 2 && Utilities.IsInteger(arr[0]) && Utilities.IsInteger(arr[1]) && int.Parse(arr[1]) > 0)
                            {
                                // The multiplier scales ttp:frameRate (60 * 1000/1001 = 59.94); it is not a rate itself.
                                fr = fr * double.Parse(arr[0], CultureInfo.InvariantCulture) / double.Parse(arr[1], CultureInfo.InvariantCulture);
                                if (fr > 20 && fr < 100)
                                {
                                    SetLoadFrameRate(fr);
                                }
                            }
                        }
                    }
                }
            }

            if (BatchSourceFrameRate.HasValue)
            {
                SetLoadFrameRate(BatchSourceFrameRate.Value);
            }

            Configuration.Settings.SubtitleSettings.TimedText10TimeCodeFormatSource = null;
            subtitle.Header = JoinLines(lines);

            var namespaceManager = new XmlNamespaceManager(xml.NameTable);
            namespaceManager.AddNamespace("ttml", "http://www.w3.org/ns/ttml");
            var body = xml.DocumentElement.SelectSingleNode("ttml:body", namespaceManager);
            var headIndex = TtmlHeadIndex.Build(xml);
            foreach (XmlNode node in body.SelectNodes("//ttml:p", namespaceManager))
            {
                TimedText10.ExtractTimeCodes(node, subtitle, LoadFrameRate, out var begin, out var end);
                var assStyle = string.Empty;
                var region = node.Attributes?["region"];
                if (region != null)
                {
                    assStyle = GetAssStyleFromRegion(region.InnerText, headIndex);
                }

                var text = assStyle + ReadParagraph(node, headIndex);

                // Keep the region name: the alignment tag above only snaps to the screen thirds,
                // the video preview positions the line from the region box itself.
                // Region geometry can change in Properties. Compare future text edits
                // against the alignment generated at import, not the new geometry.
                var p = new Paragraph(begin, end, text)
                {
                    Region = region?.InnerText,
                    ImscImportedAlignment = assStyle,
                };
                subtitle.Paragraphs.Add(p);
            }

            subtitle.Renumber();
        }

        /// <summary>
        /// Reads one TTML <c>p</c> element into subtitle text. Trailing source whitespace is
        /// trimmed here, but the line breaks a trailing <br/> adds are content: in TTML they are
        /// forced breaks with layout meaning, so dropping them changes the cue (#15289). Nested
        /// spans are read raw - only the finished paragraph is trimmed, so a space inside the
        /// last span still survives.
        /// </summary>
        private static string ReadParagraph(XmlNode node, TtmlHeadIndex headIndex)
        {
            var raw = BuildParagraph(node, headIndex, out var forcedBreakEnd);
            if (forcedBreakEnd < 0)
            {
                return raw.TrimEnd();
            }

            // Everything before the last forced break already ends in a line break, so only the
            // text behind it can be source formatting - that tail is trimmed as before.
            return raw[..forcedBreakEnd] + raw[forcedBreakEnd..].TrimEnd();
        }

        private static string BuildParagraph(XmlNode node, TtmlHeadIndex headIndex, out int forcedBreakEnd)
        {
            var pText = new StringBuilder();
            forcedBreakEnd = -1;
            foreach (XmlNode child in node.ChildNodes)
            {
                if (child.NodeType == XmlNodeType.Text)
                {
                    pText.Append(child.Value);
                }
                else if (child.Name == "br" || child.Name == "tt:br")
                {
                    pText.AppendLine();
                    forcedBreakEnd = pText.Length;
                }
                else if (TimedText10.IsInlineWhitespace(child))
                {
                    pText.Append(child.Value);
                }
                else if (child.Name == "#significant-whitespace" || child.Name == "tt:#significant-whitespace")
                {
                    pText.Append(child.InnerText);
                }
                else if (child.Name == "span" || child.Name == "tt:span")
                {
                    var isItalic = false;
                    var isBold = false;
                    var isUnderlined = false;
                    string fontFamily = null;
                    string color = null;


                    // Composing styles

                    if (child.Attributes["style"] != null)
                    {
                        var styleAttr = child.Attributes["style"].Value;
                        var styleNames = styleAttr.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

                        foreach (var styleName in styleNames)
                        {
                            try
                            {
                                if (!headIndex.HasHead)
                                {
                                    continue;
                                }

                                foreach (var styleNode in headIndex.GetStyles(styleName))
                                {
                                    if (styleNode.Attributes["tts:fontStyle"] != null && styleNode.Attributes["tts:fontStyle"].Value == "italic")
                                    {
                                        isItalic = true;
                                    }

                                    if (styleNode.Attributes["tts:fontWeight"] != null && styleNode.Attributes["tts:fontWeight"].Value == "bold")
                                    {
                                        isBold = true;
                                    }

                                    if (styleNode.Attributes["tts:textDecoration"] != null && styleNode.Attributes["tts:textDecoration"].Value == "underline")
                                    {
                                        isUnderlined = true;
                                    }

                                    if (styleNode.Attributes["tts:fontFamily"] != null)
                                    {
                                        fontFamily = styleNode.Attributes["tts:fontFamily"].Value;
                                    }

                                    if (styleNode.Attributes["tts:color"] != null)
                                    {
                                        color = styleNode.Attributes["tts:color"].Value;
                                    }
                                }
                            }
                            catch (Exception e)
                            {
                                System.Diagnostics.Debug.WriteLine(e);
                            }
                        }
                    }

                    if (child.Attributes["tts:fontStyle"] != null && child.Attributes["tts:fontStyle"].Value == "italic")
                    {
                        isItalic = true;
                    }
                    else if (child.Attributes["style"] != null && child.Attributes["style"].Value == "italic")
                    {
                        isItalic = true;
                    }


                    if (child.Attributes["tts:fontWeight"] != null && child.Attributes["tts:fontWeight"].Value == "bold")
                    {
                        isBold = true;
                    }

                    if (child.Attributes["tts:textDecoration"] != null && child.Attributes["tts:textDecoration"].Value == "underline")
                    {
                        isUnderlined = true;
                    }

                    if (child.Attributes["tts:fontFamily"] != null)
                    {
                        fontFamily = child.Attributes["tts:fontFamily"].Value;
                    }

                    if (child.Attributes["tts:color"] != null)
                    {
                        color = child.Attributes["tts:color"].Value;
                    }


                    if (fontFamily == "default")
                    {
                        // "default" is the generic IMSC font family (used by SE's own styles) -
                        // not a real font the user chose, so don't surface it as a <font> tag
                        fontFamily = null;
                    }

                    // Applying styles
                    if (isItalic)
                    {
                        pText.Append("<i>");
                    }

                    if (isBold)
                    {
                        pText.Append("<b>");
                    }

                    if (isUnderlined)
                    {
                        pText.Append("<u>");
                    }



                    if (!string.IsNullOrEmpty(fontFamily) || !string.IsNullOrEmpty(color))
                    {
                        pText.Append("<font");

                        if (!string.IsNullOrEmpty(fontFamily))
                        {
                            pText.Append($" face=\"{fontFamily}\"");
                        }

                        if (!string.IsNullOrEmpty(color))
                        {
                            pText.Append($" color=\"{color}\"");
                        }

                        pText.Append(">");
                    }

                    var contentStart = pText.Length;
                    var content = BuildParagraph(child, headIndex, out var nestedBreakEnd);
                    pText.Append(content);
                    if (nestedBreakEnd >= 0)
                    {
                        forcedBreakEnd = contentStart + nestedBreakEnd;
                    }

                    if (!string.IsNullOrEmpty(fontFamily) || !string.IsNullOrEmpty(color))
                    {
                        pText.Append("</font>");
                    }

                    if (isUnderlined)
                    {
                        pText.Append("</u>");
                    }

                    if (isBold)
                    {
                        pText.Append("</b>");
                    }

                    if (isItalic)
                    {
                        pText.Append("</i>");
                    }
                }
            }

            return pText.ToString();
        }

        public static string RemoveTags(string text)
        {
            return text
                .Replace("<bouten-dot-before>", string.Empty)
                .Replace("</bouten-dot-before>", string.Empty)

                .Replace("<bouten-dot-after>", string.Empty)
                .Replace("</bouten-dot-after>", string.Empty)

                .Replace("<bouten-dot-outside>", string.Empty)
                .Replace("</bouten-dot-outside>", string.Empty)

                .Replace("<bouten-filled-circle-outside>", string.Empty)
                .Replace("</bouten-filled-circle-outside>", string.Empty)

                .Replace("<bouten-open-circle-outside>", string.Empty)
                .Replace("</bouten-open-circle-outside>", string.Empty)

                .Replace("<bouten-open-dot-outside>", string.Empty)
                .Replace("</bouten-open-dot-outside>", string.Empty)

                .Replace("<bouten-filled-sesame-outside>", string.Empty)
                .Replace("</bouten-filled-sesame-outside>", string.Empty)

                .Replace("<bouten-open-sesame-outside>", string.Empty)
                .Replace("</bouten-open-sesame-outside>", string.Empty)

                .Replace("<bouten-auto-outside>", string.Empty)
                .Replace("</bouten-auto-outside>", string.Empty)

                .Replace("<bouten-auto>", string.Empty)
                .Replace("</bouten-auto>", string.Empty)

                .Replace("<horizontalDigit>", string.Empty)
                .Replace("</horizontalDigit>", string.Empty)

                .Replace("<ruby-container>", string.Empty)
                .Replace("</ruby-container>", string.Empty)

                .Replace("<ruby-base>", string.Empty)
                .Replace("</ruby-base>", string.Empty)

                .Replace("<ruby-base-italic>", string.Empty)
                .Replace("</ruby-base-italic>", string.Empty)

                .Replace("<ruby-text>", string.Empty)
                .Replace("</ruby-text>", string.Empty)

                .Replace("<ruby-text-after>", string.Empty)
                .Replace("</ruby-text-after>", string.Empty)

                .Replace("<ruby-text-italic>", string.Empty)
                .Replace("</ruby-text-italic>", string.Empty);
        }

        public override void RemoveNativeFormatting(Subtitle subtitle, SubtitleFormat newFormat)
        {
            foreach (var p in subtitle.Paragraphs)
            {
                p.Text = RemoveTags(p.Text);
            }
        }
    }
}
