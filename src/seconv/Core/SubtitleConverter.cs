using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.UiLogic.Export;
using Nikse.SubtitleEdit.UiLogic.Media;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;
using Spectre.Console;

namespace SeConv.Core;

internal class SubtitleConverter
{
    // Created once per run when --translate-to is set; validates the engine setup up front
    // (and, for local llama.cpp, resolves the server binary + model) so a broken translate
    // configuration fails before the first file is touched.
    private AutoTranslateRunner? _translateRunner;

    // Reserve translation inputs and already assigned outputs, even with --overwrite.
    // Two tracks with the same language must also get distinct output names.
    private readonly HashSet<string> _usedOutputFileNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// "Full frame" reaches only <see cref="ExportHandlerFcp"/> and
    /// <see cref="ExportHandlerBluRaySup"/>; the other image handlers ignore
    /// <see cref="ImageParameter.IsFullFrame"/> and write the cropped bitmap. Silently doing
    /// nothing is worse on a command line than in the export dialog - the setting often comes
    /// from a shared --settings profile - so say it was dropped (issue #14376). A text target
    /// ignores every image styling option, not just this one, so it warns for image targets only.
    /// </summary>
    private static void WarnIfFullFrameIgnored(ConversionOptions options, ConversionResult result)
    {
        if (!options.ImageStyle.IsFullFrame)
        {
            return;
        }

        var handler = ImageOutputWriter.TryCreateHandler(LibSEIntegration.NormalizeFormatName(options.Format));
        if (handler is null || handler.ExportImageType is ExportImageType.Fcp or ExportImageType.BluRaySup)
        {
            return;
        }

        result.Warnings.Add(
            $"Full frame image is not supported by '{options.Format}' and was ignored - it applies to fcpimage and bluraysup.");
    }

    /// <summary>
    /// The 3D options can reach a target that has no use for them the same way: D-Cinema has no
    /// packed frame to draw a 3D image into (it only takes the depth, as the Z-position), and
    /// everywhere else a depth without a 3D mode moves nothing.
    /// </summary>
    private static void WarnIf3DIgnored(ConversionOptions options, ConversionResult result)
    {
        var style = options.ImageStyle;
        if (style.Mode3D == Export3DMode.None && style.Depth3D == 0 && style.Plane3D == null)
        {
            return;
        }

        var handler = ImageOutputWriter.TryCreateHandler(LibSEIntegration.NormalizeFormatName(options.Format));
        if (handler is null)
        {
            return;
        }

        if (!Stereo3DImage.IsModeSupported(handler.ExportImageType))
        {
            if (style.Mode3D != Export3DMode.None)
            {
                result.Warnings.Add(
                    $"3D mode is not supported by '{options.Format}' and was ignored - D-Cinema writes the 3D depth as the Z-position instead.");
            }

            if (style.Plane3D != null)
            {
                result.Warnings.Add($"3D-Plane is not supported by '{options.Format}' and was ignored.");
            }
        }
        else if (style.Mode3D == Export3DMode.None)
        {
            result.Warnings.Add(style.Plane3D != null
                ? "3D-Plane has no effect without a 3D mode (--mode-3d) and was ignored."
                : "3D depth has no effect without a 3D mode (--mode-3d) and was ignored.");
        }
    }

    public async Task<ConversionResult> ConvertAsync(ConversionOptions options)
    {
        // Different target spellings can resolve to the same suffix. Reserve names
        // across the entire run, including earlier translation passes.
        _usedOutputFileNames.Clear();
        var targets = SplitTranslateTargets(options.TranslateTo);
        if (targets.Count <= 1)
        {
            return await ConvertSingleTargetAsync(options);
        }

        // "--translate-to da,sv,de": one full run per language, each output named after its
        // language ("movie.da.srt", "movie.sv.srt", ...).
        var merged = new ConversionResult();
        if (!string.IsNullOrEmpty(options.OutputFilename) || options.NoLanguageSuffix)
        {
            merged.Errors.Add("--output-filename and --no-language-suffix cannot be used with several --translate-to languages - the outputs would get the same name.");
            return merged;
        }

        // Enumerate the inputs once: with a wildcard ("*.srt") and the output next to the input,
        // a later language would otherwise also pick up the earlier ones' outputs
        // ("movie.de.srt" -> "movie.de.fr.srt").
        var inputFiles = GetInputFiles(options);
        foreach (var target in targets)
        {
            if (merged.Cancelled)
            {
                break;
            }

            var result = await ConvertSingleTargetAsync(options with { TranslateTo = target }, new List<string>(inputFiles));
            merged.TotalFiles += result.TotalFiles;
            merged.SuccessfulFiles += result.SuccessfulFiles;
            merged.FailedFiles += result.FailedFiles;
            merged.Errors.AddRange(result.Errors.Select(p => $"[{target}] {p}"));
            merged.Warnings.AddRange(result.Warnings.Select(p => $"[{target}] {p}"));
            merged.Files.AddRange(result.Files);
            merged.Cancelled |= result.Cancelled;
        }

        return merged;
    }

