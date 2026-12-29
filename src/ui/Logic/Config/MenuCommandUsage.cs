using System;

namespace Nikse.SubtitleEdit.Logic.Config;

public sealed class MenuCommandUsage
{
    public int Count { get; set; }
    public double Score { get; set; }
    public DateTimeOffset LastUsed { get; set; }

    // Each use contributes one point, worth half as much every two weeks.
    internal double ScoreAt(DateTimeOffset now) =>
        Score * Math.Pow(0.5, Math.Max(0, (now - LastUsed).TotalDays) / 14);

    internal void Record(DateTimeOffset now)
    {
        Score = ScoreAt(now) + 1;
        LastUsed = now;
        Count++;
    }
}
