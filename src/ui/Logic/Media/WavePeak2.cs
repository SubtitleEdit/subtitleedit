using System;
using System.Runtime.InteropServices;

namespace Nikse.SubtitleEdit.Logic.Media;

internal interface IWavePeakSource
{
    ReadOnlySpan<WavePeak2> AsSpan();
}

[StructLayout(LayoutKind.Sequential)]
public struct WavePeak2
{
    public readonly short Max;
    public readonly short Min;

    public WavePeak2(short max, short min)
    {
        Max = max;
        Min = min;
    }

    public int Abs
    {
        get { return Math.Max(Math.Abs((int)Max), Math.Abs((int)Min)); }
    }
}