    /// <summary>"da, sv,de" -> ["da", "sv", "de"], without duplicates.</summary>
    internal static List<string> SplitTranslateTargets(string? translateTo)
    {
        if (string.IsNullOrWhiteSpace(translateTo))
        {
            return new List<string>();
        }

        return translateTo
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<ConversionResult> ConvertSingleTargetAsync(ConversionOptions options, List<string>? inputFiles = null)
    {
        var result = new ConversionResult();
        _translateRunner = null;

        try
        {
            if (!string.IsNullOrWhiteSpace(options.TranslateTo))
            {
                _translateRunner = AutoTranslateRunner.Create(options);
            }

            WarnIfFullFrameIgnored(options, result);
            WarnIf3DIgnored(options, result);

            inputFiles ??= GetInputFiles(options);

            // Replacing a source tag can turn movie.de.srt into another input, movie.en.srt.
            // Every target rereads the originals. Explicit in-place conversion remains available.
            if (_translateRunner != null && !options.NoLanguageSuffix && string.IsNullOrEmpty(options.OutputFilename))
            {
                _usedOutputFileNames.UnionWith(inputFiles.Select(Path.GetFullPath));
            }

            result.TotalFiles = inputFiles.Count;

            if (inputFiles.Count == 0)
            {
                result.Errors.Add($"No files found matching pattern(s): {string.Join(", ", options.Patterns)}");
                return result;
            }

            // DVD VOB inputs are handled as one batch — the subpicture stream spans every
            // VTS_xx_*.VOB chunk of a title, so we extract them together. (One output pair
            // per discovered subtitle stream / language — see ConvertVobBatchAsync.) The
            // caller's pattern (e.g. "*.VOB") naturally selects all chunks of the title.
            // GetFiles enumeration order isn't guaranteed and chunk order affects packet
            // ordering and idx timestamps, so sort up front. DVD spec caps a VTS at 9
            // chunks, so a plain ordinal sort puts VTS_xx_1..VTS_xx_9 in playback order.
            // A DVD title set IFO (VTS_xx_0.IFO) stands for its VOB files (VTS_xx_1.VOB, ...).
            if (inputFiles.Count == 1 && IsDvdIfo(inputFiles[0], out var titleSetVobs, out var ifoError))
            {
                if (ifoError != null)
                {
                    result.Errors.Add(ifoError);
                    result.FailedFiles = 1;
                    return result;
                }

                return await ConvertVobBatchAsync(titleSetVobs, options, result);
            }

            if (inputFiles.All(f => f.EndsWith(".vob", StringComparison.OrdinalIgnoreCase)))
            {
                inputFiles.Sort(StringComparer.OrdinalIgnoreCase);
                return await ConvertVobBatchAsync(inputFiles, options, result);
            }

            // --output-filename only makes sense for a single input file (matches old SE)
            if (inputFiles.Count > 1 && !string.IsNullOrEmpty(options.OutputFilename))
            {
                result.Errors.Add($"--output-filename can only be used with a single input file (got {inputFiles.Count} matches).");
                return result;
            }

            // Image-to-image preserve path: if the user asks for an image-based target
            // (.sup, .sub/.idx, BDN-XML, DOST, FCP, D-Cinema, ImagesWithTimeCode, WebVTT
            // thumbnail) and the input is an image-based source (.sup, .sub+.idx, MKV PGS,
            // TS DVB-sub), pass the source bitmaps straight through instead of OCR'ing them
            // to text and re-rasterising at the CLI's default font. Detect once up front so
            // the per-file loop below sees only text-eligible inputs.
            var imageTargetHandler = ImageOutputWriter.TryCreateHandler(LibSEIntegration.NormalizeFormatName(options.Format));
            if (imageTargetHandler is not null && options.ForcedCues != ForcedCuesMode.All)
            {
                result.Warnings.Add($"--forced-cues applies to text output only and was ignored for '{options.Format}'.");
            }

            var fileIndex = 1;
            foreach (var inputFile in inputFiles)
            {
                CliCancellation.ThrowIfCancellationRequested();
                // --keep-timestamp: read the source's timestamps before anything is written, as
                // --overwrite can make the output the input file itself.
                var sourceTimestamps = options.KeepTimestamp ? FileTimestampHelper.Capture(inputFile) : null;
                try
                {
                    if (imageTargetHandler is not null
                        && await TryConvertImageToImageAsync(inputFile, options, result, fileIndex, sourceTimestamps))
                    {
                        fileIndex++;
                        continue;
                    }

                    // --translate-to rewrites the content's language, so the output name
                    // carries the target code ("way.zh-CN.srt") instead of the source
                    // track's - and a plain file no longer collides with its own input.
                    var translateToSuffix = LanguageToken(options, _translateRunner?.TargetLanguageCode);

                    var tracks = ContainerSubtitleLoader.TryLoadTracks(inputFile, options);
                    if (tracks is null)
                    {
                        // Regular single-file path (text or binary subtitle file)
                        var outputFile = ResolveOutputFileName(inputFile, options, translateToSuffix, null, _usedOutputFileNames);
                        EnsureBurnInWritable(outputFile, options);
                        if (!options.Quiet)
                        {
                            AnsiConsole.MarkupInterpolated($"[dim]{fileIndex}:[/] [cyan]{Path.GetFileName(inputFile)}[/] [dim]->[/] [green]{outputFile}[/]...");
                        }
                        var warnings = new List<string>();
                        await ConvertFileAsync(inputFile, outputFile, options, warnings);
                        result.SuccessfulFiles++;
                        ApplySourceTimestamp(sourceTimestamps, outputFile);
                        result.Files.Add(new FileConversionResult(inputFile, outputFile, true, null, warnings.Count > 0 ? warnings : null));
                        foreach (var warning in warnings)
                        {
                            result.Warnings.Add($"{Path.GetFileName(inputFile)}: {warning}");
                        }

                        if (!options.Quiet)
                        {
                            AnsiConsole.MarkupLine(" [green]done.[/]");
                            if (!string.IsNullOrEmpty(options.BurnInVideo))
                            {
                                AnsiConsole.MarkupLineInterpolated($"   [dim]burned in ->[/] [green]{BurnInRunner.GetOutputFileName(outputFile, options.BurnInVideo)}[/]");
                            }
                            foreach (var warning in warnings)
                            {
                                AnsiConsole.MarkupLineInterpolated($"   [yellow]warning: {warning}[/]");
                            }
                        }
                    }
                    else
                    {
                        // Container input (.mkv / .mp4 / .mcc) — one output per usable track
                        if (tracks.Count > 1 && !string.IsNullOrEmpty(options.OutputFilename))
                        {
                            throw new InvalidOperationException(
                                "--output-filename can only target a single track. Use --track-number to select one.");
                        }

                        foreach (var track in ExpandForcedCues(tracks, options, inputFile, result))
                        {
                            CliCancellation.ThrowIfCancellationRequested();
                            var outputFile = ResolveOutputFileName(inputFile, ForcedCuesCopyOptions(options, track), AppendForcedToken(translateToSuffix ?? LanguageToken(options, track.LanguageCode), track.IsForced), track.TrackNumber, _usedOutputFileNames);
                            EnsureBurnInWritable(outputFile, options);
                            var trackLabel = track.TrackNumber.HasValue ? $"#{track.TrackNumber.Value} " : string.Empty;
                            var langLabel = string.IsNullOrEmpty(track.LanguageCode) ? string.Empty : $"[{track.LanguageCode}] ";
                            if (!options.Quiet)
                            {
                                AnsiConsole.MarkupInterpolated($"[dim]{fileIndex}:[/] [cyan]{Path.GetFileName(inputFile)}[/] [yellow]{trackLabel}[/][blue]{langLabel}[/][dim]->[/] [green]{outputFile}[/]...");
                            }
                            await ConvertTrackAsync(track, outputFile, options);
                            result.SuccessfulFiles++;
                            ApplySourceTimestamp(sourceTimestamps, outputFile);
                            result.Files.Add(new FileConversionResult(inputFile, outputFile, true, null));
                            if (!options.Quiet)
                            {
                                AnsiConsole.MarkupLine(" [green]done.[/]");
                                if (!string.IsNullOrEmpty(options.BurnInVideo))
                                {
                                    AnsiConsole.MarkupLineInterpolated($"   [dim]burned in ->[/] [green]{BurnInRunner.GetOutputFileName(outputFile, options.BurnInVideo)}[/]");
                                }
                            }
                        }
                    }
                }
                catch (Exception ex) when (!CliCancellation.IsCancellationRequested)
                {
                    var msg = ErrorMessageFormatter.FormatForUser(ex, options.Verbose);
                    result.FailedFiles++;
                    result.Errors.Add($"{Path.GetFileName(inputFile)}: {msg}");
                    result.Files.Add(new FileConversionResult(inputFile, null, false, msg));

                    if (!options.Quiet)
                    {
                        AnsiConsole.MarkupLineInterpolated($" [red]error: {msg}[/]");
                    }
                }

                fileIndex++;
            }
        }
        catch (Exception ex) when (!CliCancellation.IsCancellationRequested)
        {
            result.Errors.Add($"Conversion failed: {ErrorMessageFormatter.FormatForUser(ex, options.Verbose)}");
        }
        catch (Exception) when (CliCancellation.IsCancellationRequested)
        {
            // Ctrl+C: whatever failed after it (a killed ffmpeg/llama-server, a cancelled
            // request) is the cancellation, not a broken file. Files already done stay listed.
            result.Cancelled = true;
        }

        return result;
    }

    /// <summary>
    /// <c>--forced-cues</c>: turns each loaded track into the outputs asked for, by the forced
    /// flag on each cue (see <see cref="ImageOcrLoader"/>). "only" keeps just the forced cues,
    /// "both" adds a forced-only copy after the full track - same OCR text and times, no second
    /// OCR run. A forced-only output is marked forced, so it is named "name.forced.srt". A track
    /// with no forced cues gets no forced-only output, and the run says so.
    /// </summary>
    internal static List<ContainerSubtitleLoader.LoadedTrack> ExpandForcedCues(
        List<ContainerSubtitleLoader.LoadedTrack> tracks, ConversionOptions options, string inputFile, ConversionResult result)
    {
        if (options.ForcedCues == ForcedCuesMode.All)
        {
            return tracks;
        }

        var expanded = new List<ContainerSubtitleLoader.LoadedTrack>();
        foreach (var track in tracks)
        {
            var total = track.Subtitle.Paragraphs.Count;
            var forced = track.Subtitle.Paragraphs.Where(p => p.Forced).ToList();
            var trackLabel = track.TrackNumber.HasValue ? $" track #{track.TrackNumber.Value}" : string.Empty;
            if (!options.Quiet)
            {
                var name = Path.GetFileName(inputFile);
                if (forced.Count > 0)
                {
                    AnsiConsole.MarkupLineInterpolated($"[dim]{name}{trackLabel}: {forced.Count} of {total} cue(s) flagged forced.[/]");
                }
                else
                {
                    AnsiConsole.MarkupLineInterpolated($"[dim]{name}{trackLabel}: no embedded forced cues detected.[/]");
                }
            }

            if (options.ForcedCues == ForcedCuesMode.Both)
            {
                expanded.Add(track);
            }

            if (forced.Count == 0)
            {
                result.Warnings.Add(options.ForcedCues == ForcedCuesMode.Only
                    ? $"{Path.GetFileName(inputFile)}{trackLabel}: no embedded forced cues detected - nothing saved (--forced-cues:only)."
                    : $"{Path.GetFileName(inputFile)}{trackLabel}: no embedded forced cues detected - forced-only file not saved.");
                continue;
            }

            var forcedSubtitle = new Subtitle(track.Subtitle, false);
            forcedSubtitle.Paragraphs.Clear();
            forcedSubtitle.Paragraphs.AddRange(forced.Select(p => new Nikse.SubtitleEdit.Core.Common.Paragraph(p)));
            forcedSubtitle.Renumber();
            expanded.Add(track with { Subtitle = forcedSubtitle, IsForced = true, IsForcedCuesCopy = true });
        }

        return expanded;
    }

    /// <summary>
    /// <c>--forced-cues:both</c> with <c>--output-filename</c>: the full file takes the given
    /// name and the forced-only copy gets ".forced" before the extension ("out.srt" →
    /// "out.forced.srt") instead of the collision fallback "out_2.srt".
    /// </summary>
    private static ConversionOptions ForcedCuesCopyOptions(ConversionOptions options, ContainerSubtitleLoader.LoadedTrack track)
    {
        if (!track.IsForcedCuesCopy || options.ForcedCues != ForcedCuesMode.Both || string.IsNullOrEmpty(options.OutputFilename))
        {
            return options;
        }

        var ext = Path.GetExtension(options.OutputFilename);
        var stem = options.OutputFilename.Substring(0, options.OutputFilename.Length - ext.Length);
        return options with { OutputFilename = stem + ".forced" + ext };
    }

    /// <summary>
    /// Extract the subpicture stream from one or more DVD .VOB files into a single
    /// .sub + .idx pair. Issue #15 in subtitleedit-cli — VOBs are 1+ GB MPEG-PS
    /// containers, so the regular text-loading path used to error with
    /// "input file too large". This bypasses it.
    /// </summary>
    /// <summary>
    /// True for a DVD IFO file; <paramref name="vobFiles"/> gets its title set's VOB files, or
    /// <paramref name="error"/> says why there are none.
    /// </summary>
    private static bool IsDvdIfo(string fileName, out List<string> vobFiles, out string? error)
    {
        vobFiles = [];
        error = null;
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is not (".ifo" or ".bup") || !IfoParser.IsIfo(fileName))
        {
            return false;
        }

        var ifo = new IfoParser(fileName);
        if (ifo.Type != IfoParser.IfoType.VideoTitleSet)
        {
            error = $"{Path.GetFileName(fileName)} is the disc menu IFO - use a title set IFO (VTS_xx_0.IFO) instead.";
            return true;
        }

        vobFiles = IfoParser.GetTitleVobFiles(Path.ChangeExtension(fileName, ".IFO"));
        if (vobFiles.Count == 0)
        {
            error = $"No VOB files (VTS_xx_1.VOB, ...) found next to {Path.GetFileName(fileName)}.";
        }

        return true;
    }

