using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class ExecutionSampleService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly IEmployeePenaltyService _penalties;
    private readonly NotificationService _notify;

    public ExecutionSampleService(
        IDbContextFactory<db24804Context> dbFactory,
        IEmployeePenaltyService penalties,
        NotificationService notify)
    {
        _dbFactory = dbFactory;
        _penalties = penalties;
        _notify = notify;
    }

    public async Task<SampleRequest> GetRequestAsync(int partyId)
    {
        if (partyId <= 0) return new SampleRequest();
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db, "JobOrderEngineers", "SampleRequired"))
            return new SampleRequest();
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT SampleRequired, SampleNote, SampleSetAt
FROM dbo.JobOrderEngineers WHERE PartyId = @party";
            Add(cmd, "@party", partyId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return new SampleRequest { Ready = true };
            return new SampleRequest
            {
                Ready = true,
                Saved = !reader.IsDBNull(2),
                Required = !reader.IsDBNull(0) && Convert.ToBoolean(reader.GetValue(0)),
                Note = reader.IsDBNull(1) ? null : reader.GetString(1)
            };
        });
    }

    public async Task<(bool Ok, string Message)> SaveRequestAsync(int partyId, bool required, string? note, string? username)
    {
        if (partyId <= 0) return (false, "الجوب أوردر غير محدد.");
        var text = note?.Trim() ?? "";
        if (required && string.IsNullOrWhiteSpace(text))
            return (false, "اكتب وصف العينة المطلوبة.");
        if (text.Length > 500) text = text[..500];
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db, "JobOrderEngineers", "SampleRequired"))
            return (false, "عينة التنفيذ غير متاحة حاليًا. تواصل مع مدير النظام.");
        if (!await TableExistsAsync(db, "JobOrderEngineers"))
            return (false, "عينة التنفيذ غير متاحة حاليًا. تواصل مع مدير النظام.");
        var by = string.IsNullOrWhiteSpace(username) ? "System" : username.Trim();
        await ExecAsync(db, @"
IF NOT EXISTS (SELECT 1 FROM dbo.JobOrderEngineers WHERE PartyId = @party)
    INSERT INTO dbo.JobOrderEngineers (PartyId) VALUES (@party);
UPDATE dbo.JobOrderEngineers
SET SampleRequired = @required, SampleNote = @note, SampleSetBy = @by, SampleSetAt = GETDATE()
WHERE PartyId = @party",
            ("@party", partyId), ("@required", required),
            ("@note", string.IsNullOrWhiteSpace(text) ? DBNull.Value : text), ("@by", by));
        return (true, required ? "تم حفظ العينة المطلوبة." : "تم حفظ أن العينة غير مطلوبة.");
    }

    public async Task<(bool Ok, string Message, SampleFreeze? Freeze)> PrepareChoiceAsync(int partyId, bool required, string? note, string? imagePath)
    {
        if (!required)
            return (true, "", new SampleFreeze { Known = true });
        var text = note?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(text))
            return (false, "اكتب وصف العينة المطلوبة.", null);
        if (string.IsNullOrWhiteSpace(imagePath))
            return (false, "أرفق صورة العينة.", null);
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db, "ExecutionOrders", "SampleImagePath"))
            return (false, "صورة العينة غير متاحة حاليًا. تواصل مع مدير النظام.", null);
        var engineerId = await ScalarAsync<int?>(db, @"
SELECT ExecutionEmployeeId FROM dbo.JobOrderEngineers WHERE PartyId = @party", ("@party", partyId));
        if (engineerId is not int id || id <= 0)
            return (false, "العينة مطلوبة. عيّن مهندس التنفيذ قبل اعتماد أمر التنفيذ.", null);
        return (true, "", new SampleFreeze
        {
            Known = true,
            Required = true,
            Note = text.Length > 500 ? text[..500] : text,
            ImagePath = imagePath,
            ResponsibleEmployeeId = id
        });
    }

    public async Task<(bool Ok, string Message, SampleFreeze? Freeze)> PrepareApprovalAsync(int partyId)
    {
        var request = await GetRequestAsync(partyId);
        if (!request.Ready)
            return (true, "", new SampleFreeze());
        if (!request.Required)
            return (true, "", new SampleFreeze { Known = true });
        return await PrepareChoiceAsync(partyId, true, request.Note, null);
    }

    public async Task WriteSnapshotAsync(int orderId, SampleFreeze freeze, DateTime approvedAt)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await WriteSnapshotAsync(db, orderId, freeze, approvedAt);
    }

    public async Task WriteSnapshotAsync(db24804Context db, int orderId, SampleFreeze freeze, DateTime approvedAt)
    {
        if (orderId <= 0 || !freeze.Known) return;
        if (!await ColumnsReadyAsync(db, "ExecutionOrders", "SampleRequired")) return;
        var due = approvedAt.AddDays(5);
        var hasImage = await ColumnsReadyAsync(db, "ExecutionOrders", "SampleImagePath");
        var args = new List<(string Name, object Value)>
        {
            ("@required", freeze.Required),
            ("@note", freeze.Note ?? (object)DBNull.Value),
            ("@due", freeze.Required ? due : DBNull.Value),
            ("@employee", freeze.ResponsibleEmployeeId ?? (object)DBNull.Value),
            ("@id", orderId)
        };
        var imageSet = "";
        if (hasImage)
        {
            imageSet = ",\n    SampleImagePath = @image";
            args.Add(("@image", freeze.ImagePath ?? (object)DBNull.Value));
        }
        await ExecAsync(db, $@"
UPDATE dbo.ExecutionOrders
SET SampleRequired = @required,
    SampleNote = @note,
    SampleDueAt = @due,
    SampleResponsibleEmployeeId = @employee{imageSet}
WHERE ExecutionOrderId = @id", args.ToArray());
    }

    public async Task<SampleSnapshot> GetByOrderAsync(int orderId)
    {
        if (orderId <= 0) return new SampleSnapshot();
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await ReadSnapshotAsync(db, "o.ExecutionOrderId = @id", ("@id", orderId));
    }

    public async Task<SampleSnapshot> GetByInvoiceAsync(int invoiceId)
    {
        if (invoiceId <= 0) return new SampleSnapshot();
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await ReadSnapshotAsync(db, "o.TransactionId = @id", ("@id", invoiceId));
    }

    public async Task<Dictionary<int, SampleSnapshot>> GetByInvoicesAsync(IEnumerable<int> invoiceIds)
    {
        var ids = invoiceIds.Where(id => id > 0).Distinct().Take(200).ToList();
        var result = new Dictionary<int, SampleSnapshot>();
        if (ids.Count == 0) return result;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db, "ExecutionOrders", "SampleRequired")) return result;
        var hasImage = await ColumnsReadyAsync(db, "ExecutionOrders", "SampleImagePath");
        var names = ids.Select((_, index) => "@id" + index).ToList();
        var args = ids.Select((id, index) => ("@id" + index, (object)id)).ToArray();
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
SELECT o.TransactionId, o.SampleRequired, o.SampleNote, o.SampleDueAt, o.SampleDeliveredAt, o.SampleResponsibleEmployeeId{(hasImage ? ", o.SampleImagePath" : "")}
FROM dbo.ExecutionOrders o
WHERE o.TransactionId IN ({string.Join(",", names)})";
            foreach (var arg in args) Add(cmd, arg.Item1, arg.Item2);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                result[reader.GetInt32(0)] = new SampleSnapshot
                {
                    Ready = true,
                    Found = true,
                    Required = !reader.IsDBNull(1) && Convert.ToBoolean(reader.GetValue(1)),
                    Note = reader.IsDBNull(2) ? null : reader.GetString(2),
                    DueAt = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                    DeliveredAt = reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                    ResponsibleEmployeeId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                    ImagePath = hasImage && !reader.IsDBNull(6) ? reader.GetString(6) : null
                };
            }
            return result;
        });
    }

    public async Task<(bool Ok, string Message)> MarkDeliveredAsync(int orderId, string? username, bool allowed)
    {
        if (!allowed) return (false, "تسليم العينة لمسئولها أو لمدير الإنتاج أو مدير المصنع أو الأدمن.");
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db, "ExecutionOrders", "SampleDeliveredAt"))
            return (false, "عينة التنفيذ غير متاحة حاليًا. تواصل مع مدير النظام.");
        var count = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders
