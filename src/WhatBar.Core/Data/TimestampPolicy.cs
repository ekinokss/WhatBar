using WhatBar.Core.Settings;

namespace WhatBar.Core.Data;

/// <summary>
/// S-036 row timestamp labels. Adaptive derives its label at render time, so no
/// background timer is needed; Absolute always uses the Windows locale and zone.
/// </summary>
public static class TimestampPolicy
{
    public static string Format(
        DateTimeOffset timestamp,
        TimestampFormat format,
        DateTimeOffset now)
    {
        var local = timestamp.ToLocalTime();
        var localNow = now.ToLocalTime();
        var today = localNow.Date;

        if (format == TimestampFormat.Absolute)
        {
            return local.Date == today
                ? local.ToString("t")
                : local.ToString("g");
        }

        var age = localNow - local;
        if (age < TimeSpan.FromMinutes(1))
        {
            return "Now";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return $"{Math.Max(1, (int)age.TotalMinutes)}m";
        }

        if (local.Date == today)
        {
            return $"{Math.Max(1, (int)age.TotalHours)}h";
        }

        if (local.Date == today.AddDays(-1))
        {
            return "Yesterday";
        }

        return local.Date > today.AddDays(-7)
            ? local.ToString("ddd")
            : local.ToString("d");
    }
}