    private async Task<ConversionResult> ConvertVobBatchAsync(List<string> vobFiles, ConversionOptions options, ConversionResult result)
    {
        if (!"vobsub".Equals(options.Format, StringComparison.OrdinalIgnoreCase))
        {
            result.Errors.Add(
                "VOB input is currently only supported with target format 'VobSub'. "
                + "Re-run with --format VobSub to extract subtitles to .sub + .idx, then convert that .sub to a text format (e.g. seconv movie.sub subrip) to OCR it.");
            result.FailedFiles = vobFiles.Count;
            return result;
        }

        // The VOB extractor copies subpicture packets verbatim - the timing transforms
        // never run on this path, so refuse them rather than silently ignore them.
        ThrowOnUnsupportedImagePassThroughOptions(options);

        // Derive output base name: --output-filename wins, otherwise use the first VOB's
        // stem dropped one underscore-segment (so VTS_01_1.VOB becomes VTS_01.sub for the
        // typical DVD layout). Falls back to the bare stem when there's no underscore.
        string outputBase;
        if (!string.IsNullOrEmpty(options.OutputFilename))
        {
            // Same rule as ResolveOutputFileName: a relative --output-filename still lands
            // in --output-folder; an absolute one wins outright.
            outputBase = !string.IsNullOrEmpty(options.OutputFolder) && !Path.IsPathRooted(options.OutputFilename)
                ? Path.Combine(options.OutputFolder, options.OutputFilename)
                : options.OutputFilename;
            // VobSubWriter derives the .idx path as Substring(0, length - 3) + "idx", so
            // a user-supplied --output-filename without ".sub" (e.g. "movie" or "movie.txt")
            // would produce a broken companion path like "vieidx" or "movie.tidx". Force
            // the extension here so both .sub and .idx land next to each other.
            if (!outputBase.EndsWith(".sub", StringComparison.OrdinalIgnoreCase))
            {
                outputBase = Path.ChangeExtension(outputBase, ".sub");
            }
        }
        else
        {
            var first = vobFiles[0];
            var stem = Path.GetFileNameWithoutExtension(first);
            var lastUnderscore = stem.LastIndexOf('_');
            if (lastUnderscore > 0 && int.TryParse(stem.AsSpan(lastUnderscore + 1), out _))
            {
                stem = stem[..lastUnderscore];
            }
            var outputFolder = string.IsNullOrEmpty(options.OutputFolder)
                ? Path.GetDirectoryName(first) ?? Directory.GetCurrentDirectory()
                : options.OutputFolder;
            outputBase = FileNameLengthHelper.Combine(outputFolder, stem, ".sub");
        }

        // Overwrite check is best-effort against the base path. Multi-stream DVDs land
        // additional outputs at <stem>.<n>.sub which we can't predict without parsing —
        // those existing files will be overwritten silently. Acceptable for now since
        // multi-stream DVDs are rare and the user opted into the batch by passing all VOBs.
        if (!options.Overwrite)
        {
            var pair = new[] { outputBase, Path.ChangeExtension(outputBase, ".idx") };
            foreach (var p in pair)
            {
                if (File.Exists(p))
                {
                    result.Errors.Add($"Output file already exists: {p}. Pass --overwrite to replace it.");
                    result.FailedFiles = vobFiles.Count;
                    return result;
                }
            }
        }

        if (!options.Quiet)
        {
            var label = vobFiles.Count == 1
                ? Path.GetFileName(vobFiles[0])
                : $"{vobFiles.Count} VOB files";
            AnsiConsole.MarkupInterpolated($"[dim]vob:[/] [cyan]{label}[/] [dim]->[/] [green]{outputBase}[/]...");
        }

        try
        {
            // PAL/NTSC, palette and languages come from the title set's IFO when it is next to
            // the VOBs (else PAL); --track-number picks the DVD title (program chain).
            if (options.TrackNumbers.Count > 1)
            {
                throw new InvalidOperationException("--track-number takes one DVD title number for VOB/IFO input.");
            }

            int? dvdTitleNumber = options.TrackNumbers.Count == 1 ? options.TrackNumbers[0] : null;
            var extraction = VobSubExtractor.Extract(vobFiles, outputBase, dvdTitleNumber);
            var outputs = extraction.Outputs;
            if (!options.Quiet)
            {
                AnsiConsole.MarkupInterpolated($" [dim]({extraction.Source})[/]");
            }

            // SE does not decrypt CSS - a VOB copied without decrypting gives garbled images
            if (extraction.EncryptedPacks > 0)
            {
                var warning = $"{extraction.EncryptedPacks} of {extraction.TotalPacks} subtitle packets are still CSS encrypted - the VOB files were copied without decrypting, so some subtitle images are garbled. Decrypt the DVD with a DVD ripping tool first.";
                result.Warnings.Add(warning); // listed in the summary at the end
            }

            result.SuccessfulFiles = vobFiles.Count;
            // Report the first stream's output path against each input VOB. With multiple
            // streams there's no clean 1:1 mapping back to inputs, but the OutputFile slot
            // is meant as a hint for the user — they'll see the full list in the summary.
            var primaryOutput = outputs[0].Path;
            if (options.KeepTimestamp)
            {
                var newestVob = vobFiles.OrderByDescending(File.GetLastWriteTimeUtc).First();
                var vobTimestamps = FileTimestampHelper.Capture(newestVob);
                foreach (var o in outputs)
                {
                    ApplySourceTimestamp(vobTimestamps, o.Path);
                }
            }
            foreach (var f in vobFiles)
            {
                result.Files.Add(new FileConversionResult(f, primaryOutput, true, null));
            }
            if (!options.Quiet)
            {
                if (outputs.Count == 1)
                {
                    AnsiConsole.MarkupLine($" [green]done ({outputs[0].Written} subtitle(s)).[/]");
                }
                else
                {
                    var totalWritten = outputs.Sum(o => o.Written);
                    AnsiConsole.MarkupLine($" [green]done ({totalWritten} subtitle(s) across {outputs.Count} streams).[/]");
                    foreach (var o in outputs)
                    {
                        AnsiConsole.MarkupLineInterpolated($"  [dim]stream 0x{o.StreamId:X2}:[/] [green]{o.Path}[/] ({o.Written})");
                    }
                }
            }
        }
        catch (Exception ex) when (!CliCancellation.IsCancellationRequested)
        {
            var msg = ErrorMessageFormatter.FormatForUser(ex, options.Verbose);
            result.FailedFiles = vobFiles.Count;
            result.Errors.Add($"VOB extraction failed: {msg}");
            foreach (var f in vobFiles)
            {
                result.Files.Add(new FileConversionResult(f, null, false, msg));
            }
            if (!options.Quiet)
            {
                AnsiConsole.MarkupLineInterpolated($" [red]error: {msg}[/]");
            }
        }

        await Task.CompletedTask;
        return result;
    }

    /// <summary>
    /// Image-to-image conversion: when both source and target are image-based, parse the
    /// source's bitmaps directly and feed them into the image output handler — no OCR, no
    /// re-rasterise at Arial 50pt. Supports .sup, .sub+.idx, MKV PGS, and TS DVB-sub on
    /// input. Returns true if the input was handled (recorded in <paramref name="result"/>),
    /// false if it should fall through to the OCR / text pipeline.
    /// </summary>
    private async Task<bool> TryConvertImageToImageAsync(string inputFile, ConversionOptions options, ConversionResult result, int fileIndex, FileTimestamps? sourceTimestamps)
    {
        var ext = Path.GetExtension(inputFile).ToLowerInvariant();

        if (ext == ".sup")
        {
            if (HdDvdSupParser.IsHdDvdSup(inputFile))
            {
                return await PassThroughSingleStreamAsync(inputFile, options, result, fileIndex, sourceTimestamps,
                    () => BitmapSubtitleLoader.LoadHdDvdSup(inputFile));
            }

            if (FileUtil.IsSpDvdSup(inputFile))
            {
                return await PassThroughSingleStreamAsync(inputFile, options, result, fileIndex, sourceTimestamps,
                    () => BitmapSubtitleLoader.LoadSpDvdSup(inputFile));
            }

            return await PassThroughSingleStreamAsync(inputFile, options, result, fileIndex, sourceTimestamps,
                () => BitmapSubtitleLoader.LoadBluRaySup(inputFile));
        }

        if (ext == ".sub")
        {
            // Treat .sub as VobSub input when an .idx companion exists, or when the .sub is a
            // binary VobSub stream even without one (read directly, default palette). A text
            // MicroDVD .sub starts with text, not the MPEG pack header, so it's left for the
            // text loader to detect via IsMine.
            var idxPath = Path.ChangeExtension(inputFile, ".idx");
            var hasIdx = File.Exists(idxPath);
            if (hasIdx || BitmapSubtitleLoader.IsBinaryVobSub(inputFile))
            {
                if (!hasIdx && !options.Quiet)
                {
                    AnsiConsole.MarkupLine(
                        $"[yellow]Note: VobSub '.sub' has no '.idx' companion ({Path.GetFileName(idxPath).EscapeMarkup()}); "
                        + "reading timing from the stream and using a default color palette.[/]");
                }

                // IsPal: default to PAL to match VobSubExtractor. The .idx "size:" field
                // could disambiguate per-file, but a wrong guess only affects timing scale,
                // not bitmap content.
                return await PassThroughSingleStreamAsync(inputFile, options, result, fileIndex, sourceTimestamps,
                    () => BitmapSubtitleLoader.LoadVobSub(inputFile, idxPath, isPal: true));
            }
            return false;
        }

        if (ext == ".idx")
        {
            // Accept the .idx of a VobSub pair as input (5.0.0 did): redirect to the
            // companion .sub and use this .idx for timing + palette (issue #12772).
            var subPath = Path.ChangeExtension(inputFile, ".sub");
            if (!File.Exists(subPath))
            {
                throw new InvalidOperationException(
                    $"VobSub '.idx' input has no companion '.sub' ({Path.GetFileName(subPath)}) — "
                    + "the .idx only holds timing and palette; the subtitle images live in the .sub.");
            }

            return await PassThroughSingleStreamAsync(subPath, options, result, fileIndex, sourceTimestamps,
                () => BitmapSubtitleLoader.LoadVobSub(subPath, inputFile, isPal: true));
        }

        // e.g. an HLS web rip named .mp4 - before the Matroska branch, as it could be named .mkv too
        var isTransportStreamWithOtherExtension = FileUtil.IsTransportStreamWithOtherVideoExtension(inputFile);
        if (ext is ".mkv" or ".mks" && !isTransportStreamWithOtherExtension)
        {
            return await PassThroughMatroskaPgsAsync(inputFile, options, result, fileIndex, sourceTimestamps);
        }

        if (ext is ".ts" or ".m2ts" or ".mts" || isTransportStreamWithOtherExtension)
        {
            return await PassThroughTransportStreamDvbAsync(inputFile, options, result, fileIndex, sourceTimestamps);
        }

        if (ext is ".avi" or ".divx")
        {
            return await PassThroughXSubAsync(inputFile, options, result, fileIndex, sourceTimestamps);
        }

        return false;
    }

