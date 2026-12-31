using System.Data;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace COCOBOLOERPNEW.Services;

public class ProductionStageScheduleService
{
    public const string BedroomDining = "BedroomDining";
    public const string Salon = "Salon";

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly IEmployeePenaltyService _penalties;
    private readonly NotificationService _notify;
    private readonly IProductionStageImageService _stageImages;
    private readonly IHttpContextAccessor _http;
    private readonly ILogger<ProductionStageScheduleService>? _logger;
    private readonly bool _logTimings;

    public ProductionStageScheduleService(
        IDbContextFactory<db24804Context> dbFactory,
        IEmployeePenaltyService penalties,
        NotificationService notify,
        IProductionStageImageService stageImages,
        IHttpContextAccessor http,
        ILogger<ProductionStageScheduleService>? logger = null,
        IConfiguration? configuration = null)
    {
        _dbFactory = dbFactory;
        _penalties = penalties;
        _notify = notify;
        _stageImages = stageImages;
        _http = http;
        _logger = logger;
        _logTimings = configuration?.GetValue<bool>("Performance:LogTimings") == true;
    }

    // إعدادات كتالوج المراحل لصاحب النظام فقط — بوابة الخدمة نفسها،
    // لا الواجهة وحدها.
    private bool IsAdmin => _http.HttpContext?.User?.IsInRole(SystemRoles.Admin) == true;

