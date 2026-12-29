using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

// معالجة البصمة داخل نطاق الاختيار الحالي فقط، وتُستخدم من
// شاشة الاستيراد وشاشة مراجعة البصمات الخام معًا: النطاق لا
// يتسع أبدًا من نفسه إلى كل الموظفين أو كل التواريخ، والأيام
// ذات البصمات المتعددة تُعرض للاختيار قبل تحديث الحضور.
public partial class AttendanceService
{
    private sealed record ScopedEmployee(
        int EmployeeId, int? BioEmployeeId, string FullName,
        string? Department, int? BranchId, string Status, bool? IsPermanentlyExempt)
    {
        public bool IsTracked =>
            (Status == "نشط" || Status == "Active")
            && BioEmployeeId.HasValue
            && IsPermanentlyExempt != true;
    }

    private sealed class ScopedDay
    {
        public required ScopedEmployee Employee { get; init; }
        public required DateTime Date { get; init; }
        public List<BiometricLog> Logs { get; } = new();
        public Attendance? Existing { get; set; }
        public bool IsManual { get; set; }
    }

    private sealed class ScopedResolution
    {
        public bool Ok { get; set; }
        public bool CanProcess { get; set; }
        public string Message { get; set; } = "";
        public BiometricProcessingScopeDto Scope { get; set; } = new();
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public string? BranchName { get; set; }
        public string? EmployeeName { get; set; }
        public string ScopeSummary { get; set; } = "";
        public List<ScopedDay> Days { get; } = new();
        public List<BiometricProcessingExcludedDto> Excluded { get; } = new();
        public List<ScopedEmployee> PunchEmployees { get; set; } = new();
        public List<ScopedEmployee> CoverageEmployees { get; set; } = new();
        public List<DateTime> CoverageDates { get; set; } = new();
        public List<string> LockedPayrollMonths { get; set; } = new();
        public Dictionary<int, string> BranchNames { get; set; } = new();
        public Dictionary<(int EmployeeId, DateTime Date), Attendance> ExistingByKey { get; } = new();
        public HashSet<int> ManualAttendanceIds { get; set; } = new();
    }

    public async Task<BiometricProcessingReviewDto> GetBiometricProcessingReviewAsync(
        BiometricProcessingScopeDto scope)
    {
        try
        {
            var resolution = await ResolveBiometricScopeAsync(scope);
            return BuildBiometricReview(resolution);
        }
        catch (Exception)
        {
            return new BiometricProcessingReviewDto
            {
                Ok = false,
                CanProcess = false,
                Scope = scope ?? new BiometricProcessingScopeDto(),
                Message = "تعذر تجهيز مراجعة معالجة البصمات حاليًا. تواصل مع مدير النظام."
            };
        }
    }

