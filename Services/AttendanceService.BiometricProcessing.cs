using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

// مراجعة معالجة البصمة موظفًا موظفًا على الجداول القديمة فقط:
// جدول البصمة الخام (كود/تاريخ/وقت) وجدول الحضور. لا جداول
// أجهزة، لا أعمدة ربط، ولا تحديث للحضور إلا بتطبيق صريح من
// المستخدم لاختياراته داخل نطاق الشاشة الحالي.
public partial class AttendanceService
{
    private sealed record ProcessingEmployee(
        int EmployeeId, int BioCode, string FullName,
        string? Department, int? BranchId);

    private async Task<(List<ProcessingEmployee> Employees, string? BranchName, string? Error)>
        ResolveProcessingEmployeesAsync(BiometricProcessingScopeDto scope)
    {
        string? branchName = null;
        if (scope.BranchId.HasValue)
        {
            branchName = await _db.Branches.AsNoTracking()
                .Where(b => b.BranchId == scope.BranchId.Value)
                .Select(b => b.BranchNameAr)
                .FirstOrDefaultAsync();
            if (branchName == null)
                return (new(), null, "الفرع المختار غير موجود.");
        }

        var query = _db.Employees.AsNoTracking()
            .Where(e => (e.Status == "نشط" || e.Status == "Active")
                        && e.BioEmployeeId.HasValue
                        && e.IsPermanentlyExempt != true);
        if (scope.EmployeeId.HasValue)
            query = query.Where(e => e.EmployeeId == scope.EmployeeId.Value);
        if (scope.RestrictToEmployeeIds)
        {
            var ids = (scope.EmployeeIds ?? new()).Distinct().ToList();
            query = query.Where(e => ids.Contains(e.EmployeeId));
        }
        if (scope.BiometricCode.HasValue)
            query = query.Where(e => e.BioEmployeeId == scope.BiometricCode.Value);

        var employees = await query
            .Select(e => new ProcessingEmployee(
                e.EmployeeId, e.BioEmployeeId!.Value, e.FullName, e.Department, e.BranchId))
            .ToListAsync();

        // فرع الملف يحسم صاحب الكود عند الاستيراد؛ الموظف بلا فرع
        // في بياناته والمحدد صراحة في النطاق يبقى داخل المراجعة.
        if (scope.BranchId.HasValue)
            employees = employees
                .Where(e => !e.BranchId.HasValue || e.BranchId.Value == scope.BranchId.Value)
                .ToList();

        if (!string.IsNullOrWhiteSpace(scope.SearchText))
        {
            var matched = await MatchEmployeesAsync(scope.SearchText, null, null, null);
            var matchedIds = matched.Select(e => e.EmployeeId).ToHashSet();
            employees = employees.Where(e => matchedIds.Contains(e.EmployeeId)).ToList();
        }

        return (employees, branchName, null);
    }

