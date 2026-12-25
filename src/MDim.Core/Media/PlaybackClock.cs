using System.Text;

namespace MDim.Core.Media;

/// <summary>
/// Pure media timeline and session selection helpers.
/// Session preference and LastUpdatedTime extrapolation adapted from backlit (MIT).
/// </summary>
public static class PlaybackClock
{
    private static readonly TimeSpan MaxUnboundedExtrapolation = TimeSpan.FromHours(12);

    public static TimeSpan Extrapolate(
        TimeSpan basePosition,
        DateTimeOffset lastUpdated,
        DateTimeOffset now,
        TimeSpan duration,
        bool isPlaying)
    {
        var pos = basePosition < TimeSpan.Zero ? TimeSpan.Zero : basePosition;

        if (isPlaying && lastUpdated > DateTimeOffset.MinValue.AddDays(1))
        {
            var elapsed = now - lastUpdated;
            if (elapsed > TimeSpan.Zero)
            {
                var limit = duration > TimeSpan.Zero ? duration : MaxUnboundedExtrapolation;
                if (elapsed <= limit)
                {
                    pos += elapsed;
                }
                else
                {
                    pos = duration > TimeSpan.Zero ? duration : pos;
                }
            }
        }

        if (duration > TimeSpan.Zero && pos > duration)
            pos = duration;

        return pos;
    }

    public static T? SelectPreferredSession<T>(
        IReadOnlyList<T> sessions,
        T? currentSession,
        Func<T, bool> isPlaying)
        where T : class
    {
        if (sessions.Count == 0)
            return currentSession;

        for (int i = 0; i < sessions.Count; i++)
        {
            if (isPlaying(sessions[i]))
                return sessions[i];
        }

        if (currentSession is not null)
            return currentSession;

        return sessions[0];
    }

    public static string BuildTrackKey(string? title, string? artist, string? album)
    {
        static string Clean(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var sb = new StringBuilder(value.Length);
            bool lastSpace = false;
            foreach (char ch in value.Trim())
            {
                if (char.IsWhiteSpace(ch))
                {
                    if (!lastSpace)
                    {
                        sb.Append(' ');
                        lastSpace = true;
                    }
                }
                else
                {
                    sb.Append(char.ToLowerInvariant(ch));
                    lastSpace = false;
                }
            }
            return sb.ToString();
        }

        return $"{Clean(artist)}|{Clean(title)}|{Clean(album)}";
    }

    public static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
            time = TimeSpan.Zero;

        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:D2}:{time.Seconds:D2}"
            : $"{time.Minutes}:{time.Seconds:D2}";
    }
}
