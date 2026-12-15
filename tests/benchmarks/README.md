# UI benchmarks

BenchmarkDotNet harness for the hot paths in the subtitle grid and the waveform. Deliberately
**not** part of `SubtitleEdit.sln`: it references the UI app project, and a normal solution build
should not pay for a benchmark host.

Run everything:

```bash
dotnet run -c Release --project tests/benchmarks/UiBenchmarks.csproj -- --filter '*'
```

Run one class, quickly (3 iterations instead of the default ~15):

```bash
dotnet run -c Release --project tests/benchmarks/UiBenchmarks.csproj -- --filter '*IsSelectedHelper*' --job short
```

Reports land in `tests/benchmarks/BenchmarkDotNet.Artifacts/results/` (gitignored). Pass
`--artifacts <dir>` to put them somewhere else.

## Compare rendering across revisions

Run the same scrolling frames and export cues on each revision from the repo root.

```bash
dotnet build tests/benchmarks -c Release -p:RunAnalyzers=false
DOTNET_TieredCompilation=0 dotnet tests/benchmarks/bin/Release/net10.0/UiBenchmarks.dll --compare-skia
```

This fixed-count run uses the benchmark fixtures directly. After two warmup batches,
each row gives the case, batch index, microseconds per operation and managed bytes
allocated per operation on the calling thread. Compare the median of nine batches.
Waveform batches draw 240 frames and export batches render 80 cues. Pixel checks
print dimensions and SHA-256 of decoded pixels outside the timed sections. Compare
them on the same machine with the same fonts.

## What is covered

| Benchmark | Hot path it stands in for |
| --- | --- |
| `PerfHuntRound37Benchmarks` | Longest-line sort keys, long-line detection, HTML formatting conversion, AI Review tag checks and speech-to-text JSON repair over 2,000 cues. |
| `PerfHuntRound36Benchmarks` | Color wheel creation at 200×200, transparent cropping on a 1080p frame, and source highlighting for 2,000 JSON, MicroDVD and SCC cues. |
| `PerfHuntRound35Benchmarks` | Bulk alignment, formatting removal, report clipboard export and ASS source tokenization over 2,000 cues, plus a two-token command palette search over 500 entries. |
| `IsSelectedHelperBenchmarks` | The waveform's per-pixel "is this sample selected" probe, run on every geometry rebuild (scroll / zoom / resize / selection change). |
| `WaveformSelectionBenchmarks` | The selected-paragraph hash set that `DrawParagraphs` builds every frame. |
| `SubtitleLineViewModelBenchmarks` | The row getters the grid re-reads as rows are recycled - text error highlight and CPS. |
| `SubtitleGridSelectionBenchmarks` | What `SubtitleGridSelectionChanged` does per selection change: copy the selection, find the line's index. |
| `WaveformBufferBenchmarks` | The 50 ms position timer's refill of the waveform's subtitle buffer. |
| `AudioVisualizerRenderBenchmarks` | One full playback frame of the real `AudioVisualizer.Render` (headless, real Skia, record-only): static view vs center-mode scrolling vs a forced geometry rebuild. |
| `TextMeasurerBenchmarks` | The per-line text measurement the statistics window and batch convert run over every line of a subtitle. |
| `SubtitleImageAdjusterBenchmarks` | The full-frame pixel adjustments the binary-edit dialogs run on every debounced slider tick (brightness/contrast/gamma, alpha, colorize). |
| `FixCommonErrorsAllowFixBenchmarks` | One apply pass worth of `AllowFix` probes - what every libse fix rule asks once per paragraph during "Apply selected fixes". |
| `ModifySelectionRuleBenchmarks` | One 250 ms preview-timer tick of the modify-selection window: the selected rule evaluated against every line (regex, line-count and style rules). |
| `GridCellConverterBenchmarks` | One repaint of a 200-row viewport through the time-code, gap, CPS/WPM, flow-direction and duration-background value converters. |
| `SyntaxHighlightingConverterBenchmarks` | The same repaint through the syntax highlighting converter - the most expensive per-row work in the grid - in all three formatting modes. |
| `SmallConverterBenchmarks` | The handful of small converters a row goes through (boolean/null bindings, color swatches, ellipsis, batch convert status). |
| `BrushCreationBenchmarks` | Why the converters hand out `ImmutableSolidColorBrush`: a `SolidColorBrush` is an AvaloniaObject with a property store, for a color that never changes. |
| `TimeCodeCellRepaintBenchmarks` | The grid's time-code cells as the app drives them: three cell bindings plus the accessible-name MultiBinding over the same three values. |
| `WaveformPerFrameTextBenchmarks` | A playback frame zoomed far out, and one with a video loaded whose waveform has not been generated yet. |
| `ColoredSyntaxHighlightingBenchmarks` | The syntax highlighting converter over rows carrying colours (font tags, ASSA colour overrides), in both formatting modes. |
| `BatchConvertAddFilesBenchmarks` | Batch convert "Add files"/"Add folder": the real per-file parse over text files, container fixtures (MKV/MP4/TS/SUP) and a mix - sequential vs the `BatchConvertFileLoader` queue with 1-8 workers. |
| `BatchConvertAddFilesSlowStorageBenchmarks` | The same over container files with a simulated per-file I/O wait (network share, USB/HDD). |
| `BatchConvertAddFilesUiUpdateBenchmarks` | The UI-thread work per add: one update per file vs one per ~100 ms batch (list appends + the "N files" info scan). |

Benchmarks that model a collection the app gets from Avalonia (e.g. `DataGrid.SelectedItems`)
reproduce its interface surface rather than substituting a `List<T>` - `SelectedItems` only
implements the non-generic `IList`, which is what makes `Cast<T>().ToList()` slow there, and a
`List<T>` stand-in would silently measure LINQ's fast path instead.
