using System.Security.Claims;
using COCOBOLOERPNEW.Services;

namespace COCOBOLOERPNEW.Endpoints;

/// <summary>
/// «مهامي» المدمجة كبيانات: نفس تجميع الشاشة ونفس النطاق الخادمي،
/// لمن يحتاج القائمة خارج صفحة الويب. الدخول بجلسة الويب الحالية؛
/// تطبيق الهاتف له خدمته الخاصة ويحتاج نقطة مقابلة فيها بنفس النطاق.
///   GET /api/system-tasks?scope=mine|team|branch|hr|factory|all&amp;skip=0&amp;take=200
/// أسماء النطاق ثابتة في الطلب والرد، وتُقبل أسماء enum القديمة توافقًا.
/// </summary>
public static class SystemTasksEndpoints
{
    public static IEndpointRouteBuilder MapSystemTasksEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/system-tasks", async (
            string? scope,
            int? skip,
            int? take,
            ClaimsPrincipal user,
            SystemTasksService service) =>
        {
            var requestedName = (scope ?? "mine").Trim().ToLowerInvariant();
            SystemTaskScope? requested = requestedName switch
            {
                "mine" => SystemTaskScope.Mine,
                "team" => SystemTaskScope.Team,
                "branch" => SystemTaskScope.Branch,
                "hr" or "humanresources" or "human-resources" => SystemTaskScope.HumanResources,
                "factory" or "factoryfollowup" or "factory-follow-up" => SystemTaskScope.FactoryFollowUp,
                "all" => SystemTaskScope.All,
                _ => null
            };
            if (requested == null)
                return Results.Json(new
                {
                    error = "نطاق غير معروف. النطاقات المتاحة: mine, team, branch, hr, factory, all."
                }, statusCode: 400);

            var safeSkip = Math.Max(0, skip ?? 0);
            var safeTake = Math.Clamp(take ?? 200, 1, 500);
            // نطاق واحد فقط: لا عدادات تبويبات هنا، فلا تُجمع مصادر
            // لا يمكن أن تظهر في النطاق المطلوب وحده.
            var view = await service.GetAsync(user, requested.Value,
                includeAllScopes: false);
            if (!view.Ready)
                return Results.Json(new { error = view.Message }, statusCode: 403);

            var scopeName = SystemTasksService.ScopeName(view.Scope);
            var sensitiveIdsAllowed =
                (view.Scope == SystemTaskScope.HumanResources && view.CanHumanResources)
                || (view.Scope == SystemTaskScope.FactoryFollowUp && view.CanFactoryFollowUp);
            var totalCount = view.Tasks.Count;
            var page = view.Tasks.Skip(safeSkip).Take(safeTake).ToList();
            return Results.Ok(new
            {
                scope = scopeName,
                requestedScope = SystemTasksService.ScopeName(requested.Value),
                canTeam = view.CanTeam,
                canBranch = view.CanBranch,
                canAll = view.CanAll,
                canManageGeneral = view.CanManageGeneral,
                canHumanResources = view.CanHumanResources,
                canFactoryFollowUp = view.CanFactoryFollowUp,
                sourcesUnavailable = view.SourcesUnavailableByScope
                    .GetValueOrDefault(scopeName) ?? new List<string>(),
                totalCount,
                skip = safeSkip,
                take = safeTake,
                hasMore = safeSkip + page.Count < totalCount,
                tasks = page.Select(t => new
                {
                    kind = t.Kind,
                    generalTaskId = t.GeneralTaskId,
                    source = t.SourceKey,
                    sourceLabel = t.SourceLabel,
                    title = t.Title,
                    clientName = t.ClientName,
                    detail = t.Detail,
                    employeeName = t.EmployeeName,
                    roleInTask = t.RoleInTask,
                    dueDate = t.DueDate,
                    priority = t.Priority,
                    priorityRank = t.PriorityRank,
                    referenceLabel = t.ReferenceLabel,
                    searchReference = t.SearchReference,
                    followUpKey = t.FollowUpKey,
                    status = t.Status,
                    statusLabel = t.StatusLabel,
                    isApproval = t.IsApproval,
                    isOverdue = t.IsOverdue,
                    isDueToday = t.IsDueToday,
                    branchId = t.BranchId,
                    branchName = t.BranchName,
                    branchIds = t.BranchIds,
                    documentBranchId = t.DocumentBranchId,
                    documentBranchName = t.DocumentBranchName,
                    isCompleted = t.IsCompleted,
                    isCancelled = t.IsCancelled,
                    generalStatus = t.GeneralStatus,
                    area = t.Area,
                    hrOperational = t.HrOperational,
                    subjectEmployeeId = sensitiveIdsAllowed ? t.SubjectEmployeeId : null,
                    subjectEmployeeName = sensitiveIdsAllowed ? t.SubjectEmployeeName : "",
                    escalationEmployeeIds = sensitiveIdsAllowed
                        ? t.EscalationEmployeeIds : new List<int>(),
                    route = t.Route
                })
            });
        }).RequireAuthorization();
        return app;
    }
}
