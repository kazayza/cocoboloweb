using System.Data;
using System.Data.Common;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class JobOrderEngineerService
{
    public const string DesignRole = SystemRoles.DesignEngineer;
    public const string ExecutionRole = SystemRoles.ExecutionEngineer;
    public const string DesignSeat = "Design";
    public const string ExecutionSeat = "Execution";

    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly NotificationService _notify;

    public JobOrderEngineerService(IDbContextFactory<db24804Context> dbFactory, NotificationService notify)
    {
        _dbFactory = dbFactory;
        _notify = notify;
    }

    public async Task<JobEngineerView> GetAsync(int partyId, string? username)
    {
        if (partyId <= 0)
            return new JobEngineerView();

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return new JobEngineerView();

        var row = await ReadRowAsync(db, partyId);
        var names = await NamesAsync(db, row.DesignEmployeeId, row.ExecutionEmployeeId);
        var actor = await ActorAsync(db, username);
        var clientApproved = await ClientApprovedAsync(db, partyId);
        return new JobEngineerView
        {
            Ready = true,
            DesignName = names.Design,
            ExecutionName = names.Execution,
            DesignEmployeeId = row.DesignEmployeeId,
            ExecutionEmployeeId = row.ExecutionEmployeeId,
            ClientApproved = clientApproved,
            IsAssignedDesign = actor.EmployeeId.HasValue
                && actor.EmployeeId == row.DesignEmployeeId,
            IsAssignedExecution = actor.EmployeeId.HasValue
                && actor.EmployeeId == row.ExecutionEmployeeId,
            CanTransferDesign = CanTransfer(actor, DesignSeat, row, clientApproved),
            CanTransferExecution = CanTransfer(actor, ExecutionSeat, row, clientApproved)
        };
    }

    public async Task<Dictionary<int, JobEngineerNames>> NamesForPartiesAsync(IEnumerable<int> partyIds)
    {
        var result = new Dictionary<int, JobEngineerNames>();
        var ids = partyIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0) return result;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            if (!await TablesReadyAsync(db)) return result;
            var seats = new List<(int PartyId, int? DesignId, int? ExecutionId)>();
            for (var i = 0; i < ids.Count; i += 400)
                seats.AddRange(await ReadSeatsAsync(db, ids.Skip(i).Take(400).ToList()));
            var names = await EmployeeNamesAsync(db, seats
                .SelectMany(seat => new[] { seat.DesignId, seat.ExecutionId })
                .Where(id => id.HasValue)
                .Select(id => id!.Value));
            foreach (var seat in seats)
            {
                names.TryGetValue(seat.DesignId ?? 0, out var design);
                names.TryGetValue(seat.ExecutionId ?? 0, out var execution);
                result[seat.PartyId] = new JobEngineerNames
                {
                    Design = seat.DesignId.HasValue ? design ?? "غير موجود" : null,
                    Execution = seat.ExecutionId.HasValue ? execution ?? "غير موجود" : null
                };
            }
        }
        catch
        {
            return result;
        }
        return result;
    }

    public async Task<bool> UserCanOpenJobAsync(string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return false;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await ActorAsync(db, username);
        if (actor.HasDesign || actor.HasExecution) return true;
        if (actor.EmployeeId is not int employeeId) return false;
        var assigned = await AssignedPartyIdsAsync(username, ExecutionSeat);
        if (assigned.Count > 0) return true;
        assigned = await AssignedPartyIdsAsync(username, DesignSeat);
        return assigned.Count > 0;
    }

    public async Task<List<int>> AssignedPartyIdsAsync(string? username, string seat)
    {
        if (string.IsNullOrWhiteSpace(username) || (seat != DesignSeat && seat != ExecutionSeat))
            return new();

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return new();

        var actor = await ActorAsync(db, username);
        if (actor.EmployeeId is not int employeeId || employeeId <= 0)
            return new();

        var column = seat == DesignSeat ? "DesignEmployeeId" : "ExecutionEmployeeId";
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT PartyId FROM dbo.JobOrderEngineers WHERE {column} = @employee ORDER BY PartyId";
            Add(cmd, "@employee", employeeId);
            var ids = new List<int>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                ids.Add(reader.GetInt32(0));
            return ids;
        });
    }

    public async Task<bool> IsAssignedToSeatAsync(int partyId, string? username, string seat)
    {
        if (partyId <= 0 || string.IsNullOrWhiteSpace(username) || (seat != DesignSeat && seat != ExecutionSeat))
            return false;

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return false;

        var actor = await ActorAsync(db, username);
        if (actor.EmployeeId is not int employeeId || employeeId <= 0)
            return false;

        var row = await ReadRowAsync(db, partyId);
        return seat == DesignSeat
            ? row.DesignEmployeeId == employeeId
            : row.ExecutionEmployeeId == employeeId;
    }

    public async Task<JobEngineerClaim> ClaimOnOpenAsync(int partyId, string? username)
    {
        if (partyId <= 0 || string.IsNullOrWhiteSpace(username))
            return new JobEngineerClaim();

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return new JobEngineerClaim();

        var actor = await ActorAsync(db, username);
        if (!actor.HasDesign && !actor.HasExecution)
            return new JobEngineerClaim { Ready = true };
        if (actor.EmployeeId is not int employeeId)
            return new JobEngineerClaim { Ready = true, Note = "اربط الحساب بموظف قبل استلام الجوب أوردر." };

        var dealBranch = await LatestDealBranchAsync(db, partyId);
        var factoryBranch = await FactoryBranchIdAsync(db);
        var row = await ReadRowAsync(db, partyId);
        var seat = ChooseSeat(actor, employeeId, row, dealBranch, factoryBranch);
        if (seat == null)
            return new JobEngineerClaim { Ready = true };

        var claimed = await ClaimSeatAsync(db, partyId, seat, employeeId, username.Trim());
        if (!claimed)
            return new JobEngineerClaim { Ready = true };

        var names = await NamesAsync(db, seat == DesignSeat ? employeeId : row.DesignEmployeeId, seat == ExecutionSeat ? employeeId : row.ExecutionEmployeeId);
        var takenName = seat == DesignSeat ? names.Design : names.Execution;
        await EngineerAssignmentTaskCloser.CloseAsync(db, partyId,
            seat == DesignSeat ? GeneralTaskLinks.DesignKind : GeneralTaskLinks.ExecutionKind,
            username.Trim(), takenName);
        try
        {
            await NotifyClaimAsync(db, partyId, seat, takenName, username.Trim());
        }
        catch
        {
            // الاستلام محفوظ حتى لو الإشعار فشل
        }
        return new JobEngineerClaim { Ready = true, ClaimedSeat = seat };
    }

    public async Task<List<JobEngineerCandidate>> CandidatesAsync(int partyId, string seat, string? username)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return new();

        var row = await ReadRowAsync(db, partyId);
        // قائمة المرشحين نفسها خادمية: لا تظهر إلا لمن يجوز له التحويل فعلًا.
        var actor = await ActorAsync(db, username);
        if (!CanTransfer(actor, seat, row, await ClientApprovedAsync(db, partyId)))
            return new();
        var other = seat == DesignSeat ? row.ExecutionEmployeeId : row.DesignEmployeeId;
        // مهندس التنفيذ لا يُقيَّد بفرع المصنع: صفحة أمر التنفيذ تسند أي
        // صاحب دور مهندس تنفيذ مربوط بموظف، فلا تختلف القائمة بين الشاشات.
        var branch = seat == ExecutionSeat
            ? null
            : await LatestDealBranchAsync(db, partyId);
        var holders = await RoleHoldersAsync(db, seat == ExecutionSeat ? ExecutionRole : DesignRole, seat == ExecutionSeat ? "مهندس تنفيذ" : "مهندس تصميم");
        var employees = await EmployeeNamesAsync(db, holders.Select(h => h.EmployeeId).Where(id => id.HasValue).Select(id => id!.Value));

        return holders
            .Where(h => h.EmployeeId is int id && id != other && id != (seat == DesignSeat ? row.DesignEmployeeId : row.ExecutionEmployeeId) && employees.ContainsKey(id))
            .Where(h => !branch.HasValue || h.BranchId == branch.Value)
            .GroupBy(h => h.EmployeeId!.Value)
            .Select(g => new JobEngineerCandidate { EmployeeId = g.Key, Name = employees[g.Key] })
            .OrderBy(c => c.Name)
            .ToList();
    }

    public async Task<(bool Ok, string Message)> TransferAsync(int partyId, string seat, int toEmployeeId, string? reason, string? username)
    {
        var note = reason?.Trim();
        if (partyId <= 0 || toEmployeeId <= 0)
            return (false, "اختر المهندس.");
        if (string.IsNullOrWhiteSpace(note))
            return (false, "اكتب سبب التحويل.");
        if (note.Length > 300)
            note = note[..300];
        if (seat != DesignSeat && seat != ExecutionSeat)
            return (false, "الخانة غير معروفة.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return (false, "بيانات مهندسي الجوب أوردر غير متاحة حاليًا. تواصل مع مدير النظام.");

        var actor = await ActorAsync(db, username);
        var row = await ReadRowAsync(db, partyId);
        var current = seat == DesignSeat ? row.DesignEmployeeId : row.ExecutionEmployeeId;
        var clientApproved = await ClientApprovedAsync(db, partyId);
        if (!CanTransfer(actor, seat, row, clientApproved))
            return (false, seat == ExecutionSeat && clientApproved && current.HasValue
                ? "وافق العميل على الجوب أوردر. تغيير مهندس التنفيذ لمدير المصنع أو الأدمن فقط."
                : "ليس لديك صلاحية تحويل هذه الخانة.");
        if (!await TableExistsAsync(db, "JobOrderEngineerLogs"))
            return (false, "حفظ سجل مهندسي الجوب أوردر غير متاح حاليًا. تواصل مع مدير النظام.");
        if (current == toEmployeeId)
            return (false, "المهندس المختار هو المسؤول الحالي.");

        var other = seat == DesignSeat ? row.ExecutionEmployeeId : row.DesignEmployeeId;
        if (other == toEmployeeId)
            return (false, "مهندس التصميم ومهندس التنفيذ لا يكونان نفس الشخص.");

        var holders = await RoleHoldersAsync(db, seat == ExecutionSeat ? ExecutionRole : DesignRole, seat == ExecutionSeat ? "مهندس تنفيذ" : "مهندس تصميم");
        var target = holders.FirstOrDefault(h => h.EmployeeId == toEmployeeId);
        if (target == null)
            return (false, "المهندس المختار ليس له نفس الدور أو غير مربوط بموظف.");

        var branch = seat == ExecutionSeat
            ? null
            : await LatestDealBranchAsync(db, partyId);
        if (branch.HasValue && target.BranchId != branch.Value)
            return (false, "المهندس المختار ليس من فرع هذه الخانة.");

        await EnsureRowAsync(db, partyId);
        var column = seat == DesignSeat ? "DesignEmployeeId" : "ExecutionEmployeeId";
        var at = seat == DesignSeat ? "DesignAssignedAt" : "ExecutionAssignedAt";
        var by = seat == DesignSeat ? "DesignAssignedBy" : "ExecutionAssignedBy";
        await ExecAsync(db, $@"
UPDATE dbo.JobOrderEngineers
SET {column} = @to, {at} = GETDATE(), {by} = @by
WHERE PartyId = @party",
            ("@to", toEmployeeId), ("@by", username?.Trim() ?? "System"), ("@party", partyId));
        await ExecAsync(db, @"
INSERT INTO dbo.JobOrderEngineerLogs (PartyId, Seat, FromEmployeeId, ToEmployeeId, Reason, ChangedBy)
VALUES (@party, @seat, @from, @to, @reason, @by)",
            ("@party", partyId), ("@seat", seat), ("@from", (object?)current ?? DBNull.Value),
            ("@to", toEmployeeId), ("@reason", note), ("@by", username?.Trim() ?? "System"));

        var names = await NamesAsync(db, seat == DesignSeat ? toEmployeeId : null, seat == ExecutionSeat ? toEmployeeId : null);
        var newName = seat == DesignSeat ? names.Design : names.Execution;
        await EngineerAssignmentTaskCloser.CloseAsync(db, partyId,
            seat == DesignSeat ? GeneralTaskLinks.DesignKind : GeneralTaskLinks.ExecutionKind,
            username?.Trim() ?? "System", newName);
        var oldName = current.HasValue ? (await NamesAsync(db, current, current)).Design : null;
        try
        {
            await NotifyTransferAsync(db, partyId, seat, oldName, newName, target.Username, current, note, username);
        }
        catch
        {
            // التحويل وسجله محفوظان حتى لو الإشعار فشل
        }
        return (true, seat == ExecutionSeat
            ? current.HasValue ? "تم تغيير مهندس التنفيذ." : "تم تعيين مهندس التنفيذ."
            : current.HasValue ? "تم تغيير مهندس التصميم." : "تم تعيين مهندس التصميم.");
    }

    /// <summary>
    /// سياق لوحة إسناد لعميل دون رقم فاتورة: صلاحية التعيين، والمهندس
    /// الحالي، والمرشحون، وفواتير البيع المفتوحة للعميل ليختار المركز
    /// فاتورة واحدة أو يعرض اختيارًا واضحًا. اسم العميل لا يظهر إلا
    /// لمن يجوز له التعيين أو متابعة الإسناد.
    /// </summary>
    public async Task<JobEngineerAssignmentContext> AssignmentContextAsync(
        int partyId, string seat, string? username)
    {
        var context = new JobEngineerAssignmentContext { PartyId = partyId, Seat = seat };
        if (partyId <= 0 || (seat != DesignSeat && seat != ExecutionSeat))
            return context;
        await using var db = await _dbFactory.CreateDbContextAsync();
        if (!await TablesReadyAsync(db))
            return context;
        var actor = await ActorAsync(db, username);
        var row = await ReadRowAsync(db, partyId);
        var current = seat == DesignSeat ? row.DesignEmployeeId : row.ExecutionEmployeeId;
        var canAssign = CanTransfer(actor, seat, row, await ClientApprovedAsync(db, partyId));
        var authorized = canAssign || actor.IsAdmin || actor.IsFactoryManager
            || actor.IsProductionManager || actor.IsGeneralManager || actor.IsAccountManager
            || (actor.EmployeeId.HasValue
                && (actor.EmployeeId == row.DesignEmployeeId || actor.EmployeeId == row.ExecutionEmployeeId));
        if (!authorized)
            return context;
        context.Authorized = true;
        context.CanAssign = canAssign;
        context.PartyName = await db.Parties.AsNoTracking()
            .Where(p => p.PartyId == partyId).Select(p => p.PartyName)
            .FirstOrDefaultAsync() ?? "العميل";
        if (current.HasValue)
            context.CurrentName = (await NamesAsync(db, current, current)).Design;
        context.Candidates = canAssign
            ? await CandidatesAsync(partyId, seat, username)
            : new List<JobEngineerCandidate>();
        context.OpenInvoices = await db.Transactions.AsNoTracking()
            .Where(t => t.PartyId == partyId
                && t.TransactionType == TransactionTypes.Sale
                && (t.InvoiceStatus == null || t.InvoiceStatus != InvoiceStatuses.Cancelled)
                && t.IsDelivered != true)
            .OrderBy(t => t.DueDate)
            .ThenBy(t => t.TransactionId)
            .Take(20)
            .Select(t => new JobEngineerOpenInvoice
            {
                InvoiceId = t.TransactionId,
                Number = t.ReferenceNumber ?? ("#" + t.TransactionId),
                DueDate = t.DueDate
            })
            .ToListAsync();
        return context;
    }

    public async Task NotifyAcceptedAsync(int quotationId, int partyId, string? reference, int? empId, string? createdBy, int? warehouseId, string actor)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var partyName = await db.Parties.AsNoTracking()
            .Where(p => p.PartyId == partyId)
            .Select(p => p.PartyName)
            .FirstOrDefaultAsync() ?? "العميل";
        var dealBranch = await DealBranchAsync(db, empId, createdBy, warehouseId);
        var factoryBranch = await FactoryBranchIdAsync(db);
        var recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // المهندسان المسندان وحدهما، لا كل أصحاب الدور في الفرع؛
        // المقعد الفارغ مهمة إسناد لمدير المصنع في «مهامي».
        var seats = await ReadRowAsync(db, partyId);
        var seatEmployeeIds = new[] { seats.DesignEmployeeId, seats.ExecutionEmployeeId }
            .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        if (seatEmployeeIds.Count > 0)
            foreach (var username in await db.Users.AsNoTracking()
                .Where(u => u.EmployeeId != null && seatEmployeeIds.Contains(u.EmployeeId.Value)
                    && u.IsActive != false && u.Username != null)
                .Select(u => u.Username!).ToListAsync())
                recipients.Add(username);
        if (dealBranch.HasValue)
        {
            AddBranch(recipients, await RoleHoldersAsync(db, SystemRoles.SalesManager), dealBranch.Value);
            AddBranch(recipients, await RoleHoldersAsync(db, SystemRoles.GeneralManager), dealBranch.Value);
        }
        if (factoryBranch.HasValue)
        {
            AddBranch(recipients, await RoleHoldersAsync(db, SystemRoles.FactoryManager), factoryBranch.Value);
            AddBranch(recipients, await RoleHoldersAsync(db, SystemRoles.GeneralManager), factoryBranch.Value);
        }

        recipients.RemoveWhere(u => string.Equals(u, actor, StringComparison.OrdinalIgnoreCase));
        if (recipients.Count == 0)
            return;

        var number = string.IsNullOrWhiteSpace(reference) ? $"#{quotationId}" : reference.Trim();
        var title = "مراجعة جوب أوردر بعد موافقة العرض";
        var message = $"تمت الموافقة على عرض السعر {number} للعميل {partyName}. راجع بيانات الجوب أوردر وابدأ ما يلزم.";
        var form = $"customers/{partyId}/job-spec";
        foreach (var username in recipients)
        {
            await _notify.AddAsync(title, message, username, string.IsNullOrWhiteSpace(actor) ? "System" : actor,
                form, "Parties", null);
        }
    }

    private static void AddBranch(HashSet<string> target, IEnumerable<SeatHolder> holders, int branchId)
    {
        foreach (var holder in holders)
        {
            if (holder.BranchId == branchId && !string.IsNullOrWhiteSpace(holder.Username))
                target.Add(holder.Username);
        }
    }

    private static string? ChooseSeat(SeatActor actor, int employeeId, EngineerRow row, int? dealBranch, int? factoryBranch)
    {
        var designOpen = !row.DesignEmployeeId.HasValue && row.ExecutionEmployeeId != employeeId;
        var executionOpen = !row.ExecutionEmployeeId.HasValue && row.DesignEmployeeId != employeeId;
        var canDesign = actor.HasDesign && designOpen && (!dealBranch.HasValue || actor.BranchId == dealBranch);
        var canExecution = actor.HasExecution && executionOpen && (!factoryBranch.HasValue || actor.BranchId == factoryBranch);
        if (canDesign && canExecution)
            return actor.BranchId == factoryBranch ? ExecutionSeat : DesignSeat;
        if (canDesign) return DesignSeat;
        if (canExecution) return ExecutionSeat;
        return null;
    }

    /// <summary>
    /// قاعدة الخانتين (2026-12-26): مهندس التصميم المسنَد إلى العميل يعيّن
    /// مهندس التنفيذ ويغيّره في أي وقت، إلا بعد موافقة العميل على الجوب
    /// أوردر فالتغيير لمدير المصنع أو الأدمن فقط. تعيين أول مهندس تنفيذ
    /// والمقعد فارغ يبقى متاحًا لمهندس التصميم حتى بعد الموافقة، لأن
    /// إسناده إلزامي مع اعتماد أمر التنفيذ ولا يوجد مسؤول سابق يُستبدل.
    /// صاحب مقعد التنفيذ نفسه يحوّل مقعده قبل موافقة العميل فقط.
    /// </summary>
    private static bool CanTransfer(SeatActor actor, string seat, EngineerRow row, bool clientApproved)
    {
        if (actor.IsAdmin) return true;
        if (seat == ExecutionSeat)
        {
            if (actor.IsFactoryManager) return true;
            var isAssignedDesign = actor.EmployeeId.HasValue
                && actor.EmployeeId == row.DesignEmployeeId;
            if (isAssignedDesign && (!clientApproved || !row.ExecutionEmployeeId.HasValue))
                return true;
            return !clientApproved && actor.EmployeeId.HasValue
                && actor.EmployeeId == row.ExecutionEmployeeId;
        }
        if (actor.EmployeeId.HasValue && actor.EmployeeId == row.DesignEmployeeId)
            return true;
        // مقعد تصميم فارغ: مهمة تعيينه لمدير المصنع في «مهامي»، فيعيّنه
        // هو أو الأدمن. تغيير مهندس تصميم قائم يبقى لصاحب المقعد أو الأدمن.
        return !row.DesignEmployeeId.HasValue && actor.IsFactoryManager;
    }

    /// <summary>
    /// هل وافق العميل على جوب أوردر هذا العميل؟ الموافقة على أي فاتورة له
    /// تكفي، لأن مقعدي المهندسين على ملف العميل كله لا على فاتورة بعينها:
    /// موافقة مسجلة في الجولة الحالية من المراجعة، أو أمر تنفيذ معتمد.
    /// طلب تعديل لاحق يفتح جولة جديدة فلا تعود موافقة الجولة السابقة قفلًا،
    /// ما لم يكن أمر التنفيذ اعتُمد فعلًا.
    /// </summary>
    internal static async Task<bool> ClientApprovedAsync(db24804Context db, int partyId)
    {
        if (partyId <= 0) return false;
        var approvedOrder = await (from order in db.ExecutionOrders.AsNoTracking()
                                   join invoice in db.Transactions.AsNoTracking()
                                       on order.TransactionId equals invoice.TransactionId
                                   where invoice.PartyId == partyId && order.Status == "Approved"
                                   select order.ExecutionOrderId).AnyAsync();
        if (approvedOrder) return true;
        if (!await TableExistsAsync(db, "JobOrderReviewStates")
            || !await TableExistsAsync(db, "JobOrderReviews"))
            return false;
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT CASE WHEN EXISTS (
    SELECT 1
    FROM dbo.JobOrderReviewStates s
    JOIN dbo.JobOrderReviews r
      ON r.PartyId = s.PartyId AND r.TransactionId = s.TransactionId AND r.RoundNo = s.RoundNo
    WHERE s.PartyId = @party AND r.Kind = @kind
) THEN 1 ELSE 0 END";
            Add(cmd, "@party", partyId);
            Add(cmd, "@kind", JobOrderReviewService.KindClientApproved);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync() ?? 0) == 1;
        });
    }

    private static async Task<bool> TableExistsAsync(db24804Context db, string table)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.' + @table, N'U') IS NULL THEN 0 ELSE 1 END";
            Add(cmd, "@table", table);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync() ?? 0) == 1;
        });
    }

    private async Task<bool> ClaimSeatAsync(db24804Context db, int partyId, string seat, int employeeId, string username)
    {
        await EnsureRowAsync(db, partyId);
        var column = seat == DesignSeat ? "DesignEmployeeId" : "ExecutionEmployeeId";
        var other = seat == DesignSeat ? "ExecutionEmployeeId" : "DesignEmployeeId";
        var at = seat == DesignSeat ? "DesignAssignedAt" : "ExecutionAssignedAt";
        var by = seat == DesignSeat ? "DesignAssignedBy" : "ExecutionAssignedBy";
        var count = await ExecAsync(db, $@"
UPDATE dbo.JobOrderEngineers
SET {column} = @emp, {at} = GETDATE(), {by} = @by
WHERE PartyId = @party AND {column} IS NULL AND ({other} IS NULL OR {other} <> @emp)",
            ("@emp", employeeId), ("@by", username), ("@party", partyId));
        if (count != 1)
            return false;
        await ExecAsync(db, @"
INSERT INTO dbo.JobOrderEngineerLogs (PartyId, Seat, ToEmployeeId, Reason, ChangedBy)
VALUES (@party, @seat, @to, N'استلام عند فتح الإشعار', @by)",
            ("@party", partyId), ("@seat", seat), ("@to", employeeId), ("@by", username));
        return true;
    }

    private async Task NotifyClaimAsync(db24804Context db, int partyId, string seat, string? name, string actor)
    {
        var creator = await db.Quotations.AsNoTracking()
            .Where(q => q.PartyId == partyId && q.Status == QuotationStatuses.Accepted && q.CreatedBy != null)
            .OrderByDescending(q => q.AcceptedAt)
            .Select(q => q.CreatedBy)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(creator) || string.Equals(creator, actor, StringComparison.OrdinalIgnoreCase))
            return;
        var partyName = await db.Parties.AsNoTracking().Where(p => p.PartyId == partyId).Select(p => p.PartyName).FirstOrDefaultAsync() ?? "العميل";
        var label = seat == DesignSeat ? "مهندس التصميم" : "مهندس التنفيذ";
        await _notify.AddAsync("استلام جوب أوردر",
            $"استلم {name ?? "المهندس"} مهمة {label} في جوب أوردر العميل {partyName}.",
            creator, actor, $"customers/{partyId}/job-spec", "Parties", null);
    }

    private async Task NotifyTransferAsync(db24804Context db, int partyId, string seat, string? oldName, string? newName, string? newUsername, int? oldEmployeeId, string reason, string? actor)
    {
        var partyName = await db.Parties.AsNoTracking().Where(p => p.PartyId == partyId).Select(p => p.PartyName).FirstOrDefaultAsync() ?? "العميل";
        var label = seat == DesignSeat ? "مهندس التصميم" : "مهندس التنفيذ";
        var title = seat == ExecutionSeat
            ? oldEmployeeId.HasValue ? "تغيير مهندس التنفيذ" : "تعيين مهندس التنفيذ"
            : oldEmployeeId.HasValue ? "تغيير مهندس التصميم" : "تعيين مهندس التصميم";
        var message = oldEmployeeId.HasValue
            ? $"تم تغيير {label} في جوب أوردر العميل {partyName} من {oldName ?? "غير محدد"} إلى {newName ?? "المهندس"}. السبب: {reason}"
            : $"تم تعيين {newName ?? "المهندس"} {label} في جوب أوردر العميل {partyName}. السبب: {reason}";
        var form = $"customers/{partyId}/job-spec";
        var by = string.IsNullOrWhiteSpace(actor) ? "System" : actor.Trim();
        var recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(newUsername))
            recipients.Add(newUsername);
        if (oldEmployeeId is int oldId)
        {
            var oldUser = await db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == oldId && u.IsActive != false)
                .Select(u => u.Username)
                .FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(oldUser))
                recipients.Add(oldUser);
        }
        {
            // مدير المصنع ومدير الإنتاج يعرفان بكل تعيين أو تغيير للمهندسين.
            foreach (var holder in await RoleHoldersAsync(db, SystemRoles.FactoryManager))
                if (!string.IsNullOrWhiteSpace(holder.Username)) recipients.Add(holder.Username);
            foreach (var holder in await RoleHoldersAsync(db, SystemRoles.ProductionManager))
                if (!string.IsNullOrWhiteSpace(holder.Username)) recipients.Add(holder.Username);
        }
        recipients.RemoveWhere(u => string.Equals(u, by, StringComparison.OrdinalIgnoreCase));
        foreach (var username in recipients)
            await _notify.AddAsync(title, message, username, by, form, "Parties", null);
    }

    private async Task<int?> LatestDealBranchAsync(db24804Context db, int partyId)
    {
        var quote = await db.Quotations.AsNoTracking()
            .Where(q => q.PartyId == partyId && q.Status == QuotationStatuses.Accepted)
            .OrderByDescending(q => q.QuotationId)
            .Select(q => new { q.EmpId, q.CreatedBy, q.WarehouseId })
            .FirstOrDefaultAsync()
            ?? await db.Quotations.AsNoTracking()
                .Where(q => q.PartyId == partyId)
                .OrderByDescending(q => q.QuotationId)
                .Select(q => new { q.EmpId, q.CreatedBy, q.WarehouseId })
                .FirstOrDefaultAsync();
        if (quote == null)
            return null;
        return await DealBranchAsync(db, quote.EmpId, quote.CreatedBy, quote.WarehouseId);
    }

    private async Task<int?> DealBranchAsync(db24804Context db, int? empId, string? createdBy, int? warehouseId)
    {
        if (empId is int employeeId)
        {
            var branch = await db.Employees.AsNoTracking().Where(e => e.EmployeeId == employeeId).Select(e => e.BranchId).FirstOrDefaultAsync();
            if (branch.HasValue) return branch;
        }
        if (!string.IsNullOrWhiteSpace(createdBy))
        {
            var user = await db.Users.AsNoTracking()
                .Where(u => u.Username == createdBy)
                .Select(u => new { u.EmployeeId, u.DefaultBranchId })
                .FirstOrDefaultAsync();
            if (user?.EmployeeId is int linked)
            {
                var branch = await db.Employees.AsNoTracking().Where(e => e.EmployeeId == linked).Select(e => e.BranchId).FirstOrDefaultAsync();
                if (branch.HasValue) return branch;
            }
            if (user?.DefaultBranchId is int preferred)
                return preferred;
        }
        if (warehouseId is int warehouse)
            return await db.Warehouses.AsNoTracking().Where(w => w.WarehouseId == warehouse).Select(w => w.BranchId).FirstOrDefaultAsync();
        return null;
    }

    private async Task<int?> FactoryBranchIdAsync(db24804Context db)
    {
        var branches = await db.Branches.AsNoTracking()
            .Where(b => b.IsActive)
            .Select(b => new { b.BranchId, b.BranchCode, b.BranchNameAr })
            .ToListAsync();
        var byCode = branches.FirstOrDefault(b => string.Equals((b.BranchCode ?? "").Trim(), "3", StringComparison.OrdinalIgnoreCase));
        if (byCode != null) return byCode.BranchId;
        var byId = branches.FirstOrDefault(b => b.BranchId == 3);
        if (byId != null) return byId.BranchId;
        return branches.FirstOrDefault(b => (b.BranchNameAr ?? "").Contains("مصنع"))?.BranchId;
    }

    private async Task<List<SeatHolder>> RoleHoldersAsync(db24804Context db, string role, params string[] aliases)
    {
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { role.Replace(" ", "") };
        foreach (var alias in aliases)
            wanted.Add(alias.Replace(" ", ""));
        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive != false && u.Role != null && u.Username != null)
            .Select(u => new { u.Username, u.Role, u.EmployeeId, u.DefaultBranchId })
            .ToListAsync();
        var matched = users.Where(u => wanted.Contains((u.Role ?? "").Replace(" ", "")));
        return await WithBranchesAsync(db, matched.Select(u => (u.Username!, u.EmployeeId, u.DefaultBranchId)));
    }

    private async Task<List<SeatHolder>> WithBranchesAsync(db24804Context db, IEnumerable<(string Username, int? EmployeeId, int? DefaultBranchId)> users)
    {
        var list = users.ToList();
        var employeeIds = list.Where(u => u.EmployeeId.HasValue).Select(u => u.EmployeeId!.Value).Distinct().ToList();
        var branches = employeeIds.Count == 0
            ? new Dictionary<int, int?>()
            : await db.Employees.AsNoTracking()
                .Where(e => employeeIds.Contains(e.EmployeeId) && (e.EndDate == null || e.EndDate > DateTime.Today))
                .ToDictionaryAsync(e => e.EmployeeId, e => e.BranchId);
        return list.Select(u =>
        {
            int? branch = u.DefaultBranchId;
            if (u.EmployeeId is int id && branches.TryGetValue(id, out var employeeBranch) && employeeBranch.HasValue)
                branch = employeeBranch;
            else if (u.EmployeeId is int ended && !branches.ContainsKey(ended))
                return new SeatHolder(u.Username, null, branch);
            return new SeatHolder(u.Username, u.EmployeeId, branch);
        }).ToList();
    }

    private async Task<SeatActor> ActorAsync(db24804Context db, string? username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return new SeatActor();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => new { u.UserId, u.EmployeeId, u.DefaultBranchId, u.Role })
            .FirstOrDefaultAsync();
        if (user == null)
            return new SeatActor();
        int? branch = user.DefaultBranchId;
        if (user.EmployeeId is int employeeId)
        {
            var employeeBranch = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId && (e.EndDate == null || e.EndDate > DateTime.Today))
                .Select(e => e.BranchId)
                .FirstOrDefaultAsync();
            if (employeeBranch.HasValue)
                branch = employeeBranch;
        }
        var role = (user.Role ?? "").Replace(" ", "").Replace("_", "").Replace("-", "");
        return new SeatActor
        {
            EmployeeId = user.EmployeeId,
            BranchId = branch,
            HasDesign = role.Equals(DesignRole, StringComparison.OrdinalIgnoreCase) || role.Equals("مهندستصميم", StringComparison.Ordinal),
            HasExecution = role.Equals(ExecutionRole, StringComparison.OrdinalIgnoreCase)
                || role.Equals("مهندستنفيذ", StringComparison.Ordinal)
                || role.Equals("مهندسالتنفيذ", StringComparison.Ordinal),
            IsAdmin = role.Equals("Admin", StringComparison.OrdinalIgnoreCase),
            IsFactoryManager = role.Equals(SystemRoles.FactoryManager, StringComparison.OrdinalIgnoreCase),
            IsProductionManager = role.Equals(SystemRoles.ProductionManager, StringComparison.OrdinalIgnoreCase),
            IsGeneralManager = role.Equals(SystemRoles.GeneralManager, StringComparison.OrdinalIgnoreCase),
            IsAccountManager = role.Equals(SystemRoles.AccountManager, StringComparison.OrdinalIgnoreCase)
        };
    }

    private static async Task<Dictionary<int, string>> EmployeeNamesAsync(db24804Context db, IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0)
            return new();
        return await db.Employees.AsNoTracking()
            .Where(e => list.Contains(e.EmployeeId))
            .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);
    }

    private static async Task<(string? Design, string? Execution)> NamesAsync(db24804Context db, int? designId, int? executionId)
    {
        var names = await EmployeeNamesAsync(db, new[] { designId, executionId }.Where(id => id.HasValue).Select(id => id!.Value));
        names.TryGetValue(designId ?? 0, out var design);
        names.TryGetValue(executionId ?? 0, out var execution);
        return (design, execution);
    }

    private static async Task<List<(int PartyId, int? DesignId, int? ExecutionId)>> ReadSeatsAsync(db24804Context db, List<int> ids)
    {
        if (ids.Count == 0) return new();
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            var parameters = new List<string>();
            for (var i = 0; i < ids.Count; i++)
            {
                var name = "@p" + i;
                parameters.Add(name);
                Add(cmd, name, ids[i]);
            }
            cmd.CommandText = $@"
SELECT PartyId, DesignEmployeeId, ExecutionEmployeeId
FROM dbo.JobOrderEngineers
WHERE PartyId IN ({string.Join(", ", parameters)})";
            var rows = new List<(int, int?, int?)>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                rows.Add((
                    reader.GetInt32(0),
                    reader.IsDBNull(1) ? null : reader.GetInt32(1),
                    reader.IsDBNull(2) ? null : reader.GetInt32(2)));
            }
            return rows;
        });
    }

    private async Task<EngineerRow> ReadRowAsync(db24804Context db, int partyId)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT DesignEmployeeId, ExecutionEmployeeId