    private async Task<bool> PassThroughSingleStreamAsync(
        string inputFile,
        ConversionOptions options,
        ConversionResult result,
        int fileIndex,
        FileTimestamps? sourceTimestamps,
        Func<IReadOnlyList<BitmapSubtitleLoader.BitmapSubtitleItem>> load)
    {
        var outputFile = ResolveOutputFileName(inputFile, options, usedNames: _usedOutputFileNames);
        if (!options.Quiet)
        {
            AnsiConsole.MarkupInterpolated($"[dim]{fileIndex}:[/] [cyan]{Path.GetFileName(inputFile)}[/] [dim](img→img)→[/] [green]{outputFile}[/]...");
        }

        IReadOnlyList<BitmapSubtitleLoader.BitmapSubtitleItem>? items = null;
        try
        {
            items = load();
            WritePreservedBitmaps(items, outputFile, options);
            result.SuccessfulFiles++;
            ApplySourceTimestamp(sourceTimestamps, outputFile);
            result.Files.Add(new FileConversionResult(inputFile, outputFile, true, null));
            if (!options.Quiet)
            {
                AnsiConsole.MarkupLine($" [green]done ({items.Count} bitmap(s)).[/]");
            }
        }
        catch (Exception ex) when (!CliCancellation.IsCancellationRequested)
        {
            var msg = ErrorMessageFormatter.FormatForUser(ex, options.Verbose);
            result.FailedFiles++;
            result.Errors.Add($"{Path.GetFileName(inputFile)}: {msg}");
            result.Files.Add(new FileConversionResult(inputFile, null, false, msg));
            if (!options.Quiet)
            {
                AnsiConsole.MarkupLineInterpolated($" [red]error: {msg}[/]");
            }
        }
        finally
        {
            if (items is not null)
            {
                foreach (var item in items)
                {
                    item.Dispose();
                }
            }
        }

        await Task.CompletedTask;
        return true;
    }

    private async Task<bool> PassThroughMatroskaPgsAsync(string inputFile, ConversionOptions options, ConversionResult result, int fileIndex, FileTimestamps? sourceTimestamps)
    {
        using var matroska = new Nikse.SubtitleEdit.Core.ContainerFormats.Matroska.MatroskaFile(inputFile);
        if (!matroska.IsValid)
        {
            // Not really an MKV — let the regular container loader / text loader try.
            return false;
        }

        // Every bitmap track kind is eligible for image-to-image: PGS, VobSub (whose
        // subpictures previously fell through to the OCR pipeline and were re-rasterised as
        // text at the default font — issue #12772 part 3) and DVB-sub, which did the same.
        var bitmapTracks = matroska.GetTracks(true)
            .Where(t => t.CodecId.Equals("S_HDMV/PGS", StringComparison.OrdinalIgnoreCase)
                        || t.CodecId.Equals("S_VOBSUB", StringComparison.OrdinalIgnoreCase)
                        || t.CodecId.Equals("S_DVBSUB", StringComparison.OrdinalIgnoreCase))
            .Where(t => !options.ForcedOnly || t.IsForced)
            .Where(t => options.TrackNumbers.Count == 0 || options.TrackNumbers.Contains(t.TrackNumber))
            .ToList();

        if (bitmapTracks.Count == 0)
        {
            // MKV has no bitmap tracks usable for image-to-image; fall through so the regular
            // container loader can handle text tracks / OCR-friendly tracks.
            return false;
        }

        if (bitmapTracks.Count > 1 && !string.IsNullOrEmpty(options.OutputFilename))
        {
            throw new InvalidOperationException(
                "--output-filename can only target a single track. Use --track-number to select one.");
        }

        foreach (var track in bitmapTracks)
        {
            var isVobSub = track.CodecId.Equals("S_VOBSUB", StringComparison.OrdinalIgnoreCase);
            var isDvbSub = track.CodecId.Equals("S_DVBSUB", StringComparison.OrdinalIgnoreCase);
            var outputFile = ResolveOutputFileName(
                inputFile, options, AppendForcedToken(LanguageToken(options, ContainerSubtitleLoader.SanitizeLang(track.Language)), track.IsForced), track.TrackNumber, _usedOutputFileNames);

            if (!options.Quiet)
            {
                var trackLabel = $"#{track.TrackNumber} ";
                var kind = isVobSub ? "VobSub" : isDvbSub ? "DVB" : "PGS";
                AnsiConsole.MarkupInterpolated($"[dim]{fileIndex}:[/] [cyan]{Path.GetFileName(inputFile)}[/] [yellow]{trackLabel}[/][dim]({kind} img→img)→[/] [green]{outputFile}[/]...");
            }

            IReadOnlyList<BitmapSubtitleLoader.BitmapSubtitleItem>? items = null;
            try
            {
                items = isVobSub ? BitmapSubtitleLoader.LoadMatroskaVobSub(matroska, track)
                    : isDvbSub ? BitmapSubtitleLoader.LoadMatroskaDvbSub(matroska, track)
                    : BitmapSubtitleLoader.LoadMatroskaPgs(matroska, track);
                WritePreservedBitmaps(items, outputFile, options);
                result.SuccessfulFiles++;
                ApplySourceTimestamp(sourceTimestamps, outputFile);
                result.Files.Add(new FileConversionResult(inputFile, outputFile, true, null));
                if (!options.Quiet)
                {
                    AnsiConsole.MarkupLine($" [green]done ({items.Count} bitmap(s)).[/]");
                }
            }
            catch (Exception ex) when (!CliCancellation.IsCancellationRequested)
            {
                var msg = ErrorMessageFormatter.FormatForUser(ex, options.Verbose);
                result.FailedFiles++;
                result.Errors.Add($"{Path.GetFileName(inputFile)} track #{track.TrackNumber}: {msg}");
                result.Files.Add(new FileConversionResult(inputFile, null, false, msg));
                if (!options.Quiet)
                {
                    AnsiConsole.MarkupLineInterpolated($" [red]error: {msg}[/]");
                }
            }
            finally
            {
                if (items is not null)
                {
                    foreach (var item in items)
                    {
                        item.Dispose();
                    }
                }
            }
        }

        await Task.CompletedTask;
        return true;
    }

    private async Task<bool> PassThroughTransportStreamDvbAsync(string inputFile, ConversionOptions options, ConversionResult result, int fileIndex, FileTimestamps? sourceTimestamps)
    {
        // --teletext-only means "skip DVB-sub". The regular container path
        // (ContainerSubtitleLoader.LoadTransportStream) honors this by gating its DVB-sub
        // load on !options.TeletextOnly; this preserve path has to do the same or the
        // flag is bypassed whenever the target is an image format.
        if (options.TeletextOnly)
        {
            await Task.CompletedTask;
            return false;
        }

        var streams = BitmapSubtitleLoader.LoadTransportStreamDvbSub(inputFile);
        if (streams.Count == 0)
        {
            // No DVB-sub PIDs found; let the regular container loader handle teletext / etc.
            return false;
        }

        if (streams.Count > 1 && !string.IsNullOrEmpty(options.OutputFilename))
        {
            throw new InvalidOperationException(
                "--output-filename can only target a single DVB-sub PID. Found "
                + $"{streams.Count} PIDs in the transport stream.");
        }

        foreach (var (items, pid) in streams)
        {
            // PID is the natural per-stream identifier. ResolveOutputFileName only embeds
            // languageSuffix into the filename stem (trackNumber is only used as the
            // de-duplication fallback for overwrite collisions), so pass the PID *as* the
            // language suffix to keep each PID's output stably named — otherwise multiple
            // PIDs would collide and only differ by an opaque "_2", "_3" rotation.
            var outputFile = ResolveOutputFileName(inputFile, options, languageSuffix: $"dvb_pid{pid}", trackNumber: pid, usedNames: _usedOutputFileNames);

            if (!options.Quiet)
            {
                AnsiConsole.MarkupInterpolated($"[dim]{fileIndex}:[/] [cyan]{Path.GetFileName(inputFile)}[/] [yellow]PID {pid} [/][dim](DVB img→img)→[/] [green]{outputFile}[/]...");
            }

            try
            {
                WritePreservedBitmaps(items, outputFile, options);
                result.SuccessfulFiles++;
                ApplySourceTimestamp(sourceTimestamps, outputFile);
                result.Files.Add(new FileConversionResult(inputFile, outputFile, true, null));
                if (!options.Quiet)
                {
                    AnsiConsole.MarkupLine($" [green]done ({items.Count} bitmap(s)).[/]");
                }
            }
            catch (Exception ex) when (!CliCancellation.IsCancellationRequested)
            {
                var msg = ErrorMessageFormatter.FormatForUser(ex, options.Verbose);
                result.FailedFiles++;
                result.Errors.Add($"{Path.GetFileName(inputFile)} PID {pid}: {msg}");
                result.Files.Add(new FileConversionResult(inputFile, null, false, msg));
                if (!options.Quiet)
                {
                    AnsiConsole.MarkupLineInterpolated($" [red]error: {msg}[/]");
                }
            }
            finally
            {
                foreach (var item in items)
                {
                    item.Dispose();
                }
            }
        }

        await Task.CompletedTask;
        return true;
    }

