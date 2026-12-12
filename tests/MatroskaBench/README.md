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

Numeric modes set the FileStream buffer in KiB. The sequential mode uses a
64 KiB file buffer and opts into four 1 MiB reads in flight for full scans.
A usable subtitle index takes precedence in all modes. Try an mkvmerge file with
track statistics and a second copy remuxed with `mkvmerge --no-cues` to test both paths.

For testing in the desktop app, set these environment variables before launch.

| Variable | Effect |
| --- | --- |
| `SE_MKV_BUFFER_KB` | Override the file buffer in KiB (1–4096) for local and network paths. Defaults are 4 and 64 respectively. |
| `SE_MKV_SEQUENTIAL=1` | Enable read-ahead for full subtitle scans on .NET 10. May transfer more video data on high-bitrate files. |

Unset both to restore automatic buffering and sparse scans.
