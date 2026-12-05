namespace WhatBar.Core.Data;

/// <summary>
/// Resolves the current user's real local application-data directory.
///
/// A packaged full-trust application can see a package-local
/// <c>LocalCache\Local</c> path through
/// <see cref="Environment.SpecialFolder.LocalApplicationData"/>. The ZapFast
/// backend and its discovery file are written by an unpackaged process at the
/// real user profile path, so the widget and the backend setup surface must
/// resolve that same path deliberately.
/// </summary>
public static class UserPaths
{
    public static string LocalAppData
    {
        get
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(profile))
            {
                var candidate = Path.Combine(profile, "AppData", "Local");
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }

            var environment = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (!string.IsNullOrWhiteSpace(environment))
            {
                return environment;
            }

            return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
    }
}