    /// <summary>
    /// .avi/.divx XSUB → image output without OCR. One output per subtitle stream; the stream
    /// number is used as the filename suffix (an AVI stream header carries no language) but only
    /// when the file has more than one, so the usual single-stream file keeps its plain name.
    /// </summary>
    private async Task<bool> PassThroughXSubAsync(string inputFile, ConversionOptions options, ConversionResult result, int fileIndex, FileTimestamps? sourceTimestamps)
    {
        var allStreams = BitmapSubtitleLoader.LoadXSub(inputFile);
        if (allStreams.Count == 0)
        {
            // No XSUB packets — let the regular loader report it (it also owns the error text).
            await Task.CompletedTask;
            return false;
        }

        // Every stream is decoded up front, so the ones --track-number rules out have bitmaps
        // to dispose of.
        var streams = new List<(IReadOnlyList<BitmapSubtitleLoader.BitmapSubtitleItem> Items, int? StreamNumber)>();
        foreach (var stream in allStreams)
        {
            var selected = options.TrackNumbers.Count == 0
                           || (stream.StreamNumber.HasValue && options.TrackNumbers.Contains(stream.StreamNumber.Value));
            if (selected)
            {
                streams.Add(stream);
                continue;
            }

            foreach (var item in stream.Items)
            {
                item.Dispose();
            }
        }

        try
        {
            if (streams.Count == 0)
            {
                throw new InvalidOperationException(
                    $"XSUB file has {allStreams.Count} subtitle stream(s) but none matched --track-number ({string.Join(",", options.TrackNumbers)}): {inputFile}");
            }

            if (streams.Count > 1 && !string.IsNullOrEmpty(options.OutputFilename))
            {
                throw new InvalidOperationException(
                    "--output-filename can only target a single subtitle stream. Found "
                    + $"{streams.Count} XSUB streams in the file.");
            }
        }
        catch
        {
            foreach (var (items, _) in streams)
            {
                foreach (var item in items)
                {
                    item.Dispose();
                }
            }

            throw;
        }

        foreach (var (items, streamNumber) in streams)
        {
            var languageSuffix = allStreams.Count > 1 && streamNumber.HasValue ? $"xsub_track{streamNumber.Value}" : null;
            var outputFile = ResolveOutputFileName(inputFile, options, languageSuffix, streamNumber, _usedOutputFileNames);

            if (!options.Quiet)
            {
                var trackLabel = streamNumber.HasValue ? $"#{streamNumber.Value} " : string.Empty;
                AnsiConsole.MarkupInterpolated($"[dim]{fileIndex}:[/] [cyan]{Path.GetFileName(inputFile)}[/] [yellow]{trackLabel}[/][dim](XSUB img→img)→[/] [green]{outputFile}[/]...");
            }

            try
            {
                WritePreservedBitmaps(items, outputFile, options);
                result.SuccessfulFiles++;
                ApplySourceTimestamp(sourceTimestamps, outputFile);
                result.Files.Add(new FileConversionResult(inputFile, outputFile, true, null));
                if (!options.Quiet)
                {
                    AnsiConsole.MarkupLine($" [green]done ({items.Count} bitmap(s)).[/]");
                }
            }
            catch (Exception ex) when (!CliCancellation.IsCancellationRequested)
            {
                var msg = ErrorMessageFormatter.FormatForUser(ex, options.Verbose);
                result.FailedFiles++;
                result.Errors.Add($"{Path.GetFileName(inputFile)}: {msg}");
                result.Files.Add(new FileConversionResult(inputFile, null, false, msg));
                if (!options.Quiet)
                {
                    AnsiConsole.MarkupLineInterpolated($" [red]error: {msg}[/]");
                }
            }
            finally
            {
                foreach (var item in items)
                {
                    item.Dispose();
                }
            }
        }

        await Task.CompletedTask;
        return true;
    }

    /// <summary>
    /// The bitmap pass-through path writes the source items' timestamps verbatim - none of
    /// the timing/deletion transforms run on it. Silently ignoring those options would make
    /// a run look successful while producing something other than what was asked for, so
    /// fail loudly instead (convert via a text/OCR format to apply them).
    /// </summary>
    private static void ThrowOnUnsupportedImagePassThroughOptions(ConversionOptions options)
    {
        var unsupported = new List<string>();
        if (options.Offset.HasValue) { unsupported.Add("--offset"); }
        if (options.ChangeSpeedPercent.HasValue) { unsupported.Add("--change-speed"); }
        if (options.DeleteFirst.HasValue) { unsupported.Add("--delete-first"); }
        if (options.DeleteLast.HasValue) { unsupported.Add("--delete-last"); }
        if (options.DeleteContains != null) { unsupported.Add("--delete-contains"); }
        if (options.Renumber.HasValue) { unsupported.Add("--renumber"); }
        if (options.AdjustDurationMs.HasValue) { unsupported.Add("--adjust-duration"); }
        if (options.BridgeGapsMaxMs.HasValue) { unsupported.Add("--bridge-gaps"); }
        if (options.ApplyMinGapMs.HasValue) { unsupported.Add("--apply-min-gap"); }
        if (options.TargetFps.HasValue) { unsupported.Add("--target-fps"); }

        if (unsupported.Count > 0)
        {
            throw new InvalidOperationException(
                $"Not supported when passing image subtitles straight through to an image format: {string.Join(", ", unsupported)}. " +
                "Convert to a text format (OCR) to apply timing transforms, or drop the option(s).");
        }
    }