    public async Task<bool> ReadyAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await ColumnReadyAsync(db, "ProductionStages", "Penalty1At")
            && await ColumnReadyAsync(db, "ProductionPlanMeetings", "MeetingAt");
    }

    public async Task<List<ProductionCarpentryType>> TypesAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionCarpentryTypes")) return new();
        return await db.ProductionCarpentryTypes.AsNoTracking().OrderBy(t => t.TypeName).ToListAsync();
    }

    public async Task<(bool Ok, string Message)> SaveTypeDaysAsync(string typeCode, int days, string username)
    {
        if (days <= 0) return (false, "عدد الأيام لازم يكون أكبر من صفر.");
        if (typeCode is not (BedroomDining or Salon)) return (false, "نوع النجارة غير معروف.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionCarpentryTypes"))
            return (false, "إعدادات مراحل الإنتاج غير متاحة حاليًا. تواصل مع مدير النظام.");
        var row = await db.ProductionCarpentryTypes.FirstOrDefaultAsync(t => t.TypeCode == typeCode);
        if (row == null) return (false, "نوع النجارة غير موجود.");
        row.DefaultDays = days;
        row.UpdatedBy = username;
        row.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return (true, "تم حفظ مدة النوع.");
    }

    public static string SubStageName(string typeCode) =>
        typeCode == BedroomDining ? "نوم وسفرة" : typeCode == Salon ? "صالونات وأنتريهات" : typeCode;

    public async Task<List<ProductionCarpentrySubStage>> SubStagesAsync(int stageId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionCarpentrySubStages")) return new();
        return await db.ProductionCarpentrySubStages.AsNoTracking()
            .Where(s => s.StageId == stageId).ToListAsync();
    }

    // حفظ تواريخ فرعية نجارة: أي تتابع أو تداخل أو فرعية واحدة جائز،
    // والشرط الصلب الوحيد ألا تتجاوز الفرعية نافذة النجارة الأساسية.
    public async Task<(bool Ok, string Message)> SaveSubStageAsync(
        int stageId, string typeCode, DateTime? start, DateTime? end, string username)
    {
        if (typeCode is not (BedroomDining or Salon)) return (false, "فرعية النجارة غير معروفة.");
        var name = SubStageName(typeCode);
        if (start.HasValue != end.HasValue)
            return (false, $"فرعية «{name}»: حدّد تاريخي البداية والنهاية معًا، أو اتركهما فارغين.");
        if (start.HasValue && end!.Value.Date < start.Value.Date)
            return (false, $"فرعية «{name}»: تاريخ النهاية قبل تاريخ البداية.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionCarpentrySubStages"))
            return (false, "مراحل النجارة الفرعية غير متاحة حاليًا. تواصل مع مدير النظام.");
        var stage = await db.ProductionStages.AsNoTracking().FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return (false, "مرحلة النجارة غير موجودة.");
        if (start.HasValue)
        {
            if (!stage.PlannedStart.HasValue || !stage.PlannedEnd.HasValue)
                return (false, "حدّد تاريخي بداية ونهاية مرحلة النجارة الأساسية أولًا، ثم تواريخ فرعيتها.");
            if (start.Value.Date < stage.PlannedStart.Value.Date || end!.Value.Date > stage.PlannedEnd.Value.Date)
                return (false, $"فرعية «{name}» خارج مدة النجارة الأساسية: النجارة من {stage.PlannedStart.Value:yyyy/MM/dd} إلى {stage.PlannedEnd.Value:yyyy/MM/dd} ({stage.DurationDays} يوم)، والفرعية يجب أن تقع داخلها بالكامل.");
        }
        var row = await db.ProductionCarpentrySubStages
            .FirstOrDefaultAsync(s => s.StageId == stageId && s.TypeCode == typeCode);
        if (row == null)
        {
            row = new ProductionCarpentrySubStage { StageId = stageId, TypeCode = typeCode };
            db.ProductionCarpentrySubStages.Add(row);
        }
        row.PlannedStart = start?.Date;
        row.PlannedEnd = end?.Date;
        row.UpdatedBy = username;
        row.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return (true, start.HasValue
            ? $"حُفظت فرعية «{name}» من {start.Value:yyyy/MM/dd} إلى {end!.Value:yyyy/MM/dd} داخل مدة النجارة."
            : $"أُلغيت تواريخ فرعية «{name}».");
    }

    public async Task<bool> StageNamesReadyAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await TableReadyAsync(db, "ProductionStageNames");
    }

    public async Task<List<StageNameRow>> StageNamesAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames")) return new();
        var extended = await ColumnReadyAsync(db, "ProductionStageNames", "StandardDays")
            && await ColumnReadyAsync(db, "ProductionStageNames", "SortOrder");
        var responsibleReady = await ColumnReadyAsync(db, "ProductionStageNames", "DefaultResponsibleEmployeeId");
        var qualityReady = await ColumnReadyAsync(db, "ProductionStageNames", "DefaultQualityEmployeeId");
        var rows = new List<StageNameRow>();
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText =
                "SELECT Id, Name, "
                + (extended ? "StandardDays, SortOrder" : "CAST(NULL AS INT), CAST(NULL AS INT)")
                + ", " + (responsibleReady ? "DefaultResponsibleEmployeeId" : "CAST(NULL AS INT)")
                + ", " + (qualityReady ? "DefaultQualityEmployeeId" : "CAST(NULL AS INT)")
                + " FROM dbo.ProductionStageNames ORDER BY "
                + (extended ? "CASE WHEN SortOrder IS NULL THEN 1 ELSE 0 END, SortOrder, Name" : "Name");
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var row = new StageNameRow { Id = reader.GetInt32(0), Name = reader.GetString(1) };
                if (extended)
                {
                    row.StandardDays = reader.IsDBNull(2) ? null : reader.GetInt32(2);
                    row.SortOrder = reader.IsDBNull(3) ? null : reader.GetInt32(3);
                }
                if (responsibleReady)
                    row.DefaultResponsibleEmployeeId = reader.IsDBNull(4) ? null : reader.GetInt32(4);
                if (qualityReady)
                    row.DefaultQualityEmployeeId = reader.IsDBNull(5) ? null : reader.GetInt32(5);
                rows.Add(row);
            }
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
        return rows;
    }

    public async Task<(bool Ok, string Message)> SaveStageNameStandardDaysAsync(int id, int? days)
    {
        if (!IsAdmin) return (false, "إدارة المراحل لصاحب النظام فقط.");
        if (id <= 0) return (false, "الاسم غير موجود في القائمة.");
        if (days is < 0) return (false, "الحد الأقصى للمرحلة لا يكون سالبًا.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames")) return (false, "إعدادات أسماء المراحل غير متاحة حاليًا. تواصل مع مدير النظام.");
        if (!await ColumnReadyAsync(db, "ProductionStageNames", "StandardDays"))
            return (false, "إعدادات مدد المراحل وترتيبها غير متاحة حاليًا. تواصل مع مدير النظام.");
        await ExecAsync(db, "UPDATE dbo.ProductionStageNames SET StandardDays = @days WHERE Id = @id",
            ("@days", (object?)days ?? DBNull.Value), ("@id", id));
        return (true, days is > 0 ? "تم حفظ الحد الأقصى للمرحلة." : "أُزيل الحد الأقصى؛ لا تنبيه تجاوز لهذه المرحلة.");
    }

    public async Task<(bool Ok, string Message)> SaveStageNameSortOrderAsync(int id, int? sortOrder)
    {
        if (!IsAdmin) return (false, "إدارة المراحل لصاحب النظام فقط.");
        if (id <= 0) return (false, "الاسم غير موجود في القائمة.");
        if (sortOrder is < 0) return (false, "ترتيب المرحلة لا يكون سالبًا.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames")) return (false, "إعدادات أسماء المراحل غير متاحة حاليًا. تواصل مع مدير النظام.");
        if (!await ColumnReadyAsync(db, "ProductionStageNames", "SortOrder"))
            return (false, "إعدادات مدد المراحل وترتيبها غير متاحة حاليًا. تواصل مع مدير النظام.");
        await ExecAsync(db, "UPDATE dbo.ProductionStageNames SET SortOrder = @sort WHERE Id = @id",
            ("@sort", (object?)sortOrder ?? DBNull.Value), ("@id", id));
        return (true, sortOrder.HasValue ? "تم حفظ ترتيب المرحلة." : "أُزيل ترتيب المرحلة؛ تنزل بعد المراحل المرتبة.");
    }

    public async Task<(bool Ok, string Message)> SaveStageNameDefaultResponsibleAsync(int id, int? employeeId)
    {
        if (!IsAdmin) return (false, "إدارة المراحل لصاحب النظام فقط.");
        if (id <= 0) return (false, "الاسم غير موجود في القائمة.");
        if (employeeId is <= 0) employeeId = null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames")) return (false, "إعدادات أسماء المراحل غير متاحة حاليًا. تواصل مع مدير النظام.");
        if (!await ColumnReadyAsync(db, "ProductionStageNames", "DefaultResponsibleEmployeeId"))
            return (false, "إعداد المسؤول الافتراضي للمرحلة غير متاح حاليًا. تواصل مع مدير النظام.");
        await ExecAsync(db, "UPDATE dbo.ProductionStageNames SET DefaultResponsibleEmployeeId = @employee WHERE Id = @id",
            ("@employee", (object?)employeeId ?? DBNull.Value), ("@id", id));
        return (true, employeeId.HasValue ? "تم حفظ المسؤول الافتراضي." : "أُزيل المسؤول الافتراضي؛ تُضاف المرحلة غير مسندة.");
    }

    public async Task<(bool Ok, string Message)> SaveStageNameDefaultQualityAsync(int id, int? employeeId)
    {
        if (!IsAdmin) return (false, "إدارة المراحل لصاحب النظام فقط.");
        if (id <= 0) return (false, "الاسم غير موجود في القائمة.");
        if (employeeId is <= 0) employeeId = null;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames")) return (false, "إعدادات أسماء المراحل غير متاحة حاليًا. تواصل مع مدير النظام.");
        if (!await ColumnReadyAsync(db, "ProductionStageNames", "DefaultQualityEmployeeId"))
            return (false, "إعداد مسؤول الجودة الافتراضي للمرحلة غير متاح حاليًا. تواصل مع مدير النظام.");
        await ExecAsync(db, "UPDATE dbo.ProductionStageNames SET DefaultQualityEmployeeId = @employee WHERE Id = @id",
            ("@employee", (object?)employeeId ?? DBNull.Value), ("@id", id));
        return (true, employeeId.HasValue ? "تم حفظ مسؤول الجودة الافتراضي." : "أُزيل مسؤول الجودة الافتراضي؛ تُضاف المرحلة بلا مسؤول جودة.");
    }

    public async Task<(bool Ok, string Message)> AddStageNameAsync(string? name)
    {
        var clean = name?.Trim() ?? "";
        if (clean.Length == 0) return (false, "اكتب اسم المرحلة أولًا.");
        if (clean.Length > 120) return (false, "اسم المرحلة أطول من 120 حرفًا.");
        if (string.Equals(clean, "نجارة", StringComparison.Ordinal))
            return (false, "اسم «نجارة» محجوز لمرحلة النجارة: تُضاف من أول قائمة الإضافة مباشرة، ولا يدخل قائمة الأسماء.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames"))
            return (false, "إعدادات أسماء المراحل غير متاحة حاليًا. تواصل مع مدير النظام.");
        var exists = await ScalarIntAsync(db,
            "SELECT COUNT(*) FROM dbo.ProductionStageNames WHERE Name = @name", ("@name", clean));
        if (exists > 0) return (false, "هذا الاسم موجود في القائمة بالفعل.");
        try
        {
            await ExecAsync(db, "INSERT INTO dbo.ProductionStageNames (Name) VALUES (@name)", ("@name", clean));
        }
        catch (Exception ex) when (IsDuplicateNameError(ex))
        {
            return (false, "هذا الاسم موجود في القائمة بالفعل.");
        }
        return (true, "تمت إضافة الاسم إلى قائمة أسماء المراحل.");
    }

    public async Task<(bool Ok, string Message)> RenameStageNameAsync(int id, string? name)
    {
        var clean = name?.Trim() ?? "";
        if (id <= 0) return (false, "الاسم غير موجود.");
        if (clean.Length == 0) return (false, "اكتب اسم المرحلة أولًا.");
        if (clean.Length > 120) return (false, "اسم المرحلة أطول من 120 حرفًا.");
        if (string.Equals(clean, "نجارة", StringComparison.Ordinal))
            return (false, "اسم «نجارة» محجوز لمرحلة النجارة: تُضاف من أول قائمة الإضافة مباشرة، ولا يدخل قائمة الأسماء.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames"))
            return (false, "إعدادات أسماء المراحل غير متاحة حاليًا. تواصل مع مدير النظام.");
        var exists = await ScalarIntAsync(db,
            "SELECT COUNT(*) FROM dbo.ProductionStageNames WHERE Name = @name AND Id <> @id",
            ("@name", clean), ("@id", id));
        if (exists > 0) return (false, "هذا الاسم موجود في القائمة بالفعل.");
        try
        {
            var changed = await ExecAsync(db,
                "UPDATE dbo.ProductionStageNames SET Name = @name WHERE Id = @id",
                ("@name", clean), ("@id", id));
            if (changed == 0) return (false, "الاسم غير موجود.");
        }
        catch (Exception ex) when (IsDuplicateNameError(ex))
        {
            return (false, "هذا الاسم موجود في القائمة بالفعل.");
        }
        return (true, "تم تعديل الاسم. المراحل المسجلة سابقًا تحتفظ باسمها كما هو.");
    }

    public async Task<(bool Ok, string Message)> DeleteStageNameAsync(int id)
    {
        if (id <= 0) return (false, "الاسم غير موجود.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageNames"))
            return (false, "إعدادات أسماء المراحل غير متاحة حاليًا. تواصل مع مدير النظام.");
        var changed = await ExecAsync(db,
            "DELETE FROM dbo.ProductionStageNames WHERE Id = @id", ("@id", id));
        return changed == 0
            ? (false, "الاسم غير موجود.")
            : (true, "تم حذف الاسم من القائمة. المراحل المسجلة سابقًا تحتفظ باسمها كما هو.");
    }

    private static bool IsDuplicateNameError(Exception ex) =>
        ex.ToString().Contains("2601") || ex.ToString().Contains("2627")
        || ex.ToString().Contains("UNIQUE", StringComparison.OrdinalIgnoreCase);

    private static async Task<int> ScalarIntAsync(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
            {
                var p = cmd.CreateParameter();
                p.ParameterName = parameter.Name;
                p.Value = parameter.Value;
                cmd.Parameters.Add(p);
            }
            var value = await cmd.ExecuteScalarAsync();
            return value == null || value is DBNull ? 0 : Convert.ToInt32(value);
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
    }

    public async Task<List<ProductionCarpentryLine>> LinesAsync(int stageId)
    {
        if (stageId <= 0) return new();
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionCarpentryLines")) return new();
        return await db.ProductionCarpentryLines.AsNoTracking().Where(l => l.StageId == stageId).ToListAsync();
    }

    public async Task<Dictionary<int, List<ProductionCarpentryLineComponent>>> LineComponentsAsync(int stageId)
    {
        var result = new Dictionary<int, List<ProductionCarpentryLineComponent>>();
        if (stageId <= 0) return result;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionCarpentryLineComponents")) return result;
        if (!await TableReadyAsync(db, "ProductionCarpentryLines")) return result;
        var lineIds = await db.ProductionCarpentryLines.AsNoTracking()
            .Where(l => l.StageId == stageId).Select(l => l.LineId).ToListAsync();
        if (lineIds.Count == 0) return result;
        var rows = await db.ProductionCarpentryLineComponents.AsNoTracking()
            .Where(c => lineIds.Contains(c.LineId)).ToListAsync();
        foreach (var group in rows.GroupBy(c => c.LineId))
            result[group.Key] = group.ToList();
        return result;
    }

    public async Task<List<ProductionCarpentryLineComponent>> ProductComponentsAsync(int productId)
    {
        if (productId <= 0) return new();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var rows = await db.ProductComponents.AsNoTracking()
            .Where(c => c.ProductId == productId && c.ComponentId > 0)
            .OrderBy(c => c.ComponentId)
            .ToListAsync();
        // One row per component: duplicate ProductComponents rows for the same
        // ComponentId made every duplicate appear chosen when one was picked.
        // The component travels with its full quantity, so quantities are summed.
        return rows.GroupBy(c => c.ComponentId).Select(g => new ProductionCarpentryLineComponent
        {
            LineId = 0,
            ComponentId = g.Key,
            ComponentName = g.First().ComponentName ?? "",
            Quantity = g.Sum(c => c.Quantity <= 0 ? 1 : c.Quantity)
        }).ToList();
    }

    public async Task<List<CarpentryOverlap>> OverlapsAsync(int orderId, DateTime start, DateTime end)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnReadyAsync(db, "ProductionStages", "StageKind")) return new();
        var rows = await (
            from stage in db.ProductionStages.AsNoTracking()
            join plan in db.ProductionPlans.AsNoTracking() on stage.PlanId equals plan.PlanId
            join order in db.ExecutionOrders.AsNoTracking() on plan.ExecutionOrderId equals order.ExecutionOrderId
            join invoice in db.Transactions.AsNoTracking() on order.TransactionId equals invoice.TransactionId
            join party in db.Parties.AsNoTracking() on invoice.PartyId equals party.PartyId
            where plan.ExecutionOrderId != orderId
                && stage.PlannedStart != null
                && stage.PlannedEnd != null
                && (stage.StageKind == "Carpentry" || stage.StageName == "نجارة")
                && start.Date <= stage.PlannedEnd.Value.Date
                && end.Date >= stage.PlannedStart.Value.Date
            select new CarpentryOverlap
            {
                OrderId = plan.ExecutionOrderId,
                Number = "EXE-" + plan.ExecutionOrderId.ToString("D5"),
                Customer = party.PartyName ?? "عميل",
                Start = stage.PlannedStart!.Value,
                End = stage.PlannedEnd!.Value,
                Started = stage.Status == "Started" || stage.ActualStart != null
            }).ToListAsync();
        return rows.GroupBy(r => r.OrderId).Select(g => g.First()).OrderBy(r => r.End).ToList();
    }

    // طريقة بدء المرحلة (Manual/After/With) ومرحلتها المرجعية.
    // قراءة وكتابة خام خلف حارس الأعمدة: قبل تشغيل السكربت تبقى كل
    // المراحل يدوية ولا ينكسر تحميل الصفحة.
    public async Task<Dictionary<int, StageStartMode>> StartModesAsync(int planId)
    {
        var result = new Dictionary<int, StageStartMode>();
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnReadyAsync(db, "ProductionStages", "StartMode")
            || !await ColumnReadyAsync(db, "ProductionStages", "StartRefStageId"))
            return result;
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT StageId, StartMode, StartRefStageId FROM dbo.ProductionStages WHERE PlanId = @planId AND StartMode IS NOT NULL";
            var parameter = cmd.CreateParameter();
            parameter.ParameterName = "@planId";
            parameter.Value = planId;
            cmd.Parameters.Add(parameter);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                result[reader.GetInt32(0)] = new StageStartMode
                {
                    Mode = reader.IsDBNull(1) ? "Manual" : reader.GetString(1),
                    RefStageId = reader.IsDBNull(2) ? null : reader.GetInt32(2)
                };
            }
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
        return result;
    }

    public async Task<(bool Ok, string Message)> SaveStartModeAsync(int stageId, string mode, int? refStageId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnReadyAsync(db, "ProductionStages", "StartMode")
            || !await ColumnReadyAsync(db, "ProductionStages", "StartRefStageId"))
            return mode == "Manual"
                ? (true, "")
                : (false, "طرق بدء المرحلة المرتبطة بمرحلة أخرى غير متاحة حاليًا. تواصل مع مدير النظام.");
        await ExecAsync(db,
            "UPDATE dbo.ProductionStages SET StartMode = @mode, StartRefStageId = @ref WHERE StageId = @id",
            ("@mode", mode == "Manual" ? DBNull.Value : mode),
            ("@ref", mode == "Manual" || refStageId is not > 0 ? DBNull.Value : refStageId.Value),
            ("@id", stageId));
        return (true, "");
    }


    /// <summary>
    /// بوابة بدء المرحلة على الخادم ببيانات طازجة من قاعدة البيانات:
    /// لا تبدأ مرحلة قبل انتهاء سابقاتها واكتمال اعتماداتها
    /// (ProductionStageStatusRules.StartBlockReason). تُستدعى قبل أي
    /// كتابة «Started» حتى لو أظهرت الواجهة زر البدء ببيانات قديمة.
    /// </summary>
    public async Task<(bool Ok, string Message)> StartGateAsync(int stageId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.AsNoTracking()
            .FirstOrDefaultAsync(x => x.StageId == stageId);
        if (stage == null) return (false, "المرحلة غير موجودة.");
        var plan = await db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PlanId == stage.PlanId);
        var isMaintenance = plan?.PlanKind == MaintenanceStagePlanService.KindMaintenance;
        var stages = await db.ProductionStages.AsNoTracking()
            .Where(x => x.PlanId == stage.PlanId).ToListAsync();
        var ids = stages.Select(x => x.StageId).ToList();
        var dependencies = (await db.ProductionStageDependencies.AsNoTracking()
                .Where(d => ids.Contains(d.StageId)).ToListAsync())
            .GroupBy(d => d.StageId)
            .ToDictionary(g => g.Key, g => g.Select(d => d.DependsOnStageId).ToList());
        var modes = (await StartModesAsync(stage.PlanId))
            .ToDictionary(kv => kv.Key, kv => (kv.Value.Mode, kv.Value.RefStageId));
        var reason = ProductionStageStatusRules.StartBlockReason(
            stage, stages, dependencies, modes, isMaintenance);
        return reason == null ? (true, "") : (false, reason);
    }

    // نجارة شغالة فعلًا لأمر آخر الآن (بدأت ولم تنتهِ)، للتحذير فقط.
    public async Task<List<CarpentryOverlap>> RunningCarpentryAsync(int orderId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnReadyAsync(db, "ProductionStages", "StageKind")) return new();
        var rows = await (
            from stage in db.ProductionStages.AsNoTracking()
            join plan in db.ProductionPlans.AsNoTracking() on stage.PlanId equals plan.PlanId
            join order in db.ExecutionOrders.AsNoTracking() on plan.ExecutionOrderId equals order.ExecutionOrderId
            join invoice in db.Transactions.AsNoTracking() on order.TransactionId equals invoice.TransactionId
            join party in db.Parties.AsNoTracking() on invoice.PartyId equals party.PartyId
            where plan.ExecutionOrderId != orderId
                && (stage.StageKind == "Carpentry" || stage.StageName == "نجارة")
                && stage.Status == "Started"
                && stage.ActualEnd == null
            select new CarpentryOverlap
            {
                OrderId = plan.ExecutionOrderId,
                Number = "EXE-" + plan.ExecutionOrderId.ToString("D5"),
                Customer = party.PartyName ?? "عميل",
                Start = stage.ActualStart ?? stage.PlannedStart ?? DateTime.Today,
                End = stage.PlannedEnd ?? DateTime.Today,
                Started = true
            }).ToListAsync();
        return rows.GroupBy(r => r.OrderId).Select(g => g.First()).OrderBy(r => r.End).ToList();
    }

    public async Task<(bool Ok, string Message)> SaveLineAsync(int stageId, int productId, string productName, string typeCode, int? overrideDays, bool canOverride, string username, IReadOnlyList<ProductionCarpentryLineComponent>? components = null)
    {
        if (stageId <= 0 || productId <= 0 || string.IsNullOrWhiteSpace(productName))
            return (false, "اختر المنتج ونوع النجارة.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionCarpentryLines"))
            return (false, "إعدادات مراحل الإنتاج غير متاحة حاليًا. تواصل مع مدير النظام.");
        if (components != null && !await TableReadyAsync(db, "ProductionCarpentryLineComponents"))
            return (false, "مكونات بنود النجارة غير متاحة حاليًا. تواصل مع مدير النظام.");
        var type = await db.ProductionCarpentryTypes.AsNoTracking().FirstOrDefaultAsync(t => t.TypeCode == typeCode);
        if (type == null) return (false, "نوع النجارة غير معروف.");
        var days = canOverride && overrideDays is > 0 ? overrideDays.Value : type.DefaultDays;
        if (days is not > 0) return (false, "حدد أيام النوع أولًا من صلاحية الأدمن أو مدير المصنع.");
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return (false, "مرحلة النجارة غير موجودة.");
        var line = await db.ProductionCarpentryLines.FirstOrDefaultAsync(l => l.StageId == stageId && l.ProductId == productId && l.TypeCode == typeCode);
        if (line == null)
        {
            line = new ProductionCarpentryLine { StageId = stageId, ProductId = productId };
            db.ProductionCarpentryLines.Add(line);
        }
        line.ProductName = productName.Trim();
        line.TypeCode = typeCode;
        line.DurationDays = days.Value;
        var oldEnd = stage.PlannedEnd;
        var lines = await db.ProductionCarpentryLines.Where(l => l.StageId == stageId).ToListAsync();
        if (lines.All(l => !(l.ProductId == productId && l.TypeCode == typeCode))) lines.Add(line);
        ApplyLineWindow(stage, lines);
        var shift = await ShiftFollowersAsync(db, stage, stage.PlannedStart, oldEnd);
        if (components != null)
        {
            if (line.LineId == 0) await db.SaveChangesAsync();
            var previous = await db.ProductionCarpentryLineComponents.Where(c => c.LineId == line.LineId).ToListAsync();
            db.ProductionCarpentryLineComponents.RemoveRange(previous);
            var pickedIds = components.Select(c => c.ComponentId).Distinct().ToList();
            if (pickedIds.Count > 0)
            {
                var otherLineIds = await db.ProductionCarpentryLines
                    .Where(l => l.StageId == stageId && l.ProductId == productId && l.LineId != line.LineId)
                    .Select(l => l.LineId).ToListAsync();
                if (otherLineIds.Count > 0)
                {
                    var otherRows = await db.ProductionCarpentryLineComponents
                        .Where(c => otherLineIds.Contains(c.LineId)).ToListAsync();
                    var moved = otherRows.Where(c => pickedIds.Contains(c.ComponentId)).ToList();
                    db.ProductionCarpentryLineComponents.RemoveRange(moved);
                    var emptiedLineIds = otherLineIds
                        .Where(id => otherRows.Any(c => c.LineId == id)
                            && otherRows.Where(c => c.LineId == id).All(c => pickedIds.Contains(c.ComponentId)))
                        .ToList();
                    if (emptiedLineIds.Count > 0)
                    {
                        var emptiedLines = await db.ProductionCarpentryLines
                            .Where(l => emptiedLineIds.Contains(l.LineId)).ToListAsync();
                        db.ProductionCarpentryLines.RemoveRange(emptiedLines);
                    }
                }
            }
            foreach (var row in components)
            {
                db.ProductionCarpentryLineComponents.Add(new ProductionCarpentryLineComponent
                {
                    LineId = line.LineId,
                    ComponentId = row.ComponentId,
                    ComponentName = row.ComponentName ?? "",
                    Quantity = row.Quantity <= 0 ? 1 : row.Quantity
                });
            }
        }
        await db.SaveChangesAsync();
        return (true, shift ?? "تم حفظ صف النجارة. الصفوف تشتغل مع بعض.");
    }

    public async Task<(bool Ok, string Message)> RemoveLineAsync(int lineId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var line = await db.ProductionCarpentryLines.FirstOrDefaultAsync(l => l.LineId == lineId);
        if (line == null) return (false, "الصف غير موجود.");
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == line.StageId);
        var oldEnd = stage?.PlannedEnd;
        if (await TableReadyAsync(db, "ProductionCarpentryLineComponents"))
        {
            var lineComponents = await db.ProductionCarpentryLineComponents.Where(c => c.LineId == lineId).ToListAsync();
            db.ProductionCarpentryLineComponents.RemoveRange(lineComponents);
        }
        db.ProductionCarpentryLines.Remove(line);
        await db.SaveChangesAsync();
        if (stage != null)
        {
            var lines = await db.ProductionCarpentryLines.Where(l => l.StageId == stage.StageId).ToListAsync();
            ApplyLineWindow(stage, lines);
            var shift = await ShiftFollowersAsync(db, stage, stage.PlannedStart, oldEnd);
            await db.SaveChangesAsync();
            return (true, shift ?? "تم حذف الصف.");
        }
        return (true, "تم حذف الصف.");
    }

    public async Task<string?> ReconcileCarpentryAsync(int stageId, DateTime? oldEnd, string? choice, string? note, string username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return null;
        if (await TableReadyAsync(db, "ProductionCarpentryLines"))
        {
            var lines = await db.ProductionCarpentryLines.Where(l => l.StageId == stageId).ToListAsync();
            if (lines.Count > 0)
                ApplyLineWindow(stage, lines);
        }
        if (!string.IsNullOrWhiteSpace(choice))
        {
            stage.OverlapChoice = choice;
            stage.OverlapChosenBy = username;
            stage.OverlapChosenAt = DateTime.Now;
            stage.OverlapNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        }
        var shift = await ShiftFollowersAsync(db, stage, stage.PlannedStart, oldEnd);
        await db.SaveChangesAsync();
        return shift;
    }


    // عند اكتمال اعتمادات مرحلة: إشعار مسؤول المرحلة التالية بالبدء.
    // التالية = التابعة بالاعتماد أو التالية في الترتيب، ما لم تبدأ بعد.
    // يُستدعى بعد كل اعتماد، ولا يرسل إلا عند اكتمال الاعتمادات كلها
    // (أي مرة واحدة عند الاعتماد الأخير، ويتكرر فقط إن رُجعت المرحلة
    // للشغل ثم اكتملت من جديد).
    public async Task NotifyNextStageResponsibleAsync(int stageId, string actor, bool isMaintenance = false)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var stage = await db.ProductionStages.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StageId == stageId);
            if (stage == null || !ProductionStageStatusRules.IsFullyApproved(stage, isMaintenance)) return;
            var stages = await db.ProductionStages.AsNoTracking()
                .Where(s => s.PlanId == stage.PlanId).OrderBy(s => s.SortOrder).ToListAsync();
            var stageIds = stages.Select(s => s.StageId).ToList();
            var deps = await db.ProductionStageDependencies.AsNoTracking()
                .Where(d => stageIds.Contains(d.StageId)).ToListAsync();
            var nextIds = deps.Where(d => d.DependsOnStageId == stageId).Select(d => d.StageId).ToHashSet();
            var nextByOrder = stages.FirstOrDefault(s => s.SortOrder > stage.SortOrder
                && s.Status == "Pending" && !s.ActualStart.HasValue);
            if (nextByOrder != null) nextIds.Add(nextByOrder.StageId);
            var nextStages = stages.Where(s => nextIds.Contains(s.StageId)
                && s.Status == "Pending" && !s.ActualStart.HasValue).ToList();
            if (nextStages.Count == 0) return;

            var plan = await db.ProductionPlans.AsNoTracking()
                .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId);
            var customer = await ClientNameAsync(db, plan);
            var form = isMaintenance ? "factory/maintenance-plans" : "factory/production-plans";
            int? relatedId = isMaintenance ? stage.PlanId : plan?.ExecutionOrderId;
            var table = isMaintenance ? "ProductionPlans" : "ExecutionOrders";

            foreach (var next in nextStages)
            {
                var dates = next.PlannedStart.HasValue && next.PlannedEnd.HasValue
                    ? $" مواعيدها المخططة {next.PlannedStart:yyyy/MM/dd}–{next.PlannedEnd:yyyy/MM/dd}."
                    : " حدّد مواعيدها قبل البدء.";
                var message = $"العميل {customer}: انتهت مرحلة {stage.StageName} واكتملت اعتماداتها. "
                    + $"ابدأ مرحلة {next.StageName} التالية.{dates}";
                foreach (var userId in new[] { next.WorkerUserId, next.QualityUserId }
                             .Where(id => id is > 0).Select(id => id!.Value).Distinct())
                {
                    var username = await db.Users.AsNoTracking()
                        .Where(u => u.UserId == userId).Select(u => u.Username).FirstOrDefaultAsync();
                    if (!string.IsNullOrWhiteSpace(username)
                        && !string.Equals(username, actor, StringComparison.OrdinalIgnoreCase))
                        await _notify.AddAsync("بدء المرحلة التالية", message, username, actor,
                            form, table, relatedId);
                }
            }
        }
        catch
        {
            // الإشعار لا يُفشل الاعتماد نفسه.
        }
    }

    private static async Task<string> ClientNameAsync(db24804Context db, ProductionPlan? plan)
    {
        if (plan == null || plan.ExecutionOrderId <= 0) return "الصيانة";
        var name = await (
            from order in db.ExecutionOrders.AsNoTracking()
            join invoice in db.Transactions.AsNoTracking() on order.TransactionId equals invoice.TransactionId
            join party in db.Parties.AsNoTracking() on invoice.PartyId equals party.PartyId
            where order.ExecutionOrderId == plan.ExecutionOrderId
            select party.PartyName).FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(name) ? "العميل" : name;
    }

    // تحريك المراحل التالية عند تغيير تاريخ مرحلة لا يحدث صامتًا:
    // الاختيار الصريح وحده يقرر تحريك الكل أو مراحل محددة أو لا شيء.
    // التالية في الترتيب أو التابعة بالاعتماد، ما لم تبدأ، تُزاح
    // بنفس فرق نهاية المرحلة المعدّلة مع حفظ مدتها، ويُسجل التحريك
    // في سجل تعديلاتها ويُشعر مسؤولها ومسؤول جودتها بالقديم والجديد
    // والسبب. غير المختارة تُشعر أيضًا بأن مواعيدها لم تتغير.
    public async Task<string?> ShiftSubsequentStagesAsync(
        int stageId, DateTime? oldStart, DateTime? oldEnd, string username,
        string moveMode = "None", IReadOnlyCollection<int>? selectedStageIds = null,
        string? reason = null)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId);
        if (stage == null) return null;
        var note = await ShiftFollowersAsync(db, stage, oldStart, oldEnd, username,
            moveMode, selectedStageIds, reason);
        await db.SaveChangesAsync();
        return note;
    }

    // اسم الفرع الطالب لطلبات الفروع الداخلية بدل اسم «المصنع» في الإشعارات والمتابعة.
    // مصدر الفرع الوحيد فرع الأمر الداخلي نفسه.
    private static Task<Dictionary<int, string>> InternalBranchNamesAsync(
        db24804Context db, IReadOnlyCollection<int> transactionIds) =>
        InternalBranchOrderService.DisplayNamesAsync(db, transactionIds);

    public async Task RunDueAsync(DateTime now)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var rowCount = 0;
        try
        {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnReadyAsync(db, "ProductionStages", "Penalty1At")) return;
        var rows = await (
            from stage in db.ProductionStages.AsNoTracking()
            join plan in db.ProductionPlans.AsNoTracking() on stage.PlanId equals plan.PlanId
            join order in db.ExecutionOrders.AsNoTracking() on plan.ExecutionOrderId equals order.ExecutionOrderId
            join invoice in db.Transactions.AsNoTracking() on order.TransactionId equals invoice.TransactionId
            join party in db.Parties.AsNoTracking() on invoice.PartyId equals party.PartyId
            where stage.PlannedEnd != null
                // نافذة ذات صلة فقط: منتهية في موعدها لا تحتاج ساعة،
                // والمستقبلية البعيدة التي لم تبدأ لا تنبيه لها بعد.
                && (stage.ActualEnd == null || stage.ActualEnd.Value.Date > stage.PlannedEnd.Value.Date)
                && (stage.PlannedEnd.Value.Date <= now.Date.AddDays(2)
                    || (stage.PlannedStart != null && stage.PlannedStart.Value.Date <= now.Date))
                && plan.Status == "Saved"
                && order.Status == "Approved"
                && (invoice.TransactionType == TransactionTypes.Sale
                    || (invoice.TransactionType == TransactionTypes.Purchase
                        && invoice.PartyId == SystemConstants.DefaultSupplierId
                        && invoice.ReferenceType == "PurchaseInvoice"))
                && invoice.InvoiceStatus != InvoiceStatuses.Cancelled
            select new DueStage
            {
                StageId = stage.StageId,
                PlanId = stage.PlanId,
                OrderId = plan.ExecutionOrderId,
                PartyId = party.PartyId,
                TransactionId = invoice.TransactionId,
                IsInternal = invoice.TransactionType == TransactionTypes.Purchase,
                Name = stage.StageName,
                Customer = party.PartyName ?? "عميل",
                WorkerUserId = stage.WorkerUserId,
                PlannedStart = stage.PlannedStart,
                PlannedEnd = stage.PlannedEnd!.Value,
                ActualEnd = stage.ActualEnd,
                Status = stage.Status,
                WarningAt = stage.WarningAt,
                DeadlineNoticeAt = stage.DeadlineNoticeAt,
                Penalty1At = stage.Penalty1At,
                Penalty2At = stage.Penalty2At,
                Penalty4At = stage.Penalty4At
            }).ToListAsync();
        rowCount = rows.Count;
        var internalNames = await InternalBranchNamesAsync(db,
            rows.Where(r => r.IsInternal).Select(r => r.TransactionId).Distinct().ToList());
        foreach (var row in rows.Where(r => r.IsInternal))
            if (internalNames.TryGetValue(row.TransactionId, out var internalName))
                row.Customer = internalName;
        await WarnExecutionApprovalDelayAsync(db, rows, now);
        var timelyExcuseStageIds = await TimelyExcuseStageIdsAsync(db, rows);
        foreach (var row in rows)
        {
            if (FinishedOnTime(row)) continue;
            if (timelyExcuseStageIds.Contains(row.StageId)) continue;
            var deadline = row.PlannedEnd.Date.AddDays(1);
            var span = deadline - (row.PlannedStart ?? row.PlannedEnd).Date;
            var warnAt = span.TotalHours < 48 ? (row.PlannedStart ?? row.PlannedEnd).Date : deadline.AddHours(-48);
            var number = $"EXE-{row.OrderId:D5}";
            if (row.WarningAt == null && now >= warnAt)
                await StampAsync(db, row, "WarningAt", "اقتراب نهاية المرحلة",
                    $"{number}: بقي أقل من 48 ساعة على نهاية مرحلة {row.Name} {row.CustomerLabel}، وآخر موعد للإنهاء {row.PlannedEnd:yyyy/MM/dd}. "
                    + "إن تعذر التنفيذ، قدّم طلب تعذر قبل نهاية المدة موضحًا السبب؛ طلب التعذر المقبول يوقف جزاء التأخر. "
                    + "أما انتهاء المدة دون إنهاء ودون طلب تعذر فيعني تطبيق جزاء يوم على مسؤول المرحلة، ثم جزاءات إضافية مع استمرار التأخر. "
                    + "سُجل هذا التنبيه تكليفًا من النظام في مهام مسؤول المرحلة.");
            // تكليف النظام في مهام الموظف — مرة واحدة لكل مرحلة، ويشمل
            // المراحل التي أُرسل تنبيهها قبل هذا التعديل وما زالت مفتوحة.
            if (now >= warnAt && now < deadline.AddHours(48) && row.ActualEnd == null && row.Status != "Done")
                await EnsureSystemTaskAsync(db, row, number);
            if (row.ActualEnd == null && row.Status != "Done" && row.DeadlineNoticeAt == null && now >= deadline)
                await StampAsync(db, row, "DeadlineNoticeAt", "انتهت مدة المرحلة",
                    $"{number}: انتهت مدة مرحلة {row.Name} {row.CustomerLabel} في {row.PlannedEnd:yyyy/MM/dd}، ولم يُسجل إنهاؤها ولم يوجد طلب تعذر مقبول قبل نهاية المدة. "
                    + "يُطبق جزاء يوم على مسؤول المرحلة، وإن استمر عدم التنفيذ 48 ساعة أخرى يُطبق جزاء إضافي على مسؤول المرحلة وجزاء يوم على مدير الإنتاج ومدير المصنع.");
            if (row.Penalty1At == null && now >= deadline && (row.ActualEnd == null || row.ActualEnd.Value >= deadline))
                await PenalizeAsync(db, row, "Penalty1At", 1m, deadline, onlyOpen: false);
            if (row.ActualEnd == null && row.Status != "Done")
            {
                if (row.Penalty2At == null && now >= deadline.AddHours(48))
                    await PenalizeAsync(db, row, "Penalty2At", 2m, deadline.AddHours(48), onlyOpen: true);
                if (row.Penalty4At == null && now >= deadline.AddHours(96))
                    await PenalizeAsync(db, row, "Penalty4At", 4m, deadline.AddHours(96), onlyOpen: true);
            }
        }
        }
        finally
        {
            if (_logTimings)
                _logger?.LogInformation(
                    "Performance timing {Operation} elapsedMs={ElapsedMs} rows={Rows}",
                    "production-stage-clock", stopwatch.ElapsedMilliseconds, rowCount);
        }
    }

    // تنبيه تأخر اعتماد مهندس التنفيذ: لا جزاء تلقائيًا هنا، لأن مقدار
    // جزاء الاعتماد وموعد استحقاقه غير مقررين في آلية جزاء تأخر المرحلة.
    // يصل التنبيه مرة واحدة في كل دورة إنهاء، لصاحب مقعد التنفيذ وحده،
    // عندما تكتمل اعتمادات الجودة والمديرين ويبقى اعتماده وحده مانعًا
    // لبدء المرحلة التالية بعد تجاوز نهاية المرحلة المخططة.
    private async Task WarnExecutionApprovalDelayAsync(
        db24804Context db, List<DueStage> rows, DateTime now)
    {
        var candidates = rows
            .Where(row => row.Status == "Done"
                && row.ActualEnd.HasValue
                && now.Date > row.PlannedEnd.Date)
            .ToList();
        if (candidates.Count == 0) return;
        if (!await ColumnReadyAsync(db, "ProductionStages", "ProductionApprovedAt")
            || !await ColumnReadyAsync(db, "ProductionStages", "FactoryApprovedAt")
            || !await ColumnReadyAsync(db, "ProductionStages", "ExecutionApprovedAt")
            || !await TableReadyAsync(db, "JobOrderEngineers"))
            return;

        var stageIds = candidates.Select(row => row.StageId).ToList();
        var approvals = await db.ProductionStages.AsNoTracking()
            .Where(stage => stageIds.Contains(stage.StageId))
            .Select(stage => new
            {
                stage.StageId,
                stage.QualityStatus,
                stage.ProductionApprovedAt,
                stage.FactoryApprovedAt,
                stage.ExecutionApprovedAt
            })
            .ToDictionaryAsync(stage => stage.StageId);
        candidates = candidates.Where(row =>
            approvals.TryGetValue(row.StageId, out var approval)
            && approval.QualityStatus == "Approved"
            && approval.ProductionApprovedAt.HasValue
            && approval.FactoryApprovedAt.HasValue
            && !approval.ExecutionApprovedAt.HasValue).ToList();
        if (candidates.Count == 0) return;

        var seats = new Dictionary<int, int>();
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
SELECT PartyId, ExecutionEmployeeId
FROM dbo.JobOrderEngineers
WHERE ExecutionEmployeeId IS NOT NULL";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                seats[reader.GetInt32(0)] = reader.GetInt32(1);
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
        // مقعد الطلب الداخلي مسند على أمره نفسه لا على عميل.
        var internalSeats = new Dictionary<int, int>();
        foreach (var row in candidates.Where(r => r.IsInternal))
        {
            var info = await InternalBranchOrderService.InfoByOrderAsync(db, row.OrderId);
            if (info?.ExecutionEmployeeId is > 0)
                internalSeats[row.OrderId] = info.ExecutionEmployeeId.Value;
        }
        if (seats.Count == 0 && internalSeats.Count == 0) return;

        var employeeIds = candidates
            .Select(row => row.IsInternal
                ? internalSeats.TryGetValue(row.OrderId, out var internalSeat) ? internalSeat : 0
                : seats.TryGetValue(row.PartyId, out var seat) ? seat : 0)
            .Where(id => id > 0)
            .Distinct()
            .ToList();
        if (employeeIds.Count == 0) return;
        var usernames = await db.Users.AsNoTracking()
            .Where(user => user.EmployeeId != null
                && employeeIds.Contains(user.EmployeeId.Value)
                && user.IsActive != false
                && user.Username != null)
            .Select(user => new { EmployeeId = user.EmployeeId!.Value, Username = user.Username! })
            .ToListAsync();
        var usernameByEmployee = usernames
            .GroupBy(user => user.EmployeeId)
            .ToDictionary(group => group.Key, group => group.First().Username);

        const string title = "تنبيه تأخر اعتماد مهندس التنفيذ";
        var candidateIds = candidates.Select(row => row.StageId).ToList();
        var sent = await db.Notifications.AsNoTracking()
            .Where(notification => notification.Title == title
                && notification.RelatedTable == "ProductionStages"
                && notification.RelatedId != null
                && candidateIds.Contains(notification.RelatedId.Value))
            .Select(notification => new
            {
                StageId = notification.RelatedId!.Value,
                notification.RecipientUser,
                notification.CreatedAt
            })
            .ToListAsync();

        foreach (var row in candidates)
        {
            var employeeId = row.IsInternal
                ? internalSeats.TryGetValue(row.OrderId, out var internalSeat) ? internalSeat : 0
                : seats.TryGetValue(row.PartyId, out var seat) ? seat : 0;
            if (employeeId <= 0
                || !usernameByEmployee.TryGetValue(employeeId, out var username))
                continue;
            var alreadySent = sent.Any(notification =>
                notification.StageId == row.StageId
                && string.Equals(notification.RecipientUser, username,
                    StringComparison.OrdinalIgnoreCase)
                && notification.CreatedAt >= row.ActualEnd!.Value);
            if (alreadySent) continue;

            var number = $"EXE-{row.OrderId:D5}";
            var message = $"{number}: مرحلة {row.Name} {row.CustomerLabel} انتهت في "
                + $"{row.ActualEnd:yyyy/MM/dd}، واكتملت اعتمادات الجودة ومدير الإنتاج ومدير المصنع. "
                + "اعتمادك وحده باقٍ، وهو يمنع بدء المرحلة التالية. "
                + "سيتم تنفيذ الجزاء عليك بسبب التأخر في الاعتماد. اعتمد المرحلة الآن.";
            await _notify.AddAsync(title, message, username, "system",
                $"factory/production-plans/{row.OrderId}", "ProductionStages", row.StageId);
        }
    }

    private static void ApplyLineWindow(ProductionStage stage, List<ProductionCarpentryLine> lines)
    {
        if (!stage.PlannedStart.HasValue || lines.Count == 0) return;
        var start = stage.PlannedStart.Value.Date;
        if (stage.DurationDays > 0)
        {
            var stageEnd = start.AddDays(stage.DurationDays - 1);
            foreach (var line in lines)
            {
                line.PlannedStart = start;
                var effectiveDays = Math.Min(Math.Max(1, line.DurationDays), stage.DurationDays);
                var lineEnd = start.AddDays(effectiveDays - 1);
                line.PlannedEnd = lineEnd > stageEnd ? stageEnd : lineEnd;
            }
            stage.PlannedEnd = stageEnd;
            return;
        }
        foreach (var line in lines)
        {
            line.PlannedStart = start;
            line.PlannedEnd = start.AddDays(Math.Max(1, line.DurationDays) - 1);
        }
        var end = lines.Max(l => l.PlannedEnd!.Value);
        stage.PlannedEnd = end;
        stage.DurationDays = (end.Date - start).Days + 1;
    }

    private async Task<string?> ShiftFollowersAsync(
        db24804Context db, ProductionStage stage, DateTime? oldStart, DateTime? oldEnd,
        string username = "system", string moveMode = "None",
        IReadOnlyCollection<int>? selectedStageIds = null, string? reason = null)
    {
        if (!stage.PlannedEnd.HasValue || !oldEnd.HasValue) return null;
        var delta = (stage.PlannedEnd.Value.Date - oldEnd.Value.Date).Days;
        if (delta == 0) return null;
        var stages = await db.ProductionStages.Where(s => s.PlanId == stage.PlanId).ToListAsync();
        var stageIds = stages.Select(s => s.StageId).ToList();
        var deps = await db.ProductionStageDependencies
            .Where(d => stageIds.Contains(d.StageId) || stageIds.Contains(d.DependsOnStageId)).ToListAsync();
        var followers = new HashSet<int>();
        var queue = new Queue<int>();
        queue.Enqueue(stage.StageId);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            foreach (var next in deps.Where(d => d.DependsOnStageId == id).Select(d => d.StageId))
                if (followers.Add(next)) queue.Enqueue(next);
        }
        // خطط مستوردة بلا روابط اعتماد ولا أنماط بدء: التالية في الترتيب
        // تُرحّل أيضًا، وإلا بقيت مرحلة لاحقة (كالدهان) قبل سابقتها
        // المعدّلة وسُجل عليها تأخير وهي لم يحن دورها.
        foreach (var later in stages.Where(s => s.SortOrder > stage.SortOrder))
            followers.Add(later.StageId);

        var plan = await db.ProductionPlans.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PlanId == stage.PlanId);
        var customer = await ClientNameAsync(db, plan);
        var selected = selectedStageIds?.ToHashSet() ?? new HashSet<int>();
        var candidates = stages.Where(s => followers.Contains(s.StageId)
                && !s.ActualStart.HasValue && s.Status is not ("Started" or "Done")
                && s.PlannedStart.HasValue && s.PlannedEnd.HasValue
                && !(oldStart.HasValue && s.PlannedStart.Value.Date < oldStart.Value.Date
                    && !deps.Any(d => d.StageId == s.StageId)))
            .OrderBy(s => s.SortOrder).ToList();
        var shifted = new List<(ProductionStage Stage, DateTime FromStart, DateTime FromEnd)>();
        foreach (var follower in candidates)
        {
            var chosen = moveMode == "All"
                || (moveMode == "Selected" && selected.Contains(follower.StageId));
            if (!chosen) continue;
            var fromStart = follower.PlannedStart.Value.Date;
            var fromEnd = follower.PlannedEnd.Value.Date;
            follower.PlannedStart = fromStart.AddDays(delta);
            follower.PlannedEnd = fromEnd.AddDays(delta);
            follower.DurationDays = (follower.PlannedEnd.Value.Date - follower.PlannedStart.Value.Date).Days + 1;
            follower.DatesSetBy = username;
            follower.DatesSetAt = DateTime.Now;
            // تنبيهات الموعد القديم لا تحجب تنبيهات الموعد الجديد؛
            // أختام الجزاء تبقى حتى لا يُجزى مرتين على المرحلة نفسها.
            follower.WarningAt = null;
            follower.DeadlineNoticeAt = null;
            db.ProductionStageDateRequests.Add(new ProductionStageDateRequest
            {
                StageId = follower.StageId,
                OldStart = fromStart,
                OldEnd = fromEnd,
                NewStart = follower.PlannedStart.Value,
                NewEnd = follower.PlannedEnd.Value,
                Reason = ($"تحريك باختيار صريح بسبب تعديل تاريخ مرحلة {stage.StageName}."
                    + (string.IsNullOrWhiteSpace(reason) ? "" : $" السبب: {reason.Trim()}"))[..Math.Min(500,
                        ($"تحريك باختيار صريح بسبب تعديل تاريخ مرحلة {stage.StageName}."
                        + (string.IsNullOrWhiteSpace(reason) ? "" : $" السبب: {reason.Trim()}")).Length)],
                RequestedBy = username,
                RequestedAt = DateTime.Now,
                Status = "Approved",
                DecidedBy = username,
                DecidedAt = DateTime.Now
            });
            shifted.Add((follower, fromStart, fromEnd));
        }
        if (candidates.Count > 0)
        {
            await db.SaveChangesAsync();
            var sourceDates = oldStart.HasValue
                ? $"من {oldStart:yyyy/MM/dd}–{oldEnd:yyyy/MM/dd} إلى {stage.PlannedStart:yyyy/MM/dd}–{stage.PlannedEnd:yyyy/MM/dd}"
                : $"إلى {stage.PlannedStart:yyyy/MM/dd}–{stage.PlannedEnd:yyyy/MM/dd}";
            var reasonText = string.IsNullOrWhiteSpace(reason) ? "" : $" السبب: {reason.Trim()}.";
            foreach (var follower in candidates)
            {
                var moved = shifted.FirstOrDefault(x => x.Stage.StageId == follower.StageId);
                var message = moved.Stage != null
                    ? $"العميل {customer}: عُدّل تاريخ مرحلة {stage.StageName} {sourceDates}، "
                        + $"وحُرّكت مرحلة {follower.StageName} من {moved.FromStart:yyyy/MM/dd}–{moved.FromEnd:yyyy/MM/dd} "
                        + $"إلى {follower.PlannedStart:yyyy/MM/dd}–{follower.PlannedEnd:yyyy/MM/dd}.{reasonText}"
                    : $"العميل {customer}: عُدّل تاريخ مرحلة {stage.StageName} {sourceDates}، "
                        + $"وبقيت مواعيد مرحلة {follower.StageName} كما هي "
                        + $"{follower.PlannedStart:yyyy/MM/dd}–{follower.PlannedEnd:yyyy/MM/dd} دون تحريك.{reasonText}";
                foreach (var userId in new[] { follower.WorkerUserId, follower.QualityUserId }
                             .Where(id => id is > 0).Select(id => id!.Value).Distinct())
                {
                    var recipient = await db.Users.AsNoTracking()
                        .Where(u => u.UserId == userId).Select(u => u.Username).FirstOrDefaultAsync();
                    if (!string.IsNullOrWhiteSpace(recipient)
                        && !string.Equals(recipient, username, StringComparison.OrdinalIgnoreCase))
                        await _notify.AddAsync("تغيير تاريخ مرحلة", message, recipient, username,
                            "factory/production-plans", "ExecutionOrders",
                            plan is { ExecutionOrderId: > 0 } ? plan.ExecutionOrderId : null);
                }
            }
        }
        var orderDue = await db.ExecutionOrders.AsNoTracking()
            .Where(o => db.ProductionPlans.Any(p => p.PlanId == stage.PlanId && p.ExecutionOrderId == o.ExecutionOrderId))
            .Select(o => (DateTime?)o.DueDate)
            .FirstOrDefaultAsync();
        var lastEnd = stages.Where(s => s.PlannedEnd.HasValue)
            .Select(s => s.PlannedEnd!.Value.Date).DefaultIfEmpty(stage.PlannedEnd.Value.Date).Max();
        if (orderDue.HasValue && lastEnd > orderDue.Value.Date)
            return $"حُرّكت {shifted.Count} مرحلة تالية بالاختيار المحدد. آخر نهاية {lastEnd:yyyy/MM/dd} تجاوزت تاريخ التنفيذ {orderDue:yyyy/MM/dd}، والتاريخ نفسه لم يتغير.";
        return candidates.Count > 0
            ? shifted.Count > 0
                ? $"حُرّكت {shifted.Count} مرحلة تالية بنفس فرق التعديل حسب الاختيار، وأُشعر مسؤولو المراحل التالية ومسؤولو جودتها."
                : "لم تُحرّك أي مرحلة تالية حسب الاختيار، وأُشعر مسؤولوها ومسؤولو جودتها ببقاء مواعيدها."
            : null;
    }

    private static bool FinishedOnTime(DueStage row) =>
        row.ActualEnd.HasValue && row.ActualEnd.Value.Date <= row.PlannedEnd.Date;

    private static async Task<HashSet<int>> TimelyExcuseStageIdsAsync(
        db24804Context db, IReadOnlyCollection<DueStage> rows)
    {
        var result = new HashSet<int>();
        if (rows.Count == 0) return result;
        var deadlines = rows.ToDictionary(r => r.StageId, r => r.PlannedEnd.Date.AddDays(1));
        foreach (var chunk in deadlines.Keys.Chunk(500))
        {
            var excuses = await db.ProductionExcuses.AsNoTracking()
                .Where(e => chunk.Contains(e.StageId) && e.Status != "Rejected")
                .Select(e => new { e.StageId, e.RequestedAt })
                .ToListAsync();
            foreach (var excuse in excuses)
                if (deadlines.TryGetValue(excuse.StageId, out var deadline)
                    && excuse.RequestedAt < deadline)
                    result.Add(excuse.StageId);
        }
        return result;
    }

    private async Task PenalizeManagersAsync(db24804Context db, DueStage row, string number)
    {
        var managers = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Role != null && u.Username != null)
            .Select(u => new { u.Username, u.Role, u.EmployeeId })
            .ToListAsync();
        var targets = managers
            .Where(u =>
            {
                var r = (u.Role ?? string.Empty).Replace(" ", string.Empty);
                return string.Equals(r, SystemRoles.ProductionManager, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(r, SystemRoles.FactoryManager, StringComparison.OrdinalIgnoreCase);
            })
            .GroupBy(u => u.Username!, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        foreach (var manager in targets)
        {
            var roleName = string.Equals((manager.Role ?? string.Empty).Replace(" ", string.Empty),
                    SystemRoles.ProductionManager, StringComparison.OrdinalIgnoreCase)
                ? "مدير الإنتاج" : "مدير المصنع";
            var reason = $"استمر عدم تنفيذ مرحلة {row.Name} في أمر {number} {row.CustomerLabel} 48 ساعة بعد انتهاء مدتها في {row.PlannedEnd:yyyy/MM/dd} "
                + $"دون إنهاء ودون طلب تعذر مقبول. طُبق جزاء يوم واحد من الراتب على {roleName}.";
            int? penaltyId = null;
            if (manager.EmployeeId is int employeeId)
                penaltyId = (await _penalties.CreateSystemDaysAsync(employeeId, 1m, reason)).PenaltyId;
            else
                reason += " تعذر خصم اليوم لأن حساب المدير غير مربوط بموظف.";
            await _notify.AddAsync("جزاء تأخر مرحلة — مسؤول", reason, manager.Username!, "system",
                "frm_EmployeePenalties", "EmployeePenalties", penaltyId);
            await _notify.NotifyRoleAsync("جزاء تأخر مرحلة — مسؤول", reason, SystemRoles.HrManager, "system",
                "frm_EmployeePenalties", "EmployeePenalties", penaltyId);
            await _notify.NotifyRoleAsync("جزاء تأخر مرحلة — مسؤول", reason, SystemRoles.HrOperation, "system",
                "frm_EmployeePenalties", "EmployeePenalties", penaltyId);
        }
    }

    // تكليف من النظام في مهام مسؤول المرحلة (التكليفات العامة)، مرة
    // واحدة لكل مرحلة، بموعد نهاية المرحلة وشرح طلب التعذر والجزاء.
    private async Task EnsureSystemTaskAsync(db24804Context db, DueStage row, string number)
    {
        if (row.WorkerUserId is not int userId) return;
        var employeeId = await db.Users.AsNoTracking()
            .Where(u => u.UserId == userId).Select(u => u.EmployeeId).FirstOrDefaultAsync();
        if (employeeId is not int assignee) return;
        var exists = await db.CrmTasks.AsNoTracking().AnyAsync(t =>
            t.IsActive && t.TaskScope == TaskScopes.General
            && t.LinkedEntityType == "ProductionStage" && t.LinkedEntityId == row.StageId);
        if (exists) return;
        db.CrmTasks.Add(new CrmTask
        {
            AssignedTo = assignee,
            TaskDescription = $"تكليف من النظام: إنهاء مرحلة {row.Name} في أمر {number} {row.CustomerLabel} قبل نهاية {row.PlannedEnd:yyyy/MM/dd}. "
                + "إن تعذر التنفيذ، قدّم طلب تعذر قبل نهاية المدة موضحًا السبب؛ طلب التعذر المقبول يوقف جزاء التأخر. "
                + "انتهاء المدة دون إنهاء ودون طلب تعذر يعني جزاء يوم على مسؤول المرحلة، وجزاءات إضافية مع استمرار التأخر.",
            DueDate = row.PlannedEnd.Date,
            DueTime = new TimeOnly(23, 59),
            Priority = "High",
            Status = "Pending",
            ReminderEnabled = true,
            IsActive = true,
            AssignmentSource = "System",
            TaskScope = TaskScopes.General,
            LinkedEntityType = "ProductionStage",
            LinkedEntityId = row.StageId,
            LinkedEntityTitle = $"{number} — {row.Name} — {row.Customer}",
            CreatedBy = "system",
            CreatedAt = DateTime.Now
        });
        await db.SaveChangesAsync();
    }

    private async Task StampAsync(db24804Context db, DueStage row, string column, string title, string message)
    {
        var marked = await ExecAsync(db, $@"
UPDATE dbo.ProductionStages SET {column} = GETDATE()
WHERE StageId = @id AND {column} IS NULL", ("@id", row.StageId));
        if (marked != 1) return;
        // انتهاء المدة يصل لمتابع العمليات، وتنبيه الاقتراب لمن ينفذ ويدير فقط
        await NotifyAsync(db, row, title, message, includeHrOperation: column == "DeadlineNoticeAt");
    }

    private async Task PenalizeAsync(db24804Context db, DueStage row, string column, decimal days, DateTime dueAt, bool onlyOpen)
    {
        var sql = onlyOpen
            ? $@"UPDATE dbo.ProductionStages SET {column} = GETDATE()
WHERE StageId = @id AND {column} IS NULL AND ActualEnd IS NULL AND Status <> N'Done'"
            : $@"UPDATE dbo.ProductionStages SET {column} = GETDATE()
WHERE StageId = @id AND {column} IS NULL AND (ActualEnd IS NULL OR ActualEnd >= @due)";
        var marked = await ExecAsync(db, sql, ("@id", row.StageId), ("@due", dueAt));
        if (marked != 1) return;
        var number = $"EXE-{row.OrderId:D5}";
        var reason = $"تأخر مرحلة {row.Name} في أمر {number} {row.CustomerLabel} عن موعدها {row.PlannedEnd:yyyy/MM/dd} دون إنهاء ودون طلب تعذر مقبول قبل نهاية المدة. "
            + $"طُبق جزاء {days:0} يوم من الراتب على مسؤول المرحلة بتاريخ الاستحقاق {dueAt:yyyy/MM/dd}.";
        // بعد 48 ساعة من انتهاء المدة دون تنفيذ: جزاء يوم على مدير
        // الإنتاج ومدير المصنع، مرة واحدة لكل مرحلة (مرتبط بختم
        // Penalty2At نفسه)، وإشعار شخصي لكل من طُبق عليه.
        if (column == "Penalty2At")
            await PenalizeManagersAsync(db, row, number);
        var employeeId = row.WorkerUserId is int userId
            ? await db.Users.AsNoTracking().Where(u => u.UserId == userId).Select(u => u.EmployeeId).FirstOrDefaultAsync()
            : null;
        int? penaltyId = null;
        if (employeeId is int id)
            penaltyId = (await _penalties.CreateSystemDaysAsync(id, days, reason)).PenaltyId;
        else
            reason += " تعذر خصم اليوم لأن مسؤول المرحلة غير مربوط بموظف.";
        await NotifyAsync(db, row, "جزاء تأخر المرحلة", reason, includeHrOperation: true, penaltyId: penaltyId);
    }

    private async Task NotifyAsync(db24804Context db, DueStage row, string title, string message, bool includeHrOperation = false, int? penaltyId = null)
    {
        // إشعار الجزاء يفتح شاشة الجزاءات، وغيره (تنبيه/انتهاء مدة) يفتح الخطة.
        var isPenalty = penaltyId.HasValue || title.Contains("جزاء");
        var form = isPenalty ? "frm_EmployeePenalties" : "factory/production-plans";
        var table = isPenalty ? "EmployeePenalties" : "ExecutionOrders";
        int? relatedId = isPenalty ? penaltyId : row.OrderId;
        if (includeHrOperation)
            await _notify.NotifyRoleAsync(title, message, SystemRoles.HrOperation, "system", form, table, relatedId);
        if (row.WorkerUserId is int userId)
        {
            var username = await db.Users.AsNoTracking().Where(u => u.UserId == userId).Select(u => u.Username).FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(username))
                await _notify.AddAsync(title, message, username, "system", form, table, relatedId);
        }
        await _notify.NotifyRoleAsync(title, message, SystemRoles.ProductionManager, "system", form, table, relatedId);
        await _notify.NotifyRoleAsync(title, message, SystemRoles.FactoryManager, "system", form, table, relatedId);
        await _notify.NotifyRoleAsync(title, message, SystemRoles.HrManager, "system", form, table, relatedId);
    }

    public async Task<StageFollowSnapshot> LoadFollowAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var snapshot = new StageFollowSnapshot();
        if (!await ColumnReadyAsync(db, "ProductionStages", "ProductionApprovedAt") || !await ColumnReadyAsync(db, "ProductionStages", "ExecutionApprovedAt"))
        {
            snapshot.StagesUnavailable = true;
            return snapshot;
        }
        snapshot.ReturnsReady = await TableReadyAsync(db, "ProductionStageReturns");
        List<StageFollowRow> allRaw;
        try
        {
            // مصدر واحد: مراحل الخطط المحفوظة لأوامر تنفيذ معتمدة — وهي
            // المراحل نفسها في شاشة الخطة (ProductionStages). الأسماء القديمة
            // التي قد تظهر هي مراحل خطط أقدم محفوظة في الجدول نفسه، لا جدول
            // منفصل. «تحتاج إجراء» والجارية تُشتقان في الذاكرة بتعريفات
            // شاشة الخطة نفسها.
            allRaw = await (
                from stage in db.ProductionStages.AsNoTracking()
                join plan in db.ProductionPlans.AsNoTracking() on stage.PlanId equals plan.PlanId
                join order in db.ExecutionOrders.AsNoTracking() on plan.ExecutionOrderId equals order.ExecutionOrderId
                join invoice in db.Transactions.AsNoTracking() on order.TransactionId equals invoice.TransactionId
                join party in db.Parties.AsNoTracking() on invoice.PartyId equals party.PartyId
                where plan.Status == "Saved"
                    && order.Status == "Approved"
                    && (invoice.TransactionType == TransactionTypes.Sale
                        || (invoice.TransactionType == TransactionTypes.Purchase
                            && invoice.PartyId == SystemConstants.DefaultSupplierId
                            && invoice.ReferenceType == "PurchaseInvoice"))
                    && invoice.InvoiceStatus != InvoiceStatuses.Cancelled
                select new StageFollowRow
                {
                    StageId = stage.StageId,
                    PlanId = plan.PlanId,
                    OrderId = order.ExecutionOrderId,
                    CustomerName = party.PartyName ?? "عميل",
                    StageName = stage.StageName,
                    SortOrder = stage.SortOrder,
                    Status = stage.Status,
                    QualityStatus = stage.QualityStatus,
                    WorkerName = stage.WorkerName,
                    QualityUserName = stage.QualityUserName,
                    QualityUserId = stage.QualityUserId,
                    WorkerUserId = stage.WorkerUserId,
                    PlannedStart = stage.PlannedStart,
                    PlannedEnd = stage.PlannedEnd,
                    ActualStart = stage.ActualStart,
                    ActualEnd = stage.ActualEnd,
                    DueDate = order.DueDate,
                    ProductionApprovedAt = stage.ProductionApprovedAt,
                    FactoryApprovedAt = stage.FactoryApprovedAt,
                    ExecutionApprovedBy = stage.ExecutionApprovedBy,
                    ExecutionApprovedAt = stage.ExecutionApprovedAt,
                    PartyId = party.PartyId,
                    TransactionId = invoice.TransactionId
                }).ToListAsync();
        }
        catch (Exception ex) when (ex.ToString().Contains("Invalid column", StringComparison.OrdinalIgnoreCase))
        {
            snapshot.StagesUnavailable = true;
            return snapshot;
        }
        // طلبات الفروع الداخلية في المتابعة باسم الفرع الطالب لا «المصنع».
        try
        {
            var internalFollowNames = await InternalBranchNamesAsync(db,
                allRaw.Select(r => r.TransactionId).Distinct().ToList());
            foreach (var row in allRaw)
                if (internalFollowNames.TryGetValue(row.TransactionId, out var internalFollowName))
                    row.CustomerName = internalFollowName;
        }
        catch { /* اسم الفرع تحسين عرض، لا يعطّل المتابعة */ }
        // مراحل خطط الصيانة في المتابعة نفسها بعلامة «صيانة» — بلا مبالغ.
        // استعلامات بسيطة وربط في الذاكرة: الربط السابق في استعلام واحد كان
        // يفشل صامتًا فلا تظهر مراحل الصيانة أصلًا في المتابعة وخطة القسم.
        try
        {
            var maintPlans = await db.ProductionPlans.AsNoTracking()
                .Where(x => x.PlanKind == MaintenanceStagePlanService.KindMaintenance
                    && x.Status == "Saved" && x.MaintenanceId != null)
                .Select(x => new { x.PlanId, MaintenanceId = x.MaintenanceId!.Value })
                .ToListAsync();
            if (maintPlans.Count > 0)
            {
                var maintIds = maintPlans.Select(x => x.MaintenanceId).Distinct().ToList();
                var maintOrders = await db.DeliveryMaintenanceItems.AsNoTracking()
                    .Where(x => maintIds.Contains(x.MaintenanceId) && !x.IsVoided)
                    .Select(x => new { x.MaintenanceId, x.PartyId, x.DueDate, x.IssueDescription })
                    .ToDictionaryAsync(x => x.MaintenanceId);
                var maintPlanIds = maintPlans.Where(x => maintOrders.ContainsKey(x.MaintenanceId))
                    .Select(x => x.PlanId).ToList();
                var maintStages = await db.ProductionStages.AsNoTracking()
                    .Where(x => maintPlanIds.Contains(x.PlanId)).ToListAsync();
                var partyIds = maintOrders.Values.Where(x => x.PartyId.HasValue)
                    .Select(x => x.PartyId!.Value).Distinct().ToList();
                var names = await db.Parties.AsNoTracking()
                    .Where(x => partyIds.Contains(x.PartyId))
                    .ToDictionaryAsync(x => x.PartyId, x => x.PartyName);
                var planMaint = maintPlans.ToDictionary(x => x.PlanId, x => x.MaintenanceId);
                foreach (var stage in maintStages)
                {
                    var maintId = planMaint[stage.PlanId];
                    var order = maintOrders[maintId];
                    var client = order.PartyId.HasValue && names.TryGetValue(order.PartyId.Value, out var n)
                        && !string.IsNullOrWhiteSpace(n) ? n : "عميل";
                    allRaw.Add(new StageFollowRow
                    {
                        StageId = stage.StageId,
                        PlanId = stage.PlanId,
                        OrderId = -maintId,
                        IsMaintenance = true,
                        MaintenanceId = maintId,
                        CustomerName = "صيانة — " + client,
                        StageName = stage.StageName,
                        SortOrder = stage.SortOrder,
                        Status = stage.Status,
                        QualityStatus = stage.QualityStatus,
                        WorkerName = stage.WorkerName,
                        QualityUserName = stage.QualityUserName,
                        QualityUserId = stage.QualityUserId,
                        WorkerUserId = stage.WorkerUserId,
                        PlannedStart = stage.PlannedStart,
                        PlannedEnd = stage.PlannedEnd,
                        ActualStart = stage.ActualStart,
                        ActualEnd = stage.ActualEnd,
                        DueDate = order.DueDate ?? DateTime.Today.AddYears(1),
                        ProductionApprovedAt = stage.ProductionApprovedAt,
                        FactoryApprovedAt = stage.FactoryApprovedAt,
                        PartyId = order.PartyId ?? 0,
                        TransactionId = 0,
                        ProductsSummary = order.IssueDescription
                    });
                }
            }
        }
        catch (Exception ex) when (ex.ToString().Contains("Invalid column", StringComparison.OrdinalIgnoreCase))
        {
            // قبل سكربت خطة الصيانة فقط لا صفوف صيانة؛ أي خطأ آخر يظهر ولا يُبتلع.
        }
        snapshot.Rows = allRaw.Where(row => row.NeedsFollow || row.IsRunning)
            .OrderBy(row => row.PlannedEnd ?? DateTime.MaxValue)
            .ThenBy(row => row.OrderId)
            .ToList();
        snapshot.AllRows = allRaw
            .OrderBy(row => row.PlannedEnd ?? DateTime.MaxValue)
            .ThenBy(row => row.OrderId)
            .ToList();
        // البيان لكل أمر: منتجات فاتورة البيع بالكمية فقط — لا أسعار ولا خامات.
        var txIds = allRaw.Select(row => row.TransactionId).Distinct().ToList();
        if (txIds.Count > 0)
        {
            var lines = await (
                from detail in db.TransactionDetails.AsNoTracking()
                join product in db.Products.AsNoTracking() on detail.ProductId equals product.ProductId
                where txIds.Contains(detail.TransactionId)
                orderby detail.DetailId
                select new { detail.TransactionId, product.ProductName, detail.Quantity }).ToListAsync();
            var summaries = lines.GroupBy(line => line.TransactionId).ToDictionary(
                group => group.Key,
                group => string.Join(" + ", group.Select(line =>
                    line.Quantity == 1 ? line.ProductName
                    : $"{line.Quantity:0.##} {line.ProductName}")));
            foreach (var row in allRaw)
                if (summaries.TryGetValue(row.TransactionId, out var summary))
                    row.ProductsSummary = summary;
        }
        if (snapshot.ReturnsReady && (snapshot.Rows.Count > 0 || snapshot.AllRows.Count > 0))
        {
            var ids = snapshot.Rows.Select(row => row.StageId)
                .Union(snapshot.AllRows.Select(row => row.StageId))
                .ToList();
            var reasons = await db.ProductionStageReturns.AsNoTracking()
                .Where(row => ids.Contains(row.StageId))
                .OrderByDescending(row => row.ReturnedAt)
                .Select(row => new { row.StageId, row.Reason })
                .ToListAsync();
            foreach (var row in snapshot.Rows)
                row.LastReturnReason = reasons.FirstOrDefault(item => item.StageId == row.StageId)?.Reason;
            foreach (var row in snapshot.AllRows)
                row.LastReturnReason = reasons.FirstOrDefault(item => item.StageId == row.StageId)?.Reason;
        }
        if (await TableReadyAsync(db, "ProductionCarpentrySubStages"))
        {
            var carpIds = allRaw.Where(r => r.StageName.Contains("نجارة")).Select(r => r.StageId).Distinct().ToList();
            if (carpIds.Count > 0)
            {
                var subs = await db.ProductionCarpentrySubStages.AsNoTracking()
                    .Where(s => carpIds.Contains(s.StageId) && s.PlannedStart != null && s.PlannedEnd != null)
                    .ToListAsync();
                foreach (var row in allRaw)
                    row.SubStages = subs.Where(s => s.StageId == row.StageId)
                        .Select(s => new CarpentrySubStageBar
                        {
                            TypeCode = s.TypeCode,
                            Name = SubStageName(s.TypeCode),
                            Start = s.PlannedStart!.Value,
                            End = s.PlannedEnd!.Value
                        }).OrderBy(s => s.Start).ToList();
            }
        }
        return snapshot;
    }

    public async Task<(bool Ok, string Message)> ApproveQualityAsync(int stageId, int userId, string username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId && s.Status == "Done");
        if (stage == null) return (false, "المرحلة ليست منتهية.");
        if (stage.QualityUserId != userId) return (false, "اعتماد الجودة لمسؤول الجودة المعيّن فقط.");
        if (stage.QualityStatus == "Approved") return (false, "الجودة معتمدة بالفعل.");
        stage.QualityStatus = "Approved";
        stage.QualityBy = username;
        stage.QualityAt = DateTime.Now;
        await db.SaveChangesAsync();
        await _stageImages.NotifyIfCompleteAsync(stageId, username);
        await NotifyNextStageResponsibleAsync(stageId, username);
        var qualityPlanKind = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.PlanId == stage.PlanId).Select(p => p.PlanKind).FirstOrDefaultAsync();
        var remaining = new List<string>();
        if (!stage.ProductionApprovedAt.HasValue) remaining.Add("مدير الإنتاج");
        if (!stage.FactoryApprovedAt.HasValue) remaining.Add("مدير المصنع");
        if (qualityPlanKind != MaintenanceStagePlanService.KindMaintenance && !stage.ExecutionApprovedAt.HasValue)
            remaining.Add("مهندس التنفيذ");
        var remainingText = remaining.Count == 0 ? "اكتملت الاعتمادات." : $"باقي اعتماد {string.Join(" و", remaining)}.";
        await _notify.NotifyRoleAsync("اعتماد المديرين", $"مرحلة {stage.StageName} اعتمدت جودتها. {remainingText}", SystemRoles.ProductionManager, username, "factory/stage-follow", "ProductionStages", null);
        await _notify.NotifyRoleAsync("اعتماد المديرين", $"مرحلة {stage.StageName} اعتمدت جودتها. {remainingText}", SystemRoles.FactoryManager, username, "factory/stage-follow", "ProductionStages", null);
        return (true, "تم اعتماد الجودة. اعتماد مدير المصنع ضغطة مستقلة.");
    }

    public async Task<(bool Ok, string Message)> SubstituteQualityAsync(int stageId, string username, bool factoryManager, bool productionOfficer)
    {
        if (!factoryManager && !productionOfficer) return (false, "اعتماد بدل الجودة لمسؤول الإنتاج أو مدير المصنع فقط.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId && s.Status == "Done");
        if (stage == null || stage.QualityStatus == "Approved") return (false, "لا يوجد اعتماد جودة معلّق.");
        stage.QualityStatus = "Approved";
        stage.QualitySubstituteBy = username;
        stage.QualitySubstituteAt = DateTime.Now;
        stage.QualityBy = username;
        stage.QualityAt = DateTime.Now;
        await db.SaveChangesAsync();
        await _stageImages.NotifyIfCompleteAsync(stageId, username);
        await NotifyNextStageResponsibleAsync(stageId, username);
        return (true, "تم الاعتماد بدل الجودة. اعتماد مدير المصنع لسه ضغطة مستقلة.");
    }

    public async Task<(bool Ok, string Message)> ApproveManagerAsync(int stageId, string username, bool production, bool factoryManager, bool productionManager)
    {
        if (production && !productionManager) return (false, "اعتماد مدير الإنتاج لصاحب الدور فقط.");
        if (!production && !factoryManager) return (false, "اعتماد مدير المصنع لصاحب الدور فقط.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId && s.Status == "Done");
        if (stage == null)
            return (false, "المرحلة ليست منتهية.");
        if (production)
        {
            if (stage.ProductionApprovedAt.HasValue) return (false, "اعتماد مدير الإنتاج مسجّل.");
            stage.ProductionApprovedBy = username;
            stage.ProductionApprovedAt = DateTime.Now;
        }
        else
        {
            if (stage.FactoryApprovedAt.HasValue) return (false, "اعتماد مدير المصنع مسجّل.");
            stage.FactoryApprovedBy = username;
            stage.FactoryApprovedAt = DateTime.Now;
        }
        await db.SaveChangesAsync();
        await _stageImages.NotifyIfCompleteAsync(stageId, username);
        await NotifyNextStageResponsibleAsync(stageId, username);
        return (true, production ? "تم اعتماد مدير الإنتاج." : "تم اعتماد مدير المصنع.");
    }

    public async Task<(bool Ok, string Message)> ApproveExecutionAsync(int stageId, string username, bool executionEngineer)
    {
        if (!executionEngineer) return (false, "اعتماد مهندس التنفيذ لصاحب مقعد التنفيذ على هذا الأمر فقط.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId && s.Status == "Done");
        if (stage == null) return (false, "المرحلة ليست منتهية.");
        var planKind = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.PlanId == stage.PlanId).Select(p => p.PlanKind).FirstOrDefaultAsync();
        if (planKind == MaintenanceStagePlanService.KindMaintenance)
            return (false, "مرحلة الصيانة اعتماداتها ثلاثة، بلا اعتماد مهندس تنفيذ.");
        if (stage.ExecutionApprovedAt.HasValue) return (false, "اعتماد مهندس التنفيذ مسجّل.");
        stage.ExecutionApprovedBy = username;
        stage.ExecutionApprovedAt = DateTime.Now;
        await db.SaveChangesAsync();
        await _stageImages.NotifyIfCompleteAsync(stageId, username);
        await NotifyNextStageResponsibleAsync(stageId, username);
        return (true, "تم اعتماد مهندس التنفيذ.");
    }

    public async Task<(bool Ok, string Message)> ReturnToWorkAsync(int stageId, string reason, string username, int userId, bool factoryManager, bool productionManager)
    {
        var note = reason?.Trim() ?? "";
        if (note.Length < 3) return (false, "اكتب سبب الرجوع.");
        if (note.Length > 500) note = note[..500];
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TableReadyAsync(db, "ProductionStageReturns"))
            return (false, "إرجاع المرحلة غير متاح حاليًا. تواصل مع مدير النظام.");
        var stage = await db.ProductionStages.FirstOrDefaultAsync(s => s.StageId == stageId && s.Status == "Done");
        if (stage == null) return (false, "المرحلة ليست منتهية.");
        var planKind = await db.ProductionPlans.AsNoTracking()
            .Where(p => p.PlanId == stage.PlanId).Select(p => p.PlanKind).FirstOrDefaultAsync();
        var isMaintenance = planKind == MaintenanceStagePlanService.KindMaintenance;
        if (ProductionStageStatusRules.IsFullyApproved(stage, isMaintenance))
            return (false, isMaintenance
                ? "المرحلة مقفولة. لا تُرجع بعد اكتمال الاعتمادات الثلاثة."
                : "المرحلة مقفولة. لا تُرجع بعد اكتمال الاعتمادات الأربعة.");
        var qualityCan = stage.QualityUserId == userId && stage.QualityStatus != "Approved";
        var productionCan = productionManager && stage.QualityStatus == "Approved";
        if (!qualityCan && !factoryManager && !productionCan)
            return (false, "رجوع الشغل لمسؤول الجودة أو مدير المصنع أو مدير الإنتاج بعد الجودة.");
        stage.Status = "Started";
        stage.ActualEnd = null;
        stage.QualityStatus = "Pending";
        stage.QualityBy = null;
        stage.QualityAt = null;
        stage.QualitySubstituteBy = null;
        stage.QualitySubstituteAt = null;
        stage.ProductionApprovedBy = null;
        stage.ProductionApprovedAt = null;
        stage.FactoryApprovedBy = null;
        stage.FactoryApprovedAt = null;
        stage.ExecutionApprovedBy = null;
        stage.ExecutionApprovedAt = null;
        db.ProductionStageReturns.Add(new ProductionStageReturn
        {
            StageId = stageId,
            Reason = note,
            ReturnedBy = username,
            ReturnedAt = DateTime.Now
        });
        await db.SaveChangesAsync();
        await NotifyReturnAsync(db, stage, username, note);
        return (true, "رجعت المرحلة للشغل. الجزاء المكتوب لم يُمسح.");
    }

    private async Task NotifyReturnAsync(db24804Context db, ProductionStage stage, string username, string reason)
    {
        var ids = new[] { stage.WorkerUserId, stage.QualityUserId }.Where(id => id is > 0).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0) return;
        var users = await db.Users.AsNoTracking()
            .Where(user => ids.Contains(user.UserId) && user.Username != null)
            .Select(user => user.Username!)
            .ToListAsync();
        var message = $"مرحلة {stage.StageName} رجعت للشغل. السبب: {reason}";
        foreach (var recipient in users.Where(name => !string.Equals(name, username, StringComparison.OrdinalIgnoreCase)))
            await _notify.AddAsync("رجوع مرحلة للشغل", message, recipient, username, "factory/stage-follow", "ProductionStages", null);
    }

    private static async Task<bool> ColumnReadyAsync(db24804Context db, string table, string column)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT CASE WHEN COL_LENGTH(@table, @column) IS NULL THEN 0 ELSE 1 END";
            var tableParameter = cmd.CreateParameter();
            tableParameter.ParameterName = "@table";
            tableParameter.Value = "dbo." + table;
            cmd.Parameters.Add(tableParameter);
            var columnParameter = cmd.CreateParameter();
            columnParameter.ParameterName = "@column";
            columnParameter.Value = column;
            cmd.Parameters.Add(columnParameter);
            var value = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(value) == 1;
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
    }

    private static async Task<bool> TableReadyAsync(db24804Context db, string table)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(@table, N'U') IS NULL THEN 0 ELSE 1 END";
            var parameter = cmd.CreateParameter();
            parameter.ParameterName = "@table";
            parameter.Value = "dbo." + table;
            cmd.Parameters.Add(parameter);
            var value = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(value) == 1;
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
    }

    private static async Task<int> ExecAsync(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync();
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
            {
                var p = cmd.CreateParameter();
                p.ParameterName = parameter.Name;
                p.Value = parameter.Value;
                cmd.Parameters.Add(p);
            }
            return await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
    }

    public async Task<bool> MaterialStagesReadyAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await ColumnReadyAsync(db, "ProductionPlanMaterialRequests", "StageId")
            && await ColumnReadyAsync(db, "ProductionPlanMaterialRequests", "SourceKey");
    }

    public async Task<(bool Ok, string Message)> UpdateMaterialQuantityAsync(int requestId, decimal quantity, string? unit, int userId, bool canManage)
    {
        if (quantity < 0) return (false, "يجب ألا تقل الكمية عن صفر.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnReadyAsync(db, "ProductionPlanMaterialRequests", "StageId")
            || !await ColumnReadyAsync(db, "ProductionPlanMaterialRequests", "SourceKey"))
            return (false, "ربط الخامات بالمراحل غير متاح حاليًا. تواصل مع مدير النظام.");
        var row = await db.ProductionPlanMaterialRequests.FirstOrDefaultAsync(m => m.RequestId == requestId);
        if (row == null) return (false, "طلب الخامة غير موجود.");
        if (!canManage)
        {
            if (row.StageId is not int stageId) return (false, "هذا الطلب غير مرتبط بمرحلة.");
            var stage = await db.ProductionStages.AsNoTracking().FirstOrDefaultAsync(s => s.StageId == stageId);
            if (stage == null || stage.WorkerUserId != userId)
                return (false, "تعديل الكمية والوحدة لصاحب المرحلة المرتبطة بالطلب، أو لمدير الإنتاج، أو للأدمن.");
        }
        row.Quantity = quantity;
        row.Unit = string.IsNullOrWhiteSpace(unit) ? null : unit.Trim();
        await db.SaveChangesAsync();
        return (true, "تم تحديث كمية الخامة ووحدتها.");
    }

    private sealed class DueStage
    {
        public int StageId { get; set; }
        public int PlanId { get; set; }
        public int OrderId { get; set; }
        public int PartyId { get; set; }
        public int TransactionId { get; set; }
        public bool IsInternal { get; set; }
        public string Name { get; set; } = "";
        public string Customer { get; set; } = "";
        public string CustomerLabel => IsInternal ? Customer : $"للعميل {Customer}";
        public int? WorkerUserId { get; set; }
        public DateTime? PlannedStart { get; set; }
        public DateTime PlannedEnd { get; set; }
        public DateTime? ActualEnd { get; set; }
        public string Status { get; set; } = "";
        public DateTime? WarningAt { get; set; }
        public DateTime? DeadlineNoticeAt { get; set; }
        public DateTime? Penalty1At { get; set; }
        public DateTime? Penalty2At { get; set; }
        public DateTime? Penalty4At { get; set; }
    }
}

