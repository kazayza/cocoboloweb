using System.Data.Common;
using System.Diagnostics;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace COCOBOLOERPNEW.Helpers;

/// <summary>
/// قياس أداء اختياري. مغلق افتراضيًا. يشتغل فقط لو في appsettings: "PerfLog": { "Enabled": true }.
/// بيكتب في ملف logs/perf-YYYYMMDD.log جوه فولدر الموقع. مبيغيرش أي سلوك ولا أرقام.
/// لإلغاؤه: Enabled=false (أو شيل القسم) وما فيش أي أثر.
/// </summary>
public static class PerfLog
{
    public static bool Enabled { get; private set; }
    public static int SlowMs { get; private set; } = 200;
    private static string _dir = "";
    private static readonly object _lock = new();

    public static void Configure(bool enabled, int slowMs, string contentRoot)
    {
        Enabled = enabled;
        SlowMs = slowMs > 0 ? slowMs : 200;
        _dir = Path.Combine(contentRoot, "logs");
        if (enabled)
        {
            try { Directory.CreateDirectory(_dir); } catch { Enabled = false; }
        }
    }

    public static void Write(string line)
    {
        if (!Enabled) return;
        try
        {
            var now = DateTime.Now;
            lock (_lock)
            {
                File.AppendAllText(
                    Path.Combine(_dir, $"perf-{now:yyyyMMdd}.log"),
                    $"{now:HH:mm:ss.fff} | {line}{Environment.NewLine}");
            }
        }
        catch { /* القياس ممنوع يوقع الموقع */ }
    }

    public static long Start() => Enabled ? Stopwatch.GetTimestamp() : 0;

    public static void Stop(string name, long t0)
    {
        if (!Enabled || t0 == 0) return;
        Write($"TIME | {name} | {Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F0} ms");
    }

    /// يلف أي Task بقياس وقته بدون ما يغير نتيجته أو استثناءاته.
    public static async Task TimeAsync(string name, Func<Task> action)
    {
        if (!Enabled) { await action(); return; }
        var t0 = Stopwatch.GetTimestamp();
        try { await action(); }
        finally { Stop(name, t0); }
    }
}

/// يسجل أي استعلام SQL أبطأ من الحد (SlowMs) — نص الاستعلام بس، من غير قيم البارامترات.
public class PerfSlowQueryInterceptor : DbCommandInterceptor
{
    private static void Log(DbCommand cmd, TimeSpan d, string kind)
    {
        if (d.TotalMilliseconds < PerfLog.SlowMs) return;
        var text = (cmd.CommandText ?? "").Replace("\r", " ").Replace("\n", " ");
        if (text.Length > 400) text = text[..400] + "...";
        PerfLog.Write($"SLOW | {kind} | {d.TotalMilliseconds:F0} ms | {text}");
    }

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    { Log(command, eventData.Duration, "reader"); return result; }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    { Log(command, eventData.Duration, "reader"); return new ValueTask<DbDataReader>(result); }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    { Log(command, eventData.Duration, "scalar"); return result; }

    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    { Log(command, eventData.Duration, "scalar"); return new ValueTask<object?>(result); }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    { Log(command, eventData.Duration, "nonquery"); return result; }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    { Log(command, eventData.Duration, "nonquery"); return new ValueTask<int>(result); }
}

/// يسجل فتح وقفل الاتصالات (circuits) وعدد المتصلين في نفس اللحظة.
public class PerfCircuitHandler : CircuitHandler
{
    private static int _open;

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        PerfLog.Write($"CIRCUIT | opened | now open = {Interlocked.Increment(ref _open)}");
        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        PerfLog.Write($"CIRCUIT | closed | now open = {Interlocked.Decrement(ref _open)}");
        return Task.CompletedTask;
    }
}
