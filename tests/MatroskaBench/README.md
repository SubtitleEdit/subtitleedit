# Matroska extraction benchmark

Run with an odd number of iterations and one or more MKVs. Use the same files on
the local disk and on the share under test.

```sh
dotnet run -c Release --project tests/MatroskaBench -- 5 movie.mkv other.mkv
```

The harness opens the file, discovers tracks and extracts all subtitle blocks.
It excludes one warm-up per mode and reports median elapsed milliseconds and
managed bytes allocated. It checks SHA-256 over track numbers, times, durations,
payload lengths and decoded bytes outside the timed section. Compare digests
between builds as well as across modes. Repeated reads can hit OS or NAS caches.

Auto uses the app's normal path detection. On .NET 10 a full subtitle scan uses
concurrent read-ahead on detected network shares and sparse reads locally.
Numeric modes use sparse scans with a fixed FileStream buffer in KiB.
Sequential mode uses a 64 KiB file buffer and keeps up to four 1 MiB reads
in flight for full scans.
A usable subtitle index takes precedence in all modes. Try an mkvmerge file with
track statistics and a second copy remuxed with `mkvmerge --no-cues` to test both paths.

For testing in the desktop app, set these environment variables before launch.

| Variable | Effect |
| --- | --- |
| `SE_MKV_BUFFER_KB` | Set a fixed buffer in KiB (1–4096) and use sparse reads unless sequential mode is explicitly enabled. Defaults are 4 locally and 64 on network shares. |
| `SE_MKV_SEQUENTIAL=1` | Force read-ahead for full subtitle scans on .NET 10, including local files. |
| `SE_MKV_SEQUENTIAL=0` | Disable read-ahead on .NET 10. This can save bandwidth on high-bitrate files. |

Unset both to restore automatic selection. Neither option changes which Cues are trusted.
