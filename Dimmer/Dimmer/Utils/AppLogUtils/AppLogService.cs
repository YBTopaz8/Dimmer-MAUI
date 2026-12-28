using System;
using System.Collections.Generic;
using System.Text;

namespace Dimmer.Utils.AppLogUtils;

[JsonConverter(typeof(JsonStringEnumConverter<AppLogLevel>))]
public enum AppLogLevel
{
    Info,
    Warning,
    Error,
    Fatal,
    Memory
}

public sealed record AppLogServiceEntryModel(
    DateTimeOffset Timestamp,
    AppLogLevel Level,
    string Source,
    string Message,
    string? ExceptionType = null,
    string? StackTrace = null,
    string? InnerException = null,
    bool IsTerminating = false);

public static class AppLogService
{
    private static readonly Lock _fileLock = new();
    private const string LogFolderName = "DimmerLogs";
    private const string CrashFlagFile = "last_session_crashed.flag";
    private static readonly ExceptionFilterPolicy _filterPolicy = new();

    private static readonly JsonSerializerOptions _jsonOpts = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string LogDirectory =>
        Path.Combine(FileSystem.AppDataDirectory, LogFolderName);

    private static string GetTodayLogPath()
    {
        Directory.CreateDirectory(LogDirectory);
        return Path.Combine(LogDirectory, $"dimmer_{DateTime.UtcNow:yyyy-MM-dd}.jsonl");
    }

    public static void Log(AppLogLevel level, string source, string message)
    {
        WriteEntry(new AppLogServiceEntryModel(DateTimeOffset.UtcNow, level, source, message));
    }

    public static void LogException(
        Exception ex,
        AppLogLevel level = AppLogLevel.Error,
        string source = "App",
        bool isTerminating = false)
    {
        if (level != AppLogLevel.Fatal && !_filterPolicy.ShouldLog(ex))
            return;

        var entry = new AppLogServiceEntryModel(
            Timestamp: DateTimeOffset.UtcNow,
            Level: level,
            Source: source,
            Message: ex.Message,
            ExceptionType: ex.GetType().FullName,
            StackTrace: ex.StackTrace,
            InnerException: ex.InnerException is { } inner
                ? $"{inner.GetType().FullName}: {inner.Message}\n{inner.StackTrace}"
                : null,
            IsTerminating: isTerminating);

        WriteEntry(entry);

        if (level == AppLogLevel.Fatal || isTerminating)
        {
            TryWriteCrashFlag(entry);
        }
    }

    private static void WriteEntry(AppLogServiceEntryModel entry)
    {
        try
        {
            string line = JsonSerializer.Serialize(entry, _jsonOpts) + Environment.NewLine;
            string path = GetTodayLogPath();

            lock (_fileLock)
            {
                File.AppendAllText(path, line);
            }
        }
        catch (Exception logEx)
        {
            Debug.WriteLine($"AppLogService failed: {logEx.Message}");
        }
    }

    private static void TryWriteCrashFlag(AppLogServiceEntryModel entry)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.WriteAllText(
                Path.Combine(LogDirectory, CrashFlagFile),
                JsonSerializer.Serialize(entry, _jsonOpts));
        }
        catch { }
    }

    /// <summary>
    /// Call on next boot (e.g. HomePage OnAppearing) to check if the previous run crashed.
    /// </summary>
    public static AppLogServiceEntryModel? ConsumeLastCrashFlag()
    {
        string flagPath = Path.Combine(LogDirectory, CrashFlagFile);
        if (!File.Exists(flagPath))
            return null;

        try
        {
            string json = File.ReadAllText(flagPath);
            File.Delete(flagPath);
            return JsonSerializer.Deserialize<AppLogServiceEntryModel>(json, _jsonOpts);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Loads logs for your in-app Log Viewer UI (optionally filtered by level).
    /// </summary>
    public static IReadOnlyList<AppLogServiceEntryModel> ReadLogs(AppLogLevel? filterLevel = null, int maxDays = 7)
    {
        if (!Directory.Exists(LogDirectory))
            return Array.Empty<AppLogServiceEntryModel>();

        var cutoff = DateTime.UtcNow.Date.AddDays(-maxDays);
        var entries = new List<AppLogServiceEntryModel>();

        foreach (var file in Directory.EnumerateFiles(LogDirectory, "dimmer_*.jsonl")
                                      .OrderByDescending(f => f))
        {
            if (File.GetLastWriteTimeUtc(file) < cutoff)
                continue;

            foreach (var line in File.ReadLines(file))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var entry = JsonSerializer.Deserialize<AppLogServiceEntryModel>(line, _jsonOpts);
                    if (entry != null && (filterLevel == null || entry.Level == filterLevel))
                        entries.Add(entry);
                }
                catch { /* skip partial line */ }
            }
        }

        entries.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
        return entries;
    }

    public static void PruneOldLogs(int keepDays = 14)
    {
        if (!Directory.Exists(LogDirectory)) return;
        var cutoff = DateTime.UtcNow.AddDays(-keepDays);

        foreach (var file in Directory.EnumerateFiles(LogDirectory, "dimmer_*.jsonl"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                    File.Delete(file);
            }
            catch { }
        }
    }
}