    public async Task<BiometricProcessingApplyResultDto> ApplyBiometricProcessingAsync(
        BiometricProcessingApplyRequestDto request, string currentUserName)
    {
        var result = new BiometricProcessingApplyResultDto();
        try
        {
            request ??= new BiometricProcessingApplyRequestDto();
            request.Scope ??= new BiometricProcessingScopeDto();
            request.Choices ??= new List<BiometricPunchChoiceDto>();

            var resolution = await ResolveBiometricScopeAsync(request.Scope);
            result.Review = BuildBiometricReview(resolution);
            result.ExcludedPunchCount = resolution.Excluded.Sum(x => x.PunchCount);
            result.LockedPayrollMonths = resolution.LockedPayrollMonths;
            if (!resolution.Ok || !resolution.CanProcess)
            {
                result.Message = resolution.Message;
                return result;
            }

            // التحقق الكامل قبل أي تغيير: كل اختيار يجب أن يخص
            // يوم موظف داخل النطاق، وبصمتاه من بصمات ذلك اليوم.
            var daysByKey = resolution.Days.ToDictionary(d => (d.Employee.EmployeeId, d.Date));
            var validated = new List<(ScopedDay Day, BiometricLog CheckIn, BiometricLog? CheckOut)>();
            var seen = new HashSet<(int, DateTime)>();
            foreach (var choice in request.Choices)
            {
                var key = (choice.EmployeeId, choice.Date.Date);
                if (!seen.Add(key) || !daysByKey.TryGetValue(key, out var day))
                {
                    result.Message = "يوجد اختيار خارج نطاق المعالجة الحالي؛ حدّث المراجعة ثم حاول مرة أخرى.";
                    return result;
                }

                var checkIn = day.Logs.FirstOrDefault(l => l.BiometricLogId == choice.CheckInLogId);
                var checkOut = choice.CheckOutLogId.HasValue
                    ? day.Logs.FirstOrDefault(l => l.BiometricLogId == choice.CheckOutLogId.Value)
                    : null;
                if (checkIn == null
                    || (choice.CheckOutLogId.HasValue && checkOut == null)
                    || (day.Logs.Count > 1 && checkOut == null)
                    || (day.Logs.Count == 1 && checkOut != null)
                    || (checkOut != null && checkOut.LogTime <= checkIn.LogTime))
                {
                    result.Message =
                        $"اختيار بصمات {day.Employee.FullName} في {day.Date:yyyy/MM/dd} غير صحيح؛ " +
                        "يجب أن يكون الانصراف بعد الدخول، واليوم ذو البصمة الواحدة بلا انصراف.";
                    return result;
                }
                validated.Add((day, checkIn, checkOut));
            }

            if (validated.Count == 0 && !request.Scope.GenerateDailyCoverage)
            {
                result.Message = "لا توجد أيام مختارة للمعالجة في هذا النطاق.";
                return result;
            }

            if (resolution.LockedPayrollMonths.Count > 0 && !request.PayrollConfirmed)
            {
                result.NeedsPayrollConfirmation = true;
                result.Message = string.Join(" ", resolution.LockedPayrollMonths.Select(month =>
                    $"لشهر {month} مسيّر رواتب قائم. توقفت المعالجة حتى تؤكد المتابعة، ولم تتغير جداول الرواتب."));
                return result;
            }

            var employeeIds = resolution.PunchEmployees.Select(e => e.EmployeeId)
                .Concat(resolution.CoverageEmployees.Select(e => e.EmployeeId))
                .Distinct().ToList();
            var shifts = await LoadScopedShiftsAsync(employeeIds, resolution.From, resolution.To);
            var appliedKeys = new HashSet<(int EmployeeId, DateTime Date)>();
            var auditChoices = new List<object>();

            foreach (var (day, checkIn, checkOut) in validated)
            {
                if (day.Existing != null && day.IsManual && !request.IncludeManual)
                {
                    result.ManualSkipped++;
                    continue;
                }

                var attendance = day.Existing;
                if (attendance == null)
                {
                    attendance = new Attendance
                    {
                        BiometricCode = AttendanceIdentity.InternalCode(day.Employee.EmployeeId),
                        LogDate = day.Date
                    };
                    _db.Attendances.Add(attendance);
                    day.Existing = attendance;
                    resolution.ExistingByKey[(day.Employee.EmployeeId, day.Date)] = attendance;
                }

                var shift = PickScopedShift(shifts, day.Employee.EmployeeId, day.Date);
                ApplyPunchChoiceToAttendance(
                    attendance, day.Employee.EmployeeId, day.Date,
                    checkIn.LogTime, checkOut?.LogTime, shift);
                result.PunchUpdated++;
                appliedKeys.Add((day.Employee.EmployeeId, day.Date));
                auditChoices.Add(new
                {
                    day.Employee.EmployeeId,
                    EmployeeName = day.Employee.FullName,
                    Date = day.Date,
                    CheckInLogId = checkIn.BiometricLogId,
                    CheckInTime = checkIn.LogTime.ToString("HH:mm:ss"),
                    CheckOutLogId = checkOut?.BiometricLogId,
                    CheckOutTime = checkOut?.LogTime.ToString("HH:mm:ss"),
                    PunchCount = day.Logs.Count
                });
            }

            var coverageKeys = new HashSet<(int EmployeeId, DateTime Date)>();
            if (request.Scope.GenerateDailyCoverage)
            {
                var punchKeys = resolution.Days
                    .Select(d => (d.Employee.EmployeeId, d.Date)).ToHashSet();
                var holidays = (await _db.Calendars.AsNoTracking()
                        .Where(c => c.CalendarDate >= resolution.From
                                    && c.CalendarDate <= resolution.To
                                    && c.IsHoliday == true)
                        .Select(c => c.CalendarDate)
                        .ToListAsync())
                    .Select(d => d.Date).ToHashSet();

                foreach (var date in resolution.CoverageDates)
                {
                    foreach (var employee in resolution.CoverageEmployees)
                    {
                        var key = (employee.EmployeeId, date);
                        if (punchKeys.Contains(key))
                            continue;

                        resolution.ExistingByKey.TryGetValue(key, out var existing);
                        if (existing != null
                            && resolution.ManualAttendanceIds.Contains(existing.AttendanceId)
                            && !request.IncludeManual)
                        {
                            result.ManualSkipped++;
                            continue;
                        }

                        coverageKeys.Add(key);
                        if (existing != null
                            && existing.Status is AttendanceStatus.Errand
                                or AttendanceStatus.Permission or AttendanceStatus.EarlyLeave)
                        {
                            continue;
                        }

                        var shift = PickScopedShift(shifts, employee.EmployeeId, date);
                        var status = holidays.Contains(date)
                            ? AttendanceStatus.Holiday
                            : IsEmployeeOffDay(date, shift?.OffDay1, shift?.OffDay2)
                                ? AttendanceStatus.OffDay
                                : AttendanceStatus.Absent;

                        if (existing == null)
                        {
                            existing = new Attendance
                            {
                                BiometricCode = AttendanceIdentity.InternalCode(employee.EmployeeId),
                                LogDate = date
                            };
                            _db.Attendances.Add(existing);
                            resolution.ExistingByKey[key] = existing;
                            result.CoverageCreated++;
                        }
                        else
                        {
                            result.CoverageUpdated++;
                        }

                        existing.BiometricCode = AttendanceIdentity.InternalCode(employee.EmployeeId);
                        existing.LogDate = date;
                        existing.TimeIn = null;
                        existing.TimeOut = null;
                        existing.TotalHours = null;
                        existing.LateMinutes = 0;
                        existing.EarlyLeaveMinutes = 0;
                        existing.PenaltyHours = 0;
                        existing.Status = status;
                    }
                }
            }

            await _db.SaveChangesAsync();

            // الاستثناءات المعتمدة تُطبق على الأيام المعالجة فقط،
            // وبنفس قواعد المعالجة اليومية القائمة.
            var relevantKeys = appliedKeys.Concat(coverageKeys).ToHashSet();
            if (relevantKeys.Count > 0)
            {
                var exemptions = await LoadScopedApprovedExemptionsAsync(
                    employeeIds, resolution.From, resolution.To);
                foreach (var (employeeId, exemption) in exemptions)
                {
                    if (relevantKeys.Contains((employeeId, exemption.ExemptionDate.Date)))
                        await CreateOrUpdateExemptionAttendanceAsync(exemption);
                }
                await _db.SaveChangesAsync();
            }

            await _audit.LogAsync("Attendance", "ProcessScoped",
                $"{resolution.From:yyyyMMdd}-{resolution.To:yyyyMMdd}", null, new
                {
                    resolution.Scope.DateFrom,
                    resolution.Scope.DateTo,
                    resolution.Scope.BranchId,
                    resolution.Scope.EmployeeId,
                    resolution.Scope.BiometricCode,
                    resolution.Scope.SearchText,
                    resolution.Scope.Status,
                    resolution.Scope.GenerateDailyCoverage,
                    request.IncludeManual,
                    request.PayrollConfirmed,
                    result.PunchUpdated,
                    result.CoverageCreated,
                    result.CoverageUpdated,
                    result.ManualSkipped,
                    result.ExcludedPunchCount,
                    Choices = auditChoices
                }, currentUserName);

            result.Success = true;
            result.Message =
                $"تم تحديث حضور {result.PunchUpdated} يوم من البصمات المختارة" +
                (request.Scope.GenerateDailyCoverage
                    ? $"، وإنشاء {result.CoverageCreated} سجل تغطية وتحديث {result.CoverageUpdated}"
                    : "") +
                (result.ManualSkipped > 0
                    ? $"، وتخطي {result.ManualSkipped} سجل معدل يدويًا"
                    : "") +
                (result.ExcludedPunchCount > 0
                    ? $"، واستبعاد {result.ExcludedPunchCount} بصمة غير محسومة الربط"
                    : "") + ".";
            result.Review = await GetBiometricProcessingReviewAsync(request.Scope);
            return result;
        }
        catch (Exception)
        {
            result.Success = false;
            result.Message = "تعذر تطبيق معالجة البصمات حاليًا. تواصل مع مدير النظام.";
            return result;
        }
    }