    private static void WritePreservedBitmaps(
        IReadOnlyList<BitmapSubtitleLoader.BitmapSubtitleItem> items,
        string outputFile,
        ConversionOptions options)
    {
        ThrowOnUnsupportedImagePassThroughOptions(options);
        var handler = ImageOutputWriter.TryCreateHandler(LibSEIntegration.NormalizeFormatName(options.Format))
            ?? throw new InvalidOperationException($"No image handler for format '{options.Format}'");
        var outputDir = Path.GetDirectoryName(outputFile);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }
        ImageOutputWriter.WritePreservedBitmaps(items, outputFile, handler, options);
    }

    private List<string> GetInputFiles(ConversionOptions options)
    {
        var files = new List<string>();

        var baseFolder = string.IsNullOrEmpty(options.InputFolder)
            ? Directory.GetCurrentDirectory()
            : options.InputFolder;

        foreach (var entry in options.Patterns)
        {
            // Support comma-separated patterns within a single value for backward compatibility,
            // but only when the entry itself is not a rooted path or an existing file - file names
            // contain commas too ("00800 - 22 - Subtitle (PGS), English, 1792 captions.sup").
            var subPatterns = !Path.IsPathRooted(entry) && entry.Contains(',') &&
                              !File.Exists(Path.Combine(baseFolder, entry.Trim()))
                ? entry.Split(',', StringSplitOptions.RemoveEmptyEntries)
                : (IEnumerable<string>)[entry];

            foreach (var pattern in subPatterns)
            {
                var trimmedPattern = pattern.Trim();
                var searchPath = Path.IsPathRooted(trimmedPattern)
                    ? trimmedPattern
                    : Path.Combine(baseFolder, trimmedPattern);

                var directory = Path.GetDirectoryName(searchPath) ?? baseFolder;
                var filePattern = Path.GetFileName(searchPath);

                if (Directory.Exists(directory))
                {
                    files.AddRange(Directory.GetFiles(directory, filePattern));
                }
            }
        }

        return files;
    }

    private async Task ConvertFileAsync(string inputFile, string outputFile, ConversionOptions options, List<string> warnings)
    {
        // Frame-based formats (e.g. MicroDVD) read Configuration.Settings.General.CurrentFrameRate
        // when loading. Set it before LoadSubtitle and restore in finally so concurrent or
        // subsequent files aren't affected.
        var originalFrameRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            if (options.Fps.HasValue)
            {
                Configuration.Settings.General.CurrentFrameRate = options.Fps.Value;
            }

            await Task.Run(async () =>
            {
                // --encoding:source means "use the input file's detected encoding for both
                // read and write". Resolve it per-file before the load so the same encoding
                // name flows into the save side too.
                var resolvedOptions = options;
                if (LibSEIntegration.IsSourceEncodingSentinel(options.Encoding))
                {
                    var detected = LibSEIntegration.DetectSourceEncodingName(inputFile, options.InputEncodingFallback);
                    resolvedOptions = options with { Encoding = detected };
                }

                // Load subtitle file using LibSE — keep the detected format so the
                // save side can apply RemoveNativeFormatting when the target differs.
                var (subtitle, sourceFormat) = LibSEIntegration.LoadSubtitleWithFormat(inputFile, resolvedOptions.Encoding, resolvedOptions.InputEncodingFallback, warnings);

                if (subtitle == null || subtitle.Paragraphs.Count == 0)
                {
                    throw new InvalidOperationException($"No subtitles found in file: {inputFile}");
                }

                await ApplyTransformsAndSaveAsync(subtitle, sourceFormat, outputFile, resolvedOptions);
            });
        }
        finally
        {
            Configuration.Settings.General.CurrentFrameRate = originalFrameRate;
        }
    }

    private async Task ConvertTrackAsync(ContainerSubtitleLoader.LoadedTrack track, string outputFile, ConversionOptions options)
    {
        var originalFrameRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            if (options.Fps.HasValue)
            {
                Configuration.Settings.General.CurrentFrameRate = options.Fps.Value;
            }

            await Task.Run(async () =>
            {
                if (track.Subtitle.Paragraphs.Count == 0)
                {
                    throw new InvalidOperationException("Track is empty.");
                }

                await ApplyTransformsAndSaveAsync(track.Subtitle, track.Format, outputFile, options);
            });
        }
        finally
        {
            Configuration.Settings.General.CurrentFrameRate = originalFrameRate;
        }
    }

    private async Task ApplyTransformsAndSaveAsync(Subtitle subtitle, SubtitleFormat sourceFormat, string outputFile, ConversionOptions options)
    {
        // Apply offset (must be first, before any time-based transforms)
        if (options.Offset.HasValue && options.Offset.Value != TimeSpan.Zero)
        {
            subtitle.AddTimeToAllParagraphs(options.Offset.Value);
        }

        // Apply target frame rate via libse (handles frame-based formats correctly).
        // --target-fps on its own used to be accepted and then silently ignored; SE4 converts from
        // the current frame rate in that case, and the image path here already does the same.
        if (options.TargetFps is > 0)
        {
            // Whole milliseconds: scaling start and end independently leaves fractional times in
            // everything seconv writes, and rounds two equal-length cues to different lengths.
            // The Change frame rate dialog was fixed the same way for #14056.
            subtitle.ChangeFrameRateWholeMilliseconds(options.Fps ?? Configuration.Settings.General.CurrentFrameRate, options.TargetFps.Value);
        }

        // Scale all times by 100/percent (matches Sync > Change Speed in the UI)
        if (options.ChangeSpeedPercent.HasValue && Math.Abs(options.ChangeSpeedPercent.Value - 100.0) > 0.0001)
        {
            // Whole milliseconds, like the frame rate change above: SubRip & co. truncate, so a
            // drop-frame speed saved 1500 ms (-> 1498.50015 ms) as ",498". Start and end are
            // rounded on their own, so cues that touched still touch.
            var factor = 100.0 / options.ChangeSpeedPercent.Value;
            foreach (var p in subtitle.Paragraphs)
            {
                p.StartTime.TotalMilliseconds = Math.Round(p.StartTime.TotalMilliseconds * factor, MidpointRounding.AwayFromZero);
                p.EndTime.TotalMilliseconds = Math.Round(p.EndTime.TotalMilliseconds * factor, MidpointRounding.AwayFromZero);
            }
        }

        if (options.AdjustDurationMs.HasValue)
        {
            subtitle.AdjustDisplayTimeUsingSeconds(options.AdjustDurationMs.Value / 1000.0, null);
        }

        if (options.DeleteFirst.HasValue)
            LibSEIntegration.DeleteFirst(subtitle, options.DeleteFirst.Value);

        if (options.DeleteLast.HasValue)
            LibSEIntegration.DeleteLast(subtitle, options.DeleteLast.Value);

        if (!string.IsNullOrEmpty(options.DeleteContains))
            LibSEIntegration.DeleteContains(subtitle, options.DeleteContains);

        // Auto-translate (--translate-to) before the cleanup operations, matching the UI's
        // batch convert order (fix-common-errors etc. run on the translated text).
        if (_translateRunner != null)
        {
            await _translateRunner.TranslateAsync(subtitle, CliCancellation.Token);
        }

        if (options.Operations.Count > 0)
        {
            // Wire the shared spell-check / OCR-fix engine (libuilogic) to seconv's options so the
            // "Fix common OCR errors" pass can run headless. Use --dictionary-folder when given, else
            // fall back to the dictionaries bundled into seconv (English out of the box) (#11744).
            SpellCheckConfig.DictionariesFolder = options.GetDictionaryFolder;
            SpellCheckConfig.UseWordSplitList = () => Configuration.Settings.Tools.OcrUseWordSplitList;
            SpellCheckConfig.TreatInApostropheAsIng = () => false;

            LibSEIntegration.ApplyOperations(
                subtitle,
                options.Operations,
                options.FixCommonErrorsRules,
                options.FixCommonErrorsLanguage,
                options.RemoveFormattingRules,
                options.MergeContinuationLinesMaxGapMs,
                options.MergeContinuationLinesMaxCharacters);
        }

        if (options.BridgeGapsMaxMs.HasValue && options.BridgeGapsMaxMs.Value > 0)
        {
            LibSEIntegration.BridgeGaps(subtitle, options.BridgeGapsMaxMs.Value);
        }

        if (options.ApplyMinGapMs.HasValue && options.ApplyMinGapMs.Value > 0)
        {
            LibSEIntegration.ApplyMinGap(subtitle, options.ApplyMinGapMs.Value);
        }

        if (!string.IsNullOrWhiteSpace(options.MultipleReplaceFile))
        {
            // Like Batch convert in the app: a cue the rules emptied is deleted, one that was
            // already empty is kept (#17693).
            var alreadyEmpty = subtitle.Paragraphs.Where(p => string.IsNullOrEmpty(p.Text)).ToHashSet();
            if (MultipleReplaceLoader.Apply(subtitle, options.MultipleReplaceFile) > 0 &&
                subtitle.Paragraphs.RemoveAll(p => string.IsNullOrEmpty(p.Text) && !alreadyEmpty.Contains(p)) > 0)
            {
                subtitle.Renumber();
            }
        }

        // After everything that removes, merges or splits cues: those steps renumber from 1, which
        // threw away the requested start number.
        if (options.Renumber.HasValue)
        {
            subtitle.Renumber(options.Renumber.Value);
        }

        var normalizedFormat = LibSEIntegration.NormalizeFormatName(options.Format);

        // ASSA-only post-processing: resolution + style-file overlay
        LibSEIntegration.ApplyAssaPostProcess(subtitle, normalizedFormat, options.Resolution, options.AssaStyleFile, options.LayoutResolution);

        if (options.BurnInEffects.Count > 0)
        {
            BurnInRunner.ApplyEffects(subtitle, options.BurnInEffects);
        }

        // The last point to stop before an existing output is replaced.
        CliCancellation.ThrowIfCancellationRequested();
        LibSEIntegration.SaveSubtitle(
            subtitle,
            outputFile,
            normalizedFormat,
            options.Encoding,
            sourceFormat,
            options.PacCodePage,
            options.EbuHeaderFile,
            options);

        if (!string.IsNullOrEmpty(options.BurnInVideo))
        {
            Action<int, int>? progress = options.Quiet ? null : (done, total) => ProgressLine.Report("Burn-in seconds", done, total);
            try
            {
                BurnInRunner.Run(outputFile, options.BurnInVideo, options.BurnInFfmpegArgs, options.Overwrite, progress);
            }
            finally
            {
                if (progress != null)
                {
                    ProgressLine.Finish();
                }
            }
        }
    }

    /// <summary>
    /// Refuses a burn-in that would overwrite an existing video before the .ass is written, so a
    /// refused file leaves no .ass behind either.
    /// </summary>
    private static void EnsureBurnInWritable(string outputFile, ConversionOptions options)
    {
        if (!string.IsNullOrEmpty(options.BurnInVideo))
        {
            BurnInRunner.EnsureOutputWritable(outputFile, options.BurnInVideo, options.Overwrite);
        }
    }

    /// <summary>
    /// The language part of an output name, or null with --no-language-suffix (#15156).
    /// Only the language is dropped: the "forced" token and stream labels (dvb_pid,
    /// xsub_track) still tell same-language outputs apart.
    /// </summary>
    internal static string? LanguageToken(ConversionOptions options, string? language)
    {
        return options.NoLanguageSuffix ? null : language;
    }

    /// <summary>
    /// Appends the player convention's "forced" name token (<c>movie.eng.forced.srt</c>)
    /// for forced tracks - MKV forced-display flag, or MP4 tx3g forced displayFlags -
    /// so a forced track no longer collides with its same-language full track.
    /// </summary>
    internal static string? AppendForcedToken(string? languageSuffix, bool isForced)
    {
        if (!isForced)
        {
            return languageSuffix;
        }

        return string.IsNullOrEmpty(languageSuffix) ? "forced" : $"{languageSuffix}.forced";
    }

    /// <summary>
    /// Resolves the output file name. Honors --output-filename / --output-folder. When
    /// <paramref name="languageSuffix"/> is non-empty (container tracks), inserts it
    /// between the stem and extension (<c>movie.eng.srt</c>). On collision: tries
    /// <c>movie.#&lt;track&gt;.eng.srt</c> first when a track number is given, then
    /// rotates to <c>name_2.ext</c>, <c>name_3.ext</c>, ... up to 9999.
    /// A name in <paramref name="usedNames"/> is a reserved input or an output handed out earlier (e.g.
    /// the first of two "eng" tracks) and always counts as taken - --overwrite only
    /// clobbers files from before the run, never the run's own output.
    /// --no-language-suffix is applied by the callers (<see cref="LanguageToken"/>), so
    /// with --overwrite a --translate-to run writes back to the input's own name (#15156),
    /// without it the counter keeps the input safe.
    /// </summary>
    internal static string ResolveOutputFileName(
        string inputFile,
        ConversionOptions options,
        string? languageSuffix = null,
        int? trackNumber = null,
        ISet<string>? usedNames = null)
    {
        bool TryReserve(string path) => usedNames == null || usedNames.Add(Path.GetFullPath(path));

        bool Taken(string path) => Path.Exists(path) ||
            (path.EndsWith(".sub", StringComparison.OrdinalIgnoreCase) && Path.Exists(Path.ChangeExtension(path, ".idx")));

        string folder;
        string stem;
        string extension;
        var append = string.Empty;
        var language = string.Empty;
        if (!string.IsNullOrEmpty(options.OutputFilename))
        {
            // Respect the exact destination supplied by the user.
            var path = !string.IsNullOrEmpty(options.OutputFolder) && !Path.IsPathRooted(options.OutputFilename)
                ? Path.Combine(options.OutputFolder, options.OutputFilename)
                : options.OutputFilename;
            folder = Path.GetDirectoryName(path) ?? string.Empty;
            stem = Path.GetFileNameWithoutExtension(path);
            extension = Path.GetExtension(path);
            if ((options.Overwrite || !File.Exists(path)) && TryReserve(path))
            {
                return path;
            }
        }
        else
        {
            folder = string.IsNullOrEmpty(options.OutputFolder)
                ? Path.GetDirectoryName(inputFile) ?? Directory.GetCurrentDirectory()
                : options.OutputFolder;
            stem = Path.GetFileNameWithoutExtension(inputFile);
            append = options.OutputFilenameAppend ?? string.Empty;
            extension = LibSEIntegration.GetExtensionForFormat(options.Format);
            if (!trackNumber.HasValue && !string.IsNullOrWhiteSpace(options.TranslateTo) && !string.IsNullOrEmpty(languageSuffix))
            {
                var name = SubtitleFileNameLanguage.Parse(stem);
                stem = name.BaseName;
                extension = name.TranslationSuffix(languageSuffix) + extension;
            }
            else if (!string.IsNullOrEmpty(languageSuffix))
            {
                language = "." + languageSuffix;
            }
            else
            {
                var name = SubtitleFileNameLanguage.Parse(stem, includeEnglishNames: true);
                append = stem[name.BaseName.Length..] + append;
                stem = name.BaseName;
                // A custom append can itself end in a language (e.g. ".id").
                var tagged = SubtitleFileNameLanguage.Parse(stem + append);
                if (tagged.Language.Length > 0 && tagged.BaseName.Length >= stem.Length)
                {
                    language = append[(tagged.BaseName.Length - stem.Length)..];
                    append = append[..(tagged.BaseName.Length - stem.Length)];
                }
            }

            bool TryGenerated(string ending, out string path)
            {
                path = FileNameLengthHelper.Combine(folder, stem, ending);
                // A shortened name may refer to a different source, even with --overwrite.
                var canOverwrite = options.Overwrite && Path.GetFileName(path) == stem + ending;
                return (canOverwrite || !Taken(path)) && TryReserve(path);
            }

            if (TryGenerated(append + language + extension, out var output))
            {
                return output;
            }

            if (trackNumber.HasValue && !string.IsNullOrEmpty(languageSuffix) &&
                TryGenerated($"{append}.#{trackNumber.Value}{language}{extension}", out var track))
            {
                return track;
            }
        }

        for (var i = 2; i < 10_000; i++)
        {
            var ending = $"{append}{language}_{i}{extension}";
            var candidate = FileNameLengthHelper.Combine(folder, stem, ending);
            if (language.Length > 0 && Path.GetFileName(candidate) != stem + ending)
            {
                // Keep legacy short names, but retain the language immediately before
                // the extension when producing a new shortened name.
                candidate = FileNameLengthHelper.Combine(folder, stem, $"{append}_{i}{language}{extension}");
            }
            if (!Taken(candidate) && TryReserve(candidate))
            {
                return candidate;
            }
        }
        throw new InvalidOperationException($"Could not find a free output filename for: {inputFile}");
    }

    /// <summary>
    /// --keep-timestamp: stamp the written output (file, or folder for image exports, plus a
    /// sibling .idx for VobSub) with the source file's timestamps, captured before the
    /// conversion (null when --keep-timestamp is off or the source could not be read).
    /// Best-effort, never throws.
    /// </summary>
    private static void ApplySourceTimestamp(FileTimestamps? sourceTimestamps, string outputFile)
    {
        if (sourceTimestamps == null || string.IsNullOrEmpty(outputFile))
        {
            return;
        }

        var timestamps = sourceTimestamps.Value;
        if (Directory.Exists(outputFile))
        {
            FileTimestampHelper.CopyTimestampsToDirectoryContents(timestamps, outputFile);
            return;
        }

        FileTimestampHelper.CopyTimestamps(timestamps, outputFile);
        if (outputFile.EndsWith(".sub", StringComparison.OrdinalIgnoreCase))
        {
            FileTimestampHelper.CopyTimestamps(timestamps, Path.ChangeExtension(outputFile, ".idx"));
        }
    }
}