public sealed class StageFollowSnapshot
{
    public bool StagesUnavailable { get; set; }
    public bool ReturnsReady { get; set; }
    public List<StageFollowRow> Rows { get; set; } = new();
    public List<StageFollowRow> AllRows { get; set; } = new();
}

public sealed class StageFollowRow
{
    public int StageId { get; set; }
    public int PlanId { get; set; }
    public int OrderId { get; set; }
    public bool IsMaintenance { get; set; }
    public int? MaintenanceId { get; set; }
    public int SortOrder { get; set; }
    public string Number => IsMaintenance ? $"صيانة #{MaintenanceId}" : $"EXE-{OrderId:D5}";
    public string CustomerName { get; set; } = "";
    public string StageName { get; set; } = "";
    public string Status { get; set; } = "";
    public string QualityStatus { get; set; } = "";
    public string? WorkerName { get; set; }
    public string? QualityUserName { get; set; }
    public int? QualityUserId { get; set; }
    public int? WorkerUserId { get; set; }
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
    public DateTime? ActualStart { get; set; }
    public DateTime? ActualEnd { get; set; }
    public DateTime DueDate { get; set; }
    public DateTime? ProductionApprovedAt { get; set; }
    public DateTime? FactoryApprovedAt { get; set; }
    public string? ExecutionApprovedBy { get; set; }
    public DateTime? ExecutionApprovedAt { get; set; }
    public int PartyId { get; set; }
    public int TransactionId { get; set; }
    // البيان: ملخص منتجات فاتورة البيع (الاسم والكمية فقط، بلا أسعار)
    public string ProductsSummary { get; set; } = "";
    public string? LastReturnReason { get; set; }
    public List<CarpentrySubStageBar> SubStages { get; set; } = new();
    public bool WaitingQuality => ProductionStageStatusRules.IsAwaitingQuality(Status, QualityStatus);
    public bool IsFullyApproved => ProductionStageStatusRules.IsFullyApproved(
        Status, QualityStatus, ProductionApprovedAt, FactoryApprovedAt, ExecutionApprovedAt, IsMaintenance);
    public bool WaitingManagers => Status == "Done" && (ProductionApprovedAt == null || FactoryApprovedAt == null
        || (!IsMaintenance && ExecutionApprovedAt == null));
    // تعريفات موحدة مع شاشة الخطة: المتأخرة بادئة تجاوزت نهايتها ولم تنتهِ،
    // والجارية بادئة غير متأخرة، والمنتظرة منتهية اعتماداتها الأربعة لم تكتمل
    // مقسومة بمن تبقّى (الجودة و/أو المديرون ومهندس التنفيذ).
    // تعريف موحد مع الخطة والتقارير (ProductionStageStatusRules): الجارية
    // تشمل من مرّ بدؤها المخطط ولم يُسجَّل بدؤها، والمتأخرة كل من تجاوزت
    // نهايتها المخطط ولم تنتهِ، فتدخل قائمة «تحتاج إجراء» ولا تختفي منها.
    public bool IsLate => ProductionStageStatusRules.IsLate(Status, PlannedEnd, ActualEnd);
    public bool IsRunning => ProductionStageStatusRules.IsRunning(Status, PlannedStart, ActualStart, ActualEnd) && !IsLate;
    public bool RunningUnrecorded => ProductionStageStatusRules.RunningUnrecorded(Status, PlannedStart, ActualStart, ActualEnd);
    public bool QualityUnassigned => string.IsNullOrWhiteSpace(QualityUserName);
    public int LateDays => IsLate ? ProductionStageStatusRules.LateDays(PlannedEnd) : 0;
    public bool NeedsFollow => IsLate || RunningUnrecorded || WaitingQuality || WaitingManagers;
}

public sealed class CarpentrySubStageBar
{
    public string TypeCode { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
}

public sealed class StageNameRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? StandardDays { get; set; }
    public int? SortOrder { get; set; }
    public int? DefaultResponsibleEmployeeId { get; set; }
    public int? DefaultQualityEmployeeId { get; set; }
}

public sealed class CarpentryOverlap
{
    public int OrderId { get; set; }
    public string Number { get; set; } = "";
    public string Customer { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool Started { get; set; }
}

public sealed class StageStartMode
{
    public string Mode { get; set; } = "Manual";
    public int? RefStageId { get; set; }
}