    private sealed record ScopedShift(
        int EmployeeId, TimeOnly StartTime, TimeOnly EndTime,
        byte? OffDay1, byte? OffDay2, DateTime EffectiveFrom, DateTime? EffectiveTo);

    private async Task<List<ScopedShift>> LoadScopedShiftsAsync(
        List<int> employeeIds, DateTime from, DateTime to)
    {
        if (employeeIds.Count == 0)
            return new List<ScopedShift>();
        var rows = await _db.EmployeeShifts.AsNoTracking()
            .Where(s => employeeIds.Contains(s.EmployeeId)
                        && s.EffectiveFrom <= to
                        && (s.EffectiveTo == null || s.EffectiveTo >= from))
            .Select(s => new
            {
                s.EmployeeId, s.StartTime, s.EndTime,
                s.OffDay1, s.OffDay2, s.EffectiveFrom, s.EffectiveTo
            })
            .ToListAsync();
        return rows.Select(s => new ScopedShift(
            s.EmployeeId, s.StartTime, s.EndTime,
            s.OffDay1, s.OffDay2, s.EffectiveFrom, s.EffectiveTo)).ToList();
    }

    private static ScopedShift? PickScopedShift(
        List<ScopedShift> shifts, int employeeId, DateTime date)
        => shifts
            .Where(s => s.EmployeeId == employeeId
                        && s.EffectiveFrom <= date
                        && (s.EffectiveTo == null || s.EffectiveTo >= date))
            .OrderByDescending(s => s.EffectiveFrom)
            .FirstOrDefault();