SET SampleDeliveredAt = GETDATE()
WHERE ExecutionOrderId = @id AND SampleRequired = 1 AND SampleDeliveredAt IS NULL",
            ("@id", orderId));
        return count == 1
            ? (true, "تم تسجيل تسليم العينة.")
            : (false, "العينة غير مطلوبة، أو سُجّل تسليمها من قبل.");
    }

    public async Task RunDueAsync(DateTime now)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await ColumnsReadyAsync(db, "ExecutionOrders", "SampleDueAt")) return;
        var rows = await ReadDueAsync(db);
        foreach (var row in rows)
        {
            if (row.DeliveredAt.HasValue || !row.DueAt.HasValue) continue;
            var due = row.DueAt.Value;
            if (row.ReminderAt == null && now >= due.AddHours(-48))
                await RemindAsync(db, row);
            if (row.OwnerPenaltyAt == null && now >= due)
                await PenalizeOwnerAsync(db, row);
            if (row.ManagerPenaltyAt == null && now >= due.AddDays(1))
                await PenalizeManagersAsync(db, row);
        }
    }

    private async Task RemindAsync(db24804Context db, SampleDueRow row)
    {
        var marked = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders SET SampleReminderAt = GETDATE()
WHERE ExecutionOrderId = @id AND SampleReminderAt IS NULL AND SampleDeliveredAt IS NULL",
            ("@id", row.OrderId));
        if (marked != 1) return;
        var user = await UsernameForEmployeeAsync(db, row.ResponsibleEmployeeId);
        if (string.IsNullOrWhiteSpace(user)) return;
        await _notify.AddAsync(
            "تسليم العينة خلال 48 ساعة",
            $"{row.Label}: بقي أقل من 48 ساعة على موعد تسليم العينة للعميل {row.Customer}. الوصف: {row.NoteText}",
            user, "system", row.Form, "ExecutionOrders", row.OrderId);
    }

    private async Task PenalizeOwnerAsync(db24804Context db, SampleDueRow row)
    {
        var marked = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders SET SampleOwnerPenaltyAt = GETDATE()
WHERE ExecutionOrderId = @id AND SampleOwnerPenaltyAt IS NULL AND SampleDeliveredAt IS NULL",
            ("@id", row.OrderId));
        if (marked != 1 || row.ResponsibleEmployeeId is not int employeeId) return;
        var reason = $"عدم تسليم عينة أمر التنفيذ {row.Label} للعميل {row.Customer} خلال 5 أيام من الاعتماد. {row.NoteText}";
        await _penalties.CreateSystemDayAsync(employeeId, reason);
        var user = await UsernameForEmployeeAsync(db, employeeId);
        if (!string.IsNullOrWhiteSpace(user))
            await _notify.AddAsync(
                "جزاء عدم تسليم العينة",
                reason + " طُبّق جزاء يوم خصم من الراتب.",
                user, "system", row.Form, "ExecutionOrders", row.OrderId);
    }

    private async Task PenalizeManagersAsync(db24804Context db, SampleDueRow row)
    {
        var marked = await ExecAsync(db, @"
UPDATE dbo.ExecutionOrders SET SampleManagerPenaltyAt = GETDATE()
WHERE ExecutionOrderId = @id AND SampleManagerPenaltyAt IS NULL AND SampleDeliveredAt IS NULL",
            ("@id", row.OrderId));
        if (marked != 1) return;
        var reason = $"اليوم السادس: عينة أمر التنفيذ {row.Label} للعميل {row.Customer} لم تُسلّم. {row.NoteText}";
        var managers = (await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Username != null && u.EmployeeId != null && u.Role != null)
            .Select(u => new { u.Username, u.EmployeeId, u.Role })
            .ToListAsync())
            .Where(u =>
            {
                var role = (u.Role ?? "").Replace(" ", "");
                return role.Equals(SystemRoles.ProductionManager, StringComparison.OrdinalIgnoreCase)
                    || role.Equals(SystemRoles.FactoryManager, StringComparison.OrdinalIgnoreCase);
            })
            .ToList();
        foreach (var manager in managers)
        {
            if (manager.EmployeeId is not int employeeId) continue;
            var role = (manager.Role ?? "").Replace(" ", "");
            var seat = role.Equals(SystemRoles.ProductionManager, StringComparison.OrdinalIgnoreCase)
                ? "مدير الإنتاج" : "مدير المصنع";
            await _penalties.CreateSystemDayAsync(employeeId, $"{reason} الجزاء على {seat}.");
            await _notify.AddAsync(
                "جزاء تأخر العينة",
                $"{reason} طُبّق جزاء يوم خصم من الراتب على {seat}.",
                manager.Username!, "system", row.Form, "ExecutionOrders", row.OrderId);
        }
    }

    private async Task<SampleSnapshot> ReadSnapshotAsync(db24804Context db, string where, (string, object) id)
    {
        if (!await ColumnsReadyAsync(db, "ExecutionOrders", "SampleRequired"))
            return new SampleSnapshot();
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            var hasImage = await ColumnsReadyAsync(db, "ExecutionOrders", "SampleImagePath");
            cmd.CommandText = $@"
SELECT o.SampleRequired, o.SampleNote, o.SampleDueAt, o.SampleDeliveredAt, o.SampleResponsibleEmployeeId{(hasImage ? ", o.SampleImagePath" : "")}
FROM dbo.ExecutionOrders o WHERE {where}";
            Add(cmd, id.Item1, id.Item2);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return new SampleSnapshot { Ready = true };
            return new SampleSnapshot
            {
                Ready = true,
                Found = true,
                Required = !reader.IsDBNull(0) && Convert.ToBoolean(reader.GetValue(0)),
                Note = reader.IsDBNull(1) ? null : reader.GetString(1),
                DueAt = reader.IsDBNull(2) ? null : reader.GetDateTime(2),
                DeliveredAt = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                ResponsibleEmployeeId = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                ImagePath = hasImage && !reader.IsDBNull(5) ? reader.GetString(5) : null
            };
        });
    }

    private async Task<List<SampleDueRow>> ReadDueAsync(db24804Context db)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            var rows = new List<SampleDueRow>();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT o.ExecutionOrderId, o.TransactionId, o.SampleNote, o.SampleDueAt, o.SampleDeliveredAt,
       o.SampleResponsibleEmployeeId, o.SampleReminderAt, o.SampleOwnerPenaltyAt, o.SampleManagerPenaltyAt,
       p.PartyName, t.ReferenceNumber
