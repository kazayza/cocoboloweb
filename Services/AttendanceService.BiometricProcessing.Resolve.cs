using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

// حسم نطاق معالجة البصمة من اختيار الشاشة الحالي فقط:
// فرع وفترة وموظف أو كود أو بحث أو حالة، دون توسيع صامت.
public partial class AttendanceService
{
    private async Task<ScopedResolution> ResolveBiometricScopeAsync(
        BiometricProcessingScopeDto? scope)
    {
        scope ??= new BiometricProcessingScopeDto();
        var resolution = new ScopedResolution { Scope = scope };

        if (!scope.DateFrom.HasValue || !scope.DateTo.HasValue)
        {
            resolution.Message =
                "اختر فترة التاريخ في الفلاتر أولًا؛ المعالجة لن تتسع إلى كل التواريخ.";
            return resolution;
        }

        var from = scope.DateFrom.Value.Date;
        var to = scope.DateTo.Value.Date;
        if (to < from)
        {
            resolution.Message = "تاريخ البداية بعد تاريخ النهاية؛ صحّح الفترة أولًا.";
            return resolution;
        }
        if (from > DateTime.Today)
        {
            resolution.Message = "الفترة كلها في المستقبل.";
            return resolution;
        }
        if (to > DateTime.Today)
            to = DateTime.Today;
        if ((to - from).Days + 1 > 62)
        {
            resolution.Message =
                "الفترة أطول من شهرين؛ ضيّق الفترة أو اختر موظفًا محددًا ثم حاول مرة أخرى.";
            return resolution;
        }
        resolution.From = from;
        resolution.To = to;

        await EnsureBiometricLogSchemaAsync();

        var branches = await _db.Branches.AsNoTracking()
            .Select(b => new { b.BranchId, b.BranchNameAr, b.IsActive })
            .ToListAsync();
        resolution.BranchNames = branches.ToDictionary(b => b.BranchId, b => b.BranchNameAr);
        if (scope.BranchId.HasValue)
        {
            var branch = branches.FirstOrDefault(b => b.BranchId == scope.BranchId.Value);
            if (branch == null)
            {
                resolution.Message = "الفرع المختار غير موجود.";
                return resolution;
            }
            resolution.BranchName = branch.BranchNameAr;
        }

        var employees = (await _db.Employees.AsNoTracking()
                .Select(e => new
                {
                    e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department,
                    e.BranchId, e.Status, e.IsPermanentlyExempt
                })
                .ToListAsync())
            .Select(e => new ScopedEmployee(
                e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department,
                e.BranchId, e.Status, e.IsPermanentlyExempt))
            .ToList();
        var employeesById = employees.ToDictionary(e => e.EmployeeId);

        ScopedEmployee? selectedEmployee = null;
        if (scope.EmployeeId.HasValue)
        {
            if (!employeesById.TryGetValue(scope.EmployeeId.Value, out selectedEmployee))
            {
                resolution.Message = "الموظف المختار غير موجود.";
                return resolution;
            }
            resolution.EmployeeName = selectedEmployee.FullName;
            if (selectedEmployee.IsPermanentlyExempt == true)
            {
                resolution.Message =
                    "الموظف معفى من البصمة نهائيًا؛ لا تتم معالجة حضور له من البصمة.";
                return resolution;
            }
            if (!selectedEmployee.IsTracked)
            {
                resolution.Message =
                    "الموظف المختار غير نشط أو غير مربوط بكود بصمة.";
                return resolution;
            }
            if (scope.BranchId.HasValue
                && selectedEmployee.BranchId.HasValue
                && selectedEmployee.BranchId.Value != scope.BranchId.Value)
            {
                resolution.Message =
                    "الموظف المختار لا ينتمي إلى الفرع المختار؛ لم تتسع المعالجة إلى فرع آخر.";
                return resolution;
            }
            if (scope.BiometricCode.HasValue
                && selectedEmployee.BioEmployeeId != scope.BiometricCode.Value)
            {
                resolution.Message =
                    "كود البصمة المختار لا يخص الموظف المختار؛ صحّح الاختيار أولًا.";
                return resolution;
            }
        }

        var restrictIds = scope.RestrictToEmployeeIds
            ? (scope.EmployeeIds ?? new List<int>()).Distinct().ToHashSet()
            : null;
        var excludedCodes = (scope.ExcludedBiometricCodes ?? new List<int>())
            .Distinct().ToHashSet();

        // بحث الموظف بالمطابقة العربية في الذاكرة نفسها المستخدمة
        // في سجل البصمات الخام: الاسم أو القسم، وكل كلمات البحث.
        var searchText = string.IsNullOrWhiteSpace(scope.SearchText)
            ? null
            : scope.SearchText.Trim();
        var searchTokens = searchText == null
            ? new List<string>()
            : searchText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.NormalizeForSearch())
                .Where(t => t.Length > 0)
                .Distinct()
                .ToList();
        var searchEmployeeIds = searchTokens.Count == 0
            ? new HashSet<int>()
            : employees
                .Where(e => searchTokens.All(token =>
                    e.FullName.NormalizeForSearch().Contains(token)
                    || (e.Department ?? "").NormalizeForSearch().Contains(token)))
                .Select(e => e.EmployeeId)
                .ToHashSet();
        var searchBranchIds = searchTokens.Count == 0
            ? new HashSet<int>()
            : branches
                .Where(b => searchTokens.All(token =>
                    b.BranchNameAr.NormalizeForSearch().Contains(token)))
                .Select(b => b.BranchId)
                .ToHashSet();