/// <summary><c>--forced-cues</c>: all cues, only the cues flagged forced, or both files from one OCR run.</summary>
internal enum ForcedCuesMode
{
    All,
    Only,
    Both,
}

internal record class ConversionOptions
{
    public required IReadOnlyList<string> Patterns { get; init; }
    public required string Format { get; init; }
    public string? InputFolder { get; init; }
    public string? OutputFolder { get; init; }
    public string? OutputFilename { get; init; }
    public string? Encoding { get; init; }

    /// <summary>
    /// Encoding to assume when input has no BOM and is not detected as UTF-8.
    /// Replaces the ANSI codepage heuristic only — BOM and valid UTF-8 still win.
    /// Ignored when <see cref="Encoding"/> is set (which already forces input encoding).
    /// </summary>
    public string? InputEncodingFallback { get; init; }
    public double? Fps { get; init; }
    public double? TargetFps { get; init; }
    public bool Overwrite { get; init; }

    /// <summary>
    /// --no-language-suffix: never insert a language code (translation target or container
    /// track language) between the output stem and its extension.
    /// </summary>
    public bool NoLanguageSuffix { get; init; }

    /// <summary>--keep-timestamp: copy the source file's creation/last-write time onto every output file.</summary>
    public bool KeepTimestamp { get; init; }
    public List<string> Operations { get; init; } = new();

    /// <summary>
    /// Optional FixCommonErrors rule selection. Empty/null = run all rules.
    /// Resolve via <see cref="FixCommonErrorsRunner.ResolveRuleIds"/>.
    /// </summary>
    public IReadOnlyList<string> FixCommonErrorsRules { get; init; } = [];

    /// <summary>
    /// Forces the language used for FCE gating and OCR-fix (from <c>--fce-language</c>).
    /// Null/blank = auto-detect from subtitle content. Accepts a two-letter code, three-letter
    /// code, or English name (see <see cref="FixCommonErrorsRunner.NormalizeLanguageOverride"/>).
    /// </summary>
    public string? FixCommonErrorsLanguage { get; init; }

    /// <summary>
    /// Optional formatting-removal rule selection (from <c>--remove-formatting-rules</c>).
    /// Null = bare <c>--remove-formatting</c> = strip every tag wholesale. Resolve via
    /// <see cref="RemoveFormattingRunner.ResolveRuleIds"/>.
    /// </summary>
    public IReadOnlyList<string>? RemoveFormattingRules { get; init; }

    /// <summary>Merge continuation lines: max gap in ms (<c>--merge-continuation-lines-max-gap</c>). Null = 250, like batch convert.</summary>
    public int? MergeContinuationLinesMaxGapMs { get; init; }

    /// <summary>
    /// Merge continuation lines: max characters of a merged pair (<c>--merge-continuation-lines-max-chars</c>).
    /// Null = max line length x max number of lines, like batch convert.
    /// </summary>
    public int? MergeContinuationLinesMaxCharacters { get; init; }
    public int? DeleteFirst { get; init; }
    public int? DeleteLast { get; init; }
    public string? DeleteContains { get; init; }
    public TimeSpan? Offset { get; init; }
    public int? Renumber { get; init; }
    public int? AdjustDurationMs { get; init; }

    /// <summary>Speed change as a percent: 125 = 1.25x faster (times scaled by 100/125), 80 = slower.</summary>
    public double? ChangeSpeedPercent { get; init; }

    /// <summary>Bridge gaps shorter than this many ms by extending the previous end time. Null disables.</summary>
    public int? BridgeGapsMaxMs { get; init; }

    /// <summary>Enforce a minimum gap of this many ms between consecutive paragraphs. Null disables.</summary>
    public int? ApplyMinGapMs { get; init; }
    public (int Width, int Height)? Resolution { get; init; }

    /// <summary>ASSA LayoutResX/LayoutResY to write (the video's display size). Null leaves them as they are.</summary>
    public (int Width, int Height)? LayoutResolution { get; init; }

    /// <summary>
    /// Styling for text → image output (font, outline, shadow, background box, ...).
    /// Resolved from defaults + the settings JSON's <c>exportImages</c> section + CLI flags.
    /// </summary>
    public ImageExportStyle ImageStyle { get; init; } = new();

    /// <summary>Appended to the output file name stem (before any language/track suffix). Ignored with <see cref="OutputFilename"/>.</summary>
    public string? OutputFilenameAppend { get; init; }
    public string? AssaStyleFile { get; init; }

    /// <summary>--burn-in-video: video the written ASSA file is burned into (see <see cref="BurnInRunner"/>).</summary>
    public string? BurnInVideo { get; init; }

    /// <summary>--burn-in-ffmpeg-args: encoder arguments replacing <see cref="BurnInRunner.DefaultFfmpegArgs"/>.</summary>
    public string? BurnInFfmpegArgs { get; init; }

    /// <summary>--burn-in-effects, parsed by <see cref="BurnInRunner.ParseEffects"/>; only used for the ass target.</summary>
    public IReadOnlyList<string> BurnInEffects { get; init; } = [];
    public int? PacCodePage { get; init; }

    /// <summary>PAC code page for lines in another script, written flagged as "secondary code page".</summary>
    public int? PacSecondaryCodePage { get; init; }
    public string? EbuHeaderFile { get; init; }

    /// <summary>Font embedded in D-Cinema SMPTE 2014 MXF (text) output.</summary>
    public string? DCinemaFontFile { get; init; }

    /// <summary>D-Cinema MXF output: reel length as hh:mm:ss:ff, null = until the last subtitle.</summary>
    public string? ReelDuration { get; init; }
    public string? MultipleReplaceFile { get; init; }
    public string? CustomFormatFile { get; init; }
    public IReadOnlyList<int> TrackNumbers { get; init; } = [];
    public bool ForcedOnly { get; init; }

    /// <summary>
    /// <c>--forced-cues</c>: which cues of an image source to save, by each cue's own forced
    /// flag (PGS composition object, VobSub/HD-DVD forced display command) - not the
    /// container's track-level forced flag, which <see cref="ForcedOnly"/> filters on.
    /// </summary>
    public ForcedCuesMode ForcedCues { get; init; } = ForcedCuesMode.All;

