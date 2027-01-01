using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace Nikse.SubtitleEdit.Logic.Download;

internal static class KokoroModels
{
    private const string ChineseUrl = "https://github.com/koth/kokoro.cpp/releases/download/voices_model_files/";
    private const string MultilingualUrl = "https://github.com/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.1/";

    internal sealed record Asset(string BaseUrl, string FileName, long DownloadSize, string Sha256, long? ConvertedSize = null)
    {
        public bool IsInstalled(string folder)
        {
            var file = new FileInfo(Path.Combine(folder, FileName));
            return file.Exists && file.Length == (ConvertedSize ?? DownloadSize);
        }
    }

    internal static readonly Asset Chinese = new(ChineseUrl, "kokoro-v1.1-zh.onnx", 343605188,
        "eefec708cbc7aba8e8129b5c2f7cb92e1fe7d281af1e1dd451592d9ff0714a0d");
    internal static readonly Asset ChineseVoices = new(ChineseUrl, "voices-v1.1-zh.bin", 53792177,
        "e678019845e6cfe3b7c34531779396b28f509451b91e6535d5dc09bbf11a4be5");
    internal static readonly Asset Multilingual = new(MultilingualUrl, "kokoro-v1.0.onnx", 325505369,
        "beb0d1848dee9a49da392cc3df26958d46cfa35d321edf434f52949153f0df3a");
    internal static readonly Asset MultilingualVoices = new(MultilingualUrl, "voices-v1.0.bin", 28214398,
        "bca610b8308e8d99f32e6fe4197e7ec01679264efed0cac9140fe9c29f1fbf7d", 28201848);

    private static readonly Asset[] Assets = { Chinese, ChineseVoices, Multilingual, MultilingualVoices };

    internal static Asset[] Missing(string folder) => Assets.Where(asset => !asset.IsInstalled(folder)).ToArray();
    internal static long MissingBytes(string folder) => Missing(folder).Sum(asset => asset.DownloadSize);

    // The pinned, hash-verified v1.0 NPZ contains little-endian float32 NPY v1 arrays.
    // Write the same VOIC layout as kokoro.cpp/scripts/export_voices.py.
    internal static void ConvertVoices(Stream source, Stream destination, CancellationToken token)
    {
        using var archive = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        using var writer = new BinaryWriter(destination, Encoding.UTF8, leaveOpen: true);
        writer.Write("VOIC"u8);
        writer.Write(1);
        writer.Write(archive.Entries.Count);
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            using var input = entry.Open();
            using var reader = new BinaryReader(input);
            if (reader.ReadByte() != 0x93 || !reader.ReadBytes(7).AsSpan().SequenceEqual("NUMPY\u0001\0"u8))
            {
                throw new InvalidDataException($"Invalid Kokoro voice: {entry.Name}");
            }

            var headerSize = reader.ReadUInt16();
            reader.ReadBytes(headerSize);
            const int floats = 510 * 256;
            if (entry.Length != 10 + headerSize + floats * sizeof(float))
            {
                throw new InvalidDataException($"Invalid Kokoro voice dimensions: {entry.Name}");
            }

            var name = Encoding.UTF8.GetBytes(Path.GetFileNameWithoutExtension(entry.Name));
            writer.Write(name.Length);
            writer.Write(name);
            writer.Write(floats);
            input.CopyTo(destination);
        }
    }
}
