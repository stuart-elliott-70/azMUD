using System.Globalization;
using System.Text.RegularExpressions;

namespace AzMud.Core.Scripting;

/// <summary>What a countdown timer is doing.</summary>
public enum CountdownState
{
    /// <summary>Not started (or stopped): it shows its full duration.</summary>
    Stopped,
    Running,
    Paused,
    /// <summary>It reached zero.</summary>
    Done,
}

/// <summary>The buttons of a timer, and <c>#COUNTDOWN name action</c>.</summary>
public enum CountdownAction
{
    /// <summary>Starts it from its full duration, or goes on from where it was paused.</summary>
    Start,
    Pause,
    /// <summary>Back to the full duration, not running; its completion action does not run.</summary>
    Stop,
    /// <summary>Back to the full duration; a running timer keeps running.</summary>
    Reset,
    Delete,
}

/// <summary>A countdown timer as scripts see it.</summary>
public sealed record CountdownInfo(string Name, CountdownState State, TimeSpan Remaining, string Duration, string Window)
{
    /// <summary>The seconds left, rounded up as the timer shows them (0 when it is done or stopped).</summary>
    public long SecondsLeft => State is CountdownState.Running or CountdownState.Paused ? (long)Math.Ceiling(Remaining.TotalSeconds) : 0;
}

/// <summary>
/// How a countdown's duration is written: <c>90</c> (seconds), <c>1:30</c>, <c>1:00:00</c>, <c>60m</c>, <c>1h 30m</c>; or the
/// time of day it runs until: <c>5:30pm</c>, <c>5pm</c>, <c>at 17:30</c>.
/// </summary>
public static partial class CountdownDuration
{
    /// <summary>The longest countdown.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromDays(365);

    /// <summary>Reads a duration. False when it is not one, or is zero, negative or longer than <see cref="Longest"/>.</summary>
    public static bool TryParse(string? text, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        var value = (text ?? "").Trim().ToLowerInvariant();
        if (value.Length == 0) return false;
        var seconds = value.Contains(':') ? Clock(value) : Units(value);
        if (seconds is not { } total || !(total > 0) || total > Longest.TotalSeconds) return false;
        duration = TimeSpan.FromSeconds(total);
        return true;
    }

    /// <summary>Reads a time of day (local time). <c>17:30</c> alone is 17 minutes 30 seconds: the 24-hour clock needs <c>at</c>.</summary>
    public static bool TryParseTimeOfDay(string? text, out TimeOnly time)
    {
        time = default;
        var m = TimeOfDay().Match(text ?? "");
        if (!m.Success || (!m.Groups["at"].Success && !m.Groups["half"].Success)) return false;
        int Part(string name) => m.Groups[name].Success ? int.Parse(m.Groups[name].ValueSpan, CultureInfo.InvariantCulture) : 0;
        var (hour, minute, second) = (Part("h"), Part("m"), Part("s"));
        if (m.Groups["half"].Success)
        {
            if (hour is < 1 or > 12) return false;
            hour = hour % 12 + (m.Groups["half"].ValueSpan[0] is 'p' or 'P' ? 12 : 0);
        }
        else if (!m.Groups["m"].Success) return false; // "at 5" could be either
        if (hour > 23 || minute > 59 || second > 59) return false;
        time = new TimeOnly(hour, minute, second);
        return true;
    }

    /// <summary>How long it is until the next <paramref name="time"/> on the clock in <paramref name="zone"/>: today's, or tomorrow's when that has passed.</summary>
    public static TimeSpan Until(TimeOnly time, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        TimeSpan From(DateOnly day)
        {
            var at = day.ToDateTime(time);
            return new DateTimeOffset(at, zone.GetUtcOffset(at)) - now;
        }
        var left = From(today);
        return left > TimeSpan.Zero ? left : From(today.AddDays(1));
    }

    [GeneratedRegex(@"^\s*(?<at>at\s+)?(?<h>\d{1,2})(?:[:.](?<m>\d{2})(?::(?<s>\d{2}))?)?\s*(?<half>[ap]\.?m\.?)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimeOfDay();

    /// <summary>The time as a timer shows it: <c>59:07</c>, <c>1:00:00</c>, <c>2d 03:00:00</c>; part seconds round up.</summary>
    public static string Format(TimeSpan time)
    {
        var total = (long)Math.Ceiling(Math.Max(0, time.TotalSeconds));
        var (days, hours, minutes, seconds) = (total / 86400, total / 3600 % 24, total / 60 % 60, total % 60);
        if (days > 0) return string.Create(CultureInfo.InvariantCulture, $"{days}d {hours:00}:{minutes:00}:{seconds:00}");
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes:00}:{seconds:00}");
    }

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static double? Clock(string value)
    {
        var parts = value.Split(':');
        if (parts.Length > 3) return null;
        double total = 0;
        foreach (var part in parts)
        {
            if (Number(part.Trim()) is not { } n) return null;
            total = total * 60 + n;
        }
        return total;
    }

    private static double? Units(string value)
    {
        if (Number(value) is { } plain) return plain;
        double total = 0;
        var i = 0;
        while (i < value.Length)
        {
            if (value[i] == ' ') { i++; continue; }
            var start = i;
            while (i < value.Length && (char.IsAsciiDigit(value[i]) || value[i] == '.')) i++;
            if (Number(value[start..i]) is not { } n) return null;
            while (i < value.Length && value[i] == ' ') i++;
            start = i;
            while (i < value.Length && char.IsAsciiLetter(value[i])) i++;
            double? unit = value[start..i] switch
            {
                "s" or "sec" or "secs" or "second" or "seconds" => 1,
                "m" or "min" or "mins" or "minute" or "minutes" => 60,
                "h" or "hr" or "hrs" or "hour" or "hours" => 3600,
                "d" or "day" or "days" => 86400,
                _ => null,
            };
            if (unit is not { } factor) return null;
            total += n * factor;
        }
        return total;
    }
}
