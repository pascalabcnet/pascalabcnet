using System.Diagnostics;

namespace PascalABCNet.LanguageServices;

// Each request has its own clock, including when several requests overlap.
public sealed class HintTrace : IDisposable
{
    private static readonly string? PathBase = Environment.GetEnvironmentVariable("PABC_LSP_TIMING");
    private static readonly AsyncLocal<HintTrace?> Current = new();
    private static readonly object Gate = new();
    private static int sequence;
    private readonly int id = Interlocked.Increment(ref sequence);
    private readonly Stopwatch clock = Stopwatch.StartNew();

    public static HintTrace? Start(string method, int line, int column, bool busy)
    {
        if (string.IsNullOrEmpty(PathBase)) return null;
        var trace = new HintTrace();
        Current.Value = trace;
        Mark($"{method} {line + 1}:{column + 1} busy={busy}");
        return trace;
    }

    public static void Mark(string phase)
    {
        if (Current.Value is not { } trace) return;
        var entry = $"{DateTime.UtcNow:o} {trace.id} {trace.clock.ElapsedMilliseconds}ms {phase}";
        try
        {
            lock (Gate)
                File.AppendAllText(PathBase + ".server.log", entry + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        Mark("finished");
        Current.Value = null;
    }
}
