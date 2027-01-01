using System;
using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace COCOBOLOERPNEW.Services;

public class TaskService : ITaskService
{
    private readonly db24804Context _db;
    private readonly IHttpContextAccessor _http;
    private readonly NotificationService _notify;
    private readonly IAuditService _audit;
    private readonly ILogger<TaskService> _logger;
    private readonly IDbContextFactory<db24804Context>? _dbFactory;

    public TaskService(db24804Context db, IHttpContextAccessor http, NotificationService notify, IAuditService audit, ILogger<TaskService> logger,
        IDbContextFactory<db24804Context>? dbFactory = null)
    {
        _db = db;
        _http = http;
        _notify = notify;
        _audit = audit;
        _logger = logger;
        _dbFactory = dbFactory;
    }

    // ⚡ صف موحّد داخلي: تُسقَط عليه المصادر الثلاثة بشكل واحد حتى تُدمج
    // داخل قاعدة البيانات (UNION ALL) وتُفرز وتُصفّح هناك بدل تحميل الكل.
    private sealed class UnifiedTaskRow
    {
        public int SourceRank { get; set; }
        public int TaskId { get; set; }
        public int? OpportunityId { get; set; }
        public int? PartyId { get; set; }
        public int? LeadId { get; set; }
        public bool IsLeadTask { get; set; }
        public string? ClientName { get; set; }
        public string? Phone { get; set; }
        public string? CampaignName { get; set; }
        public string? Platform { get; set; }
        public int AssignedTo { get; set; }
        public string? AssignedToName { get; set; }
        public int? TaskTypeId { get; set; }
        public string? TaskTypeName { get; set; }
        public string? TaskTypeNameAr { get; set; }
        public string? TaskDescription { get; set; }
        public DateTime DueDate { get; set; }
        public TimeOnly? DueTime { get; set; }
        public string Priority { get; set; } = "Medium";
        public string Status { get; set; } = "Pending";
        public DateTime? StartedAt { get; set; }
        public string? StartedBy { get; set; }
        public string? StartNotes { get; set; }
        public DateTime? CompletedDate { get; set; }
        public string? CompletedBy { get; set; }
        public string? CompletionNotes { get; set; }
        public bool ReminderEnabled { get; set; }
        public int? ReminderMinutes { get; set; }
        public bool IsActive { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? AssignmentSource { get; set; }
        public string? TaskScope { get; set; }
        public string TaskDueStatus { get; set; } = "";
        public int? DaysUntilDue { get; set; }
    }
    public async Task<PagedResult<TaskListDto>> GetTasksAsync(TaskFilterDto filter)
    {
        var crmAccess = _http.GetCrmAccessFrom();
        var query = _db.VwCrmTasks.AsNoTracking().AsQueryable();

        query = query.Where(t => t.Status != "Completed" && t.Status != "Cancelled");

        if (crmAccess.HasValue)
            query = query.Where(t => t.CreatedAt >= crmAccess.Value);

        // 🏢 نطاق B2B (مصدر الحقيقة: Parties.IsB2B)
        var kind = B2bViewScope.KindOf(_http?.HttpContext?.User);
        if (kind != B2bViewScope.Kind.All)
        {
            var b2b = await B2bViewScope.ResolveB2bAsync(_db);
            switch (kind)
            {
                case B2bViewScope.Kind.ExcludeB2B:
                    query = query.Where(t =>
                        !(t.PartyId.HasValue && b2b.PartyIds.Contains(t.PartyId.Value))
                        && !(t.OpportunityId.HasValue && b2b.OpportunityIds.Contains(t.OpportunityId.Value)));
                    break;
                case B2bViewScope.Kind.AllB2B:
                    query = query.Where(t =>
                        (t.PartyId.HasValue && b2b.PartyIds.Contains(t.PartyId.Value))
                        || (t.OpportunityId.HasValue && b2b.OpportunityIds.Contains(t.OpportunityId.Value)));
                    break;
                case B2bViewScope.Kind.OwnB2B:
                    var emp = await B2bViewScope.ResolveEmployeeIdAsync(_db, _http?.HttpContext?.User);
                    if (emp <= 0)
                    {
                        query = query.Where(t => false);
                    }
                    else
                    {
                        var ownOpps = await B2bViewScope.ResolveOwnB2bOpportunitiesAsync(_db, b2b.PartyIds, emp);
                        query = query.Where(t =>
                            (t.OpportunityId.HasValue && ownOpps.Contains(t.OpportunityId.Value))
                            || (!t.OpportunityId.HasValue && t.PartyId.HasValue
                                && b2b.PartyIds.Contains(t.PartyId.Value) && t.AssignedTo == emp));
                    }
                    break;
            }
        }

        if (filter.OpportunityId.HasValue)
            query = query.Where(t => t.OpportunityId == filter.OpportunityId.Value);
        if (filter.AssignedTo.HasValue)
            query = query.Where(t => t.AssignedTo == filter.AssignedTo.Value);
        if (filter.TaskTypeId.HasValue)
            query = query.Where(t => t.TaskTypeId == filter.TaskTypeId.Value);
        if (!string.IsNullOrWhiteSpace(filter.Status))
            query = query.Where(t => t.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Priority))
        {
            var dbPriority = filter.Priority == "Medium" ? "Normal" : filter.Priority;
            query = query.Where(t => t.Priority == dbPriority);
        }
        if (filter.IsOverdue == true)
            query = query.Where(t => t.DueDate < DateTime.Today && t.Status != "Completed");
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var s = filter.SearchText.Trim();
            query = query.Where(StringExtensions.NormalizedContains<VwCrmTask>(x => x.TaskDescription, StringExtensions.SearchLikePattern(s))
                    .Or(StringExtensions.NormalizedContains<VwCrmTask>(x => x.ClientName, StringExtensions.SearchLikePattern(s))));
        }
        // ⚡ المصدر الأول (عرض المهام) مع ربط بيانات البدء من جدول المهام:
        // نفس استبعاد نطاقي «عام/ليد» ونفس إثراء حقول البدء كما كانا بعد التحميل.
        var rowsA = from t in query
                    join m in _db.CrmTasks.AsNoTracking() on t.TaskId equals m.TaskId into metaGroup
                    from m in metaGroup.DefaultIfEmpty()
                    where m == null || (m.TaskScope != TaskScopes.General && m.TaskScope != TaskScopes.Lead)
                    select new UnifiedTaskRow
                    {
                        SourceRank = 0,
                        TaskId = t.TaskId,
                        OpportunityId = t.OpportunityId,
                        PartyId = t.PartyId,
                        LeadId = null,
                        IsLeadTask = false,
                        ClientName = t.ClientName,
                        Phone = t.Phone,
                        CampaignName = null,
                        Platform = null,
                        AssignedTo = t.AssignedTo,
                        AssignedToName = t.AssignedToName,
                        TaskTypeId = t.TaskTypeId,
                        TaskTypeName = t.TaskTypeName,
                        TaskTypeNameAr = t.TaskTypeNameAr,
                        TaskDescription = t.TaskDescription,
                        DueDate = t.DueDate,
                        DueTime = t.DueTime,
                        Priority = t.Priority,
                        Status = t.Status,
                        StartedAt = m != null ? m.StartedAt : null,
                        StartedBy = m != null ? m.StartedBy : null,
                        StartNotes = m != null ? m.StartNotes : null,
                        CompletedDate = t.CompletedDate,
                        CompletedBy = t.CompletedBy,
                        CompletionNotes = t.CompletionNotes,
                        ReminderEnabled = t.ReminderEnabled,
                        ReminderMinutes = t.ReminderMinutes,
                        IsActive = t.IsActive,
                        CreatedBy = t.CreatedBy,
                        CreatedAt = t.CreatedAt,
                        AssignmentSource = m != null ? m.AssignmentSource : null,
                        TaskScope = m != null ? m.TaskScope : null,
                        TaskDueStatus = t.TaskDueStatus,
                        DaysUntilDue = t.DaysUntilDue
                    };
        var leadQuery = _db.LeadInteractions.AsNoTracking()
            .Where(i => i.NextFollowUpDate.HasValue && !i.IsCompleted && !i.Lead.IsConverted && i.Lead.LeadStatus != "محول" && i.Lead.LeadStatus != "مرفوض");

