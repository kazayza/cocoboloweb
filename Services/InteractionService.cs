using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class InteractionService : IInteractionService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly IHttpContextAccessor _http;
    private readonly RecoveryService _recovery;

    public InteractionService(IDbContextFactory<db24804Context> dbFactory, IHttpContextAccessor http, RecoveryService recovery)
    { _dbFactory = dbFactory; _http = http; _recovery = recovery; }

    // 🔐 CRM Security: بوابات صلاحية + ملكية داخل الخدمة.
    private System.Security.Claims.ClaimsPrincipal? CurrentUser => _http?.HttpContext?.User;
    private bool Allowed(Func<System.Security.Claims.ClaimsPrincipal, bool> rule)
        => CrmSecurity.Allowed(CurrentUser, rule);

    /// <summary>
    /// الاستعلام المصفى المشترك بين القائمة والمؤشرات والتصدير — تعريف واحد لكل مرشح،
    /// فلا يختلف رقم البطاقة عن نتيجة النقر عليها.
    /// </summary>
    private async Task<IQueryable<VwCustomerInteraction>> BuildFilteredQueryAsync(db24804Context db, InteractionFilterDto filter)
    {
        var crmAccess = _http.GetCrmAccessFrom();
        var query = db.VwCustomerInteractions.AsNoTracking().AsQueryable();

        if (crmAccess.HasValue)
            query = query.Where(i => i.InteractionDate >= crmAccess.Value);

        // 🏢 نطاق B2B (مصدر الحقيقة: Parties.IsB2B)
        var kind = B2bViewScope.KindOf(_http?.HttpContext?.User);
        if (kind != B2bViewScope.Kind.All)
        {
            var b2b = await B2bViewScope.ResolveB2bAsync(db);
            switch (kind)
            {
                case B2bViewScope.Kind.ExcludeB2B:
                    query = query.Where(i => !b2b.PartyIds.Contains(i.PartyId) && !b2b.OpportunityIds.Contains(i.OpportunityId));
                    break;
                case B2bViewScope.Kind.AllB2B:
                    query = query.Where(i => b2b.PartyIds.Contains(i.PartyId) || b2b.OpportunityIds.Contains(i.OpportunityId));
                    break;
                case B2bViewScope.Kind.OwnB2B:
                    var emp = await B2bViewScope.ResolveEmployeeIdAsync(db, _http?.HttpContext?.User);
                    if (emp <= 0)
                    {
                        query = query.Where(i => false);
                    }
                    else
                    {
                        var ownOpps = await B2bViewScope.ResolveOwnB2bOpportunitiesAsync(db, b2b.PartyIds, emp);
                        query = query.Where(i =>
                            ownOpps.Contains(i.OpportunityId)
                            || (b2b.PartyIds.Contains(i.PartyId) && i.EmployeeId == emp));
                    }
                    break;
            }
        }

        if (filter.OpportunityId.HasValue)
            query = query.Where(i => i.OpportunityId == filter.OpportunityId.Value);
        if (filter.EmployeeId.HasValue)
            query = query.Where(i => i.EmployeeId == filter.EmployeeId.Value);
        // مجموعة مصادر مدمجة العرض (Facebook/فيسبوك مثلًا) تتقدم على المصدر المفرد
        if (filter.SourceIds is { Count: > 0 })
        {
            var sourceIds = filter.SourceIds;
            query = query.Where(i => i.SourceId.HasValue && sourceIds.Contains(i.SourceId.Value));
        }
        else if (filter.SourceId.HasValue)
            query = query.Where(i => i.SourceId == filter.SourceId.Value);
        if (filter.AdTypeId.HasValue)
            query = query.Where(i => i.AdTypeId == filter.AdTypeId.Value);
        if (filter.StatusId.HasValue)
            query = query.Where(i => i.StatusId == filter.StatusId.Value);
        if (filter.StageBeforeId.HasValue)
            query = query.Where(i => i.StageBeforeId == filter.StageBeforeId.Value);
        if (filter.StageAfterId.HasValue)
            query = query.Where(i => i.StageAfterId == filter.StageAfterId.Value);
        if (filter.StageChangesOnly == true)
            // تغيير مرحلة = مرحلتان معروفتان ومختلفتان (غياب «قبل» في أول تواصل ليس تغييرًا)
            query = query.Where(i => i.StageBeforeId.HasValue && i.StageAfterId.HasValue
                && i.StageBeforeId.Value != i.StageAfterId.Value);
        if (filter.NoFollowUpOnly == true)
            query = query.Where(i => !i.NextFollowUpDate.HasValue);
        if (filter.FutureOnly == true)
        {
            var now = DateTime.Now;
            query = query.Where(i => i.InteractionDate > now);
        }
        if (filter.PartyId.HasValue)
            query = query.Where(i => i.PartyId == filter.PartyId.Value);
        if (filter.DateFrom.HasValue)
            query = query.Where(i => i.InteractionDate >= filter.DateFrom.Value.Date);
        if (filter.DateTo.HasValue)
            query = query.Where(i => i.InteractionDate < filter.DateTo.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            // بحث حر جزئي: الاسم أو الهاتف أو محتوى التواصل، مع توحيد صور الحروف العربية
            // (أ/إ/آ→ا، ة→ه، ى→ي) والأرقام العربية، فيطابق «احمد» اسم «أحمد».
            var term = NormalizeArabicText(filter.SearchText.Trim());
            var digits = NormalizePhoneDigits(filter.SearchText);
            var hasDigits = digits.Length >= 3;
            query = query.Where(i =>
                (i.ClientName != null && i.ClientName.Replace("أ", "ا").Replace("إ", "ا").Replace("آ", "ا")
                    .Replace("ة", "ه").Replace("ى", "ي").Contains(term)) ||
                (i.Summary != null && i.Summary.Replace("أ", "ا").Replace("إ", "ا").Replace("آ", "ا")
                    .Replace("ة", "ه").Replace("ى", "ي").Contains(term)) ||
                (i.Notes != null && i.Notes.Replace("أ", "ا").Replace("إ", "ا").Replace("آ", "ا")
                    .Replace("ة", "ه").Replace("ى", "ي").Contains(term)) ||
                (hasDigits && i.Phone != null && i.Phone.Replace(" ", "").Replace("-", "").Contains(digits)) ||
                (hasDigits && i.AllPhones != null && i.AllPhones.Replace(" ", "").Replace("-", "").Contains(digits)));
        }

        return query;
    }

    private static string NormalizeArabicText(string value) => value
        .Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ٱ', 'ا')
        .Replace('ة', 'ه').Replace('ى', 'ي').Replace('ئ', 'ي');

    /// <summary>أرقام الهاتف فقط: توحيد الأرقام العربية المشرقية وحذف المسافات والفواصل.</summary>
    private static string NormalizePhoneDigits(string value)
    {
        var chars = new List<char>(value.Length);
        foreach (var c in value)
        {
            if (c >= '0' && c <= '9') chars.Add(c);
            else if (c >= '٠' && c <= '٩') chars.Add((char)('0' + (c - '٠')));
        }
        return new string(chars.ToArray());
    }

    public async Task<PagedResult<InteractionListDto>> GetInteractionsAsync(InteractionFilterDto filter)
    {
        if (!Allowed(u => CrmSecurity.CanViewInteractionsLog(u)))
            return new PagedResult<InteractionListDto> { Items = new(), TotalCount = 0, PageNumber = filter.PageNumber, PageSize = filter.PageSize };
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = await BuildFilteredQueryAsync(db, filter);

        var total = await query.CountAsync();

        // التواصلات المؤرخة في المستقبل لا تتصدر السجل: تظهر موسومة في آخر الترتيب
        var now = DateTime.Now;
        query = filter.SortDescending
            ? query.OrderBy(i => i.InteractionDate > now ? 1 : 0)
                .ThenByDescending(i => i.InteractionDate).ThenByDescending(i => i.InteractionId)
            : query.OrderBy(i => i.InteractionDate > now ? 1 : 0)
                .ThenBy(i => i.InteractionDate).ThenBy(i => i.InteractionId);

        var items = await query.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize)
            .Select(i => new InteractionListDto
            {
                InteractionId = i.InteractionId, OpportunityId = i.OpportunityId, PartyId = i.PartyId,
                ClientName = i.ClientName ?? "", Phone = i.Phone, AllPhones = i.AllPhones,
                EmployeeId = i.EmployeeId, EmployeeName = i.EmployeeName,
                SourceId = i.SourceId, SourceName = i.SourceName, SourceIcon = i.SourceIcon,
                StatusId = i.StatusId, StatusName = i.StatusName, StatusNameAr = i.StatusNameAr,
                InteractionDate = i.InteractionDate, InteractionTime = i.InteractionTime,
                Summary = i.Summary,
                StageBeforeId = i.StageBeforeId, StageBeforeName = i.StageBeforeName,
                StageBeforeNameAr = i.StageBeforeNameAr, StageBeforeColor = i.StageBeforeColor,
                StageAfterId = i.StageAfterId, StageAfterName = i.StageAfterName,
                StageAfterNameAr = i.StageAfterNameAr, StageAfterColor = i.StageAfterColor,
                AdTypeId = i.AdTypeId, AdTypeName = i.AdTypeName, AdTypeNameAr = i.AdTypeNameAr,
                NextFollowUpDate = i.NextFollowUpDate, Notes = i.Notes,
                CreatedBy = i.CreatedBy, CreatedAt = i.CreatedAt
            }).ToListAsync();

        return new PagedResult<InteractionListDto> { Items = items, TotalCount = total, PageNumber = filter.PageNumber, PageSize = filter.PageSize };
    }

    /// <summary>
    /// مؤشرات على كامل المجموعة المصفاة خادميًا، بالتعريفات نفسها للمرشحات:
    /// اليوم [اليوم، غدًا)، الأسبوع منذ 7 أيام حتى نهاية اليوم (بلا مستقبل)،
    /// تغيير مرحلة مرحلتان معروفتان مختلفتان، بدون متابعة لا تاريخ متابعة قادم.
    /// </summary>
    public async Task<InteractionStatsDto> GetInteractionStatsAsync(InteractionFilterDto filter)
    {
        if (!Allowed(u => CrmSecurity.CanViewInteractionsLog(u)))
            return new InteractionStatsDto();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var query = await BuildFilteredQueryAsync(db, filter);

        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var weekStart = today.AddDays(-7);
        var now = DateTime.Now;

        return new InteractionStatsDto
        {
            TotalInteractions = await query.CountAsync(),
            TodayCount = await query.CountAsync(i => i.InteractionDate >= today && i.InteractionDate < tomorrow),
            WeekCount = await query.CountAsync(i => i.InteractionDate >= weekStart && i.InteractionDate < tomorrow),
            StageChanges = await query.CountAsync(i => i.StageBeforeId.HasValue && i.StageAfterId.HasValue
                && i.StageBeforeId.Value != i.StageAfterId.Value),
            NoFollowUp = await query.CountAsync(i => !i.NextFollowUpDate.HasValue),
            UniqueClients = await query.Select(i => i.PartyId).Distinct().CountAsync(),
            FutureCount = await query.CountAsync(i => i.InteractionDate > now)
        };
    }

    public async Task<List<InteractionListDto>> GetByOpportunityAsync(int opportunityId)
    {
        if (!Allowed(u => CrmSecurity.CanViewOpportunities(u) || u.HasClaim("Permission", "frm_PartiesList:View")))
            return new List<InteractionListDto>();
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.VwCustomerInteractions.AsNoTracking()
            .Where(i => i.OpportunityId == opportunityId)
            .OrderByDescending(i => i.InteractionDate).ThenByDescending(i => i.InteractionId)
            .Select(i => new InteractionListDto
            {
                InteractionId = i.InteractionId, OpportunityId = i.OpportunityId, PartyId = i.PartyId,
                ClientName = i.ClientName ?? "", Phone = i.Phone,
                EmployeeId = i.EmployeeId, EmployeeName = i.EmployeeName,
                SourceId = i.SourceId, SourceName = i.SourceName,
                InteractionDate = i.InteractionDate, InteractionTime = i.InteractionTime,
                Summary = i.Summary, StageBeforeId = i.StageBeforeId, StageBeforeName = i.StageBeforeName,
                StageAfterId = i.StageAfterId, StageAfterName = i.StageAfterName,
                NextFollowUpDate = i.NextFollowUpDate, Notes = i.Notes,
                CreatedBy = i.CreatedBy, CreatedAt = i.CreatedAt
            }).ToListAsync();
    }

    /// <summary>🏢 هل يمكن للمستخدم الحالي تسجيل/تغيير صفوف على فرصة/عميل B2B؟</summary>
    private async Task<bool> CanWriteOnB2bOpportunityAsync(db24804Context db, SalesOpportunity opp)
    {
        var isB2bParty = await db.Parties.AsNoTracking()
            .AnyAsync(p => p.PartyId == opp.PartyId && p.IsB2B);
        if (!isB2bParty) return true;

        var user = _http?.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true) return true;            // نداء داخلي
        if (B2bCrmPermissions.CanViewAll(user)) return true;                  // المدراء
        if (B2bCrmPermissions.IsB2bSpecialist(user))                          // المختص: فرصه فقط
        {
            var emp = await B2bViewScope.ResolveEmployeeIdAsync(db, user);
            return emp > 0 && opp.EmployeeId == emp;
        }
        return false;
    }

    public async Task<(bool Success, string Message)> AddQuickAsync(QuickInteractionDto dto, string userName)
    {
        if (!Allowed(CrmSecurity.CanEditOpportunities))
            return (false, CrmSecurity.DeniedMessage);
        await using var db = await _dbFactory.CreateDbContextAsync();
        try
        {
            var opp = await db.SalesOpportunities.FindAsync(dto.OpportunityId);
            if (opp == null) return (false, "الفرصة غير موجودة");

            // 🔐 ملكية: غير المدير يسجّل على فرصه أو غير المسندة فقط.
            var actor = CurrentUser;
            if (!CrmSecurity.IsTrustedInternal(actor) && !CrmSecurity.IsOpportunityManager(actor!))
            {
                var myEmp = await B2bViewScope.ResolveEmployeeIdAsync(db, actor);
                if (!CrmSecurity.OwnsRecord(actor!, opp.EmployeeId, opp.CreatedBy, myEmp))
                    return (false, CrmSecurity.NotOwnedMessage);
            }

            if (!await CanWriteOnB2bOpportunityAsync(db, opp))
                return (false, "لا يمكنك تسجيل تواصل على ملف B2B — تحتاج صلاحية B2B.");

            if (!dto.SourceId.HasValue)
                return (false, "برجاء تحديد طريقة / مصدر التواصل أولاً");

            // لا تواصل بتاريخ مستقبلي: التواصل حدث وقع فعلًا
            if (dto.InteractionDate.HasValue && dto.InteractionDate.Value > DateTime.Now.AddMinutes(5))
                return (false, "لا يمكن تسجيل تواصل بتاريخ مستقبلي — اختر تاريخًا اليوم أو قبله.");

            var oldStageId = opp.StageId;
            var newStageId = dto.StageAfterId ?? oldStageId;
            var now = DateTime.Now;
            var interactionDate = dto.InteractionDate ?? now;
            OpportunityClosureApprovalRequest? approvedClosureRequest = null;

            if ((newStageId == 4 || newStageId == 5) && !CanDirectCloseOpportunities())
            {
                approvedClosureRequest = await GetApprovedClosureExecutionRequestAsync(db, dto.OpportunityId, newStageId, userName, oldStageId);
                if (approvedClosureRequest == null)
                    return (false, "هذا الإجراء يحتاج إرسال طلب موافقة إلى مدير المبيعات أو المدير العام.");

                if (!dto.LostReasonId.HasValue && approvedClosureRequest.LostReasonId.HasValue)
                    dto.LostReasonId = approvedClosureRequest.LostReasonId;

                if (string.IsNullOrWhiteSpace(dto.LostNotes))
                    dto.LostNotes = approvedClosureRequest.RequestReasonNotes;
            }

            if (newStageId != 3 && newStageId != 4 && newStageId != 5)
            {
                if (!dto.TaskTypeId.HasValue)
                    return (false, "برجاء اختيار نوع مهمة المتابعة القادمة (اتصال، اجتماع، إلخ)");
                if (!dto.NextFollowUpDate.HasValue)
                    return (false, "تاريخ المتابعة القادم إجباري لهذه المرحلة");
            }

            var interaction = new CustomerInteraction
            {
                OpportunityId = dto.OpportunityId,
                PartyId = dto.PartyId,
                EmployeeId = dto.EmployeeId,                          // ← كان ناقص
                SourceId = dto.SourceId,                              // ← كان ناقص
                StatusId = dto.StatusId,                              // ← كان ناقص
                Summary = dto.Summary,
                StageBeforeId = dto.StageBeforeId ?? oldStageId,      // ← كان ناقص
                StageAfterId = dto.StageAfterId ?? oldStageId,
                NextFollowUpDate = CrmStages.IsClosedStage(newStageId) ? null : dto.NextFollowUpDate,
                Notes = dto.Notes,
                InteractionDate = interactionDate,
                CreatedBy = userName,
                CreatedAt = now
            };
            db.CustomerInteractions.Add(interaction);

            // إغلاق مهام المتابعة القديمة وتحديثها
            if (newStageId == 4 || newStageId == 5)
            {
                var label = newStageId == 4 ? "خسارة" : "غير مهتم";
                var tasks = await db.CrmTasks
                    .Where(t => t.OpportunityId == dto.OpportunityId && (t.Status == "Pending" || t.Status == "In Progress"))
                    .ToListAsync();
                foreach (var t in tasks)
                {
                    t.Status = "Completed";
                    t.CompletedDate = now;
                    t.CompletedBy = userName;
                    t.CompletionNotes = $"تم الإلغاء تلقائياً - العميل {label}";
                }
            }
            else if (newStageId == 3)
            {
                var tasks = await db.CrmTasks
                    .Where(t => t.OpportunityId == dto.OpportunityId && (t.Status == "Pending" || t.Status == "In Progress"))
                    .ToListAsync();
                foreach (var t in tasks)
                {
                    t.Status = "Completed";
                    t.CompletedDate = now;
                    t.CompletedBy = userName;
                    t.CompletionNotes = "تم الإغلاق تلقائياً - تم البيع بنجاح";
                }
            }
            else if (dto.NextFollowUpDate.HasValue)
            {
                var oldTasks = await db.CrmTasks
                    .Where(t => t.OpportunityId == dto.OpportunityId && (t.Status == "Pending" || t.Status == "In Progress"))
                    .ToListAsync();
                foreach (var t in oldTasks)
                {
                    t.Status = "Completed";
                    t.CompletedDate = now;
                    t.CompletedBy = userName;
                    t.CompletionNotes = "تمت المتابعة وجدولة موعد جديد";
                }

                // توليد مهمة المتابعة الجديدة في جدول المهام
                var newTask = new CrmTask
                {
                    OpportunityId = dto.OpportunityId,
                    PartyId = dto.PartyId,
                    AssignedTo = dto.EmployeeId ?? opp.EmployeeId ?? 0,
                    TaskTypeId = dto.TaskTypeId ?? 1,
                    TaskDescription = dto.Summary ?? "متابعة تواصل جديد",
                    DueDate = dto.NextFollowUpDate.Value,
                    Priority = (dto.Priority == "Medium" ? "Normal" : dto.Priority) ?? "Normal",
                    Status = "Pending",
                    ReminderEnabled = true,
                    IsActive = true,
                    CreatedBy = userName,
                    CreatedAt = now
                };
                db.CrmTasks.Add(newTask);
            }

            // Update opportunity stage + followup + lost info
            if (dto.StageAfterId.HasValue && dto.StageAfterId != oldStageId)
                opp.StageId = dto.StageAfterId.Value;

            ApplyClosureState(opp, oldStageId, newStageId, userName, now);

            if (CrmStages.IsClosedStage(newStageId))
                opp.NextFollowUpDate = null;
            else if (dto.NextFollowUpDate.HasValue)
                opp.NextFollowUpDate = dto.NextFollowUpDate.Value;

            if (dto.LostReasonId.HasValue)
                opp.LostReasonId = dto.LostReasonId;

            if (!string.IsNullOrWhiteSpace(dto.LostNotes))
                opp.LostNotes = dto.LostNotes;

            if (!string.IsNullOrWhiteSpace(dto.Summary))
                opp.Notes = dto.Summary;

            if (!string.IsNullOrWhiteSpace(dto.Notes))
                opp.Guidance = dto.Notes;

            if (!opp.LastContactDate.HasValue || interactionDate > opp.LastContactDate.Value)
                opp.LastContactDate = interactionDate;
            opp.LastUpdatedBy = userName;
            opp.LastUpdatedAt = now;

            if (newStageId == 4 || newStageId == 5)
                await SyncLeadStatusForExitStageAsync(db, dto.OpportunityId, newStageId, userName, now);

            if (approvedClosureRequest != null)
                approvedClosureRequest.Status = OpportunityClosureApprovalStatuses.Executed;

            // Update party
            var party = await db.Parties.FindAsync(dto.PartyId);
            if (party != null && (!party.LastContactDate.HasValue || interactionDate > party.LastContactDate.Value))
                party.LastContactDate = interactionDate;

            await db.SaveChangesAsync();

            // 🔁 تحويل للخسارة/غير المهتم → إشعار + مهمة لخدمة العملاء فورًا
            if (newStageId == 4 || newStageId == 5)
                await _recovery.EnsureRecoveryAssignmentAsync(dto.OpportunityId);

            return (true, "تم إضافة التفاعل بنجاح");
        }
        catch (Exception ex)
        {
            return (false, $"خطأ: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    private async Task<OpportunityClosureApprovalRequest?> GetApprovedClosureExecutionRequestAsync(db24804Context db, int opportunityId, int requestedStageId, string userName, int currentStageId)
    {
        if (opportunityId <= 0 || requestedStageId <= 0 || currentStageId <= 0 || string.IsNullOrWhiteSpace(userName))
            return null;

        return await db.OpportunityClosureApprovalRequests
            .Where(r => r.OpportunityId == opportunityId
                && r.Status == OpportunityClosureApprovalStatuses.Approved
                && r.RequestedStageId == requestedStageId
                && r.CurrentStageId == currentStageId
                && r.RequestedBy == userName)
            .OrderByDescending(r => r.ReviewedAt ?? r.RequestedAt)
            .FirstOrDefaultAsync();
    }

    private async Task SyncLeadStatusForExitStageAsync(db24804Context db, int opportunityId, int stageId, string userName, DateTime now)
    {
        var linkedLead = await db.LeadsCRMs
            .FirstOrDefaultAsync(l => l.ConvertedOpportunityId == opportunityId);

        if (linkedLead == null || linkedLead.LeadStatus != "محول")
            return;

        var reasonText = stageId == 4 ? "خسارة" : "غير مهتم";
        var oldLeadStatus = linkedLead.LeadStatus;

        linkedLead.LeadStatus = "مرفوض";
        linkedLead.RejectedReason = $"الفرصة المرتبطة أصبحت {reasonText} بعد تنفيذ الإغلاق المعتمد";

        db.LeadInteractions.Add(new LeadInteraction
        {
            LeadId = linkedLead.LeadId,
            EmployeeId = linkedLead.AssignedEmployeeId,
            InteractionType = "رفض",
            InteractionDate = now,
            Summary = $"تم تحديث حالة الـ Lead تلقائياً — الفرصة #{opportunityId} أصبحت {reasonText} بعد تنفيذ الإغلاق",
            Notes = linkedLead.RejectedReason,
            OldLeadStatus = oldLeadStatus,
            NewLeadStatus = "مرفوض",
            IsSystemGenerated = true,
            CreatedBy = userName,
            CreatedAt = now
        });
    }

    private static bool IsClosedStageId(int stageId) => stageId == 3 || stageId == 4 || stageId == 5;

    private static void ApplyClosureState(SalesOpportunity opp, int oldStageId, int newStageId, string userName, DateTime now)
    {
        var wasClosed = IsClosedStageId(oldStageId);
        var isClosed = IsClosedStageId(newStageId);

        if (!wasClosed && isClosed)
        {
            opp.ClosedAt = now;
            opp.ClosedBy = userName;
            return;
        }

        if (wasClosed && !isClosed)
        {
            opp.ClosedAt = null;
            opp.ClosedBy = null;
        }
    }

    private bool CanDirectCloseOpportunities()
    {
        var user = _http.HttpContext?.User;
        if (user == null) return false;
        return user.IsInRole("Admin")
            || user.IsInRole(SystemRoles.SalesManager)
            || user.IsInRole(SystemRoles.GeneralManager);
    }
}