        var logs = await _db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate >= from && b.LogDate <= to)
            .OrderBy(b => b.LogDate)
            .ThenBy(b => b.LogTime)
            .ToListAsync();
        if (logs.Count > 30000)
        {
            resolution.Message =
                "عدد البصمات في الفترة كبير؛ ضيّق الفترة أو اختر فرعًا أو موظفًا محددًا.";
            return resolution;
        }

        var ownersByCode = employees
            .Where(e => e.BioEmployeeId.HasValue)
            .GroupBy(e => e.BioEmployeeId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());

        var excludedGroups = new Dictionary<string, BiometricProcessingExcludedDto>();
        void AddExcluded(
            BiometricLog log, int code, string? employeeName, string reason)
        {
            var branchId = log.BranchId ?? scope.BranchId;
            var key = $"{branchId}|{code}|{log.LogDate.Date:yyyyMMdd}|{reason}";
            if (!excludedGroups.TryGetValue(key, out var item))
            {
                item = new BiometricProcessingExcludedDto
                {
                    BranchId = branchId,
                    BranchName = branchId.HasValue
                        && resolution.BranchNames.TryGetValue(branchId.Value, out var name)
                            ? name
                            : null,
                    BiometricCode = code,
                    EmployeeName = employeeName,
                    Date = log.LogDate.Date,
                    Reason = reason
                };
                excludedGroups[key] = item;
            }
            item.PunchCount++;
        }

        bool SearchMatches(BiometricLog log, ScopedEmployee? owner)
        {
            if (searchText == null)
                return true;
            if (owner != null && searchEmployeeIds.Contains(owner.EmployeeId))
                return true;
            var branchId = log.BranchId ?? owner?.BranchId;
            if (branchId.HasValue && searchBranchIds.Contains(branchId.Value))
                return true;
            return (log.SourceFile?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false)
                   || (log.ImportError?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false);
        }

        var daysByKey = new Dictionary<(int EmployeeId, DateTime Date), ScopedDay>();

        foreach (var log in logs)
        {
            // الفرع: بصمة فرع آخر خارج النطاق تمامًا.
            if (scope.BranchId.HasValue
                && log.BranchId.HasValue
                && log.BranchId.Value != scope.BranchId.Value)
                continue;

            ScopedEmployee? owner = null;
            string? unresolvedReason = null;
            var rawCode = log.BranchBiometricCode
                          ?? (AttendanceIdentity.IsInternalCode(log.BiometricCode)
                              ? (int?)null
                              : log.BiometricCode);

            if (log.EmployeeId.HasValue)
            {
                employeesById.TryGetValue(log.EmployeeId.Value, out owner);
                if (owner == null)
                    unresolvedReason = "الموظف المرتبط بالبصمة غير موجود.";
                else
                {
                    rawCode ??= owner.BioEmployeeId;
                    if (log.ImportStatus is "Unlinked" or "Ambiguous" or "BranchMismatch")
                        unresolvedReason = "البصمة غير محسومة الربط؛ اربطها بموظفها أولًا.";
                    else if (log.BranchId.HasValue
                             && owner.BranchId.HasValue
                             && owner.BranchId.Value != log.BranchId.Value)
                        unresolvedReason = "فرع البصمة لا يطابق فرع الموظف المرتبط بها.";
                    else if (scope.BranchId.HasValue && !log.BranchId.HasValue
                             && owner.BranchId != scope.BranchId.Value)
                        continue; // خارج فلتر الفرع كما تظهر في السجل الخام
                }
            }
            else
            {
                if (!rawCode.HasValue)
                {
                    unresolvedReason = "البصمة بلا كود فرع يمكن حسمه.";
                }
                else
                {
                    var allOwners = ownersByCode.TryGetValue(rawCode.Value, out var found)
                        ? found
                        : new List<ScopedEmployee>();
                    List<ScopedEmployee> candidates;
                    if (log.BranchId.HasValue)
                    {
                        // الكود يُحسم داخل فرع البصمة فقط، ولو تكرر
                        // الكود نفسه في فرع آخر لا يختلطان أبدًا.
                        candidates = allOwners
                            .Where(e => !e.BranchId.HasValue
                                        || e.BranchId.Value == log.BranchId.Value)
                            .ToList();
                    }
                    else if (scope.BranchId.HasValue)
                    {
                        // بصمة قديمة بلا فرع لا تدخل فلتر فرع إلا إذا
                        // كان كودها غير مكرر وصاحبه من هذا الفرع.
                        candidates = allOwners.Count == 1
                                     && allOwners[0].BranchId == scope.BranchId.Value
                            ? allOwners
                            : new List<ScopedEmployee>();
                        if (candidates.Count == 0)
                            continue;
                    }
                    else
                    {
                        candidates = allOwners;
                    }

                    if (candidates.Count == 1)
                        owner = candidates[0];
                    else if (candidates.Count > 1)
                        unresolvedReason =
                            "الكود مكرر ولم يُحسم صاحبه داخل الفرع؛ اربطه بموظفه أولًا.";
                    else
                        unresolvedReason = log.BranchId.HasValue
                            ? "الكود غير مرتبط بموظف في هذا الفرع؛ اربطه بموظفه أولًا."
                            : "الكود غير مرتبط بموظف ولم يُحدد فرعه؛ اربطه بموظفه أولًا.";

                    if (log.ImportStatus is "Unlinked" or "Ambiguous" or "BranchMismatch")
                    {
                        owner = null;
                        unresolvedReason ??=
                            "البصمة غير محسومة الربط؛ اربطها بموظفها أولًا.";
                    }
                }
            }

            var effectiveCode = rawCode ?? owner?.BioEmployeeId ?? log.BiometricCode;
            if (scope.BiometricCode.HasValue
                && effectiveCode != scope.BiometricCode.Value)
                continue;

            var isUnresolved = owner == null || unresolvedReason != null;
            if (scope.Status == "Linked" && isUnresolved)
                continue;
            if (scope.Status == "Unlinked" && !isUnresolved)
                continue;

            if (isUnresolved)
            {
                // في نطاق الاستيراد لا تظهر إلا أكواد الملف نفسه
                // المستبعدة، لا كل بصمة غير مرتبطة في الفرع والفترة.
                if (restrictIds != null
                    && !excludedCodes.Contains(effectiveCode)
                    && scope.BiometricCode != effectiveCode)
                    continue;
                if (scope.EmployeeId.HasValue && owner?.EmployeeId != scope.EmployeeId.Value)
                    continue;
                if (!SearchMatches(log, owner))
                    continue;
                AddExcluded(log, effectiveCode, owner?.FullName,
                    unresolvedReason ?? "البصمة غير مرتبطة بموظف.");
                continue;
            }

            if (scope.Status == "Unlinked")
                continue;
            if (scope.EmployeeId.HasValue && owner!.EmployeeId != scope.EmployeeId.Value)
                continue;
            if (restrictIds != null && !restrictIds.Contains(owner!.EmployeeId))
                continue;
            if (!SearchMatches(log, owner))
                continue;

            if (!owner!.IsTracked)
            {
                AddExcluded(log, effectiveCode, owner.FullName,
                    owner.IsPermanentlyExempt == true
                        ? "الموظف معفى من البصمة نهائيًا."
                        : "الموظف غير نشط أو غير مربوط بكود بصمة.");
                continue;
            }

            var key = (owner.EmployeeId, log.LogDate.Date);
            if (!daysByKey.TryGetValue(key, out var day))
            {
                day = new ScopedDay { Employee = owner, Date = log.LogDate.Date };
                daysByKey[key] = day;
            }
            day.Logs.Add(log);
        }

        resolution.Days.AddRange(daysByKey.Values
            .OrderBy(d => d.Date)
            .ThenBy(d => d.Employee.FullName));
        foreach (var day in resolution.Days)
            day.Logs.Sort((a, b) => a.LogTime.CompareTo(b.LogTime));
        resolution.Excluded.AddRange(excludedGroups.Values
            .OrderBy(x => x.Date)
            .ThenBy(x => x.BiometricCode));

        if (resolution.Days.Count > 5000)
        {
            resolution.Message =
                "عدد أيام الموظفين في النطاق كبير؛ ضيّق الفترة أو اختر فرعًا أو موظفًا محددًا.";
            return resolution;
        }

        resolution.PunchEmployees = resolution.Days
            .Select(d => d.Employee)
            .GroupBy(e => e.EmployeeId)
            .Select(g => g.First())
            .OrderBy(e => e.FullName)
            .ToList();

        // التغطية اليومية لا تعمل إلا باختيار صريح، ونطاقها هو
        // نطاق الاختيار نفسه: موظف محدد أو بحث أو كود أو فرع.
        resolution.CoverageDates = scope.GenerateDailyCoverage
            ? ((scope.CoverageDates ?? new List<DateTime>())
                .Select(d => d.Date)
                .Where(d => d >= from && d <= to)
                .Distinct()
                .OrderBy(d => d)
                .ToList() is { Count: > 0 } explicitDates
                    ? explicitDates
                    : Enumerable.Range(0, (to - from).Days + 1)
                        .Select(i => from.AddDays(i)).ToList())
            : new List<DateTime>();

        if (scope.GenerateDailyCoverage && scope.Status != "Unlinked")
        {
            var punchEmployeeIds = resolution.PunchEmployees
                .Select(e => e.EmployeeId).ToHashSet();
            IEnumerable<ScopedEmployee> universe = employees.Where(e => e.IsTracked);
            if (scope.BranchId.HasValue)
                universe = universe.Where(e =>
                    e.BranchId == scope.BranchId.Value
                    || punchEmployeeIds.Contains(e.EmployeeId));
            // في الاستيراد، التغطية المفعلة صراحة تعني باقي موظفي
            // فرع الملف في أيام الملف، ولو كان الملف لموظف محدد.
            // من دون تفعيلها لا غياب لأي موظف آخر. أما تضييق
            // سجل البصمات إلى موظف محدد فيبقى نطاق التغطية هو نفسه.
            var expandCoverageToBranch = restrictIds != null && scope.BranchId.HasValue;
            if (scope.EmployeeId.HasValue && !expandCoverageToBranch)
                universe = universe.Where(e => e.EmployeeId == scope.EmployeeId.Value);
            if (restrictIds != null && !expandCoverageToBranch)
                universe = universe.Where(e => restrictIds.Contains(e.EmployeeId));
            if (scope.BiometricCode.HasValue && !scope.EmployeeId.HasValue && restrictIds == null)
                universe = universe.Where(e => e.BioEmployeeId == scope.BiometricCode.Value);
            if (searchText != null)
            {
                if (searchEmployeeIds.Count > 0)
                    universe = universe.Where(e => searchEmployeeIds.Contains(e.EmployeeId));
                else if (searchBranchIds.Count == 0)
                    universe = universe.Where(e => punchEmployeeIds.Contains(e.EmployeeId));
            }
            resolution.CoverageEmployees = universe
                .OrderBy(e => e.FullName).ToList();
        }
        else
        {
            resolution.CoverageEmployees = resolution.PunchEmployees;
        }

        // سجلات الحضور القائمة والتعديل اليدوي لأيام النطاق فقط.
        var relevantEmployees = resolution.PunchEmployees
            .Concat(resolution.CoverageEmployees)
            .GroupBy(e => e.EmployeeId)
            .Select(g => g.First())
            .ToList();
        if (relevantEmployees.Count > 0)
        {
            var attendanceCodes = relevantEmployees
                .Select(e => AttendanceIdentity.InternalCode(e.EmployeeId))
                .ToHashSet();
            foreach (var employee in relevantEmployees)
            {
                if (employee.BioEmployeeId.HasValue
                    && ownersByCode.TryGetValue(employee.BioEmployeeId.Value, out var owners)
                    && owners.Count == 1)
                    attendanceCodes.Add(employee.BioEmployeeId.Value);
            }
            var codeList = attendanceCodes.ToList();
            var existingRows = await _db.Attendances
                .Where(a => a.LogDate >= from && a.LogDate <= to
                            && codeList.Contains(a.BiometricCode))
                .ToListAsync();
            foreach (var employee in relevantEmployees)
            {
                var internalCode = AttendanceIdentity.InternalCode(employee.EmployeeId);
                var legacyCode = employee.BioEmployeeId.HasValue
                                 && ownersByCode.TryGetValue(employee.BioEmployeeId.Value, out var owners)
                                 && owners.Count == 1
                    ? employee.BioEmployeeId.Value
                    : (int?)null;
                foreach (var row in existingRows
                             .Where(a => a.BiometricCode == internalCode
                                         || (legacyCode.HasValue
                                             && a.BiometricCode == legacyCode.Value))
                             .OrderByDescending(a => a.BiometricCode == internalCode))
                {
                    var key = (employee.EmployeeId, row.LogDate.Date);
                    resolution.ExistingByKey.TryAdd(key, row);
                }
            }
            resolution.ManualAttendanceIds =
                await GetManualAttendanceIdsAsync(existingRows.Select(a => a.AttendanceId));
            foreach (var day in resolution.Days)
            {
                if (resolution.ExistingByKey.TryGetValue(
                        (day.Employee.EmployeeId, day.Date), out var existing))
                {
                    day.Existing = existing;
                    day.IsManual = resolution.ManualAttendanceIds.Contains(existing.AttendanceId);
                }
            }
        }

        resolution.LockedPayrollMonths = await GetScopedLockedPayrollMonthsAsync(
            resolution, relevantEmployees.Select(e => e.EmployeeId).ToList());

        resolution.ScopeSummary = BuildScopedSummary(
            resolution, selectedEmployee, searchText);
        resolution.Ok = true;

        if (scope.Status == "Unlinked")
        {
            resolution.CanProcess = false;
            resolution.Message =
                "البصمات غير المرتبطة لا تُعالج في الحضور؛ اربط كل كود بموظفه في فرعه أولًا، ثم غيّر الحالة أو أعد المراجعة.";
            return resolution;
        }

        resolution.CanProcess = true;
        resolution.Message = resolution.Days.Count == 0
            ? scope.GenerateDailyCoverage && resolution.CoverageEmployees.Count > 0
                ? "لا توجد بصمات مرتبطة في هذا النطاق؛ التغطية اليومية المختارة صراحة هي وحدها القابلة للتطبيق."
                : "لا توجد بصمات مرتبطة بموظفين في نطاق الاختيار الحالي."
            : "";
        return resolution;
    }

    private async Task<List<string>> GetScopedLockedPayrollMonthsAsync(
        ScopedResolution resolution, List<int> employeeIds)
    {
        var months = new List<string>();
        for (var cursor = new DateTime(resolution.From.Year, resolution.From.Month, 1);
             cursor <= resolution.To;
             cursor = cursor.AddMonths(1))
            months.Add(cursor.ToString("yyyy-MM"));
        months = months.Distinct().ToList();
        if (months.Count == 0)
            return months;

        var closed = new[] { PayrollPaymentStatuses.Cancelled, PayrollPaymentStatuses.Rejected };
        var locked = new HashSet<string>();
        if (employeeIds.Count > 0)
        {
            var payrollMonths = await _db.Payrolls.AsNoTracking()
                .Where(p => months.Contains(p.PayrollMonth)
                            && employeeIds.Contains(p.EmployeeId)
                            && (p.PaymentStatus == null || !closed.Contains(p.PaymentStatus)))
                .Select(p => p.PayrollMonth)
                .Distinct()
                .ToListAsync();
            foreach (var month in payrollMonths)
                locked.Add(month);
        }

        // مسيّر الشهر كله يوقف التغطية العامة فقط؛ نطاق موظف أو
        // فرع أو بحث محدد يتبع مسيّرات موظفيه أنفسهم.
        var scope = resolution.Scope;
        var isGeneralCoverage = scope.GenerateDailyCoverage
                                && !scope.EmployeeId.HasValue
                                && !scope.RestrictToEmployeeIds
                                && !scope.BiometricCode.HasValue
                                && !scope.BranchId.HasValue
                                && string.IsNullOrWhiteSpace(scope.SearchText);
        if (isGeneralCoverage)
        {
            var runMonths = await _db.PayrollRuns.AsNoTracking()
                .Where(r => months.Contains(r.PayrollMonth)
                            && r.Status != "Cancelled" && r.Status != "Rejected")
                .Select(r => r.PayrollMonth)
                .Distinct()
                .ToListAsync();
            foreach (var month in runMonths)
                locked.Add(month);
        }

        return months.Where(locked.Contains).ToList();
    }

    private static string BuildScopedSummary(
        ScopedResolution resolution, ScopedEmployee? selectedEmployee, string? searchText)
    {
        var scope = resolution.Scope;
        var parts = new List<string>
        {
            $"الفترة من {resolution.From:yyyy/MM/dd} إلى {resolution.To:yyyy/MM/dd}"
        };
        parts.Add(resolution.BranchName != null
            ? $"الفرع: {resolution.BranchName}"
            : "كل الفروع كما في الفلاتر");
        if (selectedEmployee != null)
            parts.Add($"الموظف: {selectedEmployee.FullName} (كود {selectedEmployee.BioEmployeeId})");
        else if (scope.RestrictToEmployeeIds)
            parts.Add($"الموظفون المرتبطون في هذا النطاق: {resolution.PunchEmployees.Count}");
        else if (scope.BiometricCode.HasValue)
            parts.Add($"كود البصمة: {scope.BiometricCode.Value}");
        if (!string.IsNullOrWhiteSpace(searchText))
            parts.Add($"البحث: «{searchText}»");
        if (scope.Status == "Linked")
            parts.Add("الحالة: مرتبطة بموظف");
        else if (scope.Status == "Unlinked")
            parts.Add("الحالة: غير مرتبطة");
        parts.Add(scope.GenerateDailyCoverage
            ? $"التغطية اليومية مفعلة صراحة لعدد {resolution.CoverageEmployees.Count} موظف في هذا النطاق"
            : "بلا تغطية يومية؛ لا غياب لمن لا بصمة له");
        return string.Join("؛ ", parts) + ".";
    }

    private static BiometricProcessingReviewDto BuildBiometricReview(
        ScopedResolution resolution)
    {
        var review = new BiometricProcessingReviewDto
        {
            Ok = resolution.Ok,
            CanProcess = resolution.CanProcess,
            Message = resolution.Message,
            Scope = resolution.Scope,
            ScopeSummary = resolution.ScopeSummary,
            DateFrom = resolution.From == default ? resolution.Scope.DateFrom : resolution.From,
            DateTo = resolution.To == default ? resolution.Scope.DateTo : resolution.To,
            BranchName = resolution.BranchName,
            EmployeeName = resolution.EmployeeName,
            EmployeeCount = resolution.PunchEmployees.Count,
            CoverageEmployeeCount = resolution.CoverageEmployees.Count,
            EmployeeDayCount = resolution.Days.Count,
            MultiPunchDayCount = resolution.Days.Count(d => d.Logs.Count > 1),
            SinglePunchDayCount = resolution.Days.Count(d => d.Logs.Count == 1),
            ManualDayCount = resolution.Days.Count(d => d.IsManual),
            LockedPayrollMonths = resolution.LockedPayrollMonths,
            Excluded = resolution.Excluded
        };

        foreach (var day in resolution.Days)
        {
            var punches = day.Logs.Select(l => new BiometricProcessingPunchDto
            {
                BiometricLogId = l.BiometricLogId,
                LogTime = l.LogTime
            }).ToList();

            var existingIn = day.Existing?.TimeIn;
            var existingOut = day.Existing?.TimeOut;
            var selectedIn = punches.FirstOrDefault(p => p.LogTime == existingIn)
                             ?? punches.First();
            var selectedOut = day.Logs.Count > 1
                ? punches.FirstOrDefault(p =>
                      p.LogTime == existingOut && p.LogTime > selectedIn.LogTime)
                  ?? punches.Last()
                : null;
            var isProcessed = day.Existing != null
                              && existingIn.HasValue
                              && punches.Any(p => p.LogTime == existingIn.Value)
                              && (day.Logs.Count == 1
                                  ? !existingOut.HasValue
                                  : existingOut.HasValue
                                    && punches.Any(p =>
                                        p.LogTime == existingOut.Value
                                        && p.LogTime > existingIn.Value));

            var branchId = day.Logs.FirstOrDefault(l => l.BranchId.HasValue)?.BranchId
                           ?? day.Employee.BranchId
                           ?? resolution.Scope.BranchId;
            review.Days.Add(new BiometricProcessingDayDto
            {
                EmployeeId = day.Employee.EmployeeId,
                EmployeeName = day.Employee.FullName,
                Department = day.Employee.Department,
                BranchId = branchId,
                BranchName = branchId.HasValue
                             && resolution.BranchNames.TryGetValue(branchId.Value, out var name)
                    ? name
                    : null,
                BiometricCode = day.Employee.BioEmployeeId ?? 0,
                Date = day.Date,
                Punches = punches,
                SelectedCheckInLogId = selectedIn.BiometricLogId,
                SelectedCheckOutLogId = selectedOut?.BiometricLogId,
                IsManual = day.IsManual,
                IsProcessed = isProcessed,
                ExistingTimeIn = existingIn,
                ExistingTimeOut = existingOut,
                ExistingStatus = day.Existing?.Status
            });
        }

        review.PendingDayCount = review.Days.Count(d => d.IsPending);
        review.PendingChoiceDayCount = review.Days.Count(d => d.NeedsChoice);
        return review;
    }
}