FROM dbo.ExecutionOrders o
JOIN dbo.Transactions t ON t.TransactionID = o.TransactionId
JOIN dbo.Parties p ON p.PartyID = t.PartyID
WHERE o.SampleRequired = 1 AND o.SampleDeliveredAt IS NULL AND o.SampleDueAt IS NOT NULL";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var invoiceId = reader.GetInt32(1);
                var number = reader.IsDBNull(10) ? invoiceId.ToString() : reader.GetString(10);
                rows.Add(new SampleDueRow
                {
                    OrderId = reader.GetInt32(0),
                    InvoiceId = invoiceId,
                    NoteText = reader.IsDBNull(2) ? "بدون وصف" : reader.GetString(2),
                    DueAt = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                    DeliveredAt = reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                    ResponsibleEmployeeId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                    ReminderAt = reader.IsDBNull(6) ? null : reader.GetDateTime(6),
                    OwnerPenaltyAt = reader.IsDBNull(7) ? null : reader.GetDateTime(7),
                    ManagerPenaltyAt = reader.IsDBNull(8) ? null : reader.GetDateTime(8),
                    Customer = reader.IsDBNull(9) ? "العميل" : reader.GetString(9),
                    Label = number,
                    Form = $"sales/invoices/{invoiceId}/execution"
                });
            }
            return rows;
        });
    }

    private async Task<string?> UsernameForEmployeeAsync(db24804Context db, int? employeeId)
    {
        if (employeeId is not int id) return null;
        return await db.Users.AsNoTracking()
            .Where(u => u.EmployeeId == id && u.IsActive != false && u.Username != null)
            .Select(u => u.Username)
            .FirstOrDefaultAsync();
    }

    private static async Task<bool> TableExistsAsync(db24804Context db, string table)
        => await ScalarAsync<int>(db, "SELECT CASE WHEN OBJECT_ID(@name, N'U') IS NULL THEN 0 ELSE 1 END", ("@name", "dbo." + table)) == 1;

    private static async Task<bool> ColumnsReadyAsync(db24804Context db, string table, string column)
    {
        var ready = await ScalarAsync<int?>(db,
            "SELECT COL_LENGTH(@table, @column)",
            ("@table", "dbo." + table), ("@column", column));
        return ready.HasValue;
    }

    private static async Task<T?> ScalarAsync<T>(db24804Context db, string sql, params (string Name, object Value)[] args)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var arg in args) Add(cmd, arg.Name, arg.Value);
            var value = await cmd.ExecuteScalarAsync();
            if (value == null || value == DBNull.Value) return default;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        });
    }

    private static async Task<int> ExecAsync(db24804Context db, string sql, params (string Name, object Value)[] args)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var arg in args) Add(cmd, arg.Name, arg.Value);
            return await cmd.ExecuteNonQueryAsync();
        });
    }

    private static async Task<T> WithConnectionAsync<T>(db24804Context db, Func<System.Data.Common.DbConnection, Task<T>> action)
    {
        var conn = db.Database.GetDbConnection();
        var opened = conn.State != System.Data.ConnectionState.Open;
        if (opened) await conn.OpenAsync();
        try { return await action(conn); }
        finally { if (opened) await conn.CloseAsync(); }
    }

    private static void Add(System.Data.Common.DbCommand cmd, string name, object value)
    {
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(parameter);
    }
}

