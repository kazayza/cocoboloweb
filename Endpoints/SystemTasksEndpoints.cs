using System.Security.Claims;
using COCOBOLOERPNEW.Services;

namespace COCOBOLOERPNEW.Endpoints;

/// <summary>
/// «مهامي» المدمجة كبيانات: نفس تجميع الشاشة ونفس النطاق الخادمي،
/// لمن يحتاج القائمة خارج صفحة الويب. الدخول بجلسة الويب الحالية؛
/// تطبيق الهاتف له خدمته الخاصة ويحتاج نقطة مقابلة فيها بنفس النطاق.
///   GET /api/system-tasks?scope=mine|team|branch|hr|factory|all
/// </summary>
public static class SystemTasksEndpoints
{
    public static IEndpointRouteBuilder MapSystemTasksEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/system-tasks", async (
            string? scope,
            ClaimsPrincipal user,
            SystemTasksService service) =>
        {
            var requested = (scope ?? "mine").Trim().ToLowerInvariant() switch
            {
                "team" => SystemTaskScope.Team,
                "branch" => SystemTaskScope.Branch,
                "hr" => SystemTaskScope.HumanResources,
                "factory" => SystemTaskScope.FactoryFollowUp,
                "all" => SystemTaskScope.All,
                _ => SystemTaskScope.Mine
            };
            var view = await service.GetAsync(user, requested);
            if (!view.Ready)
                return Results.Json(new { error = view.Message }, statusCode: 403);
            return Results.Ok(new
            {
                scope = view.Scope.ToString().ToLowerInvariant(),
                canTeam = view.CanTeam,
                canBranch = view.CanBranch,
                canAll = view.CanAll,
                canManageGeneral = view.CanManageGeneral,
                canHumanResources = view.CanHumanResources,
                canFactoryFollowUp = view.CanFactoryFollowUp,
                sourcesUnavailable = view.SourcesUnavailable,
                tasks = view.Tasks.Select(t => new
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
                    isApproval = t.IsApproval,
                    isOverdue = t.IsOverdue,
                    isDueToday = t.IsDueToday,
                    branchId = t.BranchId,
                    branchName = t.BranchName, branchIds = t.BranchIds, documentBranchId = t.DocumentBranchId, documentBranchName = t.DocumentBranchName,
                    isCompleted = t.IsCompleted,
                    isCancelled = t.IsCancelled,
                    generalStatus = t.GeneralStatus,
                    area = t.Area,
                    hrOperational = t.HrOperational,
                    subjectEmployeeId = t.SubjectEmployeeId,
                    subjectEmployeeName = t.SubjectEmployeeName,
                    escalationEmployeeIds = t.EscalationEmployeeIds,
                    route = t.Route
                })
            });
        }).RequireAuthorization();
        return app;
    }
}
