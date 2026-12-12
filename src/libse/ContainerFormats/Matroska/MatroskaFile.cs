using Nikse.SubtitleEdit.Core.ContainerFormats.Ebml;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.Core.ContainerFormats.Matroska
{
    public sealed partial class MatroskaFile : IDisposable
    {
        public delegate void LoadMatroskaCallback(long position, long total);

        private readonly Stream _stream;
        private readonly bool _readAhead;
        private readonly byte[] _buffer = new byte[8];

        private readonly Dictionary<int, List<MatroskaSubtitle>> _subtitleRipByTrackNumber = new Dictionary<int, List<MatroskaSubtitle>>();
        private HashSet<int> _subtitleTrackNumbers;
        private bool _subtitleRipLoaded;
        private List<MatroskaTrackInfo> _tracks;
        private List<MatroskaChapter> _chapters;
        private List<List<MatroskaChapter>> _chapterEditions;
        private int _defaultChapterEditionIndex = -1;
        private bool _chaptersRead;

        private readonly Element _segmentElement;
        private long _scanStart;
        private long _linkedSeekHead = -1;
        private long _tagsOffset = -1;
        private long _cuesOffset = -1;
        private string _writingApp;
        private long _timeCodeScale = 1000000;
        private double _duration;

        public bool IsValid { get; }

        public string Path { get; }

        // On bandwidth-limited shares SE_MKV_SEQUENTIAL=0 keeps sparse reads for
        // full scans. See tests/MatroskaBench for the buffer and read-ahead overrides.
        public MatroskaFile(string path)
            : this(path, GetReadOptions(path, Environment.GetEnvironmentVariable("SE_MKV_BUFFER_KB"),
                Environment.GetEnvironmentVariable("SE_MKV_SEQUENTIAL")))
        {
        }

        private MatroskaFile(string path, (int BufferSize, bool ReadAhead) options)
            : this(OpenFile(path, options.BufferSize, options.ReadAhead), path, options.ReadAhead)
        {
        }

        private static FileStream OpenFile(string path, int bufferSize, bool readAhead)
        {
            var options = FileOptions.None;
#if NET10_0_OR_GREATER
            // Windows needs an overlapped handle for concurrent positional reads.
            if (readAhead && OperatingSystem.IsWindows())
            {
                options = FileOptions.Asynchronous;
            }
#endif
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize, options);
        }

        /// <summary>
        /// Reads a Matroska file from a seekable stream; the stream is disposed with this instance.
        /// </summary>
        public MatroskaFile(Stream stream)
            : this(stream, string.Empty, false)
        {
        }

        private MatroskaFile(Stream stream, string path, bool readAhead)
        {
            Path = path;
            _readAhead = readAhead;
            _stream = stream;

            // read header
            var headerElement = ReadElement();
            if (headerElement.Id == ElementId.Ebml)
            {
                // read segment
                _stream.Seek(headerElement.DataSize, SeekOrigin.Current);
                _segmentElement = ReadElement();
                if (_segmentElement.Id == ElementId.Segment)
                {
                    IsValid = true; // matroska file must start with ebml header and segment
                }
            }
        }

        /// <summary>
        /// Local disk: a small 4 KB (one page) buffer. Subtitle/track extraction walks the whole
        /// cluster structure but only reads a tiny fraction of a (potentially multi-GB) file - each
        /// block's small header, then a seek past the large video/audio payload. A big buffer is
        /// counter-productive there: the forward skips are usually smaller than the buffer, so
        /// FileStream keeps refilling contiguously and ends up pulling almost the whole file off
        /// disk. One page makes the skips fall outside the buffer, cutting cold-open I/O ~4x
        /// (~700 MB -> ~175 MB on a 1 GB file) and open time several-fold (#6772). Memory-mapping
        /// was measured to be slower here (synchronous page-fault stalls).
        /// </summary>
        private const int LocalReadBufferSize = 4096;

        // A 64 KiB buffer amortizes round trips for metadata and sparse network reads
        // (#13609, #13610). For a full subtitle scan, skipping packets across buffer
        // boundaries can still defeat SMB read-ahead. Stream that pass separately.
        private const int NetworkReadBufferSize = 65536;

        private static (int BufferSize, bool ReadAhead) GetReadOptions(string path, string bufferKb, string sequential)
        {
            // Keep explicit buffer experiments reproducible, including on network shares.
            if (int.TryParse(bufferKb, out var kb) && kb >= 1 && kb <= 4096)
            {
                return (kb * 1024, sequential == "1");
            }

            var network = IsNetworkPath(path);
            var readAhead = sequential == "1" || (network && sequential != "0");
            return (network ? NetworkReadBufferSize : LocalReadBufferSize, readAhead);
        }

        /// <summary>
        /// True for a UNC path, a drive letter mapped to a network share, or (Linux/macOS) a path
        /// on a network mount. Anything that cannot be determined counts as local, so an unknown
        /// path keeps the local-disk optimization.
        /// </summary>
        private static bool IsNetworkPath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path))
                {
                    return false;
                }

                // A Windows device prefix can also refer to a local or mapped drive.
                if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
                {
                    path = path.Substring(4);
                    if (path.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    if (path.Length < 2 || path[1] != ':' || System.IO.Path.DirectorySeparatorChar == '/')
                    {
                        return false;
                    }
                }

                // \\server\share and the //server/share form .NET also accepts.
                if (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
                {
                    return true;
                }

                if (System.IO.Path.DirectorySeparatorChar == '/')
                {
                    return IsOnNetworkMount(System.IO.Path.GetFullPath(path));
                }

                // Mapped network drives (Z: -> \\server\share) look local until asked.
                var root = System.IO.Path.GetPathRoot(path);
                if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':')
                {
                    return false;
                }

                return new DriveInfo(root).DriveType == DriveType.Network;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Linux/macOS: a Samba/NFS share is just a directory under the root (/mnt/nas,
        /// /run/user/1000/gvfs/smb-share:..., /Volumes/share), so the drive-letter check above never
        /// sees it and the file got the 4 KB local buffer - the same crawl as #13609 (#17260).
        /// Find the mount the file lives on (longest mount point that prefixes the path) and ask it.
        /// </summary>
        private static bool IsOnNetworkMount(string fullPath)
        {
            DriveInfo best = null;
            var bestLength = -1;
            foreach (var drive in DriveInfo.GetDrives())
            {
                string mountPoint;
                try
                {
                    mountPoint = drive.RootDirectory.FullName;
                }
                catch
                {
                    continue;
                }

                if (mountPoint.Length > bestLength && IsUnderMountPoint(fullPath, mountPoint))
                {
                    best = drive;
                    bestLength = mountPoint.Length;
                }
            }

            if (best == null)
            {
                return false;
            }

            try
            {
                if (best.DriveType == DriveType.Network)
                {
                    return true;
                }
            }
            catch
            {
                // fall through to the file system name
            }

            try
            {
                return IsNetworkFileSystem(best.DriveFormat);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsUnderMountPoint(string fullPath, string mountPoint)
        {
            if (mountPoint == "/")
            {
                return true;
            }

            var trimmed = mountPoint.TrimEnd('/');
            return fullPath.StartsWith(trimmed, StringComparison.Ordinal) &&
                   (fullPath.Length == trimmed.Length || fullPath[trimmed.Length] == '/');
        }

        /// <summary>
        /// File system names of network mounts that .NET may not report as DriveType.Network -
        /// notably the FUSE bridges KDE (kio-fuse) and GNOME (gvfs) use when a file is opened
        /// from an smb:// location in the file dialog.
        /// </summary>
        internal static bool IsNetworkFileSystem(string driveFormat)
        {
            if (string.IsNullOrEmpty(driveFormat))
            {
                return false;
            }

            var format = driveFormat.ToLowerInvariant();
            return format == "cifs" ||
                   format.StartsWith("smb", StringComparison.Ordinal) ||   // smbfs (macOS), smb2, smb3
                   format.StartsWith("nfs", StringComparison.Ordinal) ||   // nfs, nfs4
                   format == "afpfs" ||
                   format == "webdav" ||
                   format.Contains("kio-fuse") ||
                   format.Contains("gvfs") ||
                   format.Contains("sshfs") ||
                   format.Contains("rclone");
        }

        public List<MatroskaTrackInfo> GetTracks(bool subtitleOnly = false)
        {
            ReadSegmentInfoAndTracks();

            if (_tracks == null)
            {
                return new List<MatroskaTrackInfo>();
            }

            if (!subtitleOnly)
            {
                return new List<MatroskaTrackInfo>(_tracks);
            }

            var subtitleTracks = new List<MatroskaTrackInfo>(_tracks.Count);
            for (var i = 0; i < _tracks.Count; i++)
            {
                if (_tracks[i].IsSubtitle)
                {
                    subtitleTracks.Add(_tracks[i]);
                }
            }
            return subtitleTracks;
        }

        /// <summary>
        /// Get first time of track
        /// </summary>
        /// <param name="trackNumber">Track number</param>
        /// <returns>Start time in milliseconds</returns>
        public long GetTrackStartTime(int trackNumber)
        {
            // go to segment
            _stream.Seek(_segmentElement.DataPosition, SeekOrigin.Begin);

            const int maxClustersToSeek = 100;
            var clusterNo = 0;

            Element element;
            while (_stream.Position < _stream.Length &&
                   clusterNo < maxClustersToSeek &&
                   (element = ReadElement()).Id != ElementId.None)
            {
                switch (element.Id)
                {
                    case ElementId.Info:
                        ReadInfoElement(element);
                        break;
                    case ElementId.Tracks:
                        ReadTracksElement(element);
                        break;
                    case ElementId.Cluster:
                        clusterNo++;
                        var startTime = FindTrackStartInCluster(element, trackNumber, out var found);
                        if (found)
                        {
                            return startTime;
                        }

                        break;
                }

                _stream.Seek(element.EndPosition, SeekOrigin.Begin);
            }

            return 0;
        }

        public long GetAudioTrackDelayMilliseconds(int audioTrackNumber)
        {
            var tracks = GetTracks();
            var videoTrack = tracks.Find(p => p.IsVideo && p.IsDefault) ?? tracks.Find(p => p.IsVideo);
            long videoDelay = 0;
            if (videoTrack != null)
            {
                videoDelay = GetTrackStartTime(videoTrack.TrackNumber);
            }

            return GetTrackStartTime(audioTrackNumber) - videoDelay;
        }

        private long FindTrackStartInCluster(Element cluster, int targetTrackNumber, out bool found)
        {
            found = false;
            var clusterTimeCode = 0L;
            var trackStartTime = -1L;
            var done = false;

            Element element;
            while (_stream.Position < cluster.EndPosition && (element = ReadElement()).Id != ElementId.None && !done)
            {
                switch (element.Id)
                {
                    case ElementId.None:
                        done = true;
                        break;
                    case ElementId.Timecode:
                        // Absolute timestamp of the cluster (based on TimeCodeScale)
                        clusterTimeCode = ReadUIntAsLong(element.DataSize);
                        break;
                    case ElementId.SimpleBlock:
                        var trackNumber = (int)ReadVariableLengthUInt(_stream);
                        if (trackNumber == targetTrackNumber)
                        {
                            // Timecode (relative to Cluster timecode, signed int16)
                            trackStartTime = ReadInt16();
                            done = true;
                            found = true;
                        }
                        break;
                }
                _stream.Seek(element.EndPosition, SeekOrigin.Begin);
            }

            return (long)Math.Round(GetTimeScaledToMilliseconds(clusterTimeCode + trackStartTime));
        }

        private void ReadTrackEntryElement(Element trackEntryElement)
        {
            bool isVideo = false;
            bool isAudio = false;
            bool isSubtitle = false;
            bool isDefault = true;
            bool isForced = false;
            long trackUid = 0;
            var trackNumber = 0;
            string name = string.Empty;
            string language = "eng"; // default value
            string codecId = string.Empty;
            byte[] codecPrivateRaw = null;
            int contentCompressionAlgorithm = -1;
            byte[] contentCompSettings = null;
            int contentEncodingType = -1;
            uint contentEncodingScope = 1;

            Element element;
            while (_stream.Position < trackEntryElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                switch (element.Id)
                {
                    case ElementId.Video:
                        _stream.Seek(element.DataSize, SeekOrigin.Current);
                        isVideo = true;
                        break;
                    case ElementId.Audio:
                        isAudio = true;
                        break;
                    case ElementId.TrackUid when element.DataSize <= 8:
                        trackUid = ReadUIntAsLong(element.DataSize);
                        break;
                    case ElementId.TrackNumber:
                        trackNumber = ReadUIntAsInt(element.DataSize);
                        break;
                    case ElementId.Name:
                        name = ReadString(element.DataSize, Encoding.UTF8);
                        break;
                    case ElementId.Language:
                        language = ReadString(element.DataSize, Encoding.ASCII);
                        break;
                    case ElementId.CodecId:
                        codecId = ReadString(element.DataSize, Encoding.ASCII);
                        break;
                    case ElementId.TrackType:
                        switch (_stream.ReadByte())
                        {
                            case 1:
                                isVideo = true;
                                break;
                            case 2:
                                isAudio = true;
                                break;
                            case 17:
                                isSubtitle = true;
                                break;
                        }
                        break;
                    case ElementId.CodecPrivate:
                        codecPrivateRaw = new byte[element.DataSize];
                        _stream.ReadFully(codecPrivateRaw, 0, codecPrivateRaw.Length);
                        break;
                    case ElementId.ContentEncodings:
                        contentCompressionAlgorithm = 0; // default value
                        contentEncodingType = 0; // default value

                        var contentEncodingElement = ReadElement();
                        if (contentEncodingElement.Id == ElementId.ContentEncoding)
                        {
                            ReadContentEncodingElement(element, ref contentCompressionAlgorithm, ref contentCompSettings, ref contentEncodingType, ref contentEncodingScope);
                        }
                        break;
                    case ElementId.FlagDefault:
                        isDefault = ReadUIntAsInt(element.DataSize) == 1;
                        break;
                    case ElementId.FlagForced:
                        isForced = ReadUIntAsInt(element.DataSize) == 1;
                        break;
                }
                _stream.Seek(element.EndPosition, SeekOrigin.Begin);
            }

            _tracks.Add(new MatroskaTrackInfo
            {
                TrackUid = trackUid,
                TrackNumber = trackNumber,
                IsVideo = isVideo,
                IsAudio = isAudio,
                IsSubtitle = isSubtitle,
                Language = language,
                CodecId = codecId,
                CodecPrivateRaw = codecPrivateRaw,
                Name = name,
                ContentEncodingType = contentEncodingType,
                ContentCompressionAlgorithm = contentCompressionAlgorithm,
                ContentCompSettings = contentCompSettings,
                ContentEncodingScope = contentEncodingScope,
                IsDefault = isDefault,
                IsForced = isForced,
            });
        }

        private void ReadContentEncodingElement(Element contentEncodingElement, ref int contentCompressionAlgorithm, ref byte[] contentCompSettings, ref int contentEncodingType, ref uint contentEncodingScope)
        {
            Element element;
            while (_stream.Position < contentEncodingElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                switch (element.Id)
                {
                    case ElementId.ContentEncodingOrder:
                        var contentEncodingOrder = ReadUIntAsInt(element.DataSize);
                        System.Diagnostics.Debug.WriteLine("ContentEncodingOrder: " + contentEncodingOrder);
                        break;
                    case ElementId.ContentEncodingScope:
                        contentEncodingScope = (uint)ReadUIntAsInt(element.DataSize);
                        System.Diagnostics.Debug.WriteLine("ContentEncodingScope: " + contentEncodingScope);
                        break;
                    case ElementId.ContentEncodingType:
                        contentEncodingType = ReadUIntAsInt(element.DataSize);
                        break;
                    case ElementId.ContentCompression:
                        Element compElement;
                        while (_stream.Position < element.EndPosition && (compElement = ReadElement()).Id != ElementId.None)
                        {
                            switch (compElement.Id)
                            {
                                case ElementId.ContentCompAlgo:
                                    contentCompressionAlgorithm = ReadUIntAsInt(compElement.DataSize);
                                    break;
                                case ElementId.ContentCompSettings:
                                    // for header stripping (algorithm 3): the bytes removed from the start of every frame
                                    contentCompSettings = new byte[compElement.DataSize];
                                    _stream.ReadFully(contentCompSettings, 0, contentCompSettings.Length);
                                    break;
                                default:
                                    // compElement, not element: seeking by the parent
                                    // ContentCompression's size on an unknown child (CRC-32,
                                    // Void) jumped past the whole payload and the loop then
                                    // read garbage as EBML ids.
                                    _stream.Seek(compElement.DataSize, SeekOrigin.Current);
                                    break;
                            }
                        }
                        break;
                    default:
                        _stream.Seek(element.DataSize, SeekOrigin.Current);
                        break;
                }
            }
        }

        private void ReadInfoElement(Element infoElement)
        {
            Element element;
            while (_stream.Position < infoElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                switch (element.Id)
                {
                    case ElementId.WritingApp when element.DataSize <= 256:
                        _writingApp = ReadString(element.DataSize, Encoding.UTF8);
                        break;
                    case ElementId.TimecodeScale:
                        // Timestamp scale in nanoseconds (1.000.000 means all timestamps in the segment are expressed in milliseconds)
                        _timeCodeScale = ReadUIntAsLong(element.DataSize);
                        break;
                    case ElementId.Duration:
                        // Duration of the segment (based on TimeCodeScale)
                        _duration = element.DataSize == 4 ? ReadFloat32() : ReadFloat64();
                        _duration = GetTimeScaledToMilliseconds(_duration);
                        break;
                    default:
                        _stream.Seek(element.DataSize, SeekOrigin.Current);
                        break;
                }
            }
        }

        private double GetTimeScaledToMilliseconds(double time)
        {
            return GetTimeScaledToMilliseconds(time, _timeCodeScale);
        }

        private static double GetTimeScaledToMilliseconds(double time, long timeCodeScale)
        {
            return time * timeCodeScale / 1000000.0;
        }

        private void ReadTracksElement(Element tracksElement)
        {
            _tracks = new List<MatroskaTrackInfo>();

            Element element;
            while (_stream.Position < tracksElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                if (element.Id == ElementId.TrackEntry)
                {
                    ReadTrackEntryElement(element);
                }
                else
                {
                    _stream.Seek(element.DataSize, SeekOrigin.Current);
                }
            }
        }

        /// <summary>
        /// Chapters of the default edition, or of the first one when no edition is flagged default.
        /// A file can hold several editions (a theatrical cut and a director's cut, say); returning
        /// all of them merged would interleave two different timelines into one nonsense list.
        /// </summary>
        public List<MatroskaChapter> GetChapters()
        {
            ReadChapters();

            if (_chapterEditions == null || _chapterEditions.Count == 0)
            {
                return new List<MatroskaChapter>();
            }

            var index = _defaultChapterEditionIndex >= 0 && _defaultChapterEditionIndex < _chapterEditions.Count
                ? _defaultChapterEditionIndex
                : 0;

            return _chapterEditions[index];
        }

        private void ReadChapters()
        {
            if (_chaptersRead)
            {
                return;
            }

            _chaptersRead = true;

            // go to segment
            _stream.Seek(_segmentElement.DataPosition, SeekOrigin.Begin);

            Element element;
            while (_stream.Position < _segmentElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                if (element.Id == ElementId.Chapters)
                {
                    ReadChaptersElement(element);
                }
                else
                {
                    _stream.Seek(element.DataSize, SeekOrigin.Current);
                }
            }
        }

        private void ReadChaptersElement(Element chaptersElement)
        {
            _chapterEditions = new List<List<MatroskaChapter>>();

            Element element;
            while (_stream.Position < chaptersElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                if (element.Id == ElementId.EditionEntry)
                {
                    ReadEditionEntryElement(element);
                }
                else
                {
                    _stream.Seek(element.DataSize, SeekOrigin.Current);
                }
            }
        }

        private void ReadEditionEntryElement(Element editionEntryElement)
        {
            _chapters = new List<MatroskaChapter>();
            var isDefault = false;

            Element element;
            while (_stream.Position < editionEntryElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                if (element.Id == ElementId.ChapterAtom)
                {
                    ReadChapterTimeStart(element);
                }
                else if (element.Id == ElementId.EditionFlagDefault)
                {
                    isDefault = ReadUIntAsLong(element.DataSize) != 0;
                }
                else
                {
                    _stream.Seek(element.DataSize, SeekOrigin.Current);
                }
            }

            if (isDefault && _defaultChapterEditionIndex < 0)
            {
                _defaultChapterEditionIndex = _chapterEditions.Count;
            }

            _chapterEditions.Add(_chapters);
        }

        private void ReadChapterTimeStart(Element chpaterAtom)
        {
            var chapter = new MatroskaChapter();

            Element element;
            while (_stream.Position < chpaterAtom.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                if (element.Id == ElementId.ChapterTimeStart)
                {
                    chapter.StartTime = ReadUIntAsLong(element.DataSize) / 1000000000.0;
                }
                else if (element.Id == ElementId.ChapterDisplay)
                {
                    chapter.Name = GetChapterName(element);
                }
                else if (element.Id == ElementId.ChapterAtom)
                {
                    ReadNestedChaptersTimeStart(element);
                }
                else
                {
                    _stream.Seek(element.DataSize, SeekOrigin.Current);
                }
            }

            _chapters.Add(chapter);
        }

        private void ReadNestedChaptersTimeStart(Element nestedChpaterAtom)
        {
            var chapter = new MatroskaChapter
            {
                Nested = true
            };

            Element element;
            while (_stream.Position < nestedChpaterAtom.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                if (element.Id == ElementId.ChapterTimeStart)
                {
                    chapter.StartTime = ReadUIntAsLong(element.DataSize) / 1000000000.0;
                }
                else if (element.Id == ElementId.ChapterDisplay)
                {
                    chapter.Name = GetChapterName(element);
                }
                else
                {
                    _stream.Seek(element.DataSize, SeekOrigin.Current);
                }
            }

            _chapters.Add(chapter);
        }

        private string GetChapterName(Element chapterDisplay)
        {
            Element element;
            while (_stream.Position < chapterDisplay.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                if (element.Id == ElementId.ChapString)
                {
                    return ReadString(element.DataSize, Encoding.UTF8);
                }
                else
                {
                    _stream.Seek(element.DataSize, SeekOrigin.Current);
                }
            }

            return null;
        }

        /// <summary>
        /// Parses the blocks of one cluster and hands every subtitle block to a collector.
        /// Owns its stream and scratch buffer rather than reaching into the file's fields.
        /// </summary>
        private sealed class ClusterReader
        {
            private readonly Stream _stream;
            private readonly byte[] _buffer = new byte[8];
            private readonly HashSet<int> _subtitleTrackNumbers;
            private readonly long _timeCodeScale;
            private readonly Action<MatroskaSubtitleBlock> _addSubtitleBlock;

            public ClusterReader(Stream stream, HashSet<int> subtitleTrackNumbers, long timeCodeScale, Action<MatroskaSubtitleBlock> addSubtitleBlock)
            {
                _stream = stream;
                _subtitleTrackNumbers = subtitleTrackNumbers;
                _timeCodeScale = timeCodeScale;
                _addSubtitleBlock = addSubtitleBlock;
            }

            /// <summary>Reads one cluster; the stream must be positioned at the cluster's data start.</summary>
            public void ReadCluster(Element clusterElement)
            {
                long clusterTimeCode = 0;

                Element element;
                while (_stream.Position < clusterElement.EndPosition && (element = ReadElement(_stream)).Id != ElementId.None)
                {
                    if (element.Id == ElementId.Timecode)
                    {
                        clusterTimeCode = ReadUIntAsLong(_stream, _buffer, element.DataSize);
                    }
                    else
                    {
                        ReadBlock(element, clusterTimeCode);
                    }
                }
            }

            public void ReadBlock(Element element, long timestamp, bool indexed = false)
            {
                switch (element.Id)
                {
                    case ElementId.BlockGroup:
                        ReadBlockGroupElement(element, timestamp, indexed);
                        break;
                    case ElementId.SimpleBlock:
                        var block = ReadSubtitleBlock(element, timestamp);
                        if (block != null)
                        {
                            _addSubtitleBlock(block);
                        }
                        break;
                    default:
                        _stream.Seek(element.DataSize, SeekOrigin.Current);
                        break;
                }
            }

            private void ReadBlockGroupElement(Element clusterElement, long clusterTimeCode, bool indexed)
            {
                MatroskaSubtitle subtitle = null;

                Element element;
                while (_stream.Position < clusterElement.EndPosition && (element = ReadElement(_stream)).Id != ElementId.None)
                {
                    if (indexed && (element.EndPosition > clusterElement.EndPosition ||
                        (element.Id == ElementId.BlockDuration && element.DataSize > 8) ||
                        (element.Id == ElementId.Block && subtitle != null)))
                    {
                        throw new InvalidDataException();
                    }

                    switch (element.Id)
                    {
                        case ElementId.Block:
                            var subtitleBlock = ReadSubtitleBlock(element, clusterTimeCode);
                            subtitle = subtitleBlock?.Subtitle;
                            if (subtitleBlock != null)
                            {
                                _addSubtitleBlock(subtitleBlock);
                            }
                            break;
                        case ElementId.BlockDuration:
                            var duration = ReadUIntAsLong(_stream, _buffer, element.DataSize);
                            if (subtitle != null)
                            {
                                // ffmpeg writes an all-ones BlockDuration (its "unknown" marker) for
                                // image subtitle tracks it has no duration for, which reads back as a
                                // negative tick count - treat anything nonsensical as unknown (0) so
                                // GetSubtitle can derive the end time instead of going backwards.
                                var scaled = duration < 0
                                    ? 0
                                    : (long)Math.Round(GetTimeScaledToMilliseconds(duration, _timeCodeScale));
                                subtitle.Duration = scaled < 0 ? 0 : scaled;
                            }
                            break;
                        default:
                            _stream.Seek(element.DataSize, SeekOrigin.Current);
                            break;
                    }
                }
            }

            private MatroskaSubtitleBlock ReadSubtitleBlock(Element blockElement, long clusterTimeCode)
            {
                var trackNumber = (int)ReadVariableLengthUInt(_stream);
                if (!_subtitleTrackNumbers.Contains(trackNumber))
                {
                    _stream.Seek(blockElement.EndPosition, SeekOrigin.Begin);
                    return null;
                }

                var timeCode = ReadInt16(_stream, _buffer);

                // lacing
                var flags = (byte)_stream.ReadByte();
                int frames;
                switch (flags & 6)
                {
                    case 0: // 00000000 = No lacing
                        System.Diagnostics.Debug.Print("No lacing");
                        break;
                    case 2: // 00000010 = Xiph lacing
                        frames = _stream.ReadByte() + 1;
                        System.Diagnostics.Debug.Print("Xiph lacing ({0} frames)", frames);
                        break;
                    case 4: // 00000100 = Fixed-size lacing
                        // Only the "frames - 1" count byte: fixed-size lacing has no per-lace
                        // size table (that is Xiph/EBML lacing), so reading one byte per frame
                        // here ate the first bytes of the actual subtitle payload.
                        frames = _stream.ReadByte() + 1;
                        System.Diagnostics.Debug.Print("Fixed-size lacing ({0} frames)", frames);
                        break;
                    case 6: // 00000110 = EMBL lacing
                        frames = _stream.ReadByte() + 1;
                        System.Diagnostics.Debug.Print("EBML lacing ({0} frames)", frames);
                        break;
                }

                // save subtitle data
                var dataLength = (int)(blockElement.EndPosition - _stream.Position);
                if (dataLength < 0)
                {
                    // corrupt block - its header runs past the block's end
                    _stream.Seek(blockElement.EndPosition, SeekOrigin.Begin);
                    return null;
                }

                var data = new byte[dataLength];
                _stream.ReadFully(data, 0, dataLength);

                var subtitle = new MatroskaSubtitle(data, (long)Math.Round(GetTimeScaledToMilliseconds(clusterTimeCode + timeCode, _timeCodeScale)));
                return new MatroskaSubtitleBlock(trackNumber, subtitle) { IsLaced = (flags & 6) != 0 };
            }
        }

        /// <summary>
        /// Reads the frames (blocks) of one track - e.g. a video track - in file order, without
        /// keeping them in memory. Laced blocks are skipped, and header stripping compression is
        /// undone.
        /// </summary>
        /// <param name="track">Track to read</param>
        /// <param name="onFrame">Gets the frame time in milliseconds and the frame data; returns false to stop reading</param>
        /// <param name="progressCallback">Optional progress callback</param>
        public void ReadTrackFrames(MatroskaTrackInfo track, Func<long, byte[], bool> onFrame, LoadMatroskaCallback progressCallback)
        {
            ReadSegmentInfoAndTracks();
            var headerStripping = track.ContentEncodingType == 0 && track.ContentCompressionAlgorithm == 3 && track.ContentCompSettings?.Length > 0
                ? track.ContentCompSettings
                : null;
            var stop = false;
            var clusterReader = new ClusterReader(_stream, new HashSet<int> { track.TrackNumber }, _timeCodeScale, block =>
            {
                if (stop || block.IsLaced)
                {
                    return;
                }

                var data = block.Subtitle.Data;
                if (headerStripping != null)
                {
                    var restored = new byte[headerStripping.Length + data.Length];
                    System.Buffer.BlockCopy(headerStripping, 0, restored, 0, headerStripping.Length);
                    System.Buffer.BlockCopy(data, 0, restored, headerStripping.Length, data.Length);
                    data = restored;
                }

                stop = !onFrame(block.Subtitle.Start, data);
            });

            ReadSegmentCluster(_stream, progressCallback, clusterReader, () => stop);
        }

        /// <summary>
        /// True once <see cref="GetSubtitle"/> has read the clusters; further calls are served from
        /// memory. Callers use this to skip a progress window that would just flash by.
        /// </summary>
        public bool IsSubtitleDataLoaded => _subtitleRipLoaded;

        public List<MatroskaSubtitle> GetSubtitle(int trackNumber, LoadMatroskaCallback progressCallback)
        {
            if (!_subtitleRipLoaded)
            {
                EnsureSubtitleTrackNumbers();
                _subtitleRipByTrackNumber.Clear();
                if (!TryReadSubtitleCues(progressCallback))
                {
                    _subtitleRipByTrackNumber.Clear();
                    ReadSegmentCluster(progressCallback);
                }
                _subtitleRipLoaded = true;
            }

            if (!_subtitleRipByTrackNumber.TryGetValue(trackNumber, out var subtitles))
            {
                return new List<MatroskaSubtitle>();
            }

            return subtitles;
        }

        private void EnsureSubtitleTrackNumbers()
        {
            if (_subtitleTrackNumbers == null)
            {
                ReadSegmentInfoAndTracks();
                _subtitleTrackNumbers = new HashSet<int>(
                    _tracks?.Where(p => p.IsSubtitle).Select(p => p.TrackNumber) ?? Enumerable.Empty<int>());
            }
        }

        private void AddSubtitleBlock(MatroskaSubtitleBlock subtitleBlock)
        {
            if (subtitleBlock == null)
            {
                return;
            }

            if (!_subtitleRipByTrackNumber.TryGetValue(subtitleBlock.TrackNumber, out var subtitles))
            {
                subtitles = new List<MatroskaSubtitle>();
                _subtitleRipByTrackNumber.Add(subtitleBlock.TrackNumber, subtitles);
            }

            subtitles.Add(subtitleBlock.Subtitle);
        }

        private sealed class MatroskaSubtitleBlock
        {
            public MatroskaSubtitleBlock(int trackNumber, MatroskaSubtitle subtitle)
            {
                TrackNumber = trackNumber;
                Subtitle = subtitle;
            }

            public int TrackNumber { get; }

            public MatroskaSubtitle Subtitle { get; }

            public bool IsLaced { get; set; }
        }

        public void Dispose() => Dispose(true);

        private void Dispose(bool disposing)
        {
            if (disposing)
            {
                _stream?.Dispose();
            }
        }

        private void ReadSegmentInfoAndTracks()
        {
            if (_scanStart != 0)
            {
                return;
            }

            var sawCluster = false;
            var sawInfo = false;
            var sawTracks = false;
            if (_stream.Position != _segmentElement.DataPosition)
            {
                _stream.Seek(_segmentElement.DataPosition, SeekOrigin.Begin);
            }

            Element element;
            while (_stream.Position < _segmentElement.EndPosition && (element = ReadElement()).Id != ElementId.None)
            {
                switch (element.Id)
                {
                    case ElementId.Info:
                        ReadInfoElement(element);
                        sawInfo = true;
                        break;
                    case ElementId.SeekHead:
                        ReadSeekHead(element);
                        _stream.Seek(element.EndPosition, SeekOrigin.Begin);
                        break;
                    case ElementId.Cluster:
                        sawCluster = true;
                        _stream.Seek(element.EndPosition, SeekOrigin.Begin);
                        break;
                    case ElementId.Tracks:
                        ReadTracksElement(element);
                        sawTracks = true;
                        break;
                    default:
                        _stream.Seek(element.DataSize, SeekOrigin.Current);
                        break;
                }

                // Either order is valid. Both extraction paths need the timestamp
                // scale from Info before they can interpret the first subtitle.
                if (sawInfo && sawTracks)
                {
                    _scanStart = sawCluster ? _segmentElement.DataPosition : element.EndPosition;
                    return;
                }
            }

            // Missing metadata. Cache the attempt but retain a full fallback scan.
            _scanStart = _segmentElement.DataPosition;
        }

        private void ReadSegmentCluster(LoadMatroskaCallback progressCallback)
        {
            var stream = _stream;
#if NET10_0_OR_GREATER
            // Only a full scan gets concurrent reads. Indexed extraction has already
            // returned above, so it never prefetches video around subtitle cues.
            using var readAhead = _readAhead && stream is FileStream file
                ? new MatroskaReadAheadStream(file)
                : null;
            stream = readAhead ?? stream;
#endif
            ReadSegmentCluster(stream, progressCallback, new ClusterReader(stream, _subtitleTrackNumbers, _timeCodeScale, AddSubtitleBlock), null);
        }

        private void ReadSegmentCluster(Stream stream, LoadMatroskaCallback progressCallback, ClusterReader clusterReader, Func<bool> stopRequested)
        {
            var length = stream.Length;

            // Normally continue directly after Tracks. Unusual files can put clusters first.
            var start = _scanStart == 0 ? _segmentElement.DataPosition : _scanStart;
            if (stream.Position != start)
            {
                stream.Seek(start, SeekOrigin.Begin);
            }

            while (stream.Position < _segmentElement.EndPosition)
            {
                var id = (ElementId)ReadVariableLengthUInt(stream, false);
                if (id == ElementId.None)
                {
                    // A truncated segment may claim to extend beyond EOF. Stop if we
                    // cannot find a cluster, even when the declared size is larger.
                    if (!FindNextCluster(stream))
                    {
                        return;
                    }

                    id = ElementId.Cluster;
                }

                var size = (long)ReadVariableLengthUInt(stream);
                var element = new Element(id, stream.Position, size);

                if (element.Id == ElementId.Cluster)
                {
                    clusterReader.ReadCluster(element);
                    if (stopRequested?.Invoke() == true)
                    {
                        return;
                    }
                }
                else
                {
                    stream.Seek(element.DataSize, SeekOrigin.Current);
                }

                progressCallback?.Invoke(element.EndPosition, length);
            }
        }

        private static bool FindNextCluster(Stream stream)
        {
            // Recover from a broken element ID in one forward pass. A rolling
            // four-byte window avoids a seek and another VINT decode at every byte.
            const int maxSkippedBytes = 5_000_000;
            uint window = 0;
            for (var i = 0; i < maxSkippedBytes + 3; i++)
            {
                var next = stream.ReadByte();
                if (next < 0)
                {
                    return false;
                }

                window = (window << 8) | (byte)next;
                if (window == (uint)ElementId.Cluster)
                {
                    return true;
                }
            }

            return false;
        }

        private Element ReadElement()
        {
            return ReadElement(_stream);
        }

        private static Element ReadElement(Stream stream)
        {
            var id = (ElementId)ReadVariableLengthUInt(stream, false);
            if (id == ElementId.None)
            {
                return default;
            }

            var size = (long)ReadVariableLengthUInt(stream);
            return new Element(id, stream.Position, size);
        }

        // VINT length is determined by the position of the highest set bit in
        // the first byte. Lookup table is ~5x faster than the equivalent
        // mask/shift loop and called twice per element read on every cluster.
        private static readonly byte[] VintLengthTable = BuildVintLengthTable();

        private static byte[] BuildVintLengthTable()
        {
            var table = new byte[256];
            for (var v = 1; v < 256; v++)
            {
                var mask = 0x80;
                for (var i = 0; i < 8; i++)
                {
                    if ((v & mask) == mask)
                    {
                        table[v] = (byte)(i + 1);
                        break;
                    }
                    mask >>= 1;
                }
            }
            return table;
        }

        private static ulong ReadVariableLengthUInt(Stream stream, bool unsetFirstBit = true)
        {
            var first = stream.ReadByte();
            if (first <= 0)
            {
                return 0;
            }

            var length = VintLengthTable[first];
            var result = (ulong)(unsetFirstBit ? first & (0xFF >> length) : first);
            // VINTs are usually one or two bytes. Read directly from the buffered
            // stream and reject incomplete values instead of reusing stale bytes.
            for (var i = 1; i < length; i++)
            {
                var next = stream.ReadByte();
                if (next < 0)
                {
                    return 0;
                }

                result = (result << 8) | (byte)next;
            }

            return result;
        }

        /// <summary>
        /// Reads a fixed length unsigned integer as int from the current stream.
        /// </summary>
        /// <param name="length">The length in bytes of the integer.</param>
        /// <returns>An integer, or 0 if the stream is too short.</returns>
        private int ReadUIntAsInt(long length)
        {
            // Stream.Read may legitimately return fewer bytes than requested
            // (truncated file, network stream, etc.). The previous code ignored
            // the count and folded stale _buffer bytes left over from prior
            // reads into the integer — silent garbage track numbers / pixel
            // dimensions / durations on truncated MKV files.
            // A short read is not the end of the file though: on a busy network share a
            // read can come back with only part of the integer, and giving up there left
            // the stream in the middle of the element, so everything after it was parsed
            // as garbage and no subtitles came out (#14940). Read until the integer is
            // complete; only a real end of stream yields 0.
            var bytesRead = _stream.ReadFully(_buffer, 0, (int)length);
            if (bytesRead < length)
            {
                return 0;
            }
            var result = 0;
            for (var i = 0; i < length; i++)
            {
                result = (result << 8) | _buffer[i];
            }
            return result;
        }

        /// <summary>
        /// Reads a fixed length unsigned integer as long from the current stream.
        /// </summary>
        /// <param name="length">The length in bytes of the integer.</param>
        /// <returns>A long integer, or 0 if the stream is too short.</returns>
        private long ReadUIntAsLong(long length)
        {
            return ReadUIntAsLong(_stream, _buffer, length);
        }

        private static long ReadUIntAsLong(Stream stream, byte[] buffer, long length)
        {
            // Same short-read concern as ReadUIntAsInt above.
            var bytesRead = stream.ReadFully(buffer, 0, (int)length);
            if (bytesRead < length)
            {
                return 0L;
            }
            var result = 0L;
            for (var i = 0; i < length; i++)
            {
                result = (result << 8) | buffer[i];
            }
            return result;
        }

        /// <summary>
        /// Reads a 2-byte signed integer from the current stream and advances the current position
        /// of the stream by two bytes.
        /// </summary>
        /// <returns>A 2-byte signed integer read from the current stream.</returns>
        private short ReadInt16()
        {
            return ReadInt16(_stream, _buffer);
        }

        private static short ReadInt16(Stream stream, byte[] buffer)
        {
            stream.ReadFully(buffer, 0, 2);
            return (short)(buffer[0] << 8 | buffer[1]);
        }

        /// <summary>
        /// Reads a 4-byte floating point value from the current stream and advances the current
        /// position of the stream by four bytes.
        /// </summary>
        /// <returns>A 4-byte floating point value read from the current stream.</returns>
        private float ReadFloat32()
        {
            _stream.ReadFully(_buffer, 0, 4);
            int value = BinaryPrimitives.ReadInt32BigEndian(_buffer);
            return BitConverter.Int32BitsToSingle(value);
        }

        /// <summary>
        /// Reads a 8-byte floating point value from the current stream and advances the current
        /// position of the stream by eight bytes.
        /// </summary>
        /// <returns>A 8-byte floating point value read from the current stream.</returns>
        private double ReadFloat64()
        {
            _stream.ReadFully(_buffer, 0, 8);
            long value = BinaryPrimitives.ReadInt64BigEndian(_buffer);
            return BitConverter.Int64BitsToDouble(value);
        }

        /// <summary>
        /// Reads a fixed length string from the current stream using the specified encoding.
        /// </summary>
        /// <param name="length">The length in bytes of the string.</param>
        /// <param name="encoding">The encoding of the string.</param>
        /// <returns>The string being read.</returns>
        private string ReadString(long length, Encoding encoding)
        {
            if (length <= _buffer.Length)
            {
                _stream.ReadFully(_buffer, 0, (int)length);
                return encoding.GetString(_buffer.AsSpan(0, (int)length));
            }

            var buffer = new byte[length];
            _stream.ReadFully(buffer, 0, (int)length);
            return encoding.GetString(buffer.AsSpan()); 
        }
    }
}