FROM dbo.JobOrderEngineers
WHERE PartyId = @party";
            Add(cmd, "@party", partyId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                return new EngineerRow();
            return new EngineerRow
            {
                DesignEmployeeId = reader.IsDBNull(0) ? null : reader.GetInt32(0),
                ExecutionEmployeeId = reader.IsDBNull(1) ? null : reader.GetInt32(1)
            };
        });
    }

    private async Task EnsureRowAsync(db24804Context db, int partyId)
    {
        await ExecAsync(db, @"
IF NOT EXISTS (SELECT 1 FROM dbo.JobOrderEngineers WHERE PartyId = @party)
    INSERT INTO dbo.JobOrderEngineers (PartyId) VALUES (@party)",
            ("@party", partyId));
    }

    private static async Task<bool> TablesReadyAsync(db24804Context db)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.JobOrderEngineers', N'U') IS NULL THEN 0 ELSE 1 END";
            var value = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(value) == 1;
        });
    }

    private static async Task<int> ExecAsync(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            return await cmd.ExecuteNonQueryAsync();
        });
    }

    private static void Add(DbCommand cmd, string name, object value)
    {
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(parameter);
    }

    private static async Task<T> WithConnectionAsync<T>(db24804Context db, Func<DbConnection, Task<T>> action)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            await connection.OpenAsync();
        try
        {
            return await action(connection);
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }
    }

    private sealed class EngineerRow
    {
        public int? DesignEmployeeId { get; init; }
        public int? ExecutionEmployeeId { get; init; }
    }

    private sealed class SeatActor
    {
        public int? EmployeeId { get; init; }
        public int? BranchId { get; init; }
        public bool HasDesign { get; init; }
        public bool HasExecution { get; init; }
        public bool IsAdmin { get; init; }
        public bool IsFactoryManager { get; init; }
        public bool IsProductionManager { get; init; }
        public bool IsGeneralManager { get; init; }
        public bool IsAccountManager { get; init; }
    }

    private sealed record SeatHolder(string Username, int? EmployeeId, int? BranchId);
}

