using System.Collections.Concurrent;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// قياس زمن الخادم أثناء التشغيل في ذاكرة مؤقتة فقط: اسم الشاشة أو
/// العملية وعدد المرات ومتوسط الزمن وأبطأ مرة وآخر قياس. لا أسماء
/// مستخدمين ولا بيانات حساسة ولا جدول جديد؛ يُصفَّر عند إعادة التشغيل
/// أو بزر التصفير في صفحة «قياس الأداء» للأدمن.
/// </summary>
public sealed class PerformanceMonitor
{
    public sealed class Stat
    {
        public string Name { get; init; } = "";
        public long Count;
        public long TotalMs;
        public long MaxMs;
        public long LastMs;
        public DateTime LastAt;
        public double AverageMs => Count == 0 ? 0 : (double)TotalMs / Count;
    }

    private const int MaxEntries = 400;
    private readonly ConcurrentDictionary<string, Stat> _stats = new(StringComparer.OrdinalIgnoreCase);

    public DateTime Since { get; private set; } = DateTime.Now;

    public void Record(string name, long elapsedMs)
    {
        if (string.IsNullOrWhiteSpace(name) || elapsedMs < 0) return;
        if (!_stats.TryGetValue(name, out var stat))
        {
            if (_stats.Count >= MaxEntries) return;
            stat = _stats.GetOrAdd(name, n => new Stat { Name = n });
        }
        lock (stat)
        {
            stat.Count++;
            stat.TotalMs += elapsedMs;
            if (elapsedMs > stat.MaxMs) stat.MaxMs = elapsedMs;
            stat.LastMs = elapsedMs;
            stat.LastAt = DateTime.Now;
        }
    }

    /// <summary>الأبطأ أولًا بمتوسط الزمن.</summary>
    public List<Stat> Snapshot() => _stats.Values
        .Select(s => { lock (s) return new Stat
        {
            Name = s.Name, Count = s.Count, TotalMs = s.TotalMs,
            MaxMs = s.MaxMs, LastMs = s.LastMs, LastAt = s.LastAt
        }; })
        .OrderByDescending(s => s.AverageMs)
        .ToList();

    public void Reset()
    {
        _stats.Clear();
        Since = DateTime.Now;
    }
}