        if (crmAccess.HasValue)
            leadQuery = leadQuery.Where(i => i.CreatedAt >= crmAccess.Value);
        if (filter.AssignedTo.HasValue)
            leadQuery = leadQuery.Where(i => i.Lead.AssignedEmployeeId == filter.AssignedTo.Value || i.EmployeeId == filter.AssignedTo.Value);
        if (filter.IsOverdue == true)
            leadQuery = leadQuery.Where(i => i.NextFollowUpDate.Value < DateTime.Today);
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var s = filter.SearchText.Trim();
            leadQuery = leadQuery.Where(StringExtensions.NormalizedContains<LeadInteraction>(x => x.Summary, StringExtensions.SearchLikePattern(s))
                    .Or(StringExtensions.NormalizedContains<LeadInteraction>(x => x.Lead.FullName, StringExtensions.SearchLikePattern(s))));
        }
        // ⚡ المصدر الثاني (متابعات الليدز): نفس الحقول والاشتقاقات — اسم
        // المسؤول من موظف الإسناد عند وجوده وإلا موظف التفاعل كما كان.
        var rowsB = from i in leadQuery
                    join ae in _db.Employees.AsNoTracking() on i.Lead.AssignedEmployeeId equals ae.EmployeeId into aeGroup
                    from ae in aeGroup.DefaultIfEmpty()
                    select new UnifiedTaskRow
                    {
                        SourceRank = 1,
                        TaskId = i.LeadInteractionId + 1000000,
                        OpportunityId = null,
                        PartyId = null,
                        LeadId = i.LeadId,
                        IsLeadTask = true,
                        ClientName = i.Lead.FullName ?? "غير محدد",
                        Phone = i.Lead.Phone ?? "",
                        CampaignName = i.Lead.CampaignName,
                        Platform = i.Lead.Platform,
                        AssignedTo = i.Lead.AssignedEmployeeId ?? i.EmployeeId ?? 0,
                        AssignedToName = ae != null ? ae.FullName : (i.Employee != null ? i.Employee.FullName : "غير محدد"),
                        TaskTypeId = null,
                        TaskTypeName = null,
                        TaskTypeNameAr = null,
                        TaskDescription = "متابعة Lead: " + (i.Summary ?? "تواصل مستحق"),
                        DueDate = i.NextFollowUpDate!.Value,
                        DueTime = null,
                        Priority = "Normal",
                        Status = "Pending",
                        StartedAt = null,
                        StartedBy = null,
                        StartNotes = null,
                        CompletedDate = null,
                        CompletedBy = null,
                        CompletionNotes = null,
                        ReminderEnabled = false,
                        ReminderMinutes = null,
                        IsActive = true,
                        CreatedBy = i.CreatedBy,
                        CreatedAt = i.CreatedAt,
                        AssignmentSource = null,
                        TaskScope = null,
                        TaskDueStatus = "",
                        DaysUntilDue = null
                    };
        var leadCrmTaskQuery = _db.CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.LeadId != null && t.TaskScope == TaskScopes.Lead);

        if (crmAccess.HasValue)
            leadCrmTaskQuery = leadCrmTaskQuery.Where(t => t.CreatedAt >= crmAccess.Value);
        if (filter.AssignedTo.HasValue)
            leadCrmTaskQuery = leadCrmTaskQuery.Where(t => t.AssignedTo == filter.AssignedTo.Value);
        if (filter.TaskTypeId.HasValue)
            leadCrmTaskQuery = leadCrmTaskQuery.Where(t => t.TaskTypeId == filter.TaskTypeId.Value);
        if (!string.IsNullOrWhiteSpace(filter.Status))
            leadCrmTaskQuery = leadCrmTaskQuery.Where(t => t.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Priority))
        {
            var dbPriority = filter.Priority == "Medium" ? "Normal" : filter.Priority;
            leadCrmTaskQuery = leadCrmTaskQuery.Where(t => t.Priority == dbPriority);
        }
        if (filter.IsOverdue == true)
            leadCrmTaskQuery = leadCrmTaskQuery.Where(t => t.DueDate < DateTime.Today && t.Status != "Completed");
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var s = filter.SearchText.Trim();
            leadCrmTaskQuery = leadCrmTaskQuery.Where(StringExtensions.NormalizedContains<CrmTask>(x => x.TaskDescription, StringExtensions.SearchLikePattern(s)));
        }
        // ⚡ المصدر الثالث (مهام ليدز CRM): الربط الداخلي مع الليد نفسه شرط
        // الظهور كما كان (المهمة بلا ليد موجود لا تظهر)، وحالة الاستحقاق
        // تُحسب بعد التحميل بنفس صيغتها لأنها دالة تاريخ فقط.
        var rowsC = from t in leadCrmTaskQuery
                    join l in _db.LeadsCRMs.AsNoTracking() on t.LeadId equals l.LeadId
                    select new UnifiedTaskRow
                    {
                        SourceRank = 2,
                        TaskId = t.TaskId,
                        OpportunityId = null,
                        PartyId = null,
                        LeadId = t.LeadId,
                        IsLeadTask = true,
                        ClientName = l.FullName,
                        Phone = l.Phone,
                        CampaignName = l.CampaignName,
                        Platform = l.Platform,
                        AssignedTo = t.AssignedTo,
                        AssignedToName = t.AssignedToNavigation.FullName,
                        TaskTypeId = t.TaskTypeId,
                        TaskTypeName = t.TaskType != null ? t.TaskType.TaskTypeName : null,
                        TaskTypeNameAr = t.TaskType != null ? t.TaskType.TaskTypeNameAr : null,
                        TaskDescription = t.TaskDescription,
                        DueDate = t.DueDate,
                        DueTime = t.DueTime,
                        Priority = t.Priority,
                        Status = t.Status,
                        StartedAt = t.StartedAt,
                        StartedBy = t.StartedBy,
                        StartNotes = t.StartNotes,
                        CompletedDate = t.CompletedDate,
                        CompletedBy = t.CompletedBy,
                        CompletionNotes = t.CompletionNotes,
                        ReminderEnabled = t.ReminderEnabled,
                        ReminderMinutes = t.ReminderMinutes,
                        IsActive = t.IsActive,
                        CreatedBy = t.CreatedBy,
                        CreatedAt = t.CreatedAt,
                        AssignmentSource = t.AssignmentSource,
                        TaskScope = t.TaskScope,
                        TaskDueStatus = "",
                        DaysUntilDue = null
                    };
        // ⚡ الدمج والفرز والعدّ والتصفح داخل قاعدة البيانات: فلاتر موحدة
        // على الصف المدمج (الطرف/نطاق الاستحقاق) بنفس معنى فلاتر المستدعين.
        var unified = rowsA.Concat(rowsB).Concat(rowsC);

        if (filter.PartyId.HasValue)
            unified = unified.Where(r => r.PartyId == filter.PartyId.Value);
        if (filter.DateFrom.HasValue)
            unified = unified.Where(r => r.DueDate.Date >= filter.DateFrom.Value.Date);
        if (filter.DateTo.HasValue)
            unified = unified.Where(r => r.DueDate.Date <= filter.DateTo.Value.Date);

        var total = await unified.CountAsync();

        unified = filter.SortBy switch
        {
            "DueDate" => filter.SortDescending
                ? unified.OrderByDescending(r => r.DueDate).ThenBy(r => r.SourceRank).ThenBy(r => r.TaskId)
                : unified.OrderBy(r => r.DueDate).ThenBy(r => r.SourceRank).ThenBy(r => r.TaskId),
            "Priority" => filter.SortDescending
                ? unified.OrderByDescending(r => r.Priority).ThenBy(r => r.SourceRank).ThenBy(r => r.TaskId)
                : unified.OrderBy(r => r.Priority).ThenBy(r => r.SourceRank).ThenBy(r => r.TaskId),
            _ => filter.SortDescending
                ? unified.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.SourceRank).ThenBy(r => r.TaskId)
                : unified.OrderBy(r => r.CreatedAt).ThenBy(r => r.SourceRank).ThenBy(r => r.TaskId)
        };

        var pageRows = await unified
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync();

        var today = DateTime.Today;
        var items = pageRows.Select(r =>
        {
            var dto = new TaskListDto
            {
                TaskId = r.TaskId,
                OpportunityId = r.OpportunityId,
                PartyId = r.PartyId,
                LeadId = r.LeadId,
                IsLeadTask = r.IsLeadTask,
                ClientName = r.ClientName,
                Phone = r.Phone,
                CampaignName = r.CampaignName,
                Platform = r.Platform,
                AssignedTo = r.AssignedTo,
                AssignedToName = r.AssignedToName,
                TaskTypeId = r.TaskTypeId,
                TaskTypeName = r.TaskTypeName,
                TaskTypeNameAr = r.TaskTypeNameAr,
                TaskDescription = r.TaskDescription,
                DueDate = r.DueDate,
                DueTime = r.DueTime,
                Priority = r.Priority,
                Status = r.Status,
                StartedAt = r.StartedAt,
                StartedBy = r.StartedBy,
                StartNotes = r.StartNotes,
                CompletedDate = r.CompletedDate,
                CompletedBy = r.CompletedBy,
                CompletionNotes = r.CompletionNotes,
                ReminderEnabled = r.ReminderEnabled,
                ReminderMinutes = r.ReminderMinutes,
                IsActive = r.IsActive,
                CreatedBy = r.CreatedBy,
                CreatedAt = r.CreatedAt,
                AssignmentSource = r.AssignmentSource,
                TaskScope = r.TaskScope,
                TaskDueStatus = r.TaskDueStatus,
                DaysUntilDue = r.DaysUntilDue
            };
            if (r.SourceRank == 2)
            {
                dto.TaskDueStatus = r.Status == "Completed" ? "Completed" : r.Status == "Cancelled" ? "Cancelled" : (r.DueDate.Date < today ? "Overdue" : (r.DueDate.Date == today ? "Today" : "Upcoming"));
                dto.DaysUntilDue = (r.DueDate.Date - today).Days;
            }
            return dto;
        }).ToList();

        return new PagedResult<TaskListDto> { Items = items, TotalCount = total, PageNumber = filter.PageNumber, PageSize = filter.PageSize };
    }

    public async Task<List<TaskListDto>> GetByOpportunityAsync(int opportunityId)
    {
        var items = await _db.CrmTasks.AsNoTracking()
            .Where(t => t.OpportunityId == opportunityId && t.IsActive)
            .OrderByDescending(t => t.DueDate)
            .ThenByDescending(t => t.TaskId)
            .Select(t => new TaskListDto
            {
                TaskId = t.TaskId,
                OpportunityId = t.OpportunityId,
                PartyId = t.PartyId,
                ClientName = t.Party != null ? t.Party.PartyName : null,
                Phone = t.Party != null ? t.Party.Phone : null,
                AssignedTo = t.AssignedTo,
                AssignedToName = t.AssignedToNavigation.FullName,
                TaskTypeId = t.TaskTypeId,
                TaskTypeName = t.TaskType != null ? t.TaskType.TaskTypeName : null,
                TaskTypeNameAr = t.TaskType != null ? t.TaskType.TaskTypeNameAr : null,
                TaskDescription = t.TaskDescription,
                DueDate = t.DueDate,
                DueTime = t.DueTime,
                Priority = t.Priority,
                Status = t.Status,
                StartedAt = t.StartedAt,
                StartedBy = t.StartedBy,
                StartNotes = t.StartNotes,
                CompletedDate = t.CompletedDate,
                CompletedBy = t.CompletedBy,
                CompletionNotes = t.CompletionNotes,
                ReminderEnabled = t.ReminderEnabled,
                ReminderMinutes = t.ReminderMinutes,
                IsActive = t.IsActive,
                CreatedBy = t.CreatedBy,
                CreatedAt = t.CreatedAt,
                AssignmentSource = t.AssignmentSource,
                TaskScope = t.TaskScope,
                TaskDueStatus = t.Status == "Completed" ? "Completed" : t.Status == "Cancelled" ? "Cancelled" : (t.DueDate.Date < DateTime.Today ? "Overdue" : (t.DueDate.Date == DateTime.Today ? "Today" : "Upcoming")),
                DaysUntilDue = (t.DueDate.Date - DateTime.Today).Days
            })
            .ToListAsync();

        return items;
    }

    public async Task<List<TaskListDto>> GetByLeadAsync(int leadId)
    {
        var lead = await _db.LeadsCRMs.AsNoTracking().FirstOrDefaultAsync(l => l.LeadId == leadId);
        if (lead == null) return new();

        return await _db.CrmTasks.AsNoTracking()
            .Include(t => t.AssignedToNavigation)
            .Include(t => t.TaskType)
            .Where(t => t.LeadId == leadId && t.IsActive && t.TaskScope == TaskScopes.Lead)
            .OrderByDescending(t => t.DueDate)
            .ThenByDescending(t => t.TaskId)
            .Select(t => new TaskListDto
            {
                TaskId = t.TaskId,
                LeadId = t.LeadId,
                IsLeadTask = true,
                ClientName = lead.FullName,
                Phone = lead.Phone,
                CampaignName = lead.CampaignName,
                Platform = lead.Platform,
                AssignedTo = t.AssignedTo,
                AssignedToName = t.AssignedToNavigation.FullName,
                TaskTypeId = t.TaskTypeId,
                TaskTypeName = t.TaskType != null ? t.TaskType.TaskTypeName : null,
                TaskTypeNameAr = t.TaskType != null ? t.TaskType.TaskTypeNameAr : null,
                TaskDescription = t.TaskDescription,
                DueDate = t.DueDate,
                DueTime = t.DueTime,
                Priority = t.Priority,
                Status = t.Status,
                StartedAt = t.StartedAt,
                StartedBy = t.StartedBy,
                StartNotes = t.StartNotes,
                CompletedDate = t.CompletedDate,
                CompletedBy = t.CompletedBy,
                CompletionNotes = t.CompletionNotes,
                ReminderEnabled = t.ReminderEnabled,
                ReminderMinutes = t.ReminderMinutes,
                IsActive = t.IsActive,
                CreatedBy = t.CreatedBy,
                CreatedAt = t.CreatedAt,
                AssignmentSource = t.AssignmentSource,
                TaskScope = t.TaskScope,
                TaskDueStatus = t.Status == "Completed" ? "Completed" : t.Status == "Cancelled" ? "Cancelled" : (t.DueDate.Date < DateTime.Today ? "Overdue" : (t.DueDate.Date == DateTime.Today ? "Today" : "Upcoming")),
                DaysUntilDue = (t.DueDate.Date - DateTime.Today).Days
            })
            .ToListAsync();
    }

    public async Task<List<TaskListDto>> GetGeneralTasksAsync(string userName)
    {
        await AutoCloseResolvedAssignmentTasksAsync(userName);
        var currentEmployeeId = await ResolveEmployeeIdAsync(userName);
        var canManageAll = CanManageGeneralTasks();

        var query = _db.CrmTasks.AsNoTracking()
            .Include(t => t.AssignedToNavigation)
            .Include(t => t.TaskType)
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General);

        if (!canManageAll)
        {
            // نفس نطاق «مهامي» وحوار التفاصيل: المسؤول والمنشئ والمذكور
            // في الخيط والمدير المباشر (ومن فوقه) ومدير فرع المسؤول.
            var visibleAssignees = currentEmployeeId.HasValue
                ? await VisibleAssigneeIdsAsync(currentEmployeeId.Value)
                : new List<int>();
            var mentionedIds = currentEmployeeId.HasValue
                ? await MentionedTaskIdsAsync(currentEmployeeId.Value)
                : new List<int>();
            query = query.Where(t => t.CreatedBy == userName
                || visibleAssignees.Contains(t.AssignedTo)
                || mentionedIds.Contains(t.TaskId));
        }

        return await ProjectTasksAsync(query);
    }

    /// <summary>موظفون يرى المستخدم مهامهم بصفته مديرهم المباشر أو مدير فرعهم</summary>
    private async Task<List<int>> VisibleAssigneeIdsAsync(int employeeId)
    {
        var employees = await _db.Employees.AsNoTracking()
            .Select(e => new { e.EmployeeId, e.BranchId, e.DirectManagerId }).ToListAsync();
        var managedBranches = await _db.Branches.AsNoTracking()
            .Where(b => b.IsActive && b.ManagerEmployeeId == employeeId)
            .Select(b => b.BranchId).ToListAsync();
        var byId = employees.GroupBy(e => e.EmployeeId).ToDictionary(g => g.Key, g => g.First());
        var result = new List<int> { employeeId };
        foreach (var employee in employees)
        {
            if (employee.EmployeeId == employeeId) continue;
            if (employee.BranchId.HasValue && managedBranches.Contains(employee.BranchId.Value))
            {
                result.Add(employee.EmployeeId);
                continue;
            }
            var seen = new HashSet<int>();
            var managerId = employee.DirectManagerId;
            while (managerId is int mid && seen.Add(mid))
            {
                if (mid == employeeId) { result.Add(employee.EmployeeId); break; }
                managerId = byId.TryGetValue(mid, out var mgr) ? mgr.DirectManagerId : null;
            }
        }
        return result;
    }

    private async Task<List<int>> MentionedTaskIdsAsync(int employeeId)
    {
        try
        {
            return await _db.TaskCommentMentions.AsNoTracking()
                .Where(m => m.MentionedEmployeeId == employeeId)
                .Select(m => m.Comment.TaskId).Distinct().ToListAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Mentioned task ids degraded (TaskComments tables may be missing).");
            return new();
        }
    }

    /// <summary>إسقاط موحّد CrmTask ← TaskListDto لمسارات المهام (العامة + «مهامي»)</summary>
    private static async Task<List<TaskListDto>> ProjectTasksAsync(IQueryable<CrmTask> query)
    {
        var items = await query
            .OrderBy(t => (t.Status == "Completed" || t.Status == "Cancelled") ? 1 : 0)
            .ThenBy(t => t.DueDate)
            .ThenBy(t => t.DueTime)
            .Select(t => new TaskListDto
            {
                TaskId = t.TaskId,
                OpportunityId = t.OpportunityId,
                PartyId = t.PartyId,
                ClientName = null,
                Phone = null,
                AssignedTo = t.AssignedTo,
                AssignedToName = t.AssignedToNavigation.FullName,
                TaskTypeId = t.TaskTypeId,
                TaskTypeName = t.TaskType != null ? t.TaskType.TaskTypeName : null,
                TaskTypeNameAr = t.TaskType != null ? t.TaskType.TaskTypeNameAr : null,
                TaskDescription = t.TaskDescription,
                DueDate = t.DueDate,
                DueTime = t.DueTime,
                Priority = t.Priority,
                Status = t.Status,
                StartedAt = t.StartedAt,
                StartedBy = t.StartedBy,
                StartNotes = t.StartNotes,
                CompletedDate = t.CompletedDate,
                CompletedBy = t.CompletedBy,
                CompletionNotes = t.CompletionNotes,
                ReminderEnabled = t.ReminderEnabled,
                ReminderMinutes = t.ReminderMinutes,
                IsActive = t.IsActive,
                CreatedBy = t.CreatedBy,
                CreatedAt = t.CreatedAt,
                AssignmentSource = t.AssignmentSource,
                TaskScope = t.TaskScope,
                CancelledAt = t.CancelledAt,
                CancelledBy = t.CancelledBy,
                CancellationReason = t.CancellationReason,
                AcknowledgedAt = t.AcknowledgedAt,
                AcknowledgedBy = t.AcknowledgedBy,
                ReturnedAt = t.ReturnedAt,
                ReturnedBy = t.ReturnedBy,
                ReturnReason = t.ReturnReason,
                CompletionLink = t.CompletionLink,
                LinkedEntityType = t.LinkedEntityType,
                LinkedEntityId = t.LinkedEntityId,
                LinkedEntityTitle = t.LinkedEntityTitle,
                TaskDueStatus = t.Status == "Completed" ? "Completed" : t.Status == "Cancelled" ? "Cancelled" : (t.DueDate.Date < DateTime.Today ? "Overdue" : (t.DueDate.Date == DateTime.Today ? "Today" : "Upcoming")),
                DaysUntilDue = (t.DueDate.Date - DateTime.Today).Days
            })
            .ToListAsync();
        foreach (var item in items)
            item.Priority = NormalizePriority(item.Priority);
        return items;
    }

    // ─── تطوير المهام العامة: الربط بالمستندات + «مهامي» ─────────────────────

    /// <summary>صلاحية إنشاء المهام العامة: الأدوار الثلاثة أو Claim الإنشاء</summary>
    private bool CanCreateGeneralTasks()
        => GeneralTaskPermissions.CanCreate(_http.HttpContext?.User);

    /// <summary>
    /// التحقق من مستند مرتبط وحسم عنوانه الرسمي (يُستخدم من حوار الإنشاء
    /// للمعاينة، ومن الإنشاء نفسه قبل الحفظ — العنوان لقطة لا تتغير لاحقًا).
    /// يُفحص نوع المستند وحالته وصلاحية المنشئ، وصلاحية المسؤول إن مُرّر
    /// رقمه، ولا يُكشف العنوان لمن لا صلاحية له: النتيجة null بلا تفاصيل.
    /// </summary>
    public async Task<LinkedEntityLookupDto?> ResolveLinkedEntityAsync(
        string entityType, int entityId, int? assignedToEmployeeId = null)
    {
        var (link, _) = await ResolveLinkedEntityCoreAsync(entityType, entityId, assignedToEmployeeId);
        return link;
    }

    /// <summary>نتيجة فحص مستند مرتبط: الرابط المحسوم أو سبب رفض عربي واضح بلا كشف بيانات.</summary>
    private async Task<(LinkedEntityLookupDto? Link, string? Error)> ResolveLinkedEntityCoreAsync(
        string? entityType, int entityId, int? assignedToEmployeeId = null, bool checkState = true,
        db24804Context? dbOverride = null, ClaimsPrincipal? principalOverride = null)
    {
        var db = dbOverride ?? _db;
        if (!GeneralTaskLinks.IsValidType(entityType) || entityId <= 0)
            return (null, "نوع المستند المرتبط أو رقمه غير صحيح.");

        var creator = principalOverride ?? await CurrentPrincipalAsync();
        ClaimsPrincipal? assignee = null;
        if (assignedToEmployeeId is int assigneeId)
        {
            assignee = await PrincipalForEmployeeAsync(assigneeId, db);
            if (assignee == null)
                return (null, "المسؤول لا يملك حساب مستخدم نشطًا، فلا يستطيع فتح المستند المرتبط.");
        }

        // أمر التنفيذ: الرقم المكتوب هو رقم الأمر نفسه (EXE-00007 ← 7)،
        // لا رقم الفاتورة. يُحسم هنا إلى فاتورته حتى يفتح الرابط صفحة
        // أمر تنفيذ تلك الفاتورة، ويظهر عنوانه برقمه واسم العميل للتحقق.
        if (entityType == GeneralTaskLinks.ExecutionOrder)
            return await ResolveExecutionOrderLinkAsync(db, entityId, creator, assignee, assignedToEmployeeId, checkState);

        string? title;
        int? partyId = null;
        string? stateError = null;

        switch (entityType)
        {
            case GeneralTaskLinks.Customer:
            case GeneralTaskLinks.EngineerAssignment:
            case GeneralTaskLinks.DesignAssignment:
            {
                var (name, error) = await RealCustomerNameAsync(db, entityId);
                if (error != null) return (null, error);
                partyId = entityId;
                title = entityType == GeneralTaskLinks.Customer
                    ? $"العميل {name}"
                    : entityType == GeneralTaskLinks.EngineerAssignment
                        ? $"إسناد مهندس تنفيذ للعميل {name}"
                        : $"إسناد مهندس تصميم للعميل {name}";
                if (checkState && GeneralTaskLinks.IsAssignmentType(entityType))
                {
                    var kind = GeneralTaskLinks.AssignmentKindForType(entityType)!;
                    var seatHolder = await SeatHolderEmployeeIdAsync(entityId, kind, db);
                    if (seatHolder.HasValue)
                        stateError = kind == GeneralTaskLinks.DesignKind
                            ? "مهندس التصميم مسند إلى هذا العميل بالفعل، فلا حاجة إلى مهمة إسناد."
                            : "مهندس التنفيذ مسند إلى هذا العميل بالفعل، فلا حاجة إلى مهمة إسناد.";
                }
                break;
            }
            case GeneralTaskLinks.Invoice:
            case GeneralTaskLinks.Delivery:
            case GeneralTaskLinks.JobOrder:
            {
                var row = await db.Transactions.AsNoTracking()
                    .Where(t => t.TransactionId == entityId)
                    .Select(t => new { t.ReferenceNumber, t.PartyId, t.TransactionType, t.InvoiceStatus })
                    .FirstOrDefaultAsync();
                if (row == null) return (null, "المستند المرتبط غير موجود — تحقق من النوع والرقم.");
                if (row.TransactionType != TransactionTypes.Sale)
                    return (null, "المستند المرتبط ليس فاتورة بيع، فلا يجوز ربطه بمهمة عام.");
                if (checkState && row.InvoiceStatus == InvoiceStatuses.Cancelled)
                    return (null, "فاتورة البيع ملغاة، فلا يجوز ربط مهمة بها.");
                partyId = row.PartyId;
                var prefix = entityType == GeneralTaskLinks.Invoice ? "فاتورة"
                    : entityType == GeneralTaskLinks.Delivery ? "تسليمة فاتورة" : "أمر تشغيل";
                title = $"{prefix} {row.ReferenceNumber ?? $"#{entityId}"} — {await PartyNameAsync(row.PartyId, db)}";
                break;
            }
            case GeneralTaskLinks.Quotation:
            {
                var row = await db.Quotations.AsNoTracking()
                    .Where(q => q.QuotationId == entityId)
                    .Select(q => new { q.ReferenceNumber, q.PartyId, q.Status })
                    .FirstOrDefaultAsync();
                if (row == null) return (null, "المستند المرتبط غير موجود — تحقق من النوع والرقم.");
                if (checkState && row.Status is QuotationStatuses.Rejected or QuotationStatuses.Expired)
                    return (null, "عرض السعر مرفوض أو منتهي الصلاحية، فلا يجوز ربط مهمة به.");
                if (checkState && row.Status == QuotationStatuses.Converted)
                    return (null, "عرض السعر تحوّل إلى فاتورة؛ اربط المهمة بالفاتورة بدلًا منه.");
                partyId = row.PartyId;
                title = $"عرض سعر {row.ReferenceNumber ?? $"#{entityId}"} — {await PartyNameAsync(row.PartyId, db)}";
                break;
            }
            case GeneralTaskLinks.Maintenance:
            {
                var row = await db.DeliveryMaintenanceItems.AsNoTracking()
                    .Where(m => m.MaintenanceId == entityId)
                    .Select(m => new { m.MaintenanceId, m.IssueDescription, m.Status, m.IsVoided, m.PartyId, m.TransactionId })
                    .FirstOrDefaultAsync();
                if (row == null) return (null, "المستند المرتبط غير موجود — تحقق من النوع والرقم.");
                if (checkState && (row.IsVoided || DeliveryMaintenanceStatuses.Terminal.Contains(row.Status)))
                    return (null, "بند الصيانة منتهٍ أو ملغى، فلا يجوز ربط مهمة به.");
                partyId = row.PartyId;
                title = $"صيانة تسليم #{row.MaintenanceId} — {row.IssueDescription}";
                break;
            }
            default:
                return (null, "نوع المستند المرتبط غير معتمد.");
        }

        if (stateError != null) return (null, stateError);
        if (string.IsNullOrWhiteSpace(title))
            return (null, "المستند المرتبط غير موجود — تحقق من النوع والرقم.");

        // صلاحية فتح صفحة الوجهة للمنشئ والمسؤول معًا، قبل كشف العنوان.
        if (!await CanOpenLinkedEntityAsync(db, entityType!, creator, null, partyId))
            return (null, "ليست لديك صلاحية فتح هذا المستند، فلا يجوز ربطه بمهمة.");
        if (assignee != null
            && !await CanOpenLinkedEntityAsync(db, entityType!, assignee, assignedToEmployeeId, partyId))
            return (null, "المسؤول لا يملك صلاحية فتح المستند المرتبط، فاختر مكلَّفًا آخر أو مستندًا آخر.");

        if (title.Length > 250) title = title[..250];
        return (new LinkedEntityLookupDto { EntityType = entityType!, EntityId = entityId, Title = title }, null);
    }

    private async Task<(LinkedEntityLookupDto? Link, string? Error)> ResolveExecutionOrderLinkAsync(
        db24804Context db, int executionOrderId, ClaimsPrincipal creator, ClaimsPrincipal? assignee,
        int? assignedToEmployeeId, bool checkState)
    {
        var byOrder = await db.ExecutionOrders.AsNoTracking()
            .Where(o => o.ExecutionOrderId == executionOrderId)
            .Select(o => new { o.ExecutionOrderId, o.TransactionId, o.Status })
            .FirstOrDefaultAsync();
        var byInvoice = await db.ExecutionOrders.AsNoTracking()
            .Where(o => o.TransactionId == executionOrderId)
            .OrderByDescending(o => o.ExecutionOrderId)
            .Select(o => new { o.ExecutionOrderId, o.TransactionId, o.Status })
            .FirstOrDefaultAsync();
        // رقم يصلح تفسيرين مختلفين (أمر تنفيذ وفاتورة لها أمر آخر) ملتبس:
        // يُرفض بدل تخمين مستند قد يخص عميلًا آخر.
        if (byOrder != null && byInvoice != null
            && byOrder.ExecutionOrderId != byInvoice.ExecutionOrderId)
            return (null, "رقم أمر التنفيذ ملتبس مع رقم فاتورة لها أمر تنفيذ آخر. اكتب رقم أمر التنفيذ كما يظهر بصيغة EXE ثم الرقم، أو اربط المهمة بالفاتورة نفسها.");
        var order = byOrder ?? byInvoice;
        if (order == null)
            return (null, "أمر التنفيذ غير موجود — تحقق من رقمه بصيغة EXE ثم الرقم.");
        if (checkState && string.Equals(order.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return (null, "أمر التنفيذ ملغى، فلا يجوز ربط مهمة به.");

        var invoice = await db.Transactions.AsNoTracking()
            .Where(t => t.TransactionId == order.TransactionId)
            .Select(t => new { t.PartyId, t.TransactionType, t.InvoiceStatus })
            .FirstOrDefaultAsync();
        if (invoice == null || invoice.TransactionType != TransactionTypes.Sale)
            return (null, "أمر التنفيذ غير مرتبط بفاتورة بيع قائمة.");
        if (checkState && invoice.InvoiceStatus == InvoiceStatuses.Cancelled)
            return (null, "فاتورة أمر التنفيذ ملغاة، فلا يجوز ربط مهمة بها.");

        if (!await CanOpenLinkedEntityAsync(db, GeneralTaskLinks.ExecutionOrder, creator, null, invoice.PartyId))
            return (null, "ليست لديك صلاحية فتح هذا المستند، فلا يجوز ربطه بمهمة.");
        if (assignee != null
            && !await CanOpenLinkedEntityAsync(db, GeneralTaskLinks.ExecutionOrder, assignee, assignedToEmployeeId, invoice.PartyId))
            return (null, "المسؤول لا يملك صلاحية فتح المستند المرتبط، فاختر مكلَّفًا آخر أو مستندًا آخر.");

        var title = $"أمر تنفيذ EXE-{order.ExecutionOrderId:D5} — {await PartyNameAsync(invoice.PartyId, db)}";
        if (title.Length > 250) title = title[..250];
        return (new LinkedEntityLookupDto
        {
            EntityType = GeneralTaskLinks.ExecutionOrder,
            EntityId = order.TransactionId,
            Title = title
        }, null);
    }

    /// <summary>عميل فعلي: لا مورد ولا مورد خامات ولا طرف المصنع ولا حساب موقوف.</summary>
    private async Task<(string? Name, string? Error)> RealCustomerNameAsync(db24804Context db, int partyId)
    {
        if (partyId == 11)
            return (null, "طرف المصنع ليس عميلًا، فلا يجوز ربطه بمهمة بصفته عميلًا.");
        var party = await db.Parties.AsNoTracking()
            .Where(p => p.PartyId == partyId)
            .Select(p => new
            {
                p.PartyName,
                p.IsActive,
                p.IsMaterialsSupplier,
                p.IsB2B,
                TypeName = p.PartyTypeNavigation.PartyTypeName
            })
            .FirstOrDefaultAsync();
        if (party == null) return (null, "العميل غير موجود — تحقق من الرقم.");
        if (party.IsActive == false) return (null, "حساب هذا العميل موقوف، فلا يجوز ربط مهمة به.");
        var typeName = party.TypeName ?? "";
        if (party.IsMaterialsSupplier
            || typeName.Contains("مورد") || typeName.Contains("Supplier", StringComparison.OrdinalIgnoreCase))
            return (null, "هذا الطرف مورد وليس عميلًا، فلا يجوز ربطه بمهمة بصفته عميلًا.");
        var looksCustomer = typeName.Contains("عميل") || typeName.Contains("شركة")
            || typeName.Contains("Customer", StringComparison.OrdinalIgnoreCase)
            || typeName.Contains("Company", StringComparison.OrdinalIgnoreCase)
            || typeName.Contains("Client", StringComparison.OrdinalIgnoreCase);
        if (!looksCustomer)
            return (null, "هذا الطرف ليس عميلًا، فلا يجوز ربطه بمهمة بصفته عميلًا.");
        return (party.PartyName, null);
    }

    /// <summary>
    /// هل يستطيع صاحب الحساب فتح صفحة وجهة المستند؟ بنفس بوابات الصفحات
    /// نفسها، مع استثناء أدوار الإدارة التي تنشئ المهام. فواتير البيع
    /// لا تُفتح لأدوار المصنع، وملف العميل لا يُفتح بلا صلاحيته.
    /// </summary>
    private async Task<bool> CanOpenLinkedEntityAsync(
        db24804Context db, string entityType, ClaimsPrincipal user, int? employeeId, int? partyId)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        if (user.IsInRole(SystemRoles.Admin) || user.IsInRole("Admin")) return true;
        bool Role(params string[] roles) => roles.Any(user.IsInRole);
        bool Claim(params string[] claims) => claims.Any(c => user.HasClaim("Permission", c));
        var managers = Role(SystemRoles.GeneralManager, SystemRoles.AccountManager);

        switch (entityType)
        {
            case GeneralTaskLinks.Invoice:
                return managers || Role(SystemRoles.SalesManager, SystemRoles.Sales, SystemRoles.Account, "Accountant")
                    || Claim("frm_PartiesInvoices:View");
            case GeneralTaskLinks.Delivery:
                return managers || DeliveryPermissions.CanView(user);
            case GeneralTaskLinks.JobOrder:
                if (managers || Role(SystemRoles.SalesManager, SystemRoles.Sales, SystemRoles.HrManager,
                        SystemRoles.ProductionManager, SystemRoles.FactoryManager, SystemRoles.Factory)
                    || Claim("frm_JobOrders:View"))
                    return true;
                return employeeId.HasValue && partyId.HasValue
                    && await IsSeatHolderAsync(partyId.Value, employeeId.Value, db);
            case GeneralTaskLinks.ExecutionOrder:
                if (managers || Role(SystemRoles.Sales, SystemRoles.SalesManager, SystemRoles.Factory,
                        SystemRoles.FactoryManager, SystemRoles.ProductionManager, SystemRoles.ProductionOfficer)
                    || Claim("frm_JobOrders:View"))
                    return true;
                return employeeId.HasValue && partyId.HasValue
                    && await IsSeatHolderAsync(partyId.Value, employeeId.Value, db);
            case GeneralTaskLinks.Quotation:
                return managers || Role(SystemRoles.SalesManager, SystemRoles.Sales, SystemRoles.Account, "Accountant")
                    || Claim("frmQuotationsList:View", "frmNewQuotation:View");
            case GeneralTaskLinks.Customer:
                if (!(managers || Role(SystemRoles.SalesManager, SystemRoles.HrManager)
                      || Claim("frmClientCard:View", "frm_PartiesList:View")))
                    return false;
                if (partyId.HasValue)
                {
                    var isB2b = await db.Parties.AsNoTracking()
                        .Where(p => p.PartyId == partyId.Value).Select(p => p.IsB2B)
                        .FirstOrDefaultAsync();
                    if (isB2b && !B2bCrmPermissions.CanView(user) && !managers)
                        return false;
                }
                return true;
            case GeneralTaskLinks.Maintenance:
                return managers || DeliveryPermissions.CanViewMaintenance(user);
            case GeneralTaskLinks.EngineerAssignment:
            case GeneralTaskLinks.DesignAssignment:
            {
                // وجهة الإسناد لوحة مركز المراجعة. المنشئ (بلا رقم موظف
                // في هذا الفحص) إدارة أو مبيعات تنشئ المهمة لمن يعيّن،
                // أما المسؤول فيجب أن يكون ممن يعيّن فعلًا حتى لا يتكرر
                // إسناد المهمة لمن لا يستطيع فتح لوحة التعيين.
                if (!employeeId.HasValue)
                    return managers || Role(SystemRoles.HrManager, SystemRoles.FactoryManager,
                        SystemRoles.ProductionManager, SystemRoles.SalesManager, SystemRoles.Sales);
                if (Role(SystemRoles.FactoryManager))
                    return true;
                if (partyId.HasValue)
                {
                    var kind = GeneralTaskLinks.AssignmentKindForType(entityType);
                    var designHolder = await SeatHolderEmployeeIdAsync(partyId.Value, GeneralTaskLinks.DesignKind, db);
                    if (kind == GeneralTaskLinks.ExecutionKind && designHolder == employeeId)
                        return true;
                    var holder = await SeatHolderEmployeeIdAsync(partyId.Value, kind!, db);
                    return holder == employeeId;
                }
                return false;
            }
            default:
                return false;
        }
    }

    /// <summary>حساب المنشئ الحالي، أو يُبنى من قاعدة البيانات عند غياب سياق الطلب.</summary>
    private async Task<ClaimsPrincipal> CurrentPrincipalAsync(string? userName = null)
    {
        var current = _http.HttpContext?.User;
        if (current?.Identity?.IsAuthenticated == true
            && (string.IsNullOrWhiteSpace(userName)
                || string.Equals(current.Identity.Name, userName, StringComparison.OrdinalIgnoreCase)))
            return current;
        if (!string.IsNullOrWhiteSpace(userName))
        {
            var built = await PrincipalForUserNameAsync(userName);
            if (built != null) return built;
        }
        return current ?? new ClaimsPrincipal(new ClaimsIdentity());
    }

    private async Task<ClaimsPrincipal?> PrincipalForEmployeeAsync(int employeeId, db24804Context? dbOverride = null)
    {
        var db = dbOverride ?? _db;
        var user = await db.Users.AsNoTracking()
            .Where(u => u.EmployeeId == employeeId && u.IsActive != false)
            .Select(u => new { u.UserId, u.Username, u.Role })
            .FirstOrDefaultAsync();
        return user == null ? null : await BuildPrincipalAsync(user.UserId, user.Username, user.Role, db);
    }

    private async Task<ClaimsPrincipal?> PrincipalForUserNameAsync(string userName)
    {
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Username == userName && u.IsActive != false)
            .Select(u => new { u.UserId, u.Username, u.Role })
            .FirstOrDefaultAsync();
        return user == null ? null : await BuildPrincipalAsync(user.UserId, user.Username, user.Role);
    }

    /// <summary>بناء صلاحيات حساب كما عند تسجيل الدخول: الدور وصلاحيات العرض.</summary>
    private async Task<ClaimsPrincipal> BuildPrincipalAsync(int userId, string? userName, string? role, db24804Context? dbOverride = null)
    {
        var db = dbOverride ?? _db;
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, userName ?? ""),
            new(ClaimTypes.Role, string.IsNullOrWhiteSpace(role) ? "User" : role)
        };
        var forms = await (from up in db.UserPermissions.AsNoTracking()
                           join p in db.Permissions.AsNoTracking() on up.PermissionId equals p.PermissionId
                           where up.UserId == userId && up.CanView
                           select p.FormName).ToListAsync();
        foreach (var form in forms.Where(f => !string.IsNullOrWhiteSpace(f)))
            claims.Add(new Claim("Permission", $"{form}:View"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "GeneralTaskLinkCheck"));
    }

    /// <summary>صاحب مقعد مهندس لعميل، أو null عند فراغه أو غياب بيانات المقاعد.</summary>
    private async Task<int?> SeatHolderEmployeeIdAsync(int partyId, string kind, db24804Context? dbOverride = null)
    {
        try
        {
            var column = kind == GeneralTaskLinks.DesignKind ? "DesignEmployeeId" : "ExecutionEmployeeId";
            var connection = (dbOverride ?? _db).Database.GetDbConnection();
            var opened = connection.State != System.Data.ConnectionState.Open;
            if (opened) await connection.OpenAsync();
            try
            {
                await using var cmd = connection.CreateCommand();
                cmd.CommandText = $"SELECT {column} FROM dbo.JobOrderEngineers WHERE PartyId = @party";
                var parameter = cmd.CreateParameter();
                parameter.ParameterName = "@party";
                parameter.Value = partyId;
                cmd.Parameters.Add(parameter);
                var value = await cmd.ExecuteScalarAsync();
                return value is null or DBNull ? null : Convert.ToInt32(value);
            }
            finally
            {
                if (opened) await connection.CloseAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Engineer seat lookup degraded for party {PartyId}.", partyId);
            return null;
        }
    }

    private async Task<bool> IsSeatHolderAsync(int partyId, int employeeId, db24804Context? dbOverride = null)
        => await SeatHolderEmployeeIdAsync(partyId, GeneralTaskLinks.DesignKind, dbOverride) == employeeId
           || await SeatHolderEmployeeIdAsync(partyId, GeneralTaskLinks.ExecutionKind, dbOverride) == employeeId;

    private async Task<string> PartyNameAsync(int partyId, db24804Context? dbOverride = null)
        => await (dbOverride ?? _db).Parties.AsNoTracking()
            .Where(p => p.PartyId == partyId)
            .Select(p => p.PartyName)
            .FirstOrDefaultAsync() ?? "غير محدد";

    /// <summary>
    /// قوائم «مهامي»: المهام العامة فقط (TaskScope = General) بقرار المالك —
    /// مهام الـCRM والليدز والفرص لها شاشاتها المستقلة ولا تظهر هنا نهائيًا.
    /// وارد = ما هو مُسند إليّ من المهام العامة، صادر = ما أنشأته منها.
    /// </summary>
    public async Task<MyTasksDto> GetMyTasksAsync(string userName)
    {
        await AutoCloseResolvedAssignmentTasksAsync(userName);
        var result = new MyTasksDto();
        var empId = await ResolveEmployeeIdAsync(userName);

        var baseQuery = _db.CrmTasks.AsNoTracking()
            .Include(t => t.AssignedToNavigation)
            .Include(t => t.TaskType)
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General);

        if (empId.HasValue)
            result.Assigned = await ProjectTasksAsync(baseQuery.Where(t => t.AssignedTo == empId.Value));

        result.Created = await ProjectTasksAsync(baseQuery.Where(t => t.CreatedBy == userName));

        if (empId.HasValue)
            result.Mentioned = await GetMyMentionedTasksAsync(empId.Value);

        return result;
    }

    /// <summary>
    /// مهام ذُكر فيها الموظف (@) في أي تعليق — الأحدث ذكرًا أولًا.
    /// تتحلل بأمان لقائمة فارغة عند غياب جدولي الخيط (قبل تشغيل سكربت المنصة).
    /// </summary>
    private async Task<List<TaskListDto>> GetMyMentionedTasksAsync(int employeeId)
    {
        try
        {
            var latestByTask = await _db.TaskCommentMentions.AsNoTracking()
                .Where(m => m.MentionedEmployeeId == employeeId)
                .GroupBy(m => m.Comment.TaskId)
                .Select(g => new { TaskId = g.Key, Latest = g.Max(m => m.Comment.CreatedAt) })
                .OrderByDescending(x => x.Latest)
                .Take(50)
                .ToListAsync();

            if (latestByTask.Count == 0) return new();

            var ids = latestByTask.Select(x => x.TaskId).ToList();
            var tasks = await ProjectTasksAsync(_db.CrmTasks.AsNoTracking()
                .Include(t => t.AssignedToNavigation)
                .Include(t => t.TaskType)
                .Where(t => t.IsActive && t.TaskScope == TaskScopes.General && ids.Contains(t.TaskId)));

            var order = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            return tasks.OrderBy(t => order.TryGetValue(t.TaskId, out var i) ? i : int.MaxValue).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Mentioned-tasks query degraded (TaskComments tables may be missing).");
            return new();
        }
    }

    /// <summary>عدّادات «مهامي» لشريط الصفحة الرئيسية</summary>
    public async Task<MyTasksSummaryDto> GetMyTasksSummaryAsync(string userName)
    {
        var dto = new MyTasksSummaryDto();
        var today = DateTime.Today;
        var empId = await ResolveEmployeeIdAsync(userName);

        if (empId.HasValue)
        {
            var mine = _db.CrmTasks.AsNoTracking()
                .Where(t => t.IsActive && t.TaskScope == TaskScopes.General && t.AssignedTo == empId.Value
                            && t.Status != "Completed" && t.Status != "Cancelled");
            dto.OpenAssigned = await mine.CountAsync();
            dto.OverdueAssigned = await mine.CountAsync(t => t.DueDate < today);
        }

        dto.OpenCreated = await _db.CrmTasks.AsNoTracking()
            .CountAsync(t => t.IsActive && t.TaskScope == TaskScopes.General && t.CreatedBy == userName
                             && t.Status != "Completed" && t.Status != "Cancelled");

        if (empId.HasValue)
        {
            try
            {
                dto.MentionedTasks = await _db.TaskCommentMentions.AsNoTracking()
                    .Where(m => m.MentionedEmployeeId == empId.Value
                        && m.Comment.Task.TaskScope == TaskScopes.General
                        && m.Comment.Task.IsActive
                        && m.Comment.Task.Status != "Completed"
                        && m.Comment.Task.Status != "Cancelled")
                    .Select(m => m.Comment.TaskId)
                    .Distinct()
                    .CountAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Mentioned count degraded (TaskComments tables may be missing).");
            }
        }

        return dto;
    }

    /// <summary>
    /// ملخص إدارة المهام العامة لكل موظف (استعلام تجميعي واحد) —
    /// لمن يرى الكل فقط (أدوار الإدارة)؛ غيرهم قائمة فارغة.
    /// </summary>
    public async Task<List<EmployeeTaskLoadDto>> GetGeneralTasksManagerSummaryAsync(string userName)
    {
        if (!CanManageGeneralTasks()) return new();

        var today = DateTime.Today;
        var grouped = await _db.CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General)
            .GroupBy(t => t.AssignedTo)
            .Select(g => new
            {
                EmployeeId = g.Key,
                Open = g.Count(t => t.Status == "Pending" || t.Status == "In Progress"),
                InProgress = g.Count(t => t.Status == "In Progress"),
                Overdue = g.Count(t => (t.Status == "Pending" || t.Status == "In Progress") && t.DueDate < today),
                Completed = g.Count(t => t.Status == "Completed"),
                ReturnedPending = g.Count(t => t.Status == "Pending" && t.ReturnedAt != null)
            })
            .ToListAsync();

        if (grouped.Count == 0) return new();

        var ids = grouped.Select(g => g.EmployeeId).ToList();
        var names = await _db.Employees.AsNoTracking()
            .Where(e => ids.Contains(e.EmployeeId))
            .Select(e => new { e.EmployeeId, e.FullName })
            .ToDictionaryAsync(e => e.EmployeeId, e => e.FullName);

        return grouped
            .Select(g => new EmployeeTaskLoadDto
            {
                EmployeeId = g.EmployeeId,
                EmployeeName = names.TryGetValue(g.EmployeeId, out var n) ? n : $"موظف #{g.EmployeeId}",
                OpenCount = g.Open,
                InProgressCount = g.InProgress,
                OverdueCount = g.Overdue,
                CompletedCount = g.Completed,
                ReturnedPendingCount = g.ReturnedPending
            })
            .OrderByDescending(r => r.OverdueCount)
            .ThenByDescending(r => r.OpenCount)
            .ToList();
    }

    /// <summary>🏢 هل يمكن للمستخدم الحالي إضافة صفوف على فرصة/عميل B2B؟</summary>
    private async Task<bool> CanWriteOnB2bOpportunityAsync(int opportunityId)
    {
        var user = _http?.HttpContext?.User;
        var isB2bParty = await _db.SalesOpportunities.AsNoTracking()
            .Where(o => o.OpportunityId == opportunityId)
            .AnyAsync(o => _db.Parties.Any(p => p.PartyId == o.PartyId && p.IsB2B));
        if (!isB2bParty) return true;

        if (B2bCrmPermissions.CanManage(user)) return true;                 // المدراء/المختص
        if (B2bCrmPermissions.IsB2bSpecialist(user))                          // المختص: فرصه فقط
        {
            var emp = await B2bViewScope.ResolveEmployeeIdAsync(_db, user);
            if (emp <= 0) return false;
            var owned = await _db.SalesOpportunities.AsNoTracking()
                .AnyAsync(o => o.OpportunityId == opportunityId && o.EmployeeId == emp);
            return owned;
        }
        return false;
    }

    public async Task<(bool Success, string Message)> AddQuickAsync(QuickTaskDto dto, string userName)
    {
        try
        {
            if (dto.OpportunityId.HasValue && !await CanWriteOnB2bOpportunityAsync(dto.OpportunityId.Value))
                return (false, "لا يمكنك إضافة مهمة على ملف B2B — تحتاج صلاحية B2B.");

            var task = new CrmTask
            {
                OpportunityId = dto.OpportunityId,
                PartyId = dto.PartyId,
                AssignedTo = dto.AssignedTo,
                TaskTypeId = dto.TaskTypeId,
                TaskDescription = dto.TaskDescription,
                DueDate = dto.DueDate,
                DueTime = dto.DueTime,
                Priority = NormalizePriority(dto.Priority),
                Status = "Pending",
                IsActive = true,
                AssignmentSource = dto.AssignmentSource,
                TaskScope = string.IsNullOrWhiteSpace(dto.TaskScope) ? TaskScopes.Opportunity : dto.TaskScope,
                CreatedBy = userName,
                CreatedAt = DateTime.Now
            };
            _db.CrmTasks.Add(task);
            await _db.SaveChangesAsync();
            return (true, "تم إضافة المهمة بنجاح");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "إضافة المهمة"));
        }
    }

    public async Task<(bool Success, string Message, int? TaskId)> AddGeneralManagerOpportunityTaskAsync(GeneralManagerOpportunityTaskDto dto, string userName)
    {
        if (!CanAssignGeneralManagerTasks())
            return (false, "ليست لديك صلاحية مهمة مهام المدير العام.", null);

        if (dto.OpportunityId <= 0)
            return (false, "الفرصة غير موجودة.", null);
        if (dto.AssignedTo <= 0)
            return (false, "اختر الموظف المكلف.", null);
        if (string.IsNullOrWhiteSpace(dto.TaskDescription))
            return (false, "اكتب تعليمات المهمة.", null);

        var assignee = await _db.Employees.AsNoTracking()
            .Where(e => e.EmployeeId == dto.AssignedTo)
            .Select(e => new { e.EmployeeId, e.FullName, e.Department })
            .FirstOrDefaultAsync();

        if (assignee == null)
            return (false, "الموظف غير موجود.", null);

        var allowedDepartments = new[] { "المبيعات", "إدارة العلاقات العامة" };
        if (string.IsNullOrWhiteSpace(assignee.Department) || !allowedDepartments.Contains(assignee.Department))
            return (false, "يمكن مهمة موظفي المبيعات أو إدارة العلاقات العامة فقط.", null);

        var opportunity = await _db.SalesOpportunities.AsNoTracking()
            .Where(o => o.OpportunityId == dto.OpportunityId)
            .Select(o => new { o.OpportunityId, o.PartyId, ClientName = o.Party.PartyName })
            .FirstOrDefaultAsync();

        if (opportunity == null)
            return (false, "الفرصة غير موجودة.", null);

        var now = DateTime.Now;
        var task = new CrmTask
        {
            OpportunityId = opportunity.OpportunityId,
            PartyId = dto.PartyId > 0 ? dto.PartyId : opportunity.PartyId,
            AssignedTo = dto.AssignedTo,
            TaskTypeId = dto.TaskTypeId,
            TaskDescription = dto.TaskDescription.Trim(),
            DueDate = dto.DueDate,
            DueTime = dto.DueTime,
            Priority = NormalizePriority(dto.Priority),
            Status = "Pending",
            ReminderEnabled = true,
            IsActive = true,
            AssignmentSource = "GeneralManager",
            TaskScope = TaskScopes.Opportunity,
            CreatedBy = userName,
            CreatedAt = now
        };

        _db.CrmTasks.Add(task);

        _db.CustomerInteractions.Add(new CustomerInteraction
        {
            OpportunityId = opportunity.OpportunityId,
            PartyId = task.PartyId ?? opportunity.PartyId,
            EmployeeId = null,
            SourceId = null,
            StatusId = null,
            InteractionDate = now,
            Summary = $"تم مهمة {assignee.FullName} بواسطة المدير العام {userName}",
            StageBeforeId = null,
            StageAfterId = null,
            NextFollowUpDate = null,
            Notes = BuildGeneralManagerTaskNotes(task.TaskDescription, task.DueDate, task.DueTime, task.Priority),
            CreatedBy = userName,
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        await _audit.LogAsync("CRM_Tasks", "GeneralManagerTaskAssignOpportunity", task.TaskId.ToString(), null,
            new
            {
                task.OpportunityId,
                task.PartyId,
                task.AssignedTo,
                Assignee = assignee.FullName,
                task.TaskTypeId,
                task.TaskDescription,
                task.DueDate,
                task.DueTime,
                task.Priority,
                task.AssignmentSource
            }, userName);

        var assignmentNotificationWarning = await NotifyGeneralManagerTaskAssignedToEmployeeAsync(task.TaskId, task.OpportunityId ?? 0, assignee.EmployeeId, assignee.FullName ?? "غير محدد", opportunity.ClientName ?? $"عميل #{opportunity.PartyId}", task.TaskDescription, task.DueDate, task.DueTime, task.Priority, userName);

        var successMessage = string.IsNullOrWhiteSpace(assignmentNotificationWarning)
            ? "تم إرسال المهمة من المدير العام بنجاح."
            : $"تم حفظ المهمة، لكن {assignmentNotificationWarning}";

        return (true, successMessage, task.TaskId);
    }

    public async Task<(bool Success, string Message, int? TaskId)> AddGeneralEmployeeTaskAsync(GeneralEmployeeTaskDto dto, string userName)
        => await AddGeneralEmployeeTaskCoreAsync(_db, await CurrentPrincipalAsync(userName), dto, userName);

    /// <summary>
    /// إنشاء بهوية المؤكِّد الصريحة وسياق قاعدة مستقل: مسار زكي يعمل داخل
    /// دائرة Blazor حيث سياق الطلب غير مضمون، وسياق الدائرة مشترك مع
    /// مكوّنات أخرى قد تعمل بالتوازي — فلا يُعتمد على أيٍّ منهما هنا.
    /// التحققات والصلاحية الأصلية نفسها تمامًا كمسار شاشة «مهامي».
    /// </summary>
    public async Task<(bool Success, string Message, int? TaskId)> AddGeneralEmployeeTaskAsync(GeneralEmployeeTaskDto dto, ClaimsPrincipal user)
    {
        var userName = user.Identity?.Name ?? "";
        if (_dbFactory == null)
            return await AddGeneralEmployeeTaskCoreAsync(_db, user, dto, userName);
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            return await AddGeneralEmployeeTaskCoreAsync(db, user, dto, userName);
        }
        catch (Exception ex)
        {
            return await GeneralTaskCreateFailedAsync("فتح الاتصال", ex, dto, userName);
        }
    }

    private async Task<(bool Success, string Message, int? TaskId)> AddGeneralEmployeeTaskCoreAsync(
        db24804Context db, ClaimsPrincipal principal, GeneralEmployeeTaskDto dto, string userName)
    {
        // مرحلة التنفيذ الحالية: تُسجل مع أي فشل حتى يُعرف موضعه بالضبط
        // (تحقق/مسؤول/ربط/تكرار/حفظ/تدقيق/إشعار) دون أي بيانات حساسة.
        var stage = "التحقق";
        try
        {
            if (!GeneralTaskPermissions.CanCreate(principal))
                return (false, "ليست لديك صلاحية إنشاء مهام عامة للموظفين.", null);

            if (dto.AssignedTo <= 0)
                return (false, "اختر الموظف المكلف.", null);

            if (string.IsNullOrWhiteSpace(dto.TaskDescription))
                return (false, "اكتب وصف المهمة.", null);

            if (ValidateDue(dto.DueDate, dto.DueTime) is string dueError)
                return (false, dueError, null);
            if (ValidatePriority(dto.Priority) is string priorityError)
                return (false, priorityError, null);
            if (await ValidateTaskTypeAsync(dto.TaskTypeId, db) is string typeError)
                return (false, typeError, null);

            stage = "المسؤول";
            var assignee = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == dto.AssignedTo)
                .Select(e => new { e.EmployeeId, e.FullName, e.Status, e.EndDate })
                .FirstOrDefaultAsync();

            if (assignee == null || !IsAssignableEmployee(assignee.Status, assignee.EndDate))
                return (false, "الموظف غير موجود أو غير نشط وظيفيًا.", null);

            // تصعيد متابعة: مفتاح جاهز من مهمة نظام، يُحفظ رابط متابعة
            // ويُمنع تكراره مفتوحًا لنفس المصدر.
            stage = "الربط";
            var followUpKey = GeneralTaskLinks.SanitizeFollowUpKey(
                ReadOptionalString(dto, "PresetFollowUpKey"));
            LinkedEntityLookupDto? link = null;
            if (followUpKey != null)
            {
                var existing = await OpenFollowUpTaskIdAsync(followUpKey, db);
                if (existing.HasValue)
                    return (false, "يوجد تصعيد مفتوح بالفعل لهذه المتابعة، فلم تُنشأ مهمة مكررة.", existing);
                link = new LinkedEntityLookupDto
                {
                    EntityType = GeneralTaskLinks.FollowUp,
                    EntityId = GeneralTaskLinks.FollowUpSourceId(followUpKey) ?? 0,
                    Title = GeneralTaskLinks.BuildFollowUpTitle(
                        followUpKey,
                        ReadOptionalString(dto, "PresetFollowUpTitle"),
                        ReadOptionalString(dto, "PresetFollowUpRoute"))
                };
            }
            else if (!string.IsNullOrWhiteSpace(dto.LinkedEntityType) || dto.LinkedEntityId.HasValue)
            {
                if (string.IsNullOrWhiteSpace(dto.LinkedEntityType) || !dto.LinkedEntityId.HasValue)
                    return (false, "اختر نوع المستند المرتبط ورقمه معًا، أو اترك الربط فارغًا.", null);
                var entityType = dto.LinkedEntityType.Trim();
                // مهمة إسناد مهندس لا يُربط بملف العميل أبدًا: يُحوَّل
                // تلقائيًا إلى رابط إسناد يفتح لوحة التعيين الآمنة.
                if (entityType == GeneralTaskLinks.Customer
                    && GeneralTaskLinks.AssignmentKindFor(null, dto.TaskDescription, entityType) is string assignKind)
                    entityType = GeneralTaskLinks.TypeForAssignmentKind(assignKind);
                var (resolved, linkError) = await ResolveLinkedEntityCoreAsync(
                    entityType, dto.LinkedEntityId.Value, dto.AssignedTo, dbOverride: db, principalOverride: principal);
                if (resolved == null)
                    return (false, linkError ?? "المستند المرتبط غير موجود — تحقق من النوع والرقم.", null);
                link = resolved;
            }

            // منع مهمة عامة مفتوحة مكررة لنفس المسؤول والمستند بعنوان قريب.
            stage = "التكرار";
            if (followUpKey == null
                && await HasSimilarOpenTaskAsync(dto.AssignedTo, link, dto.TaskDescription, null, db))
                return (false, "توجد مهمة عامة مفتوحة مشابهة لنفس الموظف والمستند، فلم تُنشأ مهمة مكررة.", null);

            var now = DateTime.Now;
            var assignmentSource = ResolveGeneralTaskAssignmentSource(principal);

            // اسم المنشئ كما هو مسجل في جدول المستخدمين حرفيًا: ترتيب
            // القاعدة حساس لحالة الأحرف، واسم الهوية قد يختلف في الحالة
            // عن السجل فيصطدم بأي مرجع حي على اسم المنشئ. إن لم يوجد
            // حساب مطابق بقي الاسم كما هو (لا رفض جديد).
            var createdBy = userName;
            if (!string.IsNullOrWhiteSpace(userName))
            {
                var lowered = userName.Trim().ToLower();
                var storedUserName = await db.Users.AsNoTracking()
                    .Where(u => u.Username.ToLower() == lowered)
                    .Select(u => u.Username)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(storedUserName))
                    createdBy = storedUserName;
            }

            var task = new CrmTask
            {
                // مراجع اختيارية فارغة صراحة، لا صفر أبدًا.
                OpportunityId = null,
                PartyId = null,
                LeadId = null,
                AssignedTo = dto.AssignedTo,
                TaskTypeId = dto.TaskTypeId is > 0 ? dto.TaskTypeId : null,
                TaskDescription = dto.TaskDescription.Trim(),
                DueDate = dto.DueDate,
                DueTime = dto.DueTime,
                Priority = NormalizePriority(dto.Priority),
                Status = "Pending",
                ReminderEnabled = true,
                ReminderMinutes = dto.ReminderMinutes is > 0 ? dto.ReminderMinutes : null,
                IsActive = true,
                AssignmentSource = assignmentSource,
                TaskScope = TaskScopes.General,
                LinkedEntityType = link?.EntityType,
                LinkedEntityId = link is { EntityId: > 0 } ? link.EntityId : null,
                LinkedEntityTitle = link?.Title,
                CreatedBy = createdBy,
                CreatedAt = now
            };

            stage = "الحفظ";
            db.CrmTasks.Add(task);
            await db.SaveChangesAsync();

            stage = "التدقيق";
            await _audit.LogAsync("CRM_Tasks", "GeneralEmployeeTaskAssign", task.TaskId.ToString(), null,
                new
                {
                    task.AssignedTo,
                    Assignee = assignee.FullName,
                    task.TaskTypeId,
                    task.TaskDescription,
                    task.DueDate,
                    task.DueTime,
                    task.Priority,
                    task.AssignmentSource,
                    task.TaskScope,
                    task.LinkedEntityType,
                    task.LinkedEntityId,
                    task.LinkedEntityTitle
                }, userName);

            stage = "الإشعار";
            var assignmentNotificationWarning = await NotifyGeneralEmployeeTaskAssignedToEmployeeAsync(
                db, task.TaskId,
                assignee.EmployeeId,
                assignee.FullName ?? "غير محدد",
                task.TaskDescription ?? "",
                task.DueDate,
                task.DueTime,
                task.Priority,
                assignmentSource,
                userName);

            var successMessage = string.IsNullOrWhiteSpace(assignmentNotificationWarning)
                ? "تم إرسال المهمة العامة بنجاح."
                : $"تم حفظ المهمة العامة، لكن {assignmentNotificationWarning}";

            return (true, successMessage, task.TaskId);
        }
        catch (Exception ex)
        {
            return await GeneralTaskCreateFailedAsync(stage, ex, dto, userName);
        }
    }

    /// <summary>
    /// تشخيص آمن لفشل إنشاء مهمة عامة: المرحلة ورقم خطأ قاعدة البيانات
    /// ونوع الاستثناء فقط — بلا نص مهمة ولا أسماء ولا أي بيانات حساسة.
    /// يُحفظ في التدقيق ويظهر رمزه للمستخدم حتى يُحسم السبب من أول مرة.
    /// </summary>
    private async Task<(bool Success, string Message, int? TaskId)> GeneralTaskCreateFailedAsync(
        string stage, Exception ex, GeneralEmployeeTaskDto dto, string userName)
    {
        var sqlNumber = SqlErrorNumber(ex);
        var constraint = SqlConstraintName(ex);
        var code = sqlNumber?.ToString() ?? ex.GetType().Name;
        _logger.LogError(ex,
            "General task creation failed at stage {Stage} (code {Code}, constraint {Constraint})",
            stage, code, constraint);
        await _audit.LogAsync("CRM_Tasks", "GeneralEmployeeTaskCreateFailed",
            dto.AssignedTo.ToString(), null,
            new
            {
                Stage = stage,
                ErrorType = ex.GetType().FullName,
                SqlNumber = sqlNumber,
                // اسم القيد وحده من رسالة SQL: بيانات مخطط لا بيانات
                // مستخدم، ويحسم أي مرجع اصطدم به الحفظ دون تخمين.
                Constraint = constraint
            },
            userName);
        // اسم القيد وحده (بيانات مخطط لا بيانات مستخدم) يظهر مع الرمز
        // حتى يُعرف المرجع المتعارض بالاسم من أول محاولة دون فتح سجل.
        var constraintText = string.IsNullOrWhiteSpace(constraint)
            ? "" : $"، مرجع التشخيص: {constraint}";
        return (false,
            $"تعذر إنشاء المهمة العامة حاليًا عند مرحلة {stage} (رمز التشخيص: {code}{constraintText}). حاول مرة أخرى، وإن استمرت المشكلة تواصل مع مدير النظام وأخبره برمز التشخيص.",
            null);
    }

    /// <summary>رقم خطأ SQL Server إن كان الاستثناء منه، دون أي نص من رسالته.</summary>
    private static int? SqlErrorNumber(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
            if (current is Microsoft.Data.SqlClient.SqlException sql)
                return sql.Number;
        return null;
    }

    /// <summary>
    /// اسم القيد المتعارض وحده من رسالة SQL Server (مثل FK_Tasks_TaskTypes):
    /// اسم مخطط لا يحمل أي بيانات مستخدم، ويُحفظ في التدقيق فقط.
    /// </summary>
    private static string? SqlConstraintName(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (current is not Microsoft.Data.SqlClient.SqlException sql) continue;
            var match = System.Text.RegularExpressions.Regex.Match(
                sql.Message, "constraint\\s+\"([A-Za-z0-9_]+)\"",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : null;
        }
        return null;
    }

    public async Task<(bool Success, string Message, int? TaskId)> AddLeadTaskAsync(LeadTaskDto dto, string userName)
    {
        if (!CanManageLeadTasks())
            return (false, "ليست لديك صلاحية إنشاء مهام على الليدز.", null);

        if (dto.LeadId <= 0)
            return (false, "الليد غير موجودة.", null);
        if (dto.AssignedTo <= 0)
            return (false, "اختر الموظف المكلف.", null);
        if (string.IsNullOrWhiteSpace(dto.TaskDescription))
            return (false, "اكتب وصف المهمة.", null);

        var lead = await _db.LeadsCRMs.AsNoTracking()
            .Where(l => l.LeadId == dto.LeadId)
            .Select(l => new { l.LeadId, l.FullName, l.Phone, l.LeadStatus, l.IsConverted })
            .FirstOrDefaultAsync();

        if (lead == null)
            return (false, "الليد غير موجودة.", null);
        if (lead.IsConverted || lead.LeadStatus == "محول")
            return (false, "لا يمكن إنشاء مهمة على ليد تم تحويلها بالفعل.", null);
        if (lead.LeadStatus == "مرفوض")
            return (false, "لا يمكن إنشاء مهمة على ليد مرفوضة.", null);

        var assignee = await _db.Employees.AsNoTracking()
            .Where(e => e.EmployeeId == dto.AssignedTo && (e.Status == "نشط" || e.Status == "Active"))
            .Select(e => new { e.EmployeeId, e.FullName, e.Department })
            .FirstOrDefaultAsync();

        if (assignee == null)
            return (false, "الموظف غير موجود أو غير نشط.", null);

        var allowedDepartments = new[] { "المبيعات", "إدارة العلاقات العامة" };
        if (string.IsNullOrWhiteSpace(assignee.Department) || !allowedDepartments.Contains(assignee.Department))
            return (false, "يمكن مهمة موظفي المبيعات أو إدارة العلاقات العامة فقط على الليدز.", null);

        var now = DateTime.Now;
        var assignmentSource = ResolveLeadTaskAssignmentSource();

        var task = new CrmTask
        {
            LeadId = dto.LeadId,
            AssignedTo = dto.AssignedTo,
            TaskTypeId = dto.TaskTypeId,
            TaskDescription = dto.TaskDescription.Trim(),
            DueDate = dto.DueDate,
            DueTime = dto.DueTime,
            Priority = NormalizePriority(dto.Priority),
            Status = "Pending",
            ReminderEnabled = true,
            IsActive = true,
            AssignmentSource = assignmentSource,
            TaskScope = TaskScopes.Lead,
            CreatedBy = userName,
            CreatedAt = now
        };

        _db.CrmTasks.Add(task);

        _db.LeadInteractions.Add(new LeadInteraction
        {
            LeadId = dto.LeadId,
            EmployeeId = dto.AssignedTo,
            InteractionType = LeadInteractionTypes.Assigned,
            InteractionDate = now,
            Summary = $"تم مهمة {assignee.FullName} على الليد بواسطة {GetAssignmentSourceLabel(assignmentSource)}",
            Notes = BuildLeadTaskNotes(task.TaskDescription, task.DueDate, task.DueTime, task.Priority),
            OldLeadStatus = lead.LeadStatus,
            NewLeadStatus = lead.LeadStatus,
            IsSystemGenerated = true,
            CreatedBy = userName,
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        await _audit.LogAsync("CRM_Tasks", "LeadTaskAssign", task.TaskId.ToString(), null,
            new
            {
                task.LeadId,
                task.AssignedTo,
                Assignee = assignee.FullName,
                task.TaskTypeId,
                task.TaskDescription,
                task.DueDate,
                task.DueTime,
                task.Priority,
                task.AssignmentSource,
                task.TaskScope
            }, userName);

        var assignmentNotificationWarning = await NotifyLeadTaskAssignedToEmployeeAsync(
            task.LeadId ?? 0,
            assignee.EmployeeId,
            assignee.FullName ?? "غير محدد",
            lead.FullName ?? $"Lead #{dto.LeadId}",
            task.TaskDescription ?? string.Empty,
            task.DueDate,
            task.DueTime,
            task.Priority,
            assignmentSource,
            userName);

        var successMessage = string.IsNullOrWhiteSpace(assignmentNotificationWarning)
            ? "تم إرسال مهمة الليد بنجاح."
            : $"تم حفظ مهمة الليد، لكن {assignmentNotificationWarning}";

        return (true, successMessage, task.TaskId);
    }

    public async Task<(bool Success, string Message)> StartAsync(int taskId, string? notes, string userName)
    {
        if (taskId > 1000000)
            return (false, "هذا الإجراء متاح للمهام المرتبطة بالفرص فقط.");

        var task = await _db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.IsActive);
        if (task == null) return (false, "المهمة غير موجودة");

        // ⭐ حارس الملكية (المهام العامة) قبل أي إجابة عن الحالة:
        //    البدء للمكلَّف نفسه أو لمدير فقط، وغيرهما لا يعرف حالة المهمة.
        if (string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase)
            && !await CanActOnGeneralTaskAsync(task, userName))
            return (false, "لا يمكنك بدء تنفيذ مهمة غير مُسند إليك.");

        if (task.Status == "Completed") return (false, "تم إكمال المهمة بالفعل");
        if (task.Status == "Cancelled") return (false, "المهمة ملغية ولا يمكن بدء تنفيذها");
        if (task.Status == "In Progress") return (true, "المهمة بالفعل قيد التنفيذ");
        if (string.IsNullOrWhiteSpace(notes)) return (false, "برجاء كتابة ماذا ستبدأ تنفيذه قبل بدء المهمة.");

        task.Status = "In Progress";
        // بدء جديد بعد إرجاع سابق: سبب الإرجاع القديم لا يبقى معلقًا.
        task.ReturnedAt = null;
        task.ReturnedBy = null;
        task.ReturnReason = null;
        task.StartedAt = DateTime.Now;
        task.StartedBy = userName;
        task.StartNotes = notes.Trim();

        // ⭐ الحفظ ذرّي: تغيير الحالة وسجل التفاعل في SaveChanges واحد لكل مسار
        //    (كانا حفظين منفصلين — فشل الثاني يترك الحالة متغيرة بلا سجلها).
        if (string.Equals(task.AssignmentSource, "GeneralManager", StringComparison.OrdinalIgnoreCase) && task.OpportunityId.HasValue)
        {
            var assigneeName = await _db.Employees.AsNoTracking().Where(e => e.EmployeeId == task.AssignedTo).Select(e => e.FullName).FirstOrDefaultAsync() ?? "الموظف";
            var clientName = await _db.Parties.AsNoTracking().Where(p => p.PartyId == (task.PartyId ?? 0)).Select(p => p.PartyName).FirstOrDefaultAsync() ?? "غير محدد";
            var now = DateTime.Now;

            _db.CustomerInteractions.Add(new CustomerInteraction
            {
                OpportunityId = task.OpportunityId.Value,
                PartyId = task.PartyId ?? 0,
                EmployeeId = null,
                SourceId = null,
                StatusId = null,
                InteractionDate = now,
                Summary = $"بدأ {assigneeName} تنفيذ مهمة المدير العام",
                StageBeforeId = null,
                StageAfterId = null,
                NextFollowUpDate = null,
                Notes = string.IsNullOrWhiteSpace(notes) ? task.TaskDescription : notes.Trim(),
                CreatedBy = userName,
                CreatedAt = now
            });
            await _db.SaveChangesAsync();

            await _audit.LogAsync("CRM_Tasks", "GeneralManagerTaskStart", task.TaskId.ToString(), null,
                new { task.OpportunityId, task.AssignedTo, StartedBy = userName, Notes = notes }, userName);

            await NotifyGeneralManagerTaskActionAsync(task, assigneeName, clientName, false, userName, notes);
        }
        else if (string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase))
        {
            var assigneeName = await _db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == task.AssignedTo)
                .Select(e => e.FullName)
                .FirstOrDefaultAsync() ?? "الموظف";

            await _db.SaveChangesAsync();

            await _audit.LogAsync("CRM_Tasks", "GeneralEmployeeTaskStart", task.TaskId.ToString(), null,
                new { task.AssignedTo, StartedBy = userName, Notes = notes, task.TaskDescription }, userName);

            await NotifyGeneralTaskActionAsync(task, assigneeName, false, userName, notes);
        }
        else if (string.Equals(task.TaskScope, TaskScopes.Lead, StringComparison.OrdinalIgnoreCase) && task.LeadId.HasValue)
        {
            var assigneeName = await _db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == task.AssignedTo)
                .Select(e => e.FullName)
                .FirstOrDefaultAsync() ?? "الموظف";
            var leadName = await _db.LeadsCRMs.AsNoTracking()
                .Where(l => l.LeadId == task.LeadId.Value)
                .Select(l => l.FullName)
                .FirstOrDefaultAsync() ?? $"Lead #{task.LeadId.Value}";
            var now = DateTime.Now;

            _db.LeadInteractions.Add(new LeadInteraction
            {
                LeadId = task.LeadId.Value,
                EmployeeId = task.AssignedTo,
                InteractionType = LeadInteractionTypes.Note,
                InteractionDate = now,
                Summary = $"بدأ {assigneeName} تنفيذ مهمة على الليد",
                Notes = string.IsNullOrWhiteSpace(notes) ? task.TaskDescription : notes.Trim(),
                IsSystemGenerated = true,
                CreatedBy = userName,
                CreatedAt = now
            });
            await _db.SaveChangesAsync();

            await _audit.LogAsync("CRM_Tasks", "LeadTaskStart", task.TaskId.ToString(), null,
                new { task.LeadId, task.AssignedTo, StartedBy = userName, Notes = notes, task.TaskDescription }, userName);

            await NotifyLeadTaskActionAsync(task, assigneeName, leadName, false, userName, notes);
        }
        else
        {
            // نطاقات أخرى (مهام فرص عادية): حفظ تغيير الحالة فقط
            await _db.SaveChangesAsync();
        }

        return (true, "تم تحويل المهمة إلى جاري التنفيذ");
    }

    public async Task<(bool Success, string Message)> CompleteAsync(int taskId, string notes, string userName, string? completionLink = null)
    {
        try
        {
            if (taskId > 1000000)
            {
                var interactionId = taskId - 1000000;
                var leadInteraction = await _db.LeadInteractions
                    .Include(i => i.Lead)
                    .FirstOrDefaultAsync(i => i.LeadInteractionId == interactionId);
                if (leadInteraction == null) return (false, "تفاعل الـ Lead غير موجود");

                var userEmpId = await _db.Users.AsNoTracking()
                    .Where(u => u.Username == userName && u.EmployeeId != null)
                    .Select(u => u.EmployeeId)
                    .FirstOrDefaultAsync();

                var empId = leadInteraction.Lead?.AssignedEmployeeId ?? leadInteraction.EmployeeId ?? userEmpId;

                leadInteraction.IsCompleted = true;
                leadInteraction.CompletedByEmployeeId = empId;
                leadInteraction.CompletedDate = DateTime.Now;
                if (!string.IsNullOrWhiteSpace(notes))
                {
                    leadInteraction.Notes = (leadInteraction.Notes + " [ملاحظة إنجاز: " + notes + "]").Trim();
                }
                await _db.SaveChangesAsync();
                return (true, "تم إتمام متابعة الـ Lead بنجاح");
            }

            // ⭐ FindAsync القديم كان يتجاوز IsActive وبلا أي حارس حالة — مهمة
            //    محذوفة ناعمًا كانت تُستكمل، ومكتملة كانت تُعاد كتابة إتمامها بصمت.
            var task = await _db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.IsActive);
            if (task == null) return (false, "المهمة غير موجودة");

            // ⭐ حارس الملكية (المهام العامة) قبل أي إجابة عن الحالة:
            //    الإتمام للمكلَّف نفسه أو لمدير فقط.
            if (string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase)
                && !await CanActOnGeneralTaskAsync(task, userName))
                return (false, "لا يمكنك إتمام مهمة غير مُسند إليك.");

            if (string.IsNullOrWhiteSpace(notes)) return (false, "برجاء كتابة ما الذي تم تنفيذه قبل إكمال المهمة.");
            if (task.Status == "Completed") return (false, "تم إكمال المهمة بالفعل ولا يمكن إعادة إتمامها.");
            if (task.Status == "Cancelled") return (false, "المهمة ملغية ولا يمكن إتمامها.");
            if (ValidateCompletionLink(completionLink) is string linkError)
                return (false, linkError);

            task.Status = "Completed";
            task.CompletedDate = DateTime.Now;
            task.CompletedBy = userName;
            task.CompletionNotes = notes.Trim();
            if (!string.IsNullOrWhiteSpace(completionLink))
                task.CompletionLink = completionLink.Trim();

            // ⭐ الحفظ ذرّي: الحالة وسجل التفاعل في SaveChanges واحد لكل مسار.
            if (string.Equals(task.AssignmentSource, "GeneralManager", StringComparison.OrdinalIgnoreCase) && task.OpportunityId.HasValue)
            {
                var assigneeName = await _db.Employees.AsNoTracking().Where(e => e.EmployeeId == task.AssignedTo).Select(e => e.FullName).FirstOrDefaultAsync() ?? "الموظف";
                var clientName = await _db.Parties.AsNoTracking().Where(p => p.PartyId == (task.PartyId ?? 0)).Select(p => p.PartyName).FirstOrDefaultAsync() ?? "غير محدد";
                var now = DateTime.Now;

                _db.CustomerInteractions.Add(new CustomerInteraction
                {
                    OpportunityId = task.OpportunityId.Value,
                    PartyId = task.PartyId ?? 0,
                    EmployeeId = null,
                    SourceId = null,
                    StatusId = null,
                    InteractionDate = now,
                    Summary = $"أنهى {assigneeName} مهمة المدير العام",
                    StageBeforeId = null,
                    StageAfterId = null,
                    NextFollowUpDate = null,
                    Notes = string.IsNullOrWhiteSpace(notes) ? task.TaskDescription : notes.Trim(),
                    CreatedBy = userName,
                    CreatedAt = now
                });
                await _db.SaveChangesAsync();

                await _audit.LogAsync("CRM_Tasks", "GeneralManagerTaskComplete", task.TaskId.ToString(), null,
                    new { task.OpportunityId, task.AssignedTo, CompletedBy = userName, Notes = notes }, userName);

                await NotifyGeneralManagerTaskActionAsync(task, assigneeName, clientName, true, userName, notes);
            }
            else if (string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase))
            {
                var assigneeName = await _db.Employees.AsNoTracking()
                    .Where(e => e.EmployeeId == task.AssignedTo)
                    .Select(e => e.FullName)
                    .FirstOrDefaultAsync() ?? "الموظف";

                await _db.SaveChangesAsync();

                await _audit.LogAsync("CRM_Tasks", "GeneralEmployeeTaskComplete", task.TaskId.ToString(), null,
                    new { task.AssignedTo, CompletedBy = userName, Notes = notes, task.TaskDescription }, userName);

                await NotifyGeneralTaskActionAsync(task, assigneeName, true, userName, notes);
            }
            else if (string.Equals(task.TaskScope, TaskScopes.Lead, StringComparison.OrdinalIgnoreCase) && task.LeadId.HasValue)
            {
                var assigneeName = await _db.Employees.AsNoTracking()
                    .Where(e => e.EmployeeId == task.AssignedTo)
                    .Select(e => e.FullName)
                    .FirstOrDefaultAsync() ?? "الموظف";
                var leadName = await _db.LeadsCRMs.AsNoTracking()
                    .Where(l => l.LeadId == task.LeadId.Value)
                    .Select(l => l.FullName)
                    .FirstOrDefaultAsync() ?? $"Lead #{task.LeadId.Value}";
                var now = DateTime.Now;

                _db.LeadInteractions.Add(new LeadInteraction
                {
                    LeadId = task.LeadId.Value,
                    EmployeeId = task.AssignedTo,
                    InteractionType = LeadInteractionTypes.Note,
                    InteractionDate = now,
                    Summary = $"أنهى {assigneeName} مهمة الليد",
                    Notes = string.IsNullOrWhiteSpace(notes) ? task.TaskDescription : notes.Trim(),
                    IsSystemGenerated = true,
                    CreatedBy = userName,
                    CreatedAt = now
                });
                await _db.SaveChangesAsync();

                await _audit.LogAsync("CRM_Tasks", "LeadTaskComplete", task.TaskId.ToString(), null,
                    new { task.LeadId, task.AssignedTo, CompletedBy = userName, Notes = notes, task.TaskDescription }, userName);

                await NotifyLeadTaskActionAsync(task, assigneeName, leadName, true, userName, notes);
            }
            else
            {
                // نطاقات أخرى (مهام فرص عادية): حفظ تغيير الحالة فقط
                await _db.SaveChangesAsync();
            }

            return (true, "تم إكمال المهمة");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "تنفيذ الإجراء"));
        }
    }

    public async Task<(bool Success, string Message)> DeleteAsync(int taskId, string userName)
    {
        try
        {
            var task = await _db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.IsActive);
            if (task == null) return (false, "المهمة غير موجودة");
            // الحذف لمنشئ المهمة أو مدير فقط، في كل النطاقات.
            if (!CanAdministerGeneralTask(task, userName))
                return (false, "لا يمكنك حذف مهمة لم تنشئه.");
            task.IsActive = false;
            await _db.SaveChangesAsync();
            await _audit.LogAsync("CRM_Tasks", "TaskDelete", task.TaskId.ToString(), null,
                new { task.AssignedTo, DeletedBy = userName, task.TaskDescription, task.TaskScope }, userName);
            return (true, "تم حذف المهمة");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "حذف المهمة"));
        }
    }

    /// <summary>
    /// إلغاء مهمة عامة (منشئ المهمة أو مدير) بسبب إلزامي — من Pending/In Progress فقط.
    /// حالة "Cancelled" لم يكن أي كود يكتبها قبل الآن؛ الإلغاء موثّق
    /// (CancelledAt/By/Reason) وبيُشعر المسؤول وبيُدقَّق.
    /// </summary>
    public async Task<(bool Success, string Message)> CancelGeneralTaskAsync(int taskId, string reason, string userName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(reason))
                return (false, "برجاء كتابة سبب إلغاء المهمة.");

            var task = await _db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.IsActive);
            if (task == null) return (false, "المهمة غير موجودة");
            if (!string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase))
                return (false, "الإلغاء الموثّق متاح للمهام العامة فقط.");
            if (!CanAdministerGeneralTask(task, userName))
                return (false, "لا يمكنك إلغاء مهمة لم تنشئه.");
            if (task.Status == "Completed") return (false, "لا يمكن إلغاء مهمة مكتمل.");
            if (task.Status == "Cancelled") return (false, "المهمة ملغى بالفعل.");
            if (task.Status != "Pending" && task.Status != "In Progress")
                return (false, "لا يمكن إلغاء المهمة في حالته الحالية.");

            task.Status = "Cancelled";
            task.CancelledAt = DateTime.Now;
            task.CancelledBy = userName;
            task.CancellationReason = reason.Trim();
            await _db.SaveChangesAsync();

            await _audit.LogAsync("CRM_Tasks", "GeneralEmployeeTaskCancel", task.TaskId.ToString(), null,
                new { task.AssignedTo, CancelledBy = userName, Reason = reason.Trim(), task.TaskDescription }, userName);

            await NotifyTaskEmployeeAsync(task.AssignedTo,
                "🚫 تم إلغاء مهمة",
                $"ألغى {userName} مهمة كان مُسندًا إليك.\nالمهمة: {task.TaskDescription}\nسبب الإلغاء: {reason.Trim()}",
                userName, task.TaskId);

            return (true, "تم إلغاء المهمة وإشعار المسؤول.");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "تنفيذ الإجراء"));
        }
    }

    /// <summary>
    /// تعديل مهمة عامة (منشئ المهمة أو مدير): المسؤول/النوع/الوصف/التاريخ/الأولوية.
    /// ممنوع على المكتمل والملغى. إعادة الإسناد تُصفّر الاستلام وتُشعر الطرفين،
    /// والتعديل الجوهري يُشعر المسؤول — الكل بتدقيق قبل/بعد.
    /// </summary>
    public async Task<(bool Success, string Message)> UpdateGeneralTaskAsync(UpdateGeneralTaskDto dto, string userName)
    {
        try
        {
            var task = await _db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == dto.TaskId && t.IsActive);
            if (task == null) return (false, "المهمة غير موجودة");
            if (!string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase))
                return (false, "التعديل متاح للمهام العامة فقط.");
            if (!CanAdministerGeneralTask(task, userName))
                return (false, "لا يمكنك تعديل مهمة لم تنشئه.");
            if (task.Status == "Completed" || task.Status == "Cancelled")
                return (false, "لا يمكن تعديل مهمة مكتمل أو ملغى.");
            if (string.IsNullOrWhiteSpace(dto.TaskDescription))
                return (false, "اكتب وصف المهمة.");
            // مهمة متأخر أصلًا يُعدَّل دون إجباره على تأجيل موعده:
            // الماضي ممنوع فقط إن غيّر المحرر التاريخ إلى ماضٍ جديد.
            if (dto.DueDate.Date < DateTime.Today && dto.DueDate.Date != task.DueDate.Date)
                return (false, "تاريخ التنفيذ لا يمكن أن يكون في الماضي.");
            if (dto.DueDate.Date == DateTime.Today && dto.DueTime.HasValue
                && dto.DueDate.Date.Add(dto.DueTime.Value.ToTimeSpan()) <= DateTime.Now
                && (dto.DueDate.Date != task.DueDate.Date || dto.DueTime != task.DueTime))
                return (false, "وقت التنفيذ اليوم قد مضى، فاختر وقتًا لاحقًا.");
            if (ValidatePriority(dto.Priority) is string priorityError)
                return (false, priorityError);
            if (await ValidateTaskTypeAsync(dto.TaskTypeId) is string typeError)
                return (false, typeError);

            var before = new
            {
                task.AssignedTo,
                task.TaskTypeId,
                task.TaskDescription,
                task.DueDate,
                task.DueTime,
                task.Priority,
                task.LinkedEntityType,
                task.LinkedEntityId,
                task.LinkedEntityTitle
            };

            var oldAssigneeId = task.AssignedTo;
            var reassigned = dto.AssignedTo != oldAssigneeId;
            string? newAssigneeName = null;

            if (reassigned)
            {
                var emp = await _db.Employees.AsNoTracking()
                    .Where(e => e.EmployeeId == dto.AssignedTo)
                    .Select(e => new { e.EmployeeId, e.FullName, e.Status, e.EndDate })
                    .FirstOrDefaultAsync();
                if (emp == null || !IsAssignableEmployee(emp.Status, emp.EndDate))
                    return (false, "الموظف الجديد غير موجود أو غير نشط وظيفيًا.");
                newAssigneeName = emp.FullName;
            }

            // رابط المستند: يُعدَّل إن أرسل الحوار حقوله، ويُفحص نوعه
            // وحالته وصلاحية المنشئ والمسؤول الجديد قبل الحفظ. إن لم
            // يرسل الحوار رابطًا يبقى الحالي، لكن صلاحية المسؤول الجديد
            // على فتحه تُفحص عند إعادة الإسناد.
            var linkType = ReadOptionalString(dto, "LinkedEntityType");
            var linkId = ReadOptionalInt(dto, "LinkedEntityId");
            var clearLink = ReadOptionalBool(dto, "ClearLinkedEntity") == true;
            string? newLinkType = task.LinkedEntityType;
            int? newLinkId = task.LinkedEntityId;
            string? newLinkTitle = task.LinkedEntityTitle;
            if (clearLink)
            {
                newLinkType = null;
                newLinkId = null;
                newLinkTitle = null;
            }
            else if (!string.IsNullOrWhiteSpace(linkType) || linkId.HasValue)
            {
                if (string.IsNullOrWhiteSpace(linkType) || !linkId.HasValue)
                    return (false, "اختر نوع المستند المرتبط ورقمه معًا، أو امسح الربط.");
                var entityType = linkType.Trim();
                if (entityType == GeneralTaskLinks.Customer
                    && GeneralTaskLinks.AssignmentKindFor(null, dto.TaskDescription, entityType) is string assignKind)
                    entityType = GeneralTaskLinks.TypeForAssignmentKind(assignKind);
                var (resolved, linkError) = await ResolveLinkedEntityCoreAsync(
                    entityType, linkId.Value, dto.AssignedTo);
                if (resolved == null)
                    return (false, linkError ?? "المستند المرتبط غير موجود — تحقق من النوع والرقم.");
                newLinkType = resolved.EntityType;
                newLinkId = resolved.EntityId;
                newLinkTitle = resolved.Title;
            }
            else if (reassigned && !string.IsNullOrWhiteSpace(task.LinkedEntityType)
                     && task.LinkedEntityId.HasValue
                     && task.LinkedEntityType != GeneralTaskLinks.FollowUp)
            {
                var (_, linkError) = await ResolveLinkedEntityCoreAsync(
                    task.LinkedEntityType, task.LinkedEntityId.Value, dto.AssignedTo, checkState: false);
                if (linkError != null)
                    return (false, linkError);
            }

            var effectiveLink = newLinkType == null
                ? null
                : new LinkedEntityLookupDto
                {
                    EntityType = newLinkType,
                    EntityId = newLinkId ?? 0,
                    Title = newLinkTitle ?? ""
                };
            if (newLinkType != GeneralTaskLinks.FollowUp
                && await HasSimilarOpenTaskAsync(dto.AssignedTo, effectiveLink, dto.TaskDescription, task.TaskId))
                return (false, "توجد مهمة عامة مفتوحة مشابهة لنفس الموظف والمستند، فلم يُحفظ التعديل.");

            task.AssignedTo = dto.AssignedTo;
            task.TaskTypeId = dto.TaskTypeId;
            task.TaskDescription = dto.TaskDescription.Trim();
            task.DueDate = dto.DueDate;
            task.DueTime = dto.DueTime;
            task.Priority = NormalizePriority(dto.Priority);
            task.LinkedEntityType = newLinkType;
            task.LinkedEntityId = newLinkId;
            task.LinkedEntityTitle = newLinkTitle;
            if (reassigned)
            {
                // مكلَّف جديد = بداية جديدة متسقة: يُصفَّر الاستلام
                // والإرجاع، ويعود المهمة الجاري إلى الانتظار بلا بدء سابق.
                task.AcknowledgedAt = null;
                task.AcknowledgedBy = null;
                task.ReturnedAt = null;
                task.ReturnedBy = null;
                task.ReturnReason = null;
                if (task.Status == "In Progress")
                {
                    task.Status = "Pending";
                    task.StartedAt = null;
                    task.StartedBy = null;
                    task.StartNotes = null;
                }
            }
            await _db.SaveChangesAsync();

            await _audit.LogAsync<object>("CRM_Tasks", "GeneralEmployeeTaskUpdate", task.TaskId.ToString(),
                before,
                new
                {
                    task.AssignedTo,
                    task.TaskTypeId,
                    task.TaskDescription,
                    task.DueDate,
                    task.DueTime,
                    task.Priority,
                    task.LinkedEntityType,
                    task.LinkedEntityId,
                    task.LinkedEntityTitle,
                    UpdatedBy = userName
                }, userName);

            if (reassigned)
            {
                await NotifyTaskEmployeeAsync(oldAssigneeId,
                    "↩️ تم نقل مهمة منك",
                    $"نقل {userName} مهمة كان مُسندًا إليك إلى موظف آخر.\nالمهمة: {task.TaskDescription}",
                    userName, task.TaskId);

                var warning = await NotifyGeneralEmployeeTaskAssignedToEmployeeAsync(
                    _db, task.TaskId,
                    dto.AssignedTo, newAssigneeName ?? "غير محدد", task.TaskDescription ?? "",
                    task.DueDate, task.DueTime, task.Priority, task.AssignmentSource ?? "GeneralTask", userName);

                var msg = "تم نقل المهمة إلى المسؤول الجديد وإشعار الطرفين.";
                return (true, string.IsNullOrWhiteSpace(warning) ? msg : $"{msg} لكن {warning}");
            }

            await NotifyTaskEmployeeAsync(task.AssignedTo,
                "✏️ تم تعديل مهمةك",
                $"عدّل {userName} مهمة مُسندًا إليك.\nالمهمة: {task.TaskDescription}\nالمطلوب قبل: {task.DueDate:yyyy/MM/dd}",
                userName, task.TaskId);

            return (true, "تم تحديث المهمة وإشعار المسؤول.");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "تنفيذ الإجراء"));
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    // ⭐ مرحلة النقاش: خيط التعليقات + المناداة + الاستلام/الإرجاع
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>هل المستخدم طرف في المهمة؟ مكلَّف/منشئ/مدير/مذكور في خيطه — شرط التعليق والعرض</summary>
    private async Task<bool> IsTaskParticipantAsync(CrmTask task, string userName,
        db24804Context? dbOverride = null, ClaimsPrincipal? principal = null)
    {
        var db = dbOverride ?? _db;
        if (CanAdministerGeneralTask(task, userName, principal)) return true;
        var empId = await ResolveEmployeeIdAsync(userName, db);
        if (!empId.HasValue) return false;
        if (empId.Value == task.AssignedTo) return true;
        // المدير المباشر (ومن فوقه) ومدير فرع المسؤول فقط — لا مدير فرع آخر.
        var employees = await db.Employees.AsNoTracking()
            .Select(e => new { e.EmployeeId, e.BranchId, e.DirectManagerId }).ToListAsync();
        var byId = employees.GroupBy(e => e.EmployeeId).ToDictionary(g => g.Key, g => g.First());
        if (byId.TryGetValue(task.AssignedTo, out var assignee))
        {
            var seen = new HashSet<int>();
            var managerId = assignee.DirectManagerId;
            while (managerId is int mid && seen.Add(mid))
            {
                if (mid == empId.Value) return true;
                managerId = byId.TryGetValue(mid, out var mgr) ? mgr.DirectManagerId : null;
            }
            if (assignee.BranchId is int branchId
                && await db.Branches.AsNoTracking().AnyAsync(b =>
                    b.BranchId == branchId && b.IsActive && b.ManagerEmployeeId == empId.Value))
                return true;
        }
        try
        {
            return await db.TaskCommentMentions.AsNoTracking()
                .AnyAsync(m => m.MentionedEmployeeId == empId.Value && m.Comment.TaskId == task.TaskId);
        }
        catch { return false; }
    }

    /// <summary>تفاصيل مهمة + خيط نقاشه + صلاحيات العارض (الخيط يتحلل فارغًا عند غياب جداوله)</summary>
    public async Task<TaskDetailDto?> GetTaskDetailAsync(int taskId, string userName)
    {
        var taskDto = (await ProjectTasksAsync(_db.CrmTasks.AsNoTracking()
            .Include(t => t.AssignedToNavigation)
            .Include(t => t.TaskType)
            .Where(t => t.IsActive && t.TaskId == taskId))).FirstOrDefault();
        if (taskDto is null) return null;
        var taskEntity = await _db.CrmTasks.AsNoTracking()
            .FirstOrDefaultAsync(t => t.IsActive && t.TaskId == taskId);
        // حوار التفاصيل للمهام العامة فقط — مهام CRM والليد والفرص
        // لها شاشاتها، ولا تُفتح ولا يُعلَّق عليها من هنا.
        if (taskEntity is null
            || !string.Equals(taskEntity.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase)
            || !await IsTaskParticipantAsync(taskEntity, userName))
            return null;

        var detail = new TaskDetailDto { Task = taskDto };
        var empId = await ResolveEmployeeIdAsync(userName);
        detail.ViewerEmployeeId = empId;
        detail.ViewerIsAssignee = empId.HasValue && empId.Value == taskDto.AssignedTo;
        detail.ViewerCanManage = CanManageGeneralTasks();
        detail.ViewerCanAdminister = detail.ViewerCanManage
            || string.Equals(taskDto.CreatedBy, userName, StringComparison.OrdinalIgnoreCase);

        try
        {
            detail.Comments = await _db.TaskComments.AsNoTracking()
                .Where(c => c.TaskId == taskId)
                .OrderBy(c => c.CreatedAt)
                .Select(c => new TaskCommentDto
                {
                    Id = c.Id,
                    TaskId = c.TaskId,
                    AuthorUserName = c.AuthorUserName,
                    AuthorEmployeeId = c.AuthorEmployeeId,
                    AuthorName = c.AuthorName,
                    Body = c.Body,
                    Kind = c.Kind,
                    CreatedAt = c.CreatedAt,
                    MentionedEmployeeIds = c.Mentions.Select(m => m.MentionedEmployeeId).ToList(),
                    MentionedNames = c.Mentions.Select(m => m.MentionedEmployee.FullName).ToList()
                })
                .ToListAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Task thread degraded for task {TaskId} (TaskComments table may be missing).", taskId);
        }

        return detail;
    }

    /// <summary>
    /// إضافة تعليق/تحديث تقدم — المشاركون فقط (مكلَّف/منشئ/مدير/مذكور).
    /// المناداة تصل صراحة من الواجهة (بلا تحليل نصي هش) وتُشعر أصحابها.
    /// </summary>
    public async Task<(bool Success, string Message)> AddTaskCommentAsync(AddTaskCommentDto dto, string userName)
        => await AddTaskCommentCoreAsync(_db, await CurrentPrincipalAsync(userName), dto, userName);

    public async Task<(bool Success, string Message)> AddTaskCommentAsync(AddTaskCommentDto dto, ClaimsPrincipal user)
    {
        var userName = user.Identity?.Name ?? "";
        if (_dbFactory == null)
            return await AddTaskCommentCoreAsync(_db, user, dto, userName);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await AddTaskCommentCoreAsync(db, user, dto, userName);
    }

    private async Task<(bool Success, string Message)> AddTaskCommentCoreAsync(
        db24804Context db, ClaimsPrincipal principal, AddTaskCommentDto dto, string userName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dto.Body))
                return (false, "برجاء كتابة نص التعليق أولًا.");
            if (dto.Body.Trim().Length > 2000)
                return (false, "نص التعليق أطول من الحد المسموح (2000 حرف).");

            var task = await db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == dto.TaskId && t.IsActive);
            if (task == null) return (false, "المهمة غير موجودة");
            if (!string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase))
                return (false, "التعليق متاح للمهام العامة فقط.");
            if (!await IsTaskParticipantAsync(task, userName, db, principal))
                return (false, "التعليق متاح لأطراف المهمة فقط (المسؤول والمنشئ والإدارة والمذكورون).");
            // بعد إتمام المهمة أو إلغائه يبقى النقاش مفتوحًا، لكن
            // تحديث التقدم لا معنى له على مهمة منتهٍ.
            if ((task.Status == "Completed" || task.Status == "Cancelled")
                && dto.Kind == TaskCommentKinds.Progress)
                return (false, "المهمة منتهٍ، فيمكنك إضافة تعليق فقط دون تحديث تقدم.");

            var authorEmpId = await ResolveEmployeeIdAsync(userName, db);
            var authorName = authorEmpId.HasValue
                ? await db.Employees.AsNoTracking()
                    .Where(e => e.EmployeeId == authorEmpId.Value)
                    .Select(e => e.FullName)
                    .FirstOrDefaultAsync()
                : null;

            var comment = new TaskComment
            {
                TaskId = task.TaskId,
                AuthorUserName = userName,
                AuthorEmployeeId = authorEmpId,
                AuthorName = authorName,
                Body = dto.Body.Trim(),
                Kind = dto.Kind == TaskCommentKinds.Progress ? TaskCommentKinds.Progress : TaskCommentKinds.Comment,
                CreatedAt = DateTime.Now
            };

            var mentionIds = (dto.MentionedEmployeeIds ?? new())
                .Where(id => id > 0 && id != authorEmpId)
                .Distinct()
                .ToList();
            if (mentionIds.Count > 20)
                return (false, "عدد المنادَين في التعليق الواحد لا يزيد على عشرين موظفًا.");
            if (mentionIds.Count > 0)
            {
                var mentioned = await db.Employees.AsNoTracking()
                    .Where(e => mentionIds.Contains(e.EmployeeId))
                    .Select(e => new { e.EmployeeId, e.Status, e.EndDate })
                    .ToListAsync();
                if (mentioned.Count != mentionIds.Count
                    || mentioned.Any(e => !IsAssignableEmployee(e.Status, e.EndDate)))
                    return (false, "أحد المنادَين غير موجود أو غير نشط وظيفيًا، فلم يُحفظ التعليق.");
            }
            foreach (var mid in mentionIds)
                comment.Mentions.Add(new TaskCommentMention { MentionedEmployeeId = mid });

            db.TaskComments.Add(comment);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (Exception ex) when (IsMissingThreadTable(ex))
            {
                return (false, "خيط النقاش غير متاح حاليًا. تواصل مع مدير النظام.");
            }

            foreach (var mid in mentionIds)
            {
                await NotifyTaskEmployeeAsync(mid,
                    "📣 ذُكرت في مهمة",
                    $"ذكرك {authorName ?? userName} في مهمة «{task.TaskDescription}».\nافتح الإشعار لعرض المهمة والرد على الخيط.",
                    userName, task.TaskId);
            }

            return (true, "تمت إضافة تعليقك إلى خيط المهمة.");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "تنفيذ الإجراء"));
        }
    }

    /// <summary>استلام المهمة: المسؤول يؤكد الاستلام — يُختم ويُشعر المنشئ</summary>
    public async Task<(bool Success, string Message)> AcknowledgeTaskAsync(int taskId, string userName)
    {
        try
        {
            var task = await _db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.IsActive);
            if (task == null) return (false, "المهمة غير موجودة");
            if (!string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase))
                return (false, "الاستلام الموثّق متاح للمهام العامة فقط.");
            var empId = await ResolveEmployeeIdAsync(userName);
            if (!empId.HasValue || empId.Value != task.AssignedTo)
                return (false, "استلام المهمة متاح للمكلَّف به فقط.");
            if (task.Status == "Completed" || task.Status == "Cancelled")
                return (false, "لا يمكن استلام مهمة منتهٍ أو ملغى.");
            if (task.AcknowledgedAt.HasValue)
                return (true, "المهمة مُستلم بالفعل.");

            task.AcknowledgedAt = DateTime.Now;
            task.AcknowledgedBy = userName;
            await _db.SaveChangesAsync();

            await _audit.LogAsync("CRM_Tasks", "GeneralEmployeeTaskAcknowledge", task.TaskId.ToString(), null,
                new { task.AssignedTo, AcknowledgedBy = userName, task.TaskDescription }, userName);

            await NotifyTaskCreatorAsync(task,
                "👀 تم استلام مهمةك",
                $"استلم {userName} المهمة «{task.TaskDescription}».",
                userName);

            return (true, "تم تأكيد استلام المهمة وإشعار المنشئ.");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "تنفيذ الإجراء"));
        }
    }

    /// <summary>
    /// إرجاع المهمة: المسؤول يعيده بسبب إلزامي — يعود Pending ويُصفّر الاستلام
    /// ويُشعر المنشئ ليقرر (تعديل/إعادة إسناد/إلغاء).
    /// </summary>
    public async Task<(bool Success, string Message)> ReturnTaskAsync(int taskId, string reason, string userName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(reason))
                return (false, "برجاء كتابة سبب إرجاع المهمة.");
            var task = await _db.CrmTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.IsActive);
            if (task == null) return (false, "المهمة غير موجودة");
            if (!string.Equals(task.TaskScope, TaskScopes.General, StringComparison.OrdinalIgnoreCase))
                return (false, "الإرجاع الموثّق متاح للمهام العامة فقط.");
            var empId = await ResolveEmployeeIdAsync(userName);
            if (!empId.HasValue || empId.Value != task.AssignedTo)
                return (false, "إرجاع المهمة متاح للمكلَّف به فقط.");
            if (task.Status == "Completed" || task.Status == "Cancelled")
                return (false, "لا يمكن إرجاع مهمة منتهٍ أو ملغى.");

            task.Status = "Pending";
            task.StartedAt = null;
            task.StartedBy = null;
            task.StartNotes = null;
            task.ReturnedAt = DateTime.Now;
            task.ReturnedBy = userName;
            task.ReturnReason = reason.Trim();
            task.AcknowledgedAt = null;
            task.AcknowledgedBy = null;
            await _db.SaveChangesAsync();

            await _audit.LogAsync("CRM_Tasks", "GeneralEmployeeTaskReturn", task.TaskId.ToString(), null,
                new { task.AssignedTo, ReturnedBy = userName, Reason = reason.Trim(), task.TaskDescription }, userName);

            await NotifyTaskCreatorAsync(task,
                "↩️ أُرجع مهمة أنشأته",
                $"أرجع {userName} المهمة «{task.TaskDescription}».\nسبب الإرجاع: {reason.Trim()}\nيمكنك تعديله أو إعادة إسناده أو إلغاءه من صفحة المهام.",
                userName);

            return (true, "تم إرجاع المهمة وإشعار المنشئ.");
        }
        catch (Exception ex)
        {
            return (false, SafeError(ex, "تنفيذ الإجراء"));
        }
    }

    /// <summary>إشعار منشئ المهمة بحسابه (إن وُجد وكان نشطًا) — صامت عند الغياب</summary>
    private async Task NotifyTaskCreatorAsync(CrmTask task, string title, string message, string actor)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(task.CreatedBy)) return;
            var creatorActive = await _db.Users.AsNoTracking()
                .AnyAsync(u => u.Username == task.CreatedBy && u.IsActive == true);
            if (!creatorActive) return;
            await _notify.AddAsync(
                title: title,
                message: message,
                recipientUser: task.CreatedBy,
                createdBy: actor,
                formName: "crm/general-tasks",
                relatedTable: "CRM_Tasks",
                relatedId: task.TaskId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify creator of task {TaskId}.", task.TaskId);
        }
    }

    /// <summary>هل الخطأ ناتج عن غياب جدولي خيط النقاش؟ (رسالة واضحة بدل خطأ SQL خام)</summary>
    private static bool IsMissingThreadTable(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e.Message.Contains("Invalid object name") && e.Message.Contains("TaskComment"))
                return true;
        return false;
    }

    /// <summary>إشعار موظف بحسابه المرتبط (صامت عند غياب الحساب — يُسجَّل تحذير فقط)</summary>
    private async Task NotifyTaskEmployeeAsync(int employeeId, string title, string message, string actor, int taskId)
    {
        try
        {
            var user = await _db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == employeeId && u.IsActive == true)
                .Select(u => u.Username)
                .FirstOrDefaultAsync();

            if (string.IsNullOrWhiteSpace(user))
            {
                _logger.LogWarning("Task notification skipped: employee {EmployeeId} has no active linked user. Title={Title}", employeeId, title);
                return;
            }

            await _notify.AddAsync(
                title: title,
                message: message,
                recipientUser: user,
                createdBy: actor,
                formName: "crm/general-tasks",
                relatedTable: "CRM_Tasks",
                relatedId: taskId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify employee {EmployeeId} about a general task event.", employeeId);
        }
    }

    public async Task<(bool Success, string Message)> CloseAllTasksForOpportunityAsync(int opportunityId, string status, string notes, string userName)
    {
        var tasks = await _db.CrmTasks
            .Where(t => t.OpportunityId == opportunityId && (t.Status == "Pending" || t.Status == "In Progress"))
            .ToListAsync();

        if (!tasks.Any())
            return (true, "لا توجد مهام مفتوحة");

        var now = DateTime.Now;
        foreach (var t in tasks)
        {
            t.Status = status;
            t.CompletedDate = now;
            t.CompletedBy = userName;
            t.CompletionNotes = notes;
        }

        await _db.SaveChangesAsync();
        return (true, $"تم إغلاق {tasks.Count} مهمة");
    }

    private async Task<string?> NotifyGeneralManagerTaskAssignedToEmployeeAsync(int taskId, int opportunityId, int assignedEmployeeId, string assignedEmployeeName, string clientName, string taskDescription, DateTime dueDate, TimeOnly? dueTime, string priority, string actor)
    {
        try
        {
            var user = await _db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == assignedEmployeeId && u.IsActive == true)
                .Select(u => u.Username)
                .FirstOrDefaultAsync();

            if (string.IsNullOrWhiteSpace(user))
            {
                _logger.LogWarning("General manager task {TaskId} assigned to employee {EmployeeId} but no active user is linked.", taskId, assignedEmployeeId);
                return $"الموظف {assignedEmployeeName} لا يملك حساب مستخدم نشط مربوط، لذلك لم يتم إرسال إشعار إليه.";
            }

            var dueTimeText = dueTime.HasValue ? dueTime.Value.ToString("HH:mm") : null;
            var dueText = dueTime.HasValue
                ? $"{dueDate:yyyy/MM/dd} الساعة {dueTimeText}"
                : dueDate.ToString("yyyy/MM/dd");

            var message = $"تم مهمةك من المدير العام بمتابعة الفرصة الخاصة بالعميل {clientName}.\nالوصف: {taskDescription}\nالأولوية: {GetPriorityLabel(priority)}\nالمطلوب قبل: {dueText}";

            await _notify.AddAsync(
                title: "📌 مهمة من المدير العام",
                message: message,
                recipientUser: user,
                createdBy: actor,
                formName: "crm/opportunities",
                relatedTable: "SalesOpportunities",
                relatedId: opportunityId);

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify assignee for general manager task. TaskId={TaskId}", taskId);
            return "حدثت مشكلة أثناء محاولة إرسال الإشعار للمستخدم المكلف.";
        }
    }

    private async Task NotifyGeneralManagerTaskActionAsync(CrmTask task, string assigneeName, string clientName, bool isCompleted, string actor, string? notes)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(task.CreatedBy))
            {
                _logger.LogWarning("General manager task action notification skipped because task creator is empty. TaskId={TaskId}", task.TaskId);
                return;
            }

            var title = isCompleted ? "✅ تم تنفيذ مهمةك" : "👀 بدأ تنفيذ مهمةك";
            var message = isCompleted
                ? $"قام {assigneeName} بتنفيذ المهمة الخاص بالعميل {clientName}."
                : $"بدأ {assigneeName} تنفيذ المهمة الخاص بالعميل {clientName}.";

            if (!string.IsNullOrWhiteSpace(task.TaskDescription))
                message += $"\nالمهمة: {task.TaskDescription}";

            if (!string.IsNullOrWhiteSpace(notes))
                message += $"\nملاحظات المنفذ: {notes.Trim()}";

            await _notify.AddAsync(
                title: title,
                message: message,
                recipientUser: task.CreatedBy,
                createdBy: actor,
                formName: "crm/opportunities",
                relatedTable: "SalesOpportunities",
                relatedId: task.OpportunityId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify task creator about task action. TaskId={TaskId}", task.TaskId);
        }
    }

    private async Task<string?> NotifyLeadTaskAssignedToEmployeeAsync(int leadId, int assignedEmployeeId, string assignedEmployeeName, string leadName, string taskDescription, DateTime dueDate, TimeOnly? dueTime, string priority, string assignmentSource, string actor)
    {
        try
        {
            var user = await _db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == assignedEmployeeId && u.IsActive == true)
                .Select(u => u.Username)
                .FirstOrDefaultAsync();

            if (string.IsNullOrWhiteSpace(user))
            {
                _logger.LogWarning("Lead task assigned to employee {EmployeeId} but no active user is linked. LeadId={LeadId}", assignedEmployeeId, leadId);
                return $"الموظف {assignedEmployeeName} لا يملك حساب مستخدم نشط مربوط، لذلك لم يتم إرسال إشعار إليه.";
            }

            var dueTimeText = dueTime.HasValue ? dueTime.Value.ToString("HH:mm") : null;
            var dueText = dueTime.HasValue
                ? $"{dueDate:yyyy/MM/dd} الساعة {dueTimeText}"
                : dueDate.ToString("yyyy/MM/dd");

            var sourceLabel = GetAssignmentSourceLabel(assignmentSource);
            var message = $"تم مهمةك على الليد {leadName} من {sourceLabel}.\nالوصف: {taskDescription}\nالأولوية: {GetPriorityLabel(priority)}\nالمطلوب قبل: {dueText}";

            await _notify.AddAsync(
                title: "📌 مهمة جديد على ليد",
                message: message,
                recipientUser: user,
                createdBy: actor,
                formName: "crm/leads/details",
                relatedTable: "LeadsCRM",
                relatedId: leadId);

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify assignee for lead task. LeadId={LeadId}, EmployeeId={EmployeeId}", leadId, assignedEmployeeId);
            return "حدثت مشكلة أثناء محاولة إرسال الإشعار للمستخدم المكلف.";
        }
    }

    private async Task NotifyLeadTaskActionAsync(CrmTask task, string assigneeName, string leadName, bool isCompleted, string actor, string? notes)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(task.CreatedBy) || !task.LeadId.HasValue)
            {
                _logger.LogWarning("Lead task action notification skipped because creator or LeadId is empty. TaskId={TaskId}", task.TaskId);
                return;
            }

            var title = isCompleted ? "✅ تم تنفيذ مهمة الليد" : "👀 بدأ تنفيذ مهمة الليد";
            var message = isCompleted
                ? $"قام {assigneeName} بتنفيذ المهمة الخاص بالليد {leadName}."
                : $"بدأ {assigneeName} تنفيذ المهمة الخاص بالليد {leadName}.";

            if (!string.IsNullOrWhiteSpace(task.TaskDescription))
                message += $"\nالمهمة: {task.TaskDescription}";

            if (!string.IsNullOrWhiteSpace(notes))
                message += $"\nملاحظات المنفذ: {notes.Trim()}";

            await _notify.AddAsync(
                title: title,
                message: message,
                recipientUser: task.CreatedBy,
                createdBy: actor,
                formName: "crm/leads/details",
                relatedTable: "LeadsCRM",
                relatedId: task.LeadId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify task creator about lead task action. TaskId={TaskId}", task.TaskId);
        }
    }

    private async Task<string?> NotifyGeneralEmployeeTaskAssignedToEmployeeAsync(db24804Context db, int taskId, int assignedEmployeeId, string assignedEmployeeName, string taskDescription, DateTime dueDate, TimeOnly? dueTime, string priority, string assignmentSource, string actor)
    {
        try
        {
            var user = await db.Users.AsNoTracking()
                .Where(u => u.EmployeeId == assignedEmployeeId && u.IsActive == true)
                .Select(u => u.Username)
                .FirstOrDefaultAsync();

            if (string.IsNullOrWhiteSpace(user))
            {
                _logger.LogWarning("General employee task assigned to employee {EmployeeId} but no active user is linked.", assignedEmployeeId);
                return $"الموظف {assignedEmployeeName} لا يملك حساب مستخدم نشط مربوط، لذلك لم يتم إرسال إشعار إليه.";
            }

            var dueTimeText = dueTime.HasValue ? dueTime.Value.ToString("HH:mm") : null;
            var dueText = dueTime.HasValue
                ? $"{dueDate:yyyy/MM/dd} الساعة {dueTimeText}"
                : dueDate.ToString("yyyy/MM/dd");

            var sourceLabel = GetAssignmentSourceLabel(assignmentSource);
            var message = $"تم مهمةك بمهمة عامة من {sourceLabel}.\nالوصف: {taskDescription}\nالأولوية: {GetPriorityLabel(priority)}\nالمطلوب قبل: {dueText}";

            await _notify.AddAsync(
                title: "📌 مهمة عامة جديدة",
                message: message,
                recipientUser: user,
                createdBy: actor,
                formName: "crm/general-tasks",
                relatedTable: "CRM_Tasks",
                relatedId: taskId);

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify assignee for general employee task. EmployeeId={EmployeeId}", assignedEmployeeId);
            return "حدثت مشكلة أثناء محاولة إرسال الإشعار للمستخدم المكلف.";
        }
    }

    private async Task NotifyGeneralTaskActionAsync(CrmTask task, string assigneeName, bool isCompleted, string actor, string? notes)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(task.CreatedBy))
            {
                _logger.LogWarning("General task action notification skipped because task creator is empty. TaskId={TaskId}", task.TaskId);
                return;
            }

            var title = isCompleted ? "✅ تم تنفيذ المهمة العامة" : "👀 بدأ تنفيذ المهمة العامة";
            var message = isCompleted
                ? $"قام {assigneeName} بتنفيذ المهمة العامة التي أنشأتها."
                : $"بدأ {assigneeName} تنفيذ المهمة العامة التي أنشأتها.";

            if (!string.IsNullOrWhiteSpace(task.TaskDescription))
                message += $"\nالمهمة: {task.TaskDescription}";

            if (!string.IsNullOrWhiteSpace(notes))
                message += $"\nملاحظات المنفذ: {notes.Trim()}";

            await _notify.AddAsync(
                title: title,
                message: message,
                recipientUser: task.CreatedBy,
                createdBy: actor,
                formName: "crm/general-tasks",
                relatedTable: "CRM_Tasks",
                relatedId: task.TaskId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify task creator about general task action. TaskId={TaskId}", task.TaskId);
        }
    }

    // مفردات أولوية واحدة في كل الشاشات: منخفضة/متوسطة/عالية/عاجلة.
    // قيمة المتوسطة المخزنة حيًا هي «Normal» لا «Medium»: قيد الفحص
    // CHK_Tasks_Priority على CRM_Tasks يرفض «Medium» (547 عند الحفظ،
    // ثبت حيًا 2027-01-02)، وخدمات التفاعل/الفرص تحوّل إليها أصلًا،
    // وطبقات العرض تعرض «Normal» متوسطة. «Urgent» لا تُخفَّض بصمت.
    private static string NormalizePriority(string? priority) => (priority ?? "").Trim() switch
    {
        "Urgent" or "عاجلة" or "عاجل" => "Urgent",
        "High" or "عالية" or "عالي" => "High",
        "Low" or "منخفضة" or "منخفض" => "Low",
        _ => "Normal"
    };

    private static string? ValidatePriority(string? priority)
    {
        if (string.IsNullOrWhiteSpace(priority)) return null;
        return priority.Trim() is "Urgent" or "High" or "Medium" or "Normal" or "Low"
            or "عاجلة" or "عاجل" or "عالية" or "عالي" or "متوسطة" or "متوسط" or "منخفضة" or "منخفض"
            ? null
            : "أولوية المهمة غير معروفة. اختر: منخفضة أو متوسطة أو عالية أو عاجلة.";
    }

    private static string? ValidateDue(DateTime dueDate, TimeOnly? dueTime)
    {
        if (dueDate.Date < DateTime.Today)
            return "تاريخ التنفيذ لا يمكن أن يكون في الماضي.";
        if (dueDate.Date == DateTime.Today && dueTime.HasValue
            && dueDate.Date.Add(dueTime.Value.ToTimeSpan()) <= DateTime.Now)
            return "وقت التنفيذ اليوم قد مضى، فاختر وقتًا لاحقًا.";
        return null;
    }

    private async Task<string?> ValidateTaskTypeAsync(int? taskTypeId, db24804Context? dbOverride = null)
    {
        if (!taskTypeId.HasValue) return null;
        var exists = await (dbOverride ?? _db).TaskTypes.AsNoTracking()
            .AnyAsync(t => t.TaskTypeId == taskTypeId.Value && t.IsActive);
        return exists ? null : "نوع المهمة غير موجود أو غير مفعّل.";
    }

    /// <summary>موظف يقبل المهمة: نشط أو في إجازة وما زال على قوة العمل.</summary>
    private static bool IsAssignableEmployee(string? status, DateTime? endDate)
        => (endDate == null || endDate.Value.Date > DateTime.Today)
           && (status is "نشط" or "Active" or "Working" or "بالإجازة" or "إجازة" or "OnLeave");

    private static string? ValidateCompletionLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link)) return null;
        var value = link.Trim();
        if (value.Length > 1000)
            return "رابط الإتمام أطول من الحد المسموح.";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrWhiteSpace(uri.UserInfo))
            return "رابط الإتمام يجب أن يكون رابطًا كاملًا يبدأ بـ http أو https.";
        return null;
    }

    /// <summary>رسالة خطأ عربية آمنة: التفاصيل في السجل، لا في وجه المستخدم.</summary>
    private string SafeError(Exception ex, string action)
    {
        _logger.LogError(ex, "General task action failed: {Action}", action);
        return $"تعذر {action} حاليًا. حاول مرة أخرى، وإن استمرت المشكلة تواصل مع مدير النظام.";
    }

    // حقول اختيارية يضيفها حوار الواجهة إلى DTO دون كسر التوافق:
    // PresetFollowUpKey/Title/Route عند الإنشاء، وLinkedEntityType/Id
    // وClearLinkedEntity عند التعديل. تُقرأ إن وُجدت وتُتجاهل إن غابت.
    private static string? ReadOptionalString(object dto, string property)
        => dto.GetType().GetProperty(property)?.GetValue(dto) as string;

    private static int? ReadOptionalInt(object dto, string property)
        => dto.GetType().GetProperty(property)?.GetValue(dto) as int?;

    private static bool? ReadOptionalBool(object dto, string property)
        => dto.GetType().GetProperty(property)?.GetValue(dto) as bool?;

    /// <summary>مهمة عامة مفتوحة مشابهة لنفس المسؤول والمستند بعنوان قريب؟</summary>
    private async Task<bool> HasSimilarOpenTaskAsync(
        int assignedTo, LinkedEntityLookupDto? link, string? description, int? excludeTaskId,
        db24804Context? dbOverride = null)
    {
        var normalized = GeneralTaskLinks.NormalizeArabic(description);
        if (normalized.Length == 0) return false;
        var open = await (dbOverride ?? _db).CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General
                && t.AssignedTo == assignedTo
                && (t.Status == "Pending" || t.Status == "In Progress")
                && (excludeTaskId == null || t.TaskId != excludeTaskId.Value))
            .Select(t => new { t.TaskDescription, t.LinkedEntityType, t.LinkedEntityId })
            .ToListAsync();
        foreach (var task in open)
        {
            var sameDocument = link == null
                ? string.IsNullOrWhiteSpace(task.LinkedEntityType)
                : task.LinkedEntityType == link.EntityType
                  && task.LinkedEntityId == (link.EntityId > 0 ? link.EntityId : null);
            if (!sameDocument) continue;
            var other = GeneralTaskLinks.NormalizeArabic(task.TaskDescription);
            if (other == normalized) return true;
            var words = normalized.Split(' ').ToHashSet();
            var otherWords = other.Split(' ').ToHashSet();
            if (words.Count >= 3 && otherWords.Count >= 3)
            {
                var overlap = words.Intersect(otherWords).Count();
                var union = words.Union(otherWords).Count();
                if (union > 0 && (double)overlap / union >= 0.8) return true;
            }
        }
        return false;
    }

    private async Task<int?> OpenFollowUpTaskIdAsync(string followUpKey, db24804Context? dbOverride = null)
    {
        var prefix = $"followup:{followUpKey}|";
        return await (dbOverride ?? _db).CrmTasks.AsNoTracking()
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General
                && (t.Status == "Pending" || t.Status == "In Progress")
                && t.LinkedEntityType == GeneralTaskLinks.FollowUp
                && t.LinkedEntityTitle != null
                && t.LinkedEntityTitle.StartsWith(prefix))
            .Select(t => (int?)t.TaskId)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// إغلاق تصعيدات متابعة مفتوحة لمفتاح بعينه بعد حل مصدرها. الإغلاق
    /// إلغاء موثّق بالسبب والمنفّذ، ولا يمس أي مهمة آخر.
    /// </summary>
    public async Task<int> CloseFollowUpTasksAsync(string followUpKey, string reason, string userName)
    {
        var key = GeneralTaskLinks.SanitizeFollowUpKey(followUpKey);
        if (key == null) return 0;
        var prefix = $"followup:{key}|";
        var tasks = await _db.CrmTasks
            .Where(t => t.IsActive && t.TaskScope == TaskScopes.General
                && (t.Status == "Pending" || t.Status == "In Progress")
                && t.LinkedEntityType == GeneralTaskLinks.FollowUp
                && t.LinkedEntityTitle != null
                && t.LinkedEntityTitle.StartsWith(prefix))
            .ToListAsync();
        foreach (var task in tasks)
        {
            task.Status = "Cancelled";
            task.CancelledAt = DateTime.Now;
            task.CancelledBy = string.IsNullOrWhiteSpace(userName) ? "System" : userName;
            task.CancellationReason = string.IsNullOrWhiteSpace(reason)
                ? "أُغلق تلقائيًا بعد حل سبب المتابعة."
                : reason.Trim();
        }
        if (tasks.Count > 0)
            await _db.SaveChangesAsync();
        return tasks.Count;
    }

    /// <summary>
    /// عند قراءة القوائم: مهام إسناد مهندس قديمة أو تصعيدات إسناد
    /// حُلّ سببها بتعيين المقعد تُغلق تلقائيًا بدل بقائها مفتوحة.
    /// </summary>
    private async Task AutoCloseResolvedAssignmentTasksAsync(string userName)
    {
        try
        {
            var candidates = await _db.CrmTasks.AsNoTracking()
                .Where(t => t.IsActive && t.TaskScope == TaskScopes.General
                    && (t.Status == "Pending" || t.Status == "In Progress")
                    && (t.LinkedEntityType == GeneralTaskLinks.Customer
                        || t.LinkedEntityType == GeneralTaskLinks.EngineerAssignment
                        || t.LinkedEntityType == GeneralTaskLinks.DesignAssignment
                        || t.LinkedEntityType == GeneralTaskLinks.FollowUp))
                .Select(t => new { t.LinkedEntityType, t.LinkedEntityId, t.LinkedEntityTitle, t.TaskDescription })
                .ToListAsync();
            var parties = new HashSet<(int PartyId, string Kind)>();
            foreach (var task in candidates)
            {
                var kind = GeneralTaskLinks.AssignmentKindFor(
                    task.LinkedEntityTitle, task.TaskDescription, task.LinkedEntityType);
                if (kind != null && task.LinkedEntityId is int partyId && partyId > 0
                    && task.LinkedEntityType != GeneralTaskLinks.FollowUp)
                    parties.Add((partyId, kind));
                else if (task.LinkedEntityType == GeneralTaskLinks.FollowUp)
                {
                    var key = GeneralTaskLinks.ParseFollowUpTitle(task.LinkedEntityTitle).Key ?? "";
                    var keyKind = key.Contains("design-assignment", StringComparison.OrdinalIgnoreCase)
                        ? GeneralTaskLinks.DesignKind
                        : key.Contains("execution-assignment", StringComparison.OrdinalIgnoreCase)
                            ? GeneralTaskLinks.ExecutionKind : null;
                    var invoiceId = GeneralTaskLinks.FollowUpSourceId(key);
                    if (keyKind != null && invoiceId.HasValue)
                    {
                        var party = await _db.Transactions.AsNoTracking()
                            .Where(t => t.TransactionId == invoiceId.Value)
                            .Select(t => (int?)t.PartyId).FirstOrDefaultAsync();
                        if (party.HasValue) parties.Add((party.Value, keyKind));
                    }
                }
            }
            foreach (var (partyId, kind) in parties)
            {
                var holder = await SeatHolderEmployeeIdAsync(partyId, kind);
                if (!holder.HasValue) continue;
                var name = await _db.Employees.AsNoTracking()
                    .Where(e => e.EmployeeId == holder.Value)
                    .Select(e => e.FullName).FirstOrDefaultAsync();
                await EngineerAssignmentTaskCloser.CloseAsync(_db, partyId, kind, "System", name);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Auto-close of resolved assignment tasks degraded.");
        }
    }

    private static string GetPriorityLabel(string? priority) => NormalizePriority(priority) switch
    {
        "Urgent" => "عاجلة",
        "High" => "عالية",
        "Low" => "منخفضة",
        _ => "متوسطة"
    };

    private static string BuildGeneralManagerTaskNotes(string? description, DateTime dueDate, TimeOnly? dueTime, string? priority)
    {
        var dueText = dueTime.HasValue ? $"{dueDate:yyyy/MM/dd} - {dueTime.Value.ToString("HH:mm")}" : dueDate.ToString("yyyy/MM/dd");
        return $"مهمة من المدير العام | الأولوية: {GetPriorityLabel(priority)} | التنفيذ خلال: {dueText}" +
               (string.IsNullOrWhiteSpace(description) ? string.Empty : $" | التعليمات: {description}");
    }

    private static string BuildLeadTaskNotes(string? description, DateTime dueDate, TimeOnly? dueTime, string? priority)
    {
        var dueText = dueTime.HasValue ? $"{dueDate:yyyy/MM/dd} - {dueTime.Value.ToString("HH:mm")}" : dueDate.ToString("yyyy/MM/dd");
        return $"مهمة على ليد | الأولوية: {GetPriorityLabel(priority)} | التنفيذ خلال: {dueText}" +
               (string.IsNullOrWhiteSpace(description) ? string.Empty : $" | التعليمات: {description}");
    }

    private static string GetAssignmentSourceLabel(string? assignmentSource) => assignmentSource switch
    {
        SystemRoles.GeneralManager => "المدير العام",
        SystemRoles.AccountManager => "مدير الحسابات",
        SystemRoles.Admin or "Admin" => "الإدارة",
        _ => "الإدارة"
    };

    private string ResolveGeneralTaskAssignmentSource(ClaimsPrincipal? principal = null)
    {
        var user = principal ?? _http.HttpContext?.User;
        if (user?.IsInRole(SystemRoles.GeneralManager) == true) return SystemRoles.GeneralManager;
        if (user?.IsInRole(SystemRoles.AccountManager) == true) return SystemRoles.AccountManager;
        if (user?.IsInRole(SystemRoles.Admin) == true || user?.IsInRole("Admin") == true) return SystemRoles.Admin;
        return "GeneralTask";
    }

    private string ResolveLeadTaskAssignmentSource()
    {
        var user = _http.HttpContext?.User;
        if (user?.IsInRole(SystemRoles.GeneralManager) == true) return SystemRoles.GeneralManager;
        if (user?.IsInRole(SystemRoles.AccountManager) == true) return SystemRoles.AccountManager;
        if (user?.IsInRole(SystemRoles.Admin) == true || user?.IsInRole("Admin") == true) return SystemRoles.Admin;
        return "LeadTask";
    }

    private bool CanManageGeneralTasks()
    {
        var user = _http.HttpContext?.User;
        return user?.IsInRole(SystemRoles.GeneralManager) == true
            || user?.IsInRole(SystemRoles.AccountManager) == true
            || user?.IsInRole(SystemRoles.Admin) == true
            || user?.IsInRole("Admin") == true;
    }

    /// <summary>رقم الموظف المرتبط بحساب المستخدم (null لو الحساب غير مربوط بموظف)</summary>
    private async Task<int?> ResolveEmployeeIdAsync(string? userName, db24804Context? dbOverride = null)
    {
        if (string.IsNullOrWhiteSpace(userName)) return null;
        return await (dbOverride ?? _db).Users.AsNoTracking()
            .Where(u => u.Username == userName && u.EmployeeId != null)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// ⭐ من يحق له بدء/إتمام مهمة عام: المسؤول نفسه (حسابه مربوط بموظف المهمة)
    /// أو مدير بأدوار CanManageGeneralTasks. الحارس هنا في الخدمة هو مصدر
    /// الحقيقة — قبل هذا الإصلاح كان البدء/الإتمام محميين بإخفاء الأزرار فقط.
    /// </summary>
    private async Task<bool> CanActOnGeneralTaskAsync(CrmTask task, string userName)
    {
        if (CanManageGeneralTasks()) return true;
        var empId = await ResolveEmployeeIdAsync(userName);
        return empId.HasValue && empId.Value == task.AssignedTo;
    }

    /// <summary>من يحق له إلغاء/تعديل مهمة عامة بعينها: منشؤه أو مدير.</summary>
    private bool CanAdministerGeneralTask(CrmTask task, string userName, ClaimsPrincipal? principal = null)
        => (principal != null ? GeneralTaskPermissions.CanManageAll(principal) : CanManageGeneralTasks())
           || string.Equals(task.CreatedBy, userName, StringComparison.OrdinalIgnoreCase);

    private bool CanManageLeadTasks()
    {
        var user = _http.HttpContext?.User;
        return user?.IsInRole(SystemRoles.GeneralManager) == true
            || user?.IsInRole(SystemRoles.AccountManager) == true
            || user?.IsInRole(SystemRoles.Admin) == true
            || user?.IsInRole("Admin") == true;
    }

    private bool CanAssignGeneralManagerTasks()
    {
        var user = _http.HttpContext?.User;
        return user?.IsInRole(SystemRoles.GeneralManager) == true;
    }
}