public sealed class JobEngineerNames
{
    public string? Design { get; init; }
    public string? Execution { get; init; }
}

public sealed class JobEngineerView
{
    public bool Ready { get; init; }
    public string? DesignName { get; init; }
    public string? ExecutionName { get; init; }
    public int? DesignEmployeeId { get; init; }
    public int? ExecutionEmployeeId { get; init; }
    public bool ClientApproved { get; init; }
    public bool IsAssignedDesign { get; init; }
    public bool IsAssignedExecution { get; init; }
    public bool CanTransferDesign { get; init; }
    public bool CanTransferExecution { get; init; }
}

public sealed class JobEngineerClaim
{
    public bool Ready { get; init; }
    public string? ClaimedSeat { get; init; }
    public string? Note { get; init; }
}

public sealed class JobEngineerCandidate
{
    public int EmployeeId { get; init; }
    public string Name { get; set; } = "";
}


/// <summary>سياق لوحة إسناد مهندس لعميل في مركز المراجعة.</summary>
public sealed class JobEngineerAssignmentContext
{
    public int PartyId { get; init; }
    public string Seat { get; init; } = "";
    public bool Authorized { get; set; }
    public bool CanAssign { get; set; }
    public string? PartyName { get; set; }
    public string? CurrentName { get; set; }
    public List<JobEngineerCandidate> Candidates { get; set; } = new();
    public List<JobEngineerOpenInvoice> OpenInvoices { get; set; } = new();
}

public sealed class JobEngineerOpenInvoice
{
    public int InvoiceId { get; init; }
    public string Number { get; init; } = "";
    public DateTime? DueDate { get; init; }
}