    private static void ApplyPunchChoiceToAttendance(
        Attendance attendance, int employeeId, DateTime date,
        TimeOnly timeIn, TimeOnly? timeOut, ScopedShift? shift)
    {
        var expectedIn = shift?.StartTime ?? new TimeOnly(8, 0);
        var expectedOut = shift?.EndTime ?? new TimeOnly(17, 0);
        var lateMinutes = timeIn > expectedIn
            ? (int)(timeIn - expectedIn).TotalMinutes
            : 0;
        var earlyLeaveMinutes = timeOut.HasValue && timeOut.Value < expectedOut
            ? (int)(expectedOut - timeOut.Value).TotalMinutes
            : 0;
        decimal? totalHours = null;
        if (timeOut.HasValue)
        {
            var duration = timeOut.Value.ToTimeSpan() - timeIn.ToTimeSpan();
            if (duration < TimeSpan.Zero)
                duration += TimeSpan.FromHours(24);
            totalHours = (decimal)duration.TotalHours;
        }

        attendance.BiometricCode = AttendanceIdentity.InternalCode(employeeId);
        attendance.LogDate = date.Date;
        attendance.TimeIn = timeIn;
        attendance.TimeOut = timeOut;
        attendance.TotalHours = totalHours;
        attendance.LateMinutes = lateMinutes;
        attendance.EarlyLeaveMinutes = earlyLeaveMinutes;
        attendance.PenaltyHours = 0;
        attendance.Status = lateMinutes > 0
            ? AttendanceStatus.Late
            : AttendanceStatus.Present;
    }

    private async Task<List<(int EmployeeId, DailyExemption Exemption)>>
        LoadScopedApprovedExemptionsAsync(List<int> employeeIds, DateTime from, DateTime to)
    {
        if (employeeIds.Count == 0)
            return new List<(int, DailyExemption)>();

        var employees = await _db.Employees.AsNoTracking()
            .Where(e => employeeIds.Contains(e.EmployeeId))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId })
            .ToListAsync();
        var bioCodes = employees
            .Where(e => e.BioEmployeeId.HasValue)
            .Select(e => e.BioEmployeeId!.Value).Distinct().ToList();
        var allOwners = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId.HasValue && bioCodes.Contains(e.BioEmployeeId.Value))
            .Select(e => new { e.EmployeeId, Bio = e.BioEmployeeId!.Value })
            .ToListAsync();

        var rows = (await _db.DailyExemptions
                .Where(x => x.ExemptionDate >= from && x.ExemptionDate <= to
                            && ((x.EmployeeId.HasValue && employeeIds.Contains(x.EmployeeId.Value))
                                || (!x.EmployeeId.HasValue && bioCodes.Contains(x.BioEmployeeId))))
                .ToListAsync())
            .Where(x => ExemptionStatus.InferStatus(x.Status, x.ApprovedBy)
                        == ExemptionStatus.Approved)
            .ToList();

        var mapped = new List<(int, DailyExemption)>();
        foreach (var exemption in rows)
        {
            int? ownerId = exemption.EmployeeId;
            if (!ownerId.HasValue)
            {
                var owners = allOwners
                    .Where(o => o.Bio == exemption.BioEmployeeId).ToList();
                if (owners.Count == 1 && employeeIds.Contains(owners[0].EmployeeId))
                    ownerId = owners[0].EmployeeId;
            }
            if (!ownerId.HasValue || !employeeIds.Contains(ownerId.Value))
                continue;
            exemption.EmployeeId = ownerId.Value;
            mapped.Add((ownerId.Value, exemption));
        }
        return mapped;
    }
}
