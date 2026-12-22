using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace Hive;

public static class HiveLog
{
    private static readonly object Gate = new();
    private static string? _sessionPath;
    public static string LogDirectory => Environment.GetEnvironmentVariable("HIVE_LOG_DIRECTORY") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hive", "logs");

    public static void Start(string mode)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                _sessionPath = Path.Combine(LogDirectory, $"hive-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}.log");
                Write("INFO", $"Hive {mode} started.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine(exception);
            }
        }
    }

    public static void Error(string operation, Exception exception) => Write("ERROR", $"{operation}: {exception}");

    private static void Write(string level, string message)
    {
        lock (Gate)
        {
            if (_sessionPath is null) return;
            try
            {
                using var stream = new FileStream(_sessionPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                writer.WriteLine($"{DateTimeOffset.UtcNow:O} [{level}] {message}");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine(exception);
            }
        }
    }

    public static string? LatestLog() => Directory.Exists(LogDirectory)
        ? Directory.EnumerateFiles(LogDirectory, "hive-*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
        : null;
}