    public async Task<BiometricProcessingReviewDto> GetBiometricProcessingReviewAsync(
        BiometricProcessingScopeDto scope)
    {
        var review = new BiometricProcessingReviewDto { Scope = scope };
        try
        {
            var from = scope.DateFrom?.Date;
            var to = scope.DateTo?.Date;
            if (from.HasValue && to.HasValue && to.Value < from.Value)
                (from, to) = (to, from);
            review.DateFrom = from;
            review.DateTo = to;

            var (employees, branchName, error) = await ResolveProcessingEmployeesAsync(scope);
            review.BranchName = branchName;
            if (error != null)
            {
                review.Message = error;
                return review;
            }
            review.EmployeeName = scope.EmployeeId.HasValue && employees.Count == 1
                ? employees[0].FullName : null;
            review.CoverageEmployeeCount = employees.Count;

            var codes = employees.Select(e => e.BioCode).Distinct().ToList();
            var logsQuery = _db.BiometricLogs.AsNoTracking().AsQueryable();
            if (from.HasValue) logsQuery = logsQuery.Where(b => b.LogDate >= from.Value);
            if (to.HasValue) logsQuery = logsQuery.Where(b => b.LogDate <= to.Value);
            var excludedCodes = (scope.ExcludedBiometricCodes ?? new()).Distinct().ToList();
            var allCodes = codes.Concat(excludedCodes).Distinct().ToList();
            logsQuery = logsQuery.Where(b => allCodes.Contains(b.BiometricCode));
            var logs = await logsQuery
                .OrderBy(b => b.LogDate).ThenBy(b => b.BiometricCode).ThenBy(b => b.LogTime)
                .Select(b => new { b.BiometricLogId, b.BiometricCode, Date = b.LogDate.Date, b.LogTime })
                .ToListAsync();

            foreach (var group in logs.Where(l => excludedCodes.Contains(l.BiometricCode))
                         .GroupBy(l => (l.BiometricCode, l.Date)))
            {
                review.Excluded.Add(new BiometricProcessingExcludedDto
                {
                    BranchId = scope.BranchId,
                    BranchName = branchName,
                    BiometricCode = group.Key.BiometricCode,
                    Date = group.Key.Date,
                    PunchCount = group.Count(),
                    Reason = "كود غير مرتبط أو غير محسوم في هذا النطاق؛ لن يُعالج لأي موظف."
                });
            }

            var dates = logs.Select(l => l.Date).Distinct().ToList();
            var attendances = codes.Count == 0 || dates.Count == 0
                ? new List<Attendance>()
                : await _db.Attendances.AsNoTracking()
                    .Where(a => codes.Contains(a.BiometricCode)
                                && (!from.HasValue || a.LogDate >= from.Value)
                                && (!to.HasValue || a.LogDate <= to.Value))
                    .ToListAsync();
            var attendanceByKey = attendances
                .GroupBy(a => (a.BiometricCode, a.LogDate.Date))
                .ToDictionary(g => g.Key, g => g.First());
            var manualIds = await GetManualAttendanceIdsAsync(attendances.Select(a => a.AttendanceId));

            foreach (var employee in employees.OrderBy(e => e.FullName))
            {
                foreach (var dayGroup in logs
                             .Where(l => l.BiometricCode == employee.BioCode)
                             .GroupBy(l => l.Date).OrderBy(g => g.Key))
                {
                    var punches = dayGroup.OrderBy(l => l.LogTime).ToList();
                    attendanceByKey.TryGetValue((employee.BioCode, dayGroup.Key), out var existing);
                    var selectedIn = punches.First();
                    var selectedOut = punches.Count > 1 ? punches.Last() : null;
                    // إن كان الحضور الحالي مطابقًا لبصمتين موجودتين،
                    // اعرضهما مختارتين واعتبر اليوم معالجًا.
                    if (existing?.TimeIn.HasValue == true)
                    {
                        var matchIn = punches.FirstOrDefault(p => p.LogTime == existing.TimeIn.Value);
                        if (matchIn != null) selectedIn = matchIn;
                    }
                    if (existing?.TimeOut.HasValue == true)
                    {
                        var matchOut = punches.FirstOrDefault(p => p.LogTime == existing.TimeOut.Value);
                        if (matchOut != null) selectedOut = matchOut;
                    }
                    var isProcessed = existing?.TimeIn.HasValue == true
                                      && existing.TimeIn.Value == selectedIn.LogTime
                                      && existing.TimeOut == selectedOut?.LogTime;
                    review.Days.Add(new BiometricProcessingDayDto
                    {
                        EmployeeId = employee.EmployeeId,
                        EmployeeName = employee.FullName,
                        Department = employee.Department,
                        BranchId = employee.BranchId ?? scope.BranchId,
                        BranchName = branchName,
                        BiometricCode = employee.BioCode,
                        Date = dayGroup.Key,
                        Punches = punches.Select(p => new BiometricProcessingPunchDto
                        {
                            BiometricLogId = p.BiometricLogId,
                            LogTime = p.LogTime
                        }).ToList(),
                        SelectedCheckInLogId = selectedIn.BiometricLogId,
                        SelectedCheckOutLogId = selectedOut?.BiometricLogId,
                        IsManual = existing != null && manualIds.Contains(existing.AttendanceId),
                        IsProcessed = isProcessed,
                        ExistingTimeIn = existing?.TimeIn,
                        ExistingTimeOut = existing?.TimeOut,
                        ExistingStatus = existing?.Status
                    });
                }
            }

            review.Days = review.Days
                .OrderBy(d => d.Date).ThenBy(d => d.EmployeeName).ToList();
            review.EmployeeCount = review.Days.Select(d => d.EmployeeId).Distinct().Count();
            review.EmployeeDayCount = review.Days.Count;
            review.MultiPunchDayCount = review.Days.Count(d => d.HasMultiplePunches);
            review.SinglePunchDayCount = review.Days.Count(d => d.Punches.Count == 1);
            review.PendingDayCount = review.Days.Count(d => d.IsPending);
            review.PendingChoiceDayCount = review.Days.Count(d => d.NeedsChoice);
            review.ManualDayCount = review.Days.Count(d => d.IsManual);

            var lockedFrom = from ?? review.Days.Select(d => (DateTime?)d.Date).Min();
            var lockedTo = to ?? review.Days.Select(d => (DateTime?)d.Date).Max();
            if (lockedFrom.HasValue && lockedTo.HasValue)
                review.LockedPayrollMonths = await GetLockedPayrollMonthsAsync(
                    lockedFrom.Value, lockedTo.Value, scope.EmployeeId);

            review.ScopeSummary =
                $"{(branchName == null ? "كل الفروع" : branchName)}" +
                $"{(review.EmployeeName == null ? "" : $" — {review.EmployeeName} فقط")}" +
                $"{(from.HasValue ? $" — من {from:yyyy/MM/dd}" : "")}" +
                $"{(to.HasValue ? $" إلى {to:yyyy/MM/dd}" : "")}";
            review.Ok = true;
            review.CanProcess = review.Days.Count > 0 || scope.GenerateDailyCoverage;
            review.Message = review.Days.Count == 0
                ? "لا توجد بصمات مرتبطة بموظف داخل هذا النطاق."
                : review.PendingChoiceDayCount > 0
                    ? "راجع كل موظف ويوم: اختر بصمة الدخول وبصمة الانصراف، ثم طبّق الاختيارات. لن يتحدث الحضور قبل التطبيق."
                    : "راجع بصمات كل موظف ويوم، ثم طبّق الاختيارات لتحديث الحضور.";
            return review;
        }
        catch (Exception)
        {
            review.Message = "تعذر تجهيز مراجعة معالجة البصمات حاليًا. تواصل مع مدير النظام.";
            return review;
        }
    }

