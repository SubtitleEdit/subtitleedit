using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;

if (args.Length < 2 || !int.TryParse(args[0], out var repeats) || repeats < 1)
{
    Console.Error.WriteLine("Usage: MatroskaBench <iterations> <file.mkv> ...");
    return 1;
}

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.WriteLine("file mode median_ms allocated_bytes subtitles sha256");
foreach (var path in args.Skip(1))
{
    string expected = null;
    foreach (var mode in new[] { "auto", "4", "16", "32", "64", "128", "256", "512", "1024", "2048", "sequential" })
    {
        Environment.SetEnvironmentVariable("SE_MKV_BUFFER_KB", mode switch
        {
            "auto" => null,
            "sequential" => "64",
            _ => mode
        });
        Environment.SetEnvironmentVariable("SE_MKV_SEQUENTIAL", mode == "sequential" ? "1" : null);
        var times = new List<double>();
        var allocations = new List<long>();
        for (var i = 0; i <= repeats; i++)
        {
            var allocated = GC.GetTotalAllocatedBytes(true);
            var timer = Stopwatch.StartNew();
            using var mkv = new MatroskaFile(path);
            var tracks = mkv.GetTracks(true);
            var results = tracks.Select(t => (Track: t, Blocks: mkv.GetSubtitle(t.TrackNumber, null))).ToList();
            timer.Stop();
            allocated = GC.GetTotalAllocatedBytes(true) - allocated;

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var (track, blocks) in results)
            {
                hash.AppendData(BitConverter.GetBytes(track.TrackNumber));
                foreach (var sub in blocks)
                {
                    var bytes = sub.GetData(track);
                    hash.AppendData(BitConverter.GetBytes(sub.Start));
                    hash.AppendData(BitConverter.GetBytes(sub.Duration));
                    hash.AppendData(BitConverter.GetBytes(bytes.Length));
                    hash.AppendData(bytes);
                }
            }

            var digest = Convert.ToHexString(hash.GetHashAndReset());
            expected ??= digest;
            if (digest != expected) throw new InvalidDataException(path);
            if (i == 0) continue; // warm up JIT and filesystem cache
            times.Add(timer.Elapsed.TotalMilliseconds);
            allocations.Add(allocated);
            if (i == repeats)
            {
                Console.WriteLine($"{Path.GetFileName(path)} {mode} {times.Order().ElementAt(repeats / 2):F2} " +
                    $"{allocations.Order().ElementAt(repeats / 2)} {results.Sum(r => r.Blocks.Count)} {digest}");
            }
        }
    }
}

return 0;