    /// <summary>OCR engine identifier: <c>tesseract</c> | <c>nocr</c> | <c>binaryocr</c> | <c>ollama</c> | <c>llamacpp</c> | <c>paddle</c> | <c>applevision</c>.</summary>
    public string OcrEngine { get; init; } = "tesseract";

    /// <summary>Language code or human name passed to the OCR engine (Tesseract: ISO 639-2 like <c>eng</c>; Paddle: <c>en</c>; Ollama: human name like <c>English</c>).</summary>
    /// <summary>Null = let each OCR engine apply its own default code set.</summary>
    public string? OcrLanguage { get; init; }

    /// <summary>Path to a <c>.nocr</c> database file (required when <c>OcrEngine == "nocr"</c>).</summary>
    public string? OcrDb { get; init; }

    /// <summary>Folder with Hunspell dictionaries + *_OCRFixReplaceList.xml, enabling the "Fix common OCR errors" pass.</summary>
    public string? DictionaryFolder { get; init; }

    public BundledDictionaries.FolderCache DictionaryCache { get; init; } = BundledDictionaries.CreateCache();

    public string GetDictionaryFolder() =>
        string.IsNullOrEmpty(DictionaryFolder) ? DictionaryCache.GetFolder() : DictionaryFolder;

    /// <summary>
    /// When true, image-based sources (Blu-Ray <c>.sup</c>, VobSub <c>.sub</c>+<c>.idx</c>,
    /// MKV PGS/VobSub, MP4 VobSub, TS DVB-sub) are converted to a text format keeping only
    /// their time codes — OCR is skipped entirely and each entry's text is left empty. No
    /// OCR engine is created, so this works without Tesseract/Paddle/etc. installed. Ignored
    /// for text inputs and image output targets.
    /// </summary>
    public bool TimeCodesOnly { get; init; }

    /// <summary>
    /// VobSub OCR only: before recognition, rebuild each subpicture as a crisp black-on-white
    /// bitmap using histogram-based colour isolation — the innermost colour plane (the
    /// glyph fill) becomes black and the outline / anti-alias tiers collapse into the white
    /// background. Improves recognition on discs whose gray outlines otherwise melt adjacent
    /// characters together. On by default; disable with <c>--no-vobsub-isolate-colors</c> to
    /// OCR the raw palette. See <see cref="VobSubColorIsolation"/>. Ignored for non-VobSub
    /// sources and in <see cref="TimeCodesOnly"/> mode.
    /// </summary>
    public bool VobSubIsolateColors { get; init; } = true;

    /// <summary>
    /// PGS / DVB-sub OCR only: before recognition, rebuild each bitmap as crisp black-on-white
    /// via <see cref="VobSubColorIsolation.BinarizeForOcr"/>. PGS glyphs are typically
    /// white fill with a black outline on transparency; composited onto the opaque white OCR
    /// canvas the fill vanishes and Tesseract receives hollow outline rings, which garbles
    /// some entries deterministically (issue #12291). On by default; disable with
    /// <c>--no-pgs-isolate-colors</c> to OCR the raw bitmap. The CLI always turns it off for
    /// <c>applevision</c>, which reads the raw bitmap better. Ignored in
    /// <see cref="TimeCodesOnly"/> mode.
    /// </summary>
    public bool PgsIsolateColors { get; init; } = true;

    /// <summary>
    /// OCR only: prefix each recognised text with the ASSA alignment tag (<c>{\an8}</c>, ...)
    /// matching where its image sits in the video frame - the OCR window's "Auto-detect ASSA
    /// alignment". Bottom-centre (an2) is the default and gets no tag. Sources that do not
    /// report a frame size are left untagged. Ignored in <see cref="TimeCodesOnly"/> mode.
    /// </summary>
    public bool OcrAutoDetectAssaAlignment { get; init; }

    /// <summary>Ollama API endpoint (default <c>http://localhost:11434/api/chat</c>).</summary>
    public string? OllamaUrl { get; init; }

    /// <summary>Ollama vision model (default <c>llama3.2-vision</c>).</summary>
    public string? OllamaModel { get; init; }

    /// <summary>llama.cpp OCR: endpoint of an already-running llama-server; skips the local auto-start.</summary>
    public string? OcrUrl { get; init; }

    /// <summary>llama.cpp OCR model: curated <c>.gguf</c> file name or full path (default: first installed OCR model).</summary>
    public string? OcrModel { get; init; }

    /// <summary>
    /// Prompt for the prompt-driven OCR engines (llamacpp, ollama); <c>{language}</c> is replaced
    /// with <see cref="OcrLanguage"/>. Null = each engine's built-in default.
    /// </summary>
    public string? OcrPrompt { get; init; }

    /// <summary>llamacpp/ollama OCR: retries of an image request that failed with a busy server or a dropped connection, 0-100. Null = <see cref="OcrRetry.DefaultRetries"/>.</summary>
    public int? OcrRetries { get; init; }

    /// <summary>llamacpp/ollama OCR: longest wait between retries in seconds, 0-3600. Null = <see cref="OcrRetry.DefaultDelaySeconds"/>.</summary>
    public int? OcrRetryDelay { get; init; }

    /// <summary>Auto-translate target language (code or English name). Non-null enables translation.</summary>
    public string? TranslateTo { get; init; }

    /// <summary>Auto-translate source language. Null = auto-detect per file.</summary>
    public string? TranslateFrom { get; init; }

    /// <summary>Translate engine id, see <see cref="AutoTranslateRunner.SupportedEngines"/>. Null/empty = llamacpp.</summary>
    public string? TranslateEngine { get; init; }

    /// <summary>Endpoint of an already-running translate server; for llamacpp this skips the local llama-server auto-start.</summary>
    public string? TranslateUrl { get; init; }

    /// <summary>Model: ollama/lmstudio/openai-compatible model name, or llamacpp .gguf file name/path.</summary>
    public string? TranslateModel { get; init; }

    /// <summary>API key for the engines in <see cref="AutoTranslateRunner.ApiKeyEngines"/>.</summary>
    public string? TranslateApiKey { get; init; }

    /// <summary>
    /// Prompt override for the LLM translate engines (llamacpp/ollama/lmstudio/openai-compatible): inline text
    /// (<c>\n</c> for a line break) or the path to a text file. See
    /// <see cref="AutoTranslateRunner.ReadPromptOption"/>.
    /// </summary>
    public string? TranslatePrompt { get; init; }

    /// <summary>Advanced engines (<see cref="AutoTranslateRunner.AdvancedEngines"/>): subtitle lines per request, 1-50. Null = 10.</summary>
    public int? TranslateBatchSize { get; init; }

    /// <summary>Advanced engines: already-translated lines sent as context before each batch, 0-50. Null = 12.</summary>
    public int? TranslateHistory { get; init; }

    /// <summary>Advanced engines: what the content is about; inline text or the path to a text file (see <see cref="AutoTranslateRunner.ReadPromptOption"/>).</summary>
    public string? TranslateSynopsis { get; init; }

    /// <summary>Advanced engines: glossary, one "source term = translation" per line; inline text (<c>\n</c> for a line break) or the path to a text file.</summary>
    public string? TranslateGlossary { get; init; }

    /// <summary>Advanced engines: default | formal | informal (see <see cref="AutoTranslateRunner.FormalityValues"/>).</summary>
    public string? TranslateFormality { get; init; }

    /// <summary>Advanced engines: ask the model to keep each line's number of line breaks (the GUI's "Keep line breaks" switch). Null = the settings file's value, else on.</summary>
    public bool? TranslateKeepLineBreaks { get; init; }

    /// <summary>Advanced engines: extra request body fields as one JSON object (inline, or the path to a .json file), merged into every request last so they win. Null = the settings file's value.</summary>
    public string? TranslateRequestJson { get; init; }

    /// <summary>Retries of a request that failed with a busy server or a dropped connection, 0-100. Null = 5.</summary>
    public int? TranslateRetries { get; init; }

    /// <summary>Longest wait between translate retries in seconds, 0-3600. Null = 60.</summary>
    public int? TranslateRetryDelay { get; init; }

    /// <summary>
    /// Advanced engines: the <c>tools.llamaCppAdvanced</c> section of a <c>--settings</c> file
    /// (what the GUI's "Advanced..." dialog edits), the base the seven options above and the
    /// prompt are applied onto. Null = the dialog's defaults.
    /// </summary>
    public SeLlamaCppAdvanced? TranslateAdvancedSettings { get; init; }

    public bool TeletextOnly { get; init; }
    public bool SkipTeletext { get; init; }
    public int? TeletextOnlyPage { get; init; }

    /// <summary>Plain text output: merge every paragraph into one space-separated block (no blank lines).</summary>
    public bool PlainTextMerge { get; init; }

    /// <summary>Plain text output: unbreak each paragraph, joining its lines into one.</summary>
    public bool PlainTextUnbreak { get; init; }

    /// <summary>Plain text output: emit a blank line between consecutive paragraphs. Default true (legacy behaviour).</summary>
    public bool PlainTextLineBetweenSubtitles { get; init; } = true;

    public bool Quiet { get; init; }
    public bool Verbose { get; init; }
}

internal class ConversionResult
{
    public int TotalFiles { get; set; }
    public int SuccessfulFiles { get; set; }
    public int FailedFiles { get; set; }
    public List<string> Errors { get; set; } = new();

    /// <summary>Non-fatal per-file issues (e.g. undecodable rows skipped); do not affect <see cref="Success"/>.</summary>
    public List<string> Warnings { get; set; } = new();

    public List<FileConversionResult> Files { get; set; } = new();

    /// <summary>Stopped by Ctrl+C; <see cref="Files"/> lists what was done before that.</summary>
    public bool Cancelled { get; set; }

    public bool Success => FailedFiles == 0 && Errors.Count == 0 && !Cancelled;
}

internal sealed record FileConversionResult(string Input, string? Output, bool Success, string? Error, IReadOnlyList<string>? Warnings = null);
