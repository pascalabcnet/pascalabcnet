using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace CodeCompletion
{
    internal static class SemanticHoverDiagnostics
    {
        internal static readonly bool Enabled = ReadEnabled();

        private static bool ReadEnabled()
        {
            try
            {
                return string.Equals(Environment.GetEnvironmentVariable("PABC_INTELLISENSE_LOG"), "1", StringComparison.Ordinal);
            }
            catch (Exception) { return false; }
        }

        private static readonly object Gate = new object();
        private static string logFile;

        private static string GetLogFile()
        {
            if (logFile != null) return logFile;
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(appData))
                appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            string directory = Path.Combine(appData, "PascalABC.NET", "Logs");
            Directory.CreateDirectory(directory);
            // The desktop and the language server can be running simultaneously.
            // Each process writes its own session log.
            using (var process = Process.GetCurrentProcess())
                logFile = Path.Combine(directory, "IntelliSense-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) +
                    "-" + process.Id + ".log");
            return logFile;
        }

        internal static void Write(string file, string status, string detail, long elapsedMilliseconds)
        {
            if (!Enabled) return;
            try
            {
                string line = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) +
                    " | " + status + " | " + elapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms | " +
                    OneLine(file) + (string.IsNullOrEmpty(detail) ? "" : " | " + OneLine(detail));
                lock (Gate)
                    File.AppendAllText(GetLogFile(), line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception)
            {
                // Optional logging must never interfere with IntelliSense.
            }
        }

        private static string OneLine(string text) => (text ?? "").Replace("\r", " ").Replace("\n", " ");
    }
}
