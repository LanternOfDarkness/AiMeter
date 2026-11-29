namespace AiMeter.Services;

/// <summary>Pure parsing/comparison logic for the Run value, kept free of registry access.</summary>
internal static class StartupRegistrationEvaluator
{
    public static StartupRegistration Evaluate(string? runValue, string? currentExePath)
    {
        var path = ExtractPath(runValue);
        if (path is null) return StartupRegistration.NotRegistered;

        return string.Equals(path, currentExePath, StringComparison.OrdinalIgnoreCase)
            ? StartupRegistration.CurrentExe
            : StartupRegistration.OtherPath;
    }

    /// <summary>Strips one pair of surrounding quotes and drops any arguments after the exe.</summary>
    public static string? ExtractPath(string? runValue)
    {
        if (string.IsNullOrWhiteSpace(runValue)) return null;

        var value = runValue.Trim();
        if (value[0] == '"')
        {
            var closing = value.IndexOf('"', 1);
            var quoted = closing > 0 ? value[1..closing] : value[1..];
            return quoted.Length > 0 ? quoted : null;
        }

        var space = value.IndexOf(' ');
        var path = space > 0 ? value[..space] : value;
        return path.Length > 0 ? path : null;
    }
}