    public async Task<BiometricProcessingApplyResultDto> ApplyBiometricProcessingAsync(
        BiometricProcessingApplyRequestDto request, string currentUserName)
    {
        var result = new BiometricProcessingApplyResultDto();
        try
        {
            var review = await GetBiometricProcessingReviewAsync(request.Scope);
            result.Review = review;
            if (!review.Ok)
            {
                result.Message = review.Message;
                return result;
            }
            result.ExcludedPunchCount = review.Excluded.Sum(x => x.PunchCount);
            result.LockedPayrollMonths = review.LockedPayrollMonths;
            if (review.NeedsPayrollConfirmation && !request.PayrollConfirmed)
            {
                result.NeedsPayrollConfirmation = true;
                result.Message = string.Join(" ", review.LockedPayrollMonths.Select(month =>
                    $"لشهر {month} مسيّر رواتب قائم. توقفت المعالجة حتى تؤكد المتابعة، ولم تتغير جداول الرواتب."));
                return result;
            }

            var dayByKey = review.Days.ToDictionary(d => (d.EmployeeId, d.Date.Date));
            var choices = (request.Choices ?? new())
                .GroupBy(c => (c.EmployeeId, c.Date.Date))
                .Select(g => g.Last()).ToList();

            // تحقق كامل قبل أي كتابة: كل اختيار داخل النطاق وبصماته موجودة.
            foreach (var choice in choices)
            {
                if (!dayByKey.TryGetValue((choice.EmployeeId, choice.Date.Date), out var day))
                {
                    result.Message = "يوجد اختيار خارج نطاق المعالجة الحالي؛ حدّث المراجعة وحاول مجددًا.";
                    return result;
                }
                var checkIn = day.Punches.FirstOrDefault(p => p.BiometricLogId == choice.CheckInLogId);
                var checkOut = choice.CheckOutLogId.HasValue
                    ? day.Punches.FirstOrDefault(p => p.BiometricLogId == choice.CheckOutLogId.Value)
                    : null;
                if (checkIn == null
                    || (day.Punches.Count > 1 && checkOut == null)
                    || (day.Punches.Count == 1 && checkOut != null)
                    || (checkOut != null && checkOut.LogTime <= checkIn.LogTime))
                {
                    result.Message = $"اختيار بصمات {day.EmployeeName} في {day.Date:yyyy/MM/dd} غير صحيح؛ يجب أن يكون الانصراف بعد الدخول.";
                    return result;
                }
            }

            var codes = review.Days.Select(d => d.BiometricCode).Distinct().ToList();
            var dates = choices.Select(c => c.Date.Date).Distinct().ToList();
            var existingRows = codes.Count == 0 || dates.Count == 0
                ? new List<Attendance>()
                : await _db.Attendances
                    .Where(a => codes.Contains(a.BiometricCode) && dates.Contains(a.LogDate.Date))
                    .ToListAsync();
            var existingByKey = existingRows
                .GroupBy(a => (a.BiometricCode, a.LogDate.Date))
                .ToDictionary(g => g.Key, g => g.First());
            var manualIds = await GetManualAttendanceIdsAsync(existingRows.Select(a => a.AttendanceId));

            var shifts = codes.Count == 0
                ? new()
                : await _db.EmployeeShifts.AsNoTracking()
                    .Where(s => s.BiometricCode.HasValue && codes.Contains(s.BiometricCode.Value))
                    .OrderByDescending(s => s.EffectiveFrom)
                    .Select(s => new { s.BiometricCode, s.StartTime, s.EndTime, s.EffectiveFrom, s.EffectiveTo })
                    .ToListAsync();

            foreach (var choice in choices)
            {
                var day = dayByKey[(choice.EmployeeId, choice.Date.Date)];
                existingByKey.TryGetValue((day.BiometricCode, day.Date.Date), out var existing);
                if (existing != null && manualIds.Contains(existing.AttendanceId) && !request.IncludeManual)
                {
                    result.ManualSkipped++;
                    continue;
                }
                var checkIn = day.Punches.First(p => p.BiometricLogId == choice.CheckInLogId);
                var checkOut = choice.CheckOutLogId.HasValue
                    ? day.Punches.First(p => p.BiometricLogId == choice.CheckOutLogId.Value)
                    : null;
                var shift = shifts.FirstOrDefault(s => s.BiometricCode == day.BiometricCode
                                                       && s.EffectiveFrom <= day.Date
                                                       && (s.EffectiveTo == null || s.EffectiveTo >= day.Date));
                var expectedIn = shift?.StartTime ?? new TimeOnly(8, 0);
                var expectedOut = shift?.EndTime ?? new TimeOnly(17, 0);
                var late = checkIn.LogTime > expectedIn
                    ? (int)(checkIn.LogTime - expectedIn).TotalMinutes : 0;
                var early = checkOut != null && checkOut.LogTime < expectedOut
                    ? (int)(expectedOut - checkOut.LogTime).TotalMinutes : 0;

                if (existing == null)
                {
                    existing = new Attendance { BiometricCode = day.BiometricCode, LogDate = day.Date.Date };
                    _db.Attendances.Add(existing);
                    existingByKey[(day.BiometricCode, day.Date.Date)] = existing;
                }
                existing.TimeIn = checkIn.LogTime;
                existing.TimeOut = checkOut?.LogTime;
                existing.TotalHours = checkOut == null
                    ? null
                    : (decimal)(checkOut.LogTime.ToTimeSpan() - checkIn.LogTime.ToTimeSpan()).TotalHours;
                existing.LateMinutes = late;
                existing.EarlyLeaveMinutes = early;
                existing.Status = late > 0 ? AttendanceStatus.Late : AttendanceStatus.Present;
                result.PunchUpdated++;
            }
            await _db.SaveChangesAsync();

            if (request.Scope.GenerateDailyCoverage)
            {
                var coverageDates = request.Scope.CoverageDates is { Count: > 0 }
                    ? request.Scope.CoverageDates.Select(d => d.Date).Distinct().ToList()
                    : review.Days.Select(d => d.Date.Date).Distinct().ToList();
                var (coverageEmployees, _, _) = await ResolveProcessingEmployeesAsync(request.Scope);
                var chosenKeys = choices.Select(c => (c.EmployeeId, c.Date.Date)).ToHashSet();
                foreach (var date in coverageDates.OrderBy(d => d))
                {
                    // الأيام متعددة البصمات غير المختارة تبقى معلقة؛
                    // التغطية لا تحسمها بالأولى والأخيرة من وراء المستخدم.
                    var deferredCodes = review.Days
                        .Where(d => d.Date.Date == date && d.HasMultiplePunches)
                        .Select(d => d.BiometricCode).ToHashSet();
                    var codesForDate = coverageEmployees
                        .Select(e => e.BioCode).Where(c => !deferredCodes.Contains(c))
                        .Distinct().ToList();
                    if (codesForDate.Count == 0) continue;
                    var dayResult = await ProcessDayCoreAsync(
                        date, request.Scope.EmployeeId, request.IncludeManual,
                        generateCoverage: true, payrollConfirmed: true, currentUserName,
                        onlyBioCodes: codesForDate);
                    result.CoverageCreated += dayResult.CoverageCreated;
                    result.CoverageUpdated += dayResult.CoverageUpdated;
                }
            }

            await _audit.LogAsync("Attendance", "ProcessReview",
                $"{request.Scope.DateFrom:yyyy-MM-dd}|{request.Scope.DateTo:yyyy-MM-dd}", null,
                new
                {
                    result.PunchUpdated,
                    result.CoverageCreated,
                    result.CoverageUpdated,
                    result.ManualSkipped,
                    request.Scope.BranchId,
                    request.Scope.EmployeeId,
                    EmployeeIds = request.Scope.EmployeeIds
                }, currentUserName);

            result.Success = true;
            result.Message =
                $"تم تطبيق اختيارات المعالجة على {result.PunchUpdated} يوم موظف وتحديث الحضور." +
                (result.ManualSkipped > 0 ? $" وتخطي {result.ManualSkipped} تعديل يدوي." : "") +
                (result.ExcludedPunchCount > 0 ? $" واستُبعدت {result.ExcludedPunchCount} بصمة غير محسومة." : "");
            result.Review = await GetBiometricProcessingReviewAsync(request.Scope);
            return result;
        }
        catch (Exception)
        {
            result.Message = "تعذر تطبيق اختيارات معالجة البصمات حاليًا. تواصل مع مدير النظام.";
            return result;
        }
    }
}
