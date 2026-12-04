namespace Super.Launcher;

public enum LogKind
{
    Output,
    Error,
    Warning,
    Step,
    Success,
}

public sealed record LogLine(string Text, LogKind Kind)
{
    // Error and warning lines from MSBuild, the compiler and the runtime.
    public static LogKind Classify(string text)
    {
        if (text.Contains(": error ", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("error ", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Unhandled exception", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Build FAILED", StringComparison.Ordinal))
        {
            return LogKind.Error;
        }

        if (text.Contains(": warning ", StringComparison.OrdinalIgnoreCase))
        {
            return LogKind.Warning;
        }

        return LogKind.Output;
    }

    // MSB3021/MSB3027: a running Super.Cook.Tool holds DLLs the build wants to replace.
    public static bool IsLockedFile(string text) =>
        text.Contains("MSB3021", StringComparison.Ordinal) || text.Contains("MSB3027", StringComparison.Ordinal);
}