public sealed class SampleRequest
{
    public bool Ready { get; init; }
    public bool Saved { get; init; }
    public bool Required { get; init; }
    public string? Note { get; init; }
}

public sealed class SampleFreeze
{
    public bool Known { get; init; }
    public bool Required { get; init; }
    public string? Note { get; init; }
    public string? ImagePath { get; init; }
    public int? ResponsibleEmployeeId { get; init; }
}

public sealed class SampleSnapshot
{
    public bool Ready { get; init; }
    public bool Found { get; init; }
    public bool Required { get; init; }
    public string? Note { get; init; }
    public string? ImagePath { get; init; }
    public DateTime? DueAt { get; init; }
    public DateTime? DeliveredAt { get; init; }
    public int? ResponsibleEmployeeId { get; init; }
    public string StateText => !Required ? "غير مطلوبة" : DeliveredAt.HasValue ? "تم التسليم" : "مطلوبة";
}

public sealed class SampleDueRow
{
    public int OrderId { get; init; }
    public int InvoiceId { get; init; }
    public string NoteText { get; init; } = "";
    public DateTime? DueAt { get; init; }
    public DateTime? DeliveredAt { get; init; }
    public int? ResponsibleEmployeeId { get; init; }
    public DateTime? ReminderAt { get; init; }
    public DateTime? OwnerPenaltyAt { get; init; }
    public DateTime? ManagerPenaltyAt { get; init; }
    public string Customer { get; init; } = "";
    public string Label { get; init; } = "";
    public string Form { get; init; } = "";
}
