using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public partial class AttendanceService : IAttendanceService
{
    private readonly db24804Context _db;
    private readonly IAuditService _audit;
    private readonly NotificationService _notify;

    public AttendanceService(db24804Context db, IAuditService audit, NotificationService notify)
    {
        _db = db;
        _audit = audit;
        _notify = notify;
    }

    private sealed record EmployeeMatch(
        int EmployeeId, int? BioEmployeeId, string FullName,
        string? Department, int? BranchId, string? NationalId);

    // مطابقة اسم الموظف في الذاكرة بتوحيد عربي، نفس إصلاح بحث
    // البصمات الخام: كل كلمة في البحث يجب أن توجد في الاسم أو
    // القسم أو الرقم القومي، فلا تمنع المسافات الزائدة أو ترتيب
    // الكلمات أو «ى/ي» و«ة/ه» والهمزات ظهور الموظف، ولا نعتمد
    // على ترجمة LIKE/التوحيد داخل قاعدة البيانات (جدول الموظفين
    // صغير). تُستخدم في سجل الحضور وإحصائياته واقتراحات البحث.
    private async Task<List<EmployeeMatch>> MatchEmployeesAsync(
        string? searchText, string? department, int? employeeId, int? branchId,
        bool includeNationalId = true, CancellationToken cancellationToken = default)
    {
        var employees = await _db.Employees.AsNoTracking()
            .Select(e => new EmployeeMatch(
                e.EmployeeId, e.BioEmployeeId, e.FullName,
                e.Department, e.BranchId, e.NationalId))
            .ToListAsync(cancellationToken);

        IEnumerable<EmployeeMatch> matched = employees;
        if (employeeId.HasValue)
            matched = matched.Where(e => e.EmployeeId == employeeId.Value);
        if (!string.IsNullOrWhiteSpace(department))
            matched = matched.Where(e => e.Department == department);
        if (branchId.HasValue)
            matched = matched.Where(e => e.BranchId == branchId.Value);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var searchTokens = searchText.Trim()
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.NormalizeForSearch())
                .Where(t => t.Length > 0)
                .Distinct()
                .ToList();
            if (searchTokens.Count == 0)
                return new List<EmployeeMatch>();
            matched = matched.Where(e => searchTokens.All(token =>
                e.FullName.NormalizeForSearch().Contains(token)
                || (e.Department ?? "").NormalizeForSearch().Contains(token)
                || (includeNationalId
                    && ((e.NationalId ?? "").NormalizeForSearch().Contains(token)
                        || (token.PhoneDigits().Length >= 3
                            && (e.NationalId ?? "").PhoneDigits().Contains(token.PhoneDigits()))))));
        }

        return matched.ToList();
    }

    // اقتراحات أسماء الموظفين أثناء الكتابة في حقل بحث سجل
    // الحضور بالاسم أو القسم، وكل الموظفين لا النشطين
    // فقط لأن السجل يعرض حضور من ترك العمل أيضًا. لا تُعاد
    // بيانات حساسة (رقم قومي/راتب) مع الاقتراح.
    public async Task<List<EmployeeListDto>> SearchAttendanceEmployeesAsync(
        string searchText, ClaimsPrincipal? user, int? branchId = null, int maxResults = 20,
        CancellationToken cancellationToken = default)
    {
        // نفس بوابة عرض سجل الحضور في الشاشة، مفروضة في الخدمة:
        // الاقتراحات لا تكشف أسماء الموظفين لمن لا يرى السجل أصلًا.
        if (string.IsNullOrWhiteSpace(searchText)
            || !AppAuthorization.HasClaimOrRole(user,
                new[] { "frm_Attendance:View" },
                new[] { "Account", "AccountManager", "HrManager", "HRManager" }))
            return new List<EmployeeListDto>();
        cancellationToken.ThrowIfCancellationRequested();

        // عنوان الحقل «بحث (اسم / قسم)»: الاقتراحات بالاسم والقسم
        // فقط، ولا يُطابَق الرقم القومي هنا.
        var matched = await MatchEmployeesAsync(
            searchText, null, null, branchId,
            includeNationalId: false, cancellationToken: cancellationToken);
        var items = matched
            .OrderBy(e => e.FullName)
            .Take(maxResults)
            .Select(e => new EmployeeListDto
            {
                EmployeeId = e.EmployeeId,
                FullName = e.FullName,
                Department = e.Department,
                BioEmployeeId = e.BioEmployeeId,
                BranchId = e.BranchId
            })
            .ToList();

        if (items.Any(x => x.BranchId.HasValue))
        {
            var branchIds = items.Where(x => x.BranchId.HasValue)
                .Select(x => x.BranchId!.Value).Distinct().ToList();
            var names = await _db.Branches.AsNoTracking()
                .Where(b => branchIds.Contains(b.BranchId))
                .Select(b => new { b.BranchId, b.BranchNameAr })
                .ToDictionaryAsync(b => b.BranchId, b => b.BranchNameAr, cancellationToken);
            foreach (var item in items)
            {
                if (item.BranchId.HasValue && names.TryGetValue(item.BranchId.Value, out var name))
                    item.BranchName = name;
            }
        }

        return items;
    }

    // أكواد سجلات الحضور للموظفين المطابقين: الكود الداخلي دائمًا،
    // أما كود البصمة الخام فيُضاف فقط إذا كان كل مالكيه داخل
    // المطابقين. الكود قد يتكرر بين الفروع وسجل الحضور لا يحمل
    // فرعًا، فإضافته عند اختيار موظف واحد تسحب حضور موظف فرع آخر
    // بنفس الكود؛ عندها يبقى الكود الداخلي وحده هو المفتاح الآمن.

    // ════════════════════════════════════════════════════════════
    //  جلب قائمة الحضور
    // ════════════════════════════════════════════════════════════
    public async Task<PagedResult<AttendanceListDto>> GetAttendanceAsync(AttendanceFilterDto filter)
    {
        var query = _db.Attendances.AsNoTracking().AsQueryable();

        // === الفلاتر ===
        if (filter.DateFrom.HasValue)
            query = query.Where(a => a.LogDate >= filter.DateFrom.Value.Date);

        if (filter.DateTo.HasValue)
            query = query.Where(a => a.LogDate <= filter.DateTo.Value.Date);

        if (filter.BiometricCode.HasValue)
            query = query.Where(a => a.BiometricCode == filter.BiometricCode.Value);

        if (!string.IsNullOrWhiteSpace(filter.Status))
            query = query.Where(a => a.Status == filter.Status);

        if (filter.LateOnly == true)
            query = query.Where(a => a.LateMinutes > 0);

        if (filter.AbsentOnly == true)
            query = query.Where(a => a.Status == AttendanceStatus.Absent ||
                                     ((a.Status == null || a.Status == "") && a.TimeIn == null && a.TimeOut == null));

        // === البحث بالاسم أو القسم أو الفرع ===
        if (!string.IsNullOrWhiteSpace(filter.SearchText) ||
            !string.IsNullOrWhiteSpace(filter.Department) ||
            filter.EmployeeId.HasValue ||
            filter.BranchId.HasValue)
        {
            var matchingEmployees = await MatchEmployeesAsync(
                filter.SearchText, filter.Department, filter.EmployeeId, filter.BranchId);
            var matchingBiometricCodes = matchingEmployees
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .Distinct()
                .ToList();

            if (matchingBiometricCodes.Any())
                query = query.Where(a => matchingBiometricCodes.Contains(a.BiometricCode));
            else
                return new PagedResult<AttendanceListDto> { Items = new(), TotalCount = 0 };
        }

        // === العدد الكلي ===
        var totalCount = await query.CountAsync();

        // === الترتيب ===
        query = filter.SortDescending
            ? query.OrderByDescending(a => a.LogDate).ThenByDescending(a => a.AttendanceId)
            : query.OrderBy(a => a.LogDate).ThenBy(a => a.AttendanceId);

        // === الصفحات ===
        var items = await query
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(a => new AttendanceListDto
            {
                AttendanceId = a.AttendanceId,
                BiometricCode = a.BiometricCode,
                LogDate = a.LogDate,
                TimeIn = a.TimeIn,
                TimeOut = a.TimeOut,
                Status = a.Status,
                TotalHours = a.TotalHours,
                LateMinutes = a.LateMinutes,
                EarlyLeaveMinutes = a.EarlyLeaveMinutes,
                PenaltyHours = a.PenaltyHours
            })
            .ToListAsync();

        // === ربط بيانات الموظفين ===
        await FillEmployeeData(items);

        return new PagedResult<AttendanceListDto>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize
        };
    }

    // ════════════════════════════════════════════════════════════
    //  جلب سجل حضور واحد
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceListDto?> GetAttendanceByIdAsync(int attendanceId)
    {
        var attendance = await _db.Attendances.AsNoTracking()
            .FirstOrDefaultAsync(a => a.AttendanceId == attendanceId);

        if (attendance == null) return null;

        var dto = new AttendanceListDto
        {
            AttendanceId = attendance.AttendanceId,
            BiometricCode = attendance.BiometricCode,
            LogDate = attendance.LogDate,
            TimeIn = attendance.TimeIn,
            TimeOut = attendance.TimeOut,
            Status = attendance.Status,
            TotalHours = attendance.TotalHours,
            LateMinutes = attendance.LateMinutes,
            EarlyLeaveMinutes = attendance.EarlyLeaveMinutes,
            PenaltyHours = attendance.PenaltyHours
        };

        await FillEmployeeData(new List<AttendanceListDto> { dto });
        return dto;
    }

    // ════════════════════════════════════════════════════════════
    //  الإحصائيات
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceStatisticsDto> GetStatisticsAsync(AttendanceFilterDto filter)
    {
        var query = _db.Attendances.AsNoTracking().AsQueryable();

        if (filter.DateFrom.HasValue)
            query = query.Where(a => a.LogDate >= filter.DateFrom.Value.Date);

        if (filter.DateTo.HasValue)
            query = query.Where(a => a.LogDate <= filter.DateTo.Value.Date);

        if (filter.BiometricCode.HasValue)
            query = query.Where(a => a.BiometricCode == filter.BiometricCode.Value);

        if (!string.IsNullOrWhiteSpace(filter.SearchText) ||
            !string.IsNullOrWhiteSpace(filter.Department) ||
            filter.EmployeeId.HasValue ||
            filter.BranchId.HasValue)
        {
            var matchingEmployees = await MatchEmployeesAsync(
                filter.SearchText, filter.Department, filter.EmployeeId, filter.BranchId);
            var matchingBiometricCodes = matchingEmployees
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .Distinct()
                .ToList();

            if (!matchingBiometricCodes.Any())
                return new AttendanceStatisticsDto();

            query = query.Where(a => matchingBiometricCodes.Contains(a.BiometricCode));
        }

        var records = await query.ToListAsync();

        if (!records.Any())
            return new AttendanceStatisticsDto();

        var totalRecords = records.Count;
        var totalEmployees = records.Select(r => r.BiometricCode).Distinct().Count();
        var totalDays = records.Select(r => r.LogDate.Date).Distinct().Count();

        var workingRecords = records.Where(IsWorkingAttendanceRecord).ToList();
        var presentCount = workingRecords.Count(IsPresentAttendanceRecord);
        var absentCount = workingRecords.Count(IsAbsentAttendanceRecord);
        var lateCount = workingRecords.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0);
        var earlyLeaveCount = workingRecords.Count(a => a.Status == AttendanceStatus.EarlyLeave || (a.EarlyLeaveMinutes ?? 0) > 0);

        var totalHours = workingRecords.Sum(a => a.TotalHours ?? 0);
        var totalLateMinutes = workingRecords.Sum(a => a.LateMinutes ?? 0);
        var totalPenaltyHours = workingRecords.Sum(a => a.PenaltyHours ?? 0);
        var attendanceBase = workingRecords.Count;

        return new AttendanceStatisticsDto
        {
            TotalRecords = totalRecords,
            TotalEmployees = totalEmployees,
            TotalDays = totalDays,
            PresentCount = presentCount,
            AbsentCount = absentCount,
            LateCount = lateCount,
            EarlyLeaveCount = earlyLeaveCount,
            TotalHours = totalHours,
            AverageHours = presentCount > 0 ? Math.Round(totalHours / presentCount, 1) : 0,
            AverageHoursPerEmployee = totalEmployees > 0 ? Math.Round(totalHours / totalEmployees, 1) : 0,
            TotalLateMinutes = totalLateMinutes,
            TotalPenaltyHours = totalPenaltyHours,
            AttendanceRate = attendanceBase > 0 ? Math.Round((decimal)presentCount / attendanceBase * 100, 1) : 0,
            AbsenceRate = attendanceBase > 0 ? Math.Round((decimal)absentCount / attendanceBase * 100, 1) : 0,
            LateRate = presentCount > 0 ? Math.Round((decimal)lateCount / presentCount * 100, 1) : 0
        };
    }
    public async Task<AttendanceStatisticsDto> GetTodayStatisticsAsync(int? branchId = null)
    {
        var today = DateTime.Today;

        var todayRecords = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate == today)
            .ToListAsync();

        var workingToday = todayRecords.Where(IsWorkingAttendanceRecord).ToList();

        var trackedEmployeesQuery = _db.Employees.AsNoTracking()
            .Where(e => (e.Status == "نشط" || e.Status == "Active") && e.BioEmployeeId.HasValue);

        if (branchId.HasValue)
            trackedEmployeesQuery = trackedEmployeesQuery.Where(e => e.BranchId == branchId.Value);

        var trackedEmployees = await trackedEmployeesQuery.CountAsync();

        var presentCount = workingToday.Count(IsPresentAttendanceRecord);
        var lateCount = workingToday.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0);
        var absentCount = workingToday.Count(IsAbsentAttendanceRecord);

        return new AttendanceStatisticsDto
        {
            TotalRecords = todayRecords.Count,
            TotalEmployees = trackedEmployees,
            TotalDays = 1,
            PresentCount = presentCount,
            AbsentCount = absentCount,
            LateCount = lateCount,
            TodayPresent = presentCount,
            TodayAbsent = absentCount,
            TodayLate = lateCount,
            TotalHours = workingToday.Sum(a => a.TotalHours ?? 0),
            AverageHours = presentCount > 0 ? Math.Round(workingToday.Sum(a => a.TotalHours ?? 0) / presentCount, 1) : 0,
            AttendanceRate = workingToday.Count > 0 ? Math.Round((decimal)presentCount / workingToday.Count * 100, 1) : 0,
            LateRate = presentCount > 0 ? Math.Round((decimal)lateCount / presentCount * 100, 1) : 0
        };
    }

    // ════════════════════════════════════════════════════════════
    //  Dashboard Data
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceDashboardDto> GetDashboardDataAsync(DateTime? dateFrom = null, DateTime? dateTo = null, int? branchId = null)
    {
        var fromDate = dateFrom ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var toDate = dateTo ?? DateTime.Today;

        var dashboard = new AttendanceDashboardDto();

        // 1. الإحصائيات العامة
        dashboard.Statistics = await GetStatisticsAsync(new AttendanceFilterDto
        {
            DateFrom = fromDate,
            DateTo = toDate,
            BranchId = branchId
        });

        // إضافة إحصائيات اليوم
        var todayStats = await GetTodayStatisticsAsync(branchId);
        dashboard.Statistics.TodayPresent = todayStats.TodayPresent;
        dashboard.Statistics.TodayAbsent = todayStats.TodayAbsent;
        dashboard.Statistics.TodayLate = todayStats.TodayLate;

        // (12-H10) متوسط وقت الوصول اليوم — بديل الرقم الثابت (08:12) اللي كان مكتوب في الشاشة
        var todayArrivals = (await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate == DateTime.Today && a.TimeIn != null)
            .Select(a => a.TimeIn)
            .ToListAsync())
            .Where(t => t.HasValue)
            .Select(t => t!.Value)
            .ToList();

        if (todayArrivals.Count > 0)
        {
            var avgMinutes = todayArrivals.Average(t => t.Hour * 60 + t.Minute);
            dashboard.Statistics.AvgArrivalTime = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Round(avgMinutes)));
        }

        // 2. الاتجاه اليومي
        var dailyData = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= fromDate && a.LogDate <= toDate)
            .GroupBy(a => a.LogDate)
            .Select(g => new DailyAttendanceSummary
            {
                Date = g.Key,
                PresentCount = g.Count(a => (a.TimeIn != null) || a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.Late || a.Status == AttendanceStatus.Errand || a.Status == AttendanceStatus.EarlyLeave),
                AbsentCount = g.Count(a => a.Status == AttendanceStatus.Absent),
                LateCount = g.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0)
            })
            .OrderBy(d => d.Date)
            .ToListAsync();

        foreach (var day in dailyData)
        {
            day.DayName = day.Date.ToString("ddd", new System.Globalization.CultureInfo("ar-EG"));
            var total = day.PresentCount + day.AbsentCount;
            day.AttendanceRate = total > 0 ? Math.Round((decimal)day.PresentCount / total * 100, 1) : 0;
        }
        dashboard.DailyTrend = dailyData;

        // 3. حسب القسم
        var employeesWithDept = await _db.Employees.AsNoTracking()
            .Where(e => e.Status == "نشط" && e.BioEmployeeId.HasValue)
            .Select(e => new { e.BioEmployeeId, e.Department })
            .ToListAsync();

        var attendanceInPeriod = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= fromDate && a.LogDate <= toDate)
            .ToListAsync();

        var byDepartment = employeesWithDept
            .GroupBy(e => e.Department ?? "بدون قسم")
            .Select(g =>
            {
                var deptCodes = g.Select(e => e.BioEmployeeId!.Value).ToList();
                var deptAttendance = attendanceInPeriod.Where(a => deptCodes.Contains(a.BiometricCode)).ToList();
                var workingRecords = deptAttendance.Where(IsWorkingAttendanceRecord).ToList();
                var presentCount = workingRecords.Count(IsPresentAttendanceRecord);
                var absentCount = workingRecords.Count(IsAbsentAttendanceRecord);
                var totalRecords = workingRecords.Count;

                return new DepartmentAttendanceSummary
                {
                    Department = g.Key,
                    EmployeeCount = g.Count(),
                    PresentCount = presentCount,
                    AbsentCount = absentCount,
                    AttendanceRate = totalRecords > 0 ? Math.Round((decimal)presentCount / totalRecords * 100, 1) : 0,
                    AverageHours = presentCount > 0 ? Math.Round(workingRecords.Sum(a => a.TotalHours ?? 0) / presentCount, 1) : 0
                };
            })
            .OrderByDescending(d => d.AttendanceRate)
            .ToList();

        dashboard.ByDepartment = byDepartment;

        // 4. أفضل الموظفين
        var employeeRanks = await GetEmployeeRanksAsync(fromDate, toDate);
        dashboard.TopEmployees = employeeRanks.OrderByDescending(e => e.AttendanceRate).Take(5).ToList();
        dashboard.BottomEmployees = employeeRanks.Where(e => e.AttendanceRate < 100).OrderBy(e => e.AttendanceRate).Take(5).ToList();

        // 5. آخر البصمات
        dashboard.RecentLogs = await GetRecentLogsAsync();

        // 6. توزيع ساعات اليوم
        dashboard.TodayHourlyDistribution = await GetTodayHourlyDistributionAsync();

        return dashboard;
    }

    private async Task<List<EmployeeAttendanceRank>> GetEmployeeRanksAsync(DateTime fromDate, DateTime toDate)
    {
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.Status == "نشط" && e.BioEmployeeId.HasValue)
            .Select(e => new { e.EmployeeId, e.FullName, e.Department, e.BioEmployeeId })
            .ToListAsync();

        var attendanceData = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= fromDate && a.LogDate <= toDate)
            .ToListAsync();

        var workingDays = GetWorkingDays(fromDate, toDate, false);

        var ranks = employees.Select(emp =>
        {
            var empAttendance = attendanceData.Where(a => a.BiometricCode == emp.BioEmployeeId!.Value).ToList();
            var presentDays = empAttendance.Count(IsPresentAttendanceRecord);
            var explicitAbsence = empAttendance.Count(IsAbsentAttendanceRecord);

            return new EmployeeAttendanceRank
            {
                EmployeeId = emp.EmployeeId,
                EmployeeName = emp.FullName,
                Department = emp.Department,
                PresentDays = presentDays,
                AbsentDays = Math.Max(explicitAbsence, workingDays - presentDays),
                LateDays = empAttendance.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0),
                AttendanceRate = workingDays > 0 ? Math.Round((decimal)presentDays / workingDays * 100, 1) : 0,
                TotalHours = empAttendance.Sum(a => a.TotalHours ?? 0)
            };
        }).ToList();

        return ranks;
    }

    private async Task<List<RecentAttendanceLog>> GetRecentLogsAsync()
    {
        var today = DateTime.Today;
        
        var logs = await _db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate == today)
            .OrderByDescending(b => b.LogTime)
            .Take(10)
            .ToListAsync();

        var biometricCodes = logs.Select(l => l.BiometricCode).Distinct().ToList();
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId.HasValue && biometricCodes.Contains(e.BioEmployeeId.Value))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department })
            .ToListAsync();
        var shiftByEmployee = await LoadShiftWindowsByEmployeeAsync(
            employees.Select(e => e.EmployeeId), today);

        var result = logs.Select(l =>
        {
            var owners = employees.Where(e => e.BioEmployeeId == l.BiometricCode).ToList();
            var emp = owners.FirstOrDefault();
            var isFirstLog = !logs.Any(x => x.BiometricCode == l.BiometricCode && x.LogTime < l.LogTime);
            // التأخير من بداية وردية الموظف نفسه فقط؛ كود مكرر بين
            // موظفين أو وردية غير معروفة لا يُحسب تأخيرًا من ساعة ثابتة.
            var shiftWindow = owners.Count == 1
                && shiftByEmployee.TryGetValue(owners[0].EmployeeId, out var ownerShift)
                ? ownerShift : null;
            
            return new RecentAttendanceLog
            {
                BiometricCode = l.BiometricCode,
                EmployeeName = emp?.FullName ?? $"كود: {l.BiometricCode}",
                Department = emp?.Department,
                LogTime = l.LogTime,
                LogType = isFirstLog ? "حضور" : "انصراف",
                IsLate = isFirstLog && shiftWindow != null && l.LogTime > shiftWindow.Start
            };
        }).ToList();

        return result;
    }

    private async Task<List<HourlyDistribution>> GetTodayHourlyDistributionAsync()
    {
        var today = DateTime.Today;
        
        var logs = await _db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate == today)
            .ToListAsync();

        var distribution = Enumerable.Range(6, 12) // من 6 صباحاً حتى 6 مساءً
            .Select(hour => new HourlyDistribution
            {
                Hour = hour,
                Count = logs.Count(l => l.LogTime.Hour == hour)
            })
            .ToList();

        return distribution;
    }

    // ════════════════════════════════════════════════════════════
    //  تعديل سجل حضور
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> UpdateAttendanceAsync(AttendanceEditDto dto, string currentUserName)
    {
        var attendance = await _db.Attendances.FindAsync(dto.AttendanceId);
        if (attendance == null)
            return (false, "سجل الحضور غير موجود.");

        try
        {
            var oldData = new
            {
                attendance.TimeIn,
                attendance.TimeOut,
                attendance.Status,
                attendance.TotalHours,
                attendance.LateMinutes,
                attendance.EarlyLeaveMinutes
            };

            var shiftWindow = await ResolveShiftWindowForCodeAsync(dto.BiometricCode, dto.LogDate);
            ApplyAttendanceEditValues(attendance, dto, shiftWindow);

            await _db.SaveChangesAsync();

            // تسجيل في الـ Audit
            await _audit.LogAsync<object?>("Attendance", "Update",
                dto.AttendanceId.ToString(),
                oldData,
                new
                {
                    dto.TimeIn,
                    dto.TimeOut,
                    dto.Status,
                    attendance.TotalHours,
                    dto.EditReason
                },
                currentUserName);

            return (true, "تم تعديل سجل الحضور بنجاح.");
        }
        catch (Exception ex)
        {
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}");
        }
    }

    public async Task<(bool Success, string Message, int? AttendanceId)> UpsertAttendanceAsync(AttendanceEditDto dto, string currentUserName)
    {
        if (dto.BiometricCode <= 0)
            return (false, "كود البصمة مطلوب.", null);

        var employeeExists = await _db.Employees.AsNoTracking()
            .AnyAsync(e => e.BioEmployeeId == dto.BiometricCode);
        if (!employeeExists)
            return (false, "الموظف المرتبط بكود البصمة غير موجود.", null);

        try
        {
            var attendance = dto.AttendanceId > 0
                ? await _db.Attendances.FirstOrDefaultAsync(a => a.AttendanceId == dto.AttendanceId)
                : await _db.Attendances.FirstOrDefaultAsync(a => a.BiometricCode == dto.BiometricCode && a.LogDate.Date == dto.LogDate.Date);

            var isNew = attendance == null;
            object? oldData = null;

            if (attendance == null)
            {
                attendance = new Attendance
                {
                    BiometricCode = dto.BiometricCode,
                    LogDate = dto.LogDate.Date
                };
                _db.Attendances.Add(attendance);
            }
            else
            {
                oldData = new
                {
                    attendance.TimeIn,
                    attendance.TimeOut,
                    attendance.Status,
                    attendance.TotalHours,
                    attendance.LateMinutes,
                    attendance.EarlyLeaveMinutes
                };
            }

            attendance.BiometricCode = dto.BiometricCode;
            attendance.LogDate = dto.LogDate.Date;

            var shiftWindow = await ResolveShiftWindowForCodeAsync(dto.BiometricCode, dto.LogDate);
            ApplyAttendanceEditValues(attendance, dto, shiftWindow);

            await _db.SaveChangesAsync();

            await _audit.LogAsync("Attendance", isNew ? "Insert" : "Update",
                attendance.AttendanceId.ToString(),
                oldData,
                new
                {
                    attendance.BiometricCode,
                    attendance.LogDate,
                    attendance.TimeIn,
                    attendance.TimeOut,
                    attendance.Status,
                    attendance.TotalHours,
                    attendance.LateMinutes,
                    attendance.EarlyLeaveMinutes,
                    dto.EditReason,
                    Source = "ManualDailyEntry"
                },
                currentUserName);

            return (true,
                isNew ? "تم إنشاء سجل الحضور اليدوي بنجاح." : "تم تحديث سجل الحضور اليدوي بنجاح.",
                attendance.AttendanceId);
        }
        catch (Exception ex)
        {
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}", null);
        }
    }

    // ════════════════════════════════════════════════════════════
    //  حذف سجل حضور
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> DeleteAttendanceAsync(int attendanceId, string currentUserName)
    {
        var attendance = await _db.Attendances.FindAsync(attendanceId);
        if (attendance == null)
            return (false, "سجل الحضور غير موجود.");

        try
        {
            var oldData = new
            {
                attendance.BiometricCode,
                attendance.LogDate,
                attendance.TimeIn,
                attendance.TimeOut,
                attendance.Status
            };

            _db.Attendances.Remove(attendance);
            await _db.SaveChangesAsync();

            await _audit.LogAsync<object?>("Attendance", "Delete",
                attendanceId.ToString(), oldData, null, currentUserName);

            return (true, "تم حذف سجل الحضور بنجاح.");
        }
        catch (Exception ex)
        {
            return (false, $"حدث خطأ: {UserFacingError.Message(ex)}");
        }
    }

    // ════════════════════════════════════════════════════════════
    //  تقرير الحضور الشهري
    // ════════════════════════════════════════════════════════════
    public async Task<List<AttendanceReportDto>> GetAttendanceReportAsync(AttendanceReportFilterDto filter)
    {
        // جلب الموظفين
        var employeesQuery = _db.Employees.AsNoTracking()
            .Where(e => e.Status == "نشط" && e.BioEmployeeId.HasValue);

        if (filter.EmployeeId.HasValue)
            employeesQuery = employeesQuery.Where(e => e.EmployeeId == filter.EmployeeId.Value);

        if (!string.IsNullOrWhiteSpace(filter.Department))
            employeesQuery = employeesQuery.Where(e => e.Department == filter.Department);

        // ⭐ فلتر الفرع (اختياري — Null = كل الفروع)
        if (filter.BranchId.HasValue)
            employeesQuery = employeesQuery.Where(e => e.BranchId == filter.BranchId.Value);

        var employees = await employeesQuery
            .Select(e => new { e.EmployeeId, e.FullName, e.Department, e.BioEmployeeId })
            .ToListAsync();

        // جلب سجلات الحضور
        var biometricCodes = employees.Select(e => e.BioEmployeeId!.Value).ToList();
        
        var attendanceRecords = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= filter.DateFrom.Date && 
                        a.LogDate <= filter.DateTo.Date &&
                        biometricCodes.Contains(a.BiometricCode))
            .ToListAsync();

        var report = new List<AttendanceReportDto>();

        foreach (var emp in employees)
        {
            var workingDays = filter.IncludeWeekends
                ? (filter.DateTo.Date - filter.DateFrom.Date).Days + 1
                : await GetWorkingDaysForEmployeeAsync(emp.EmployeeId, filter.DateFrom, filter.DateTo);

            var empAttendance = attendanceRecords
                .Where(a => a.BiometricCode == emp.BioEmployeeId!.Value)
                .ToList();

            var presentDays = empAttendance.Count(IsPresentAttendanceRecord);
            var explicitAbsence = empAttendance.Count(IsAbsentAttendanceRecord);
            var dto = new AttendanceReportDto
            {
                EmployeeId = emp.EmployeeId,
                BiometricCode = emp.BioEmployeeId!.Value,
                EmployeeName = emp.FullName,
                Department = emp.Department,
                WorkingDays = workingDays,
                PresentDays = presentDays,
                AbsentDays = Math.Max(explicitAbsence, workingDays - presentDays),
                LateDays = empAttendance.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0),
                EarlyLeaveDays = empAttendance.Count(a => a.Status == AttendanceStatus.EarlyLeave || (a.EarlyLeaveMinutes ?? 0) > 0),
                TotalHours = empAttendance.Sum(a => a.TotalHours ?? 0),
                RequiredHours = workingDays * 8, // افتراضي 8 ساعات
                TotalLateMinutes = empAttendance.Sum(a => a.LateMinutes ?? 0),
                TotalEarlyLeaveMinutes = empAttendance.Sum(a => a.EarlyLeaveMinutes ?? 0),
                TotalPenaltyHours = empAttendance.Sum(a => a.PenaltyHours ?? 0)
            };

            dto.OvertimeHours = Math.Max(0, dto.TotalHours - dto.RequiredHours);
            dto.ShortageHours = Math.Max(0, dto.RequiredHours - dto.TotalHours);

            report.Add(dto);
        }

        return report.OrderBy(r => r.EmployeeName).ToList();
    }

    // ════════════════════════════════════════════════════════════
    //  تصدير الحضور إلى Excel
    // ════════════════════════════════════════════════════════════
    public async Task<byte[]> ExportAttendanceToExcelAsync(AttendanceFilterDto filter)
    {
        var exportFilter = new AttendanceFilterDto
        {
            DateFrom = filter.DateFrom,
            DateTo = filter.DateTo,
            BiometricCode = filter.BiometricCode,
            Department = filter.Department,
            Status = filter.Status,
            SearchText = filter.SearchText,
            BranchId = filter.BranchId,
            PageNumber = 1,
            PageSize = 100000
        };

        var result = await GetAttendanceAsync(exportFilter);

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("سجل الحضور");

        // Headers
        var headers = new[] { "م", "الموظف", "القسم", "كود البصمة", "التاريخ", "اليوم", "الحضور", "الانصراف", "الساعات", "التأخير", "خروج مبكر", "الحالة" };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x23, 0x7E);
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // Data
        for (int i = 0; i < result.Items.Count; i++)
        {
            var item = result.Items[i];
            var row = i + 2;

            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = item.EmployeeName;
            ws.Cell(row, 3).Value = item.Department ?? "";
            ws.Cell(row, 4).Value = item.BiometricCode;
            ws.Cell(row, 5).Value = item.LogDateDisplay;
            ws.Cell(row, 6).Value = item.DayName;
            ws.Cell(row, 7).Value = item.TimeInDisplay;
            ws.Cell(row, 8).Value = item.TimeOutDisplay;
            ws.Cell(row, 9).Value = item.TotalHoursDisplay;
            ws.Cell(row, 10).Value = item.LateDisplay;
            ws.Cell(row, 11).Value = item.EarlyLeaveDisplay;
            ws.Cell(row, 12).Value = item.Status ?? "";

            // تلوين الحالة
            if (item.IsAbsent)
                ws.Cell(row, 12).Style.Font.FontColor = XLColor.Red;
            else if (item.IsLate)
                ws.Cell(row, 12).Style.Font.FontColor = XLColor.Orange;

            for (int col = 1; col <= headers.Length; col++)
                ws.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);
        ws.RightToLeft = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ════════════════════════════════════════════════════════════
    //  تصدير التقرير إلى Excel
    // ════════════════════════════════════════════════════════════
    public async Task<byte[]> ExportReportToExcelAsync(AttendanceReportFilterDto filter)
    {
        var report = await GetAttendanceReportAsync(filter);

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("تقرير الحضور");

        // العنوان
        ws.Cell(1, 1).Value = $"تقرير الحضور والانصراف من {filter.DateFrom:yyyy/MM/dd} إلى {filter.DateTo:yyyy/MM/dd}";
        ws.Range(1, 1, 1, 12).Merge();
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        // Headers
        var headers = new[] { "م", "الموظف", "القسم", "أيام العمل", "حضور", "غياب", "تأخير", "خروج مبكر", "الساعات", "نسبة الحضور", "دقائق التأخير", "الجزاءات" };
        var headerRow = 3;

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(headerRow, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x23, 0x7E);
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // Data
        for (int i = 0; i < report.Count; i++)
        {
            var item = report[i];
            var row = headerRow + i + 1;

            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = item.EmployeeName;
            ws.Cell(row, 3).Value = item.Department ?? "";
            ws.Cell(row, 4).Value = item.WorkingDays;
            ws.Cell(row, 5).Value = item.PresentDays;
            ws.Cell(row, 6).Value = item.AbsentDays;
            ws.Cell(row, 7).Value = item.LateDays;
            ws.Cell(row, 8).Value = item.EarlyLeaveDays;
            ws.Cell(row, 9).Value = Math.Round(item.TotalHours, 1);
            ws.Cell(row, 10).Value = $"{item.AttendancePercentage}%";
            ws.Cell(row, 11).Value = item.TotalLateMinutes;
            ws.Cell(row, 12).Value = Math.Round(item.TotalPenaltyHours, 2);

            // تلوين نسبة الحضور
            if (item.AttendancePercentage < 80)
                ws.Cell(row, 10).Style.Font.FontColor = XLColor.Red;
            else if (item.AttendancePercentage < 95)
                ws.Cell(row, 10).Style.Font.FontColor = XLColor.Orange;
            else
                ws.Cell(row, 10).Style.Font.FontColor = XLColor.Green;

            for (int col = 1; col <= headers.Length; col++)
                ws.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // الإجماليات
        var totalRow = headerRow + report.Count + 1;
        ws.Cell(totalRow, 1).Value = "الإجمالي";
        ws.Cell(totalRow, 5).Value = report.Sum(r => r.PresentDays);
        ws.Cell(totalRow, 6).Value = report.Sum(r => r.AbsentDays);
        ws.Cell(totalRow, 7).Value = report.Sum(r => r.LateDays);
        ws.Cell(totalRow, 9).Value = Math.Round(report.Sum(r => r.TotalHours), 1);
        ws.Cell(totalRow, 11).Value = report.Sum(r => r.TotalLateMinutes);
        ws.Row(totalRow).Style.Font.Bold = true;
        ws.Row(totalRow).Style.Fill.BackgroundColor = XLColor.LightGray;

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(headerRow);
        ws.RightToLeft = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ════════════════════════════════════════════════════════════
    //  سجلات البصمة الخام
    // ════════════════════════════════════════════════════════════
        public async Task<PagedResult<BiometricLogDto>> GetBiometricLogsAsync(BiometricLogFilterDto filter)
    {
        var query = _db.BiometricLogs.AsNoTracking().AsQueryable();

        if (filter.DateFrom.HasValue)
            query = query.Where(b => b.LogDate >= filter.DateFrom.Value.Date);

        if (filter.DateTo.HasValue)
            query = query.Where(b => b.LogDate <= filter.DateTo.Value.Date);

        if (filter.BiometricCode.HasValue)
            query = query.Where(b => b.BiometricCode == filter.BiometricCode.Value);

        // البحث بالاسم أو القسم بمطابقة عربية في الذاكرة
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var matchingEmployees = await MatchEmployeesAsync(filter.SearchText, null, null, null);
            var matchingCodes = matchingEmployees
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .Distinct()
                .ToList();

            if (matchingCodes.Any())
                query = query.Where(b => matchingCodes.Contains(b.BiometricCode));
            else
                return new PagedResult<BiometricLogDto> { Items = new(), TotalCount = 0 };
        }

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(b => b.LogDate)
            .ThenByDescending(b => b.LogTime)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(b => new BiometricLogDto
            {
                BiometricLogId = b.BiometricLogId,
                BiometricCode = b.BiometricCode,
                LogDate = b.LogDate,
                LogTime = b.LogTime
            })
            .ToListAsync();

        // ربط بيانات الموظفين
        var biometricCodes = items.Select(i => i.BiometricCode).Distinct().ToList();
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId.HasValue && biometricCodes.Contains(e.BioEmployeeId.Value))
            .Select(e => new { e.BioEmployeeId, e.FullName, e.Department })
            .ToListAsync();

        foreach (var item in items)
        {
            var emp = employees.FirstOrDefault(e => e.BioEmployeeId == item.BiometricCode);
            item.EmployeeName = emp?.FullName;
            item.Department = emp?.Department;
        }

        return new PagedResult<BiometricLogDto>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize
        };
    }

    // ════════════════════════════════════════════════════════════
    //  معالجة سجلات البصمة (تحويل الخام إلى حضور)
    //  يوم واحد لكل الموظفين — مسار الاستيراد والمعالجة القديمة
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> ProcessBiometricLogsAsync(DateTime date, string currentUserName)
    {
        var day = await ProcessDayCoreAsync(date, null, includeManual: false, generateCoverage: true, payrollConfirmed: false, currentUserName);
        return (day.Success, day.Message);
    }

    public async Task<BiometricProcessPreview> PreviewBiometricProcessAsync(DateTime from, DateTime to, int? employeeId)
    {
        var range = NormalizeProcessRange(from, to);
        if (!range.Ok)
            return new BiometricProcessPreview { Ok = false, Message = range.Message };

        var employees = await LoadTrackedEmployeesAsync(employeeId);
        if (!string.IsNullOrEmpty(employees.Error))
            return new BiometricProcessPreview { Ok = false, Message = employees.Error };

        var locked = await GetLockedPayrollMonthsAsync(range.From, range.To, employeeId);

        return new BiometricProcessPreview
        {
            Ok = true,
            From = range.From,
            To = range.To,
            DayCount = range.DayCount,
            EmployeeCount = employees.Items.Count,
            EmployeeName = employees.Items.Count == 1 && employeeId.HasValue ? employees.Items[0].FullName : null,
            LockedPayrollMonths = locked,
            Message = locked.Count == 0
                ? $"المعاينة: {range.DayCount} يوم، {employees.Items.Count} موظف."
                : string.Join(" ", locked.Select(month => $"لشهر {month} مسيّر رواتب قائم. توقفت المعالجة حتى تؤكد المتابعة، ولم تتغير جداول الرواتب."))
        };
    }

    public Task<BiometricProcessDayResult> ProcessBiometricDayAsync(
        DateTime date, int? employeeId, bool includeManual, bool payrollConfirmed, string currentUserName)
        => ProcessDayCoreAsync(date, employeeId, includeManual, generateCoverage: true, payrollConfirmed, currentUserName);

    private async Task<BiometricProcessDayResult> ProcessDayCoreAsync(
        DateTime date,
        int? employeeId,
        bool includeManual,
        bool generateCoverage,
        bool payrollConfirmed,
        string currentUserName,
        IReadOnlyCollection<int>? onlyBioCodes = null)
    {
        var result = new BiometricProcessDayResult { Date = date.Date };
        if (date.Date > DateTime.Today)
        {
            result.Message = "لا يمكن معالجة تاريخ في المستقبل.";
            return result;
        }

        var month = date.ToString("yyyy-MM");
        if (!payrollConfirmed && await IsPayrollMonthLockedAsync(month, employeeId))
        {
            result.NeedsPayrollConfirmation = true;
            result.Message = $"لشهر {month} مسيّر رواتب قائم. توقفت المعالجة حتى تؤكد المتابعة، ولم تتغير جداول الرواتب.";
            return result;
        }

        try
        {
            var tracked = await LoadTrackedEmployeesAsync(employeeId);
            if (!string.IsNullOrEmpty(tracked.Error))
            {
                result.Message = tracked.Error;
                return result;
            }

            var employees = tracked.Items;
            if (onlyBioCodes is { Count: > 0 })
            {
                var set = onlyBioCodes.ToHashSet();
                employees = employees.Where(e => set.Contains(e.BioEmployeeId)).ToList();
            }

            if (employees.Count == 0)
            {
                result.Success = true;
                result.Message = "لا يوجد موظفون مرتبطون بالبصمة في هذا النطاق.";
                return result;
            }

            var bioCodes = employees.Select(e => e.BioEmployeeId).Distinct().ToList();

            var logs = await _db.BiometricLogs.AsNoTracking()
                .Where(b => b.LogDate.Date == date.Date && bioCodes.Contains(b.BiometricCode))
                .OrderBy(b => b.BiometricCode)
                .ThenBy(b => b.LogTime)
                .ToListAsync();

            // الوردية تخص الموظف برقمه، لا كود البصمة: الكود قد يتكرر
            // بين فرعين، وصف الوردية قد يحمل كودًا قديمًا أو فارغًا.
            var shiftByEmployee = await LoadShiftWindowsByEmployeeAsync(
                employees.Select(e => e.EmployeeId), date);

            ShiftWindow? ShiftForCode(int code)
            {
                var windows = employees
                    .Where(e => e.BioEmployeeId == code)
                    .Select(e => shiftByEmployee.TryGetValue(e.EmployeeId, out var w) ? w : null)
                    .ToList();
                return windows.Count > 0 && windows.All(w => w != null)
                       && windows.Distinct().Count() == 1
                    ? windows[0] : null;
            }

            var approvedExemptions = (await _db.DailyExemptions
                    .Where(x => x.ExemptionDate.Date == date.Date && bioCodes.Contains(x.BioEmployeeId))
                    .ToListAsync())
                .Where(x => ExemptionStatus.InferStatus(x.Status, x.ApprovedBy) == ExemptionStatus.Approved)
                .ToList();
            var exemptionCodes = approvedExemptions.Select(x => x.BioEmployeeId).ToHashSet();

            var existingRecords = await _db.Attendances
                .Where(a => a.LogDate.Date == date.Date && bioCodes.Contains(a.BiometricCode))
                .ToListAsync();
            var existingByCode = existingRecords.ToDictionary(a => a.BiometricCode, a => a);
            var manualIds = includeManual
                ? new HashSet<int>()
                : await GetManualAttendanceIdsAsync(existingRecords.Select(a => a.AttendanceId));

            var punched = new HashSet<int>();

            foreach (var group in logs.GroupBy(l => l.BiometricCode))
            {
                var bioCode = group.Key;
                existingByCode.TryGetValue(bioCode, out var existing);
                if (existing != null && manualIds.Contains(existing.AttendanceId))
                {
                    result.ManualSkipped++;
                    punched.Add(bioCode);
                    continue;
                }

                var dayLogs = group.OrderBy(l => l.LogTime).ToList();
                var timeIn = dayLogs.First().LogTime;
                var timeOut = dayLogs.Count > 1 ? dayLogs.Last().LogTime : (TimeOnly?)null;
                var shiftWindow = ShiftForCode(bioCode);
                // بلا وردية معروفة للموظف لا نخترع بداية 8 صباحًا:
                // بصمة قبل العاشرة لوردية تبدأ العاشرة ليست تأخيرًا.
                var lateMinutes = shiftWindow != null && timeIn > shiftWindow.Start
                    ? (int)(timeIn - shiftWindow.Start).TotalMinutes : 0;
                var earlyLeaveMinutes = shiftWindow != null && timeOut.HasValue && timeOut.Value < shiftWindow.End
                    ? (int)(shiftWindow.End - timeOut.Value).TotalMinutes
                    : 0;
                decimal? totalHours = null;
                if (timeOut.HasValue)
                {
                    var dur = timeOut.Value.ToTimeSpan() - timeIn.ToTimeSpan();
                    if (dur < TimeSpan.Zero) dur += TimeSpan.FromHours(24);
                    totalHours = (decimal)dur.TotalHours;
                }

                if (existing == null)
                {
                    existing = new Attendance { BiometricCode = bioCode, LogDate = date.Date };
                    _db.Attendances.Add(existing);
                    existingByCode[bioCode] = existing;
                }

                existing.TimeIn = timeIn;
                existing.TimeOut = timeOut;
                existing.TotalHours = totalHours;
                existing.LateMinutes = lateMinutes;
                existing.EarlyLeaveMinutes = earlyLeaveMinutes;
                existing.Status = lateMinutes > 0 ? AttendanceStatus.Late : AttendanceStatus.Present;
                result.PunchUpdated++;
                punched.Add(bioCode);
            }

            if (generateCoverage)
            {
                var isHoliday = await _db.Calendars.AsNoTracking()
                    .AnyAsync(c => c.CalendarDate.Date == date.Date && c.IsHoliday == true);

                foreach (var employee in employees)
                {
                    if (punched.Contains(employee.BioEmployeeId))
                        continue;

                    existingByCode.TryGetValue(employee.BioEmployeeId, out var existing);
                    if (existing != null && manualIds.Contains(existing.AttendanceId))
                    {
                        result.ManualSkipped++;
                        continue;
                    }

                    if (existing != null && exemptionCodes.Contains(employee.BioEmployeeId)
                        && existing.Status is AttendanceStatus.Errand or AttendanceStatus.Permission or AttendanceStatus.EarlyLeave)
                    {
                        continue;
                    }

                    shiftByEmployee.TryGetValue(employee.EmployeeId, out var employeeShift);
                    var isOffDay = IsEmployeeOffDay(date, employeeShift?.OffDay1, employeeShift?.OffDay2);
                    var status = isHoliday
                        ? AttendanceStatus.Holiday
                        : isOffDay ? AttendanceStatus.OffDay : AttendanceStatus.Absent;

                    if (existing == null)
                    {
                        existing = new Attendance
                        {
                            BiometricCode = employee.BioEmployeeId,
                            LogDate = date.Date
                        };
                        _db.Attendances.Add(existing);
                        existingByCode[employee.BioEmployeeId] = existing;
                        result.CoverageCreated++;
                    }
                    else
                    {
                        result.CoverageUpdated++;
                    }

                    existing.TimeIn = null;
                    existing.TimeOut = null;
                    existing.TotalHours = null;
                    existing.LateMinutes = 0;
                    existing.EarlyLeaveMinutes = 0;
                    existing.PenaltyHours = 0;
                    existing.Status = status;
                }
            }

            await _db.SaveChangesAsync();

            foreach (var exemption in approvedExemptions)
            {
                if (existingByCode.TryGetValue(exemption.BioEmployeeId, out var row)
                    && manualIds.Contains(row.AttendanceId))
                    continue;
                await CreateOrUpdateExemptionAttendanceAsync(exemption);
            }

            await _db.SaveChangesAsync();

            await _audit.LogAsync("Attendance", "Process", date.ToString("yyyy-MM-dd"), null, new
            {
                result.PunchUpdated,
                result.CoverageCreated,
                result.CoverageUpdated,
                result.ManualSkipped,
                EmployeeId = employeeId,
                Date = date.Date
            }, currentUserName);

            result.Success = true;
            result.Message =
                $"تمت معالجة {date:yyyy/MM/dd}: {result.PunchUpdated} من البصمة، " +
                $"{result.CoverageCreated} سجل جديد، {result.CoverageUpdated} محدّث (غياب/راحة/إجازة)" +
                (result.ManualSkipped > 0 ? $"، وتخطي {result.ManualSkipped} تعديل يدوي" : "");
            return result;
        }
        catch (Exception ex)
        {
            result.Message = $"حدث خطأ في {date:yyyy/MM/dd}: {UserFacingError.Message(ex)}";
            return result;
        }
    }

    private static (bool Ok, string Message, DateTime From, DateTime To, int DayCount) NormalizeProcessRange(DateTime from, DateTime to)
    {
        var start = from.Date;
        var end = to.Date;
        if (end < start)
            (start, end) = (end, start);
        if (start > DateTime.Today)
            return (false, "الفترة كلها في المستقبل.", start, end, 0);
        if (end > DateTime.Today)
            end = DateTime.Today;
        var days = (end - start).Days + 1;
        if (days > 31)
            return (false, "الحد 31 يوم في المرة الواحدة. قسّم الفترة أو اختار شهر واحد.", start, end, days);
        return (true, "", start, end, days);
    }

    private async Task<List<string>> GetLockedPayrollMonthsAsync(DateTime from, DateTime to, int? employeeId)
    {
        var months = new List<string>();
        for (var cursor = new DateTime(from.Year, from.Month, 1); cursor <= to; cursor = cursor.AddMonths(1))
            months.Add(cursor.ToString("yyyy-MM"));

        var locked = new List<string>();
        foreach (var month in months.Distinct())
        {
            if (await IsPayrollMonthLockedAsync(month, employeeId))
                locked.Add(month);
        }
        return locked;
    }

    private async Task<bool> IsPayrollMonthLockedAsync(string month, int? employeeId)
    {
        var closed = new[] { PayrollPaymentStatuses.Cancelled, PayrollPaymentStatuses.Rejected };
        var payrolls = _db.Payrolls.AsNoTracking().Where(p => p.PayrollMonth == month);
        if (employeeId.HasValue)
            payrolls = payrolls.Where(p => p.EmployeeId == employeeId.Value);

        var hasPayroll = await payrolls.AnyAsync(p => p.PaymentStatus == null || !closed.Contains(p.PaymentStatus));
        if (hasPayroll)
            return true;

        if (employeeId.HasValue)
            return false;

        return await _db.PayrollRuns.AsNoTracking().AnyAsync(r =>
            r.PayrollMonth == month && r.Status != "Cancelled" && r.Status != "Rejected");
    }

    private async Task<(List<(int EmployeeId, int BioEmployeeId, string FullName)> Items, string? Error)> LoadTrackedEmployeesAsync(int? employeeId)
    {
        // ⭐ استبعاد المعفيين من البصمة نهائيًا (IsPermanentlyExempt) من المصدر نفسه:
        // كل مسارات المعالجة التلقائية (يوم واحد/فترة/استيراد) تمر من هنا، فلا يُنشأ
        // للمعفى أي سجل تغطية (غائب/إجازة/راحة) ولا تُعالج له بصمات — نفس القاعدة
        // المطبقة في الكوكبيت وزكي، لكن من الخدمة المشتركة نفسها (F-23).
        var query = _db.Employees.AsNoTracking()
            .Where(e => (e.Status == "نشط" || e.Status == "Active") && e.BioEmployeeId.HasValue
                        && e.IsPermanentlyExempt != true);
        if (employeeId.HasValue)
            query = query.Where(e => e.EmployeeId == employeeId.Value);

        var items = await query
            .Select(e => new { e.EmployeeId, Bio = e.BioEmployeeId!.Value, e.FullName })
            .ToListAsync();

        if (employeeId.HasValue && items.Count == 0)
        {
            var isExempt = await _db.Employees.AsNoTracking()
                .AnyAsync(e => e.EmployeeId == employeeId.Value && e.IsPermanentlyExempt == true);
            if (isExempt)
                return (new(), "الموظف معفى من البصمة نهائيًا — لا تتم معالجة حضور له من البصمة.");

            return (new(), "الموظف غير موجود، أو غير نشط، أو غير مربوط بكود بصمة.");
        }

        return (items.Select(e => (e.EmployeeId, e.Bio, e.FullName)).ToList(), null);
    }

    private async Task<HashSet<int>> GetManualAttendanceIdsAsync(IEnumerable<int> attendanceIds)
    {
        var ids = attendanceIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0)
            return new HashSet<int>();

        var keys = ids.Select(id => id.ToString()).ToList();
        var logged = await _db.AuditLogs.AsNoTracking()
            .Where(a => a.TableName == "Attendance"
                     && a.PrimaryKeyValue != null
                     && keys.Contains(a.PrimaryKeyValue)
                     && (a.ActionType == "Update" || a.ActionType == "Insert"))
            .Select(a => a.PrimaryKeyValue)
            .ToListAsync();

        var manual = new HashSet<int>();
        foreach (var key in logged)
        {
            if (int.TryParse(key, out var id))
                manual.Add(id);
        }
        return manual;
    }

    private sealed class ResolvedCode
    {
        public int? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public int? StoredCode { get; set; }
        public string Status { get; set; } = "Unlinked";
        public bool IsLinked => EmployeeId.HasValue && StoredCode.HasValue
                                && Status is "Linked" or "Suggested";
    }

    // اختيار الفرع والموظف في شاشة الاستيراد يحسم صاحب كود الملف
    // قبل الحفظ فقط. الحفظ نفسه بالطريقة القديمة: جدول البصمة
    // يحمل كود بصمة الموظف وتاريخها ووقتها، بلا جداول أو أعمدة
    // إضافية، ولا تتغير بيانات الموظف من الاستيراد.
    private async Task<(Branch? Branch, Dictionary<int, ResolvedCode> Map)> ResolveCodesAsync(
        List<int> codes, BiometricImportOptionsDto options)
    {
        Branch? branch = null;
        if (options.BranchId.HasValue)
            branch = await _db.Branches.AsNoTracking()
                .FirstOrDefaultAsync(b => b.BranchId == options.BranchId.Value && b.IsActive);

        var linkMap = (options.Links ?? new())
            .GroupBy(l => l.BiometricCode)
            .ToDictionary(g => g.Key, g => g.Last().EmployeeId);
        var linkedEmployeeIds = linkMap.Values.Distinct().ToList();
        var linkedEmployees = await _db.Employees.AsNoTracking()
            .Where(e => linkedEmployeeIds.Contains(e.EmployeeId))
            .Select(e => new { e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId })
            .ToDictionaryAsync(e => e.EmployeeId);
        var codeOwners = (await _db.Employees.AsNoTracking()
                .Where(e => e.BioEmployeeId.HasValue && codes.Contains(e.BioEmployeeId.Value))
                .Select(e => new { e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId })
                .ToListAsync())
                .Select(e => (e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId)).ToList();
        var branchEmployees = branch == null
            ? new List<(int EmployeeId, string FullName, int? BioEmployeeId, int? BranchId)>()
            : codeOwners.Where(e => e.BranchId == branch.BranchId).ToList();

        var map = new Dictionary<int, ResolvedCode>();
        foreach (var code in codes)
        {
            if (branch == null)
            {
                map[code] = new ResolvedCode { Status = "Unlinked" };
                continue;
            }

            if (linkMap.TryGetValue(code, out var linkedId))
            {
                if (!linkedEmployees.TryGetValue(linkedId, out var linked)
                    || !linked.BioEmployeeId.HasValue)
                {
                    map[code] = new ResolvedCode { Status = "Unlinked" };
                    continue;
                }
                if (linked.BranchId.HasValue && linked.BranchId.Value != branch.BranchId)
                {
                    map[code] = new ResolvedCode
                    {
                        EmployeeId = linked.EmployeeId,
                        EmployeeName = linked.FullName,
                        Status = "BranchMismatch"
                    };
                    continue;
                }
                var conflict = branchEmployees.Any(e => e.BioEmployeeId == code && e.EmployeeId != linkedId);
                map[code] = conflict
                    ? new ResolvedCode { Status = "Ambiguous" }
                    : new ResolvedCode
                    {
                        EmployeeId = linked.EmployeeId,
                        EmployeeName = linked.FullName,
                        StoredCode = linked.BioEmployeeId.Value,
                        Status = "Linked"
                    };
                continue;
            }

            var candidates = branchEmployees.Where(e => e.BioEmployeeId == code).ToList();
            if (candidates.Count == 0)
            {
                var owners = codeOwners.Where(e => e.BioEmployeeId == code).ToList();
                if (owners.Count == 1 && !owners[0].BranchId.HasValue)
                    candidates = owners;
            }
            map[code] = candidates.Count switch
            {
                1 => new ResolvedCode
                {
                    EmployeeId = candidates[0].EmployeeId,
                    EmployeeName = candidates[0].FullName,
                    StoredCode = code,
                    Status = "Suggested"
                },
                > 1 => new ResolvedCode { Status = "Ambiguous" },
                _ => new ResolvedCode { Status = "Unlinked" }
            };
        }
        return (branch, map);
    }

    private static string PunchKey(ImportedBiometricRow r)
        => $"{r.BiometricCode}|{r.LogDate:yyyyMMdd}|{r.LogTime:HHmmss}";

    private static string StoredPunchKey(ImportedBiometricRow r, ResolvedCode res)
        => $"{res.StoredCode}|{r.LogDate:yyyyMMdd}|{r.LogTime:HHmmss}";

    private async Task<HashSet<string>> ExistingStoredPunchKeysAsync(
        List<ImportedBiometricRow> rows, Dictionary<int, ResolvedCode> resolved)
    {
        var linkedRows = rows.Where(r => resolved[r.BiometricCode].IsLinked).ToList();
        if (!linkedRows.Any()) return new HashSet<string>();
        var storedCodes = linkedRows
            .Select(r => resolved[r.BiometricCode].StoredCode!.Value).Distinct().ToList();
        var min = linkedRows.Min(r => r.LogDate.Date);
        var max = linkedRows.Max(r => r.LogDate.Date);
        var existing = await _db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate >= min && b.LogDate <= max
                        && storedCodes.Contains(b.BiometricCode))
            .Select(b => new { b.BiometricCode, Date = b.LogDate.Date, b.LogTime })
            .ToListAsync();
        return existing
            .Select(x => $"{x.BiometricCode}|{x.Date:yyyyMMdd}|{x.LogTime:HHmmss}")
            .ToHashSet();
    }

    private async Task<string?> PrepareImportSelectionAsync(BiometricImportOptionsDto options)
    {
        if (!options.SelectedEmployeeId.HasValue)
            return null;
        var employee = await _db.Employees.AsNoTracking()
            .Where(e => e.EmployeeId == options.SelectedEmployeeId.Value)
            .Select(e => new { e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId })
            .FirstOrDefaultAsync();
        if (employee == null)
            return "الموظف المحدد غير موجود.";
        if (!employee.BioEmployeeId.HasValue)
            return "الموظف المحدد غير مربوط بكود بصمة.";
        if (options.BranchId.HasValue
            && employee.BranchId.HasValue
            && employee.BranchId.Value != options.BranchId.Value)
            return "الموظف المحدد لا ينتمي إلى فرع الملف المختار.";
        if (options.SpecificBiometricCode.HasValue
            && options.SpecificBiometricCode.Value != employee.BioEmployeeId.Value)
            return "كود البصمة المختار لا يخص الموظف المحدد.";
        options.SpecificBiometricCode ??= employee.BioEmployeeId.Value;
        options.Links ??= new List<BiometricCodeLinkDto>();
        options.Links.RemoveAll(l => l.BiometricCode == employee.BioEmployeeId.Value);
        options.Links.Add(new BiometricCodeLinkDto
        {
            BiometricCode = employee.BioEmployeeId.Value,
            EmployeeId = employee.EmployeeId
        });
        return null;
    }

    public async Task<BiometricImportPreviewDto> PreviewBiometricImportAsync(
        Stream fileStream, string fileName, BiometricImportOptionsDto options)
    {
        var preview = new BiometricImportPreviewDto();
        try
        {
            if (IsInvalidDateRange(options))
            {
                preview.Warnings.Add("تاريخ البداية بعد تاريخ النهاية؛ صحّح الفترة أولًا.");
                return preview;
            }
            var selectionError = await PrepareImportSelectionAsync(options);
            if (selectionError != null)
            {
                preview.Warnings.Add(selectionError);
                return preview;
            }
            var parsed = await ParseBiometricImportRowsAsync(fileStream, fileName, options);
            preview.TotalRows = parsed.Rows.Count + parsed.ExcludedByDateRows + parsed.Errors.Count;
            preview.ValidRows = parsed.Rows.Count;
            preview.ExcludedByDateRows = parsed.ExcludedByDateRows;
            preview.FileFromDate = parsed.FileFromDate;
            preview.FileToDate = parsed.FileToDate;
            preview.ParseErrorCount = parsed.Errors.Count;
            preview.Errors = parsed.Errors.Take(20).ToList();
            if (parsed.ExcludedByDateRows > 0)
                preview.Warnings.Add($"استُبعدت {parsed.ExcludedByDateRows} بصمة خارج الفترة المختارة؛ لن تُستورد ولن تُعالج.");

            var unique = parsed.Rows.GroupBy(PunchKey).Select(g => g.First()).ToList();
            preview.DuplicateInFile = parsed.Rows.Count - unique.Count;
            if (!unique.Any())
            {
                preview.Warnings.Add(parsed.ExcludedByDateRows > 0
                    ? "لا توجد بصمات داخل الفترة المختارة."
                    : "لا توجد بصمات صالحة في الملف.");
                return preview;
            }
            preview.FromDate = unique.Min(r => r.LogDate.Date);
            preview.ToDate = unique.Max(r => r.LogDate.Date);

            var codes = unique.Select(r => r.BiometricCode).Distinct().ToList();
            var (branch, resolved) = await ResolveCodesAsync(codes, options);
            if (!options.BranchId.HasValue)
                preview.Warnings.Add("اختر فرع الملف أولًا لحسم صاحب كل كود داخل الفرع.");
            else if (branch == null)
                preview.Warnings.Add("الفرع المختار غير موجود أو غير نشط.");

            var existing = await ExistingStoredPunchKeysAsync(unique, resolved);
            var linkedUnique = unique.Where(r => resolved[r.BiometricCode].IsLinked).ToList();
            preview.AlreadyExisting = linkedUnique.Count(
                r => existing.Contains(StoredPunchKey(r, resolved[r.BiometricCode])));
            preview.NewRows = linkedUnique.Count - preview.AlreadyExisting;

            foreach (var group in unique.GroupBy(r => r.BiometricCode).OrderBy(g => g.Key))
            {
                var res = resolved[group.Key];
                preview.Codes.Add(new BiometricImportPreviewCodeDto
                {
                    BiometricCode = group.Key,
                    Count = group.Count(),
                    EmployeeId = res.EmployeeId,
                    EmployeeName = res.EmployeeName,
                    Status = res.Status,
                    FirstPunch = group.Min(r => r.LogDate.Date + r.LogTime.ToTimeSpan()),
                    LastPunch = group.Max(r => r.LogDate.Date + r.LogTime.ToTimeSpan())
                });
                if (res.IsLinked) preview.LinkedRows += group.Count();
                else if (res.Status is "Ambiguous" or "BranchMismatch") preview.AmbiguousRows += group.Count();
                else preview.UnlinkedRows += group.Count();
            }
            var linkedDays = linkedUnique
                .GroupBy(r => (resolved[r.BiometricCode].EmployeeId!.Value, r.LogDate.Date))
                .ToList();
            preview.LinkedEmployeeCount = linkedDays
                .Select(g => g.Key.Item1).Distinct().Count();
            preview.EmployeeDayCount = linkedDays.Count;
            preview.MultiPunchDayCount = linkedDays.Count(g => g.Count() > 1);
            preview.SinglePunchDayCount = linkedDays.Count(g => g.Count() == 1);
            if (preview.UnlinkedRows > 0)
                preview.Warnings.Add($"يوجد {preview.UnlinkedRows} بصمة بأكواد غير مرتبطة بموظف في هذا الفرع؛ اربط كل كود بموظفه من المعاينة، وغير المرتبط لن يُستورد.");
            if (preview.AmbiguousRows > 0)
                preview.Warnings.Add("يوجد كود يحتاج حسمًا داخل الفرع؛ اختر الموظف الصحيح من موظفي هذا الفرع قبل الاستيراد، وغير المحسوم لن يُستورد.");
        }
        catch (Exception)
        {
            preview.Errors.Add("تعذرت معاينة ملف البصمة حاليًا. تواصل مع مدير النظام.");
            preview.ParseErrorCount++;
        }
        return preview;
    }

    public async Task<BiometricImportResultDto> ImportBiometricLogsAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options, string currentUserName)
    {
        var result = new BiometricImportResultDto();
        try
        {
            if (!options.BranchId.HasValue)
            {
                result.Errors.Add("اختر فرع الملف قبل الاستيراد.");
                result.ErrorCount++;
                return result;
            }
            if (IsInvalidDateRange(options))
            {
                result.Errors.Add("تاريخ البداية بعد تاريخ النهاية؛ صحّح الفترة أولًا.");
                result.ErrorCount++;
                return result;
            }
            var selectionError = await PrepareImportSelectionAsync(options);
            if (selectionError != null)
            {
                result.Errors.Add(selectionError);
                result.ErrorCount++;
                return result;
            }

            var parsed = await ParseBiometricImportRowsAsync(fileStream, fileName, options);
            result.TotalRows = parsed.Rows.Count + parsed.ExcludedByDateRows + parsed.Errors.Count;
            result.ExcludedByDateRows = parsed.ExcludedByDateRows;
            result.SkippedCount += parsed.ExcludedByDateRows;
            if (parsed.ExcludedByDateRows > 0)
                result.Warnings.Add($"استُبعدت {parsed.ExcludedByDateRows} بصمة خارج الفترة المختارة؛ لم تُستورد ولم تُعالج.");
            result.Errors.AddRange(parsed.Errors.Take(20));
            result.ErrorCount += parsed.Errors.Count;
            if (!parsed.Rows.Any())
            {
                result.Warnings.Add(parsed.ExcludedByDateRows > 0
                    ? "لا توجد بصمات داخل الفترة المختارة."
                    : "لم يتم العثور على أي بصمات صالحة داخل الملف.");
                return result;
            }

            var uniqueRows = parsed.Rows.GroupBy(PunchKey).Select(g => g.First()).ToList();
            result.SkippedCount += parsed.Rows.Count - uniqueRows.Count;
            if (parsed.Rows.Count != uniqueRows.Count)
                result.Warnings.Add("تم تجاهل بصمات مكررة داخل الملف نفسه.");

            var codes = uniqueRows.Select(x => x.BiometricCode).Distinct().ToList();
            var (branch, resolved) = await ResolveCodesAsync(codes, options);
            if (branch == null)
            {
                result.Errors.Add("الفرع المختار غير موجود أو غير نشط.");
                result.ErrorCount++;
                return result;
            }

            var existingSet = await ExistingStoredPunchKeysAsync(uniqueRows, resolved);
            var toInsert = new List<BiometricLog>();
            var unlinkedCodes = new List<int>();
            foreach (var row in uniqueRows)
            {
                var res = resolved[row.BiometricCode];
                if (!res.IsLinked)
                {
                    result.SkippedCount++;
                    result.ErrorCount++;
                    if (!unlinkedCodes.Contains(row.BiometricCode))
                        unlinkedCodes.Add(row.BiometricCode);
                    continue;
                }
                var key = StoredPunchKey(row, res);
                if (existingSet.Contains(key))
                {
                    result.SkippedCount++;
                    continue;
                }
                existingSet.Add(key);
                toInsert.Add(new BiometricLog
                {
                    BiometricCode = res.StoredCode!.Value,
                    LogDate = row.LogDate.Date,
                    LogTime = row.LogTime
                });
            }
            if (unlinkedCodes.Any())
                result.Warnings.Add($"لم تُستورد بصمات الأكواد غير المرتبطة أو غير المحسومة في هذا الفرع: {string.Join("، ", unlinkedCodes)}.");

            if (toInsert.Any())
            {
                _db.BiometricLogs.AddRange(toInsert);
                await _db.SaveChangesAsync();
            }
            result.ImportedCount = toInsert.Count;
            result.ImportedDates = toInsert.Select(x => x.LogDate.Date).Distinct().OrderBy(x => x).ToList();

            // مراجعة ما بعد الاستيراد تظهر دائمًا قبل مغادرة الصفحة،
            // موظفًا موظفًا ويومًا يومًا، حتى لو كانت البصمات موجودة
            // قبلًا. الاستيراد وحده لا يحدّث الحضور؛ التحديث بتطبيق
            // صريح، أو تلقائيًا لأيام البصمة الواحدة فقط إن فعّلها.
            var linkedRows = uniqueRows.Where(r => resolved[r.BiometricCode].IsLinked).ToList();
            if (linkedRows.Any())
            {
                var scope = new BiometricProcessingScopeDto
                {
                    BranchId = branch.BranchId,
                    EmployeeId = options.SelectedEmployeeId,
                    RestrictToEmployeeIds = true,
                    EmployeeIds = linkedRows
                        .Select(r => resolved[r.BiometricCode].EmployeeId!.Value)
                        .Distinct().ToList(),
                    DateFrom = linkedRows.Min(r => r.LogDate.Date),
                    DateTo = linkedRows.Max(r => r.LogDate.Date),
                    GenerateDailyCoverage = options.ProcessAfterImport && options.GenerateDailyCoverage,
                    ExcludedBiometricCodes = unlinkedCodes,
                    CoverageDates = linkedRows.Select(r => r.LogDate.Date).Distinct().ToList()
                };
                result.ProcessingScope = scope;
                result.ProcessingReview = await GetBiometricProcessingReviewAsync(scope);
                result.DeferredMultiPunchDayCount = result.ProcessingReview.Days
                    .Count(d => d.HasMultiplePunches && d.IsPending);

                if (options.ProcessAfterImport)
                {
                    var singleChoices = result.ProcessingReview.Days
                        .Where(d => d.Punches.Count == 1 && d.IsPending && !d.IsManual)
                        .Select(d => new BiometricPunchChoiceDto
                        {
                            EmployeeId = d.EmployeeId,
                            Date = d.Date,
                            CheckInLogId = d.SelectedCheckInLogId,
                            CheckOutLogId = null
                        }).ToList();
                    if (singleChoices.Any() || scope.GenerateDailyCoverage)
                    {
                        var applied = await ApplyBiometricProcessingAsync(
                            new BiometricProcessingApplyRequestDto
                            {
                                Scope = scope,
                                Choices = singleChoices,
                                IncludeManual = false,
                                PayrollConfirmed = false
                            }, currentUserName);
                        result.ProcessingMessage = applied.Message;
                        result.AutoProcessedDayCount = applied.PunchUpdated;
                        if (applied.Review != null)
                            result.ProcessingReview = applied.Review;
                        result.DeferredMultiPunchDayCount = result.ProcessingReview.Days
                            .Count(d => d.HasMultiplePunches && d.IsPending);
                        if (!applied.Success)
                            result.Warnings.Add(applied.Message);
                    }
                }
            }

            await _audit.LogAsync("BiometricLog", "Import", fileName, null,
                new
                {
                    fileName,
                    BranchId = branch.BranchId,
                    result.TotalRows,
                    result.ImportedCount,
                    result.SkippedCount,
                    result.ErrorCount,
                    options.ProcessAfterImport,
                    options.GenerateDailyCoverage,
                    options.SpecificBiometricCode,
                    options.SelectedEmployeeId,
                    options.DateFrom,
                    options.DateTo,
                    result.ExcludedByDateRows
                },
                currentUserName);
        }
        catch (Exception)
        {
            result.Errors.Add("تعذر استيراد ملف البصمة حاليًا. تواصل مع مدير النظام.");
            result.ErrorCount++;
        }
        return result;
    }

    public async Task<byte[]> GetBiometricImportTemplateAsync()
    {
        await Task.CompletedTask;

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("BiometricImport");
        ws.RightToLeft = true;

        ws.Cell(1, 1).Value = "BiometricCode";
        ws.Cell(1, 2).Value = "LogDate";
        ws.Cell(1, 3).Value = "LogTime";

        ws.Cell(2, 1).Value = 101;
        ws.Cell(2, 2).Value = DateTime.Today.ToString("yyyy/MM/dd");
        ws.Cell(2, 3).Value = "08:55:00";
        ws.Cell(3, 1).Value = 101;
        ws.Cell(3, 2).Value = DateTime.Today.ToString("yyyy/MM/dd");
        ws.Cell(3, 3).Value = "17:04:00";

        ws.Row(1).Style.Font.Bold = true;
        ws.Row(1).Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x23, 0x7E);
        ws.Row(1).Style.Font.FontColor = XLColor.White;
        ws.Columns().AdjustToContents();

        var help = workbook.Worksheets.Add("Instructions");
        help.RightToLeft = true;
        help.Cell(1, 1).Value = "تعليمات استيراد البصمة";
        help.Cell(1, 1).Style.Font.Bold = true;
        help.Cell(3, 1).Value = "1) الأعمدة الافتراضية: BiometricCode, LogDate, LogTime";
        help.Cell(4, 1).Value = "2) يمكن أيضًا استخدام عمود واحد باسم DateTime أو Timestamp";
        help.Cell(5, 1).Value = "3) إذا كان الملف لموظف واحد فقط يمكنك تحديد كود البصمة من الشاشة";
        help.Cell(6, 1).Value = "4) لو فعلت خيار إنشاء تغطية يومية سيقوم النظام بإنشاء غياب/راحة/إجازة لباقي الموظفين في نفس اليوم";
        help.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ════════════════════════════════════════════════════════════
    //  بصمتي الشخصية
    // ════════════════════════════════════════════════════════════
    // ════════════════════════════════════════════════════════════
    //  بيانات الموظف المرتبط بالمستخدم الحالي (لصفحة طلباتي)
    // ════════════════════════════════════════════════════════════
    public async Task<(int EmployeeId, string FullName)?> GetMyEmployeeInfoAsync(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return null;

        var appUser = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == userName);

        if (appUser?.EmployeeId == null)
            return null;

        var emp = await _db.Employees.AsNoTracking()
            .Where(e => e.EmployeeId == appUser.EmployeeId.Value)
            .Select(e => new { e.EmployeeId, e.FullName })
            .FirstOrDefaultAsync();

        if (emp == null)
            return null;

        return (emp.EmployeeId, emp.FullName);
    }

    public async Task<List<AttendanceListDto>> GetMyAttendanceAsync(string userName, DateTime? month = null)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return new List<AttendanceListDto>();

        // جلب الموظف من اليوزر
        var appUser = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == userName);

        if (appUser?.EmployeeId == null)
            return new List<AttendanceListDto>();

        var employee = await _db.Employees.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeId == appUser.EmployeeId.Value);

        if (employee?.BioEmployeeId == null)
            return new List<AttendanceListDto>();

        var targetMonth = month ?? DateTime.Today;
        var startDate = new DateTime(targetMonth.Year, targetMonth.Month, 1);
        var endDate = startDate.AddMonths(1).AddDays(-1);

        var items = await _db.Attendances.AsNoTracking()
            .Where(a => a.BiometricCode == employee.BioEmployeeId.Value &&
                        a.LogDate >= startDate &&
                        a.LogDate <= endDate)
            .OrderByDescending(a => a.LogDate)
            .Select(a => new AttendanceListDto
            {
                AttendanceId = a.AttendanceId,
                BiometricCode = a.BiometricCode,
                EmployeeId = employee.EmployeeId,
                EmployeeName = employee.FullName,
                Department = employee.Department,
                LogDate = a.LogDate,
                TimeIn = a.TimeIn,
                TimeOut = a.TimeOut,
                Status = a.Status,
                TotalHours = a.TotalHours,
                LateMinutes = a.LateMinutes,
                EarlyLeaveMinutes = a.EarlyLeaveMinutes,
                PenaltyHours = a.PenaltyHours
            })
            .ToListAsync();

        return items;
    }

    // ════════════════════════════════════════════════════════════
    //  إحصائياتي الشخصية
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceStatisticsDto> GetMyStatisticsAsync(string userName, DateTime? month = null)
    {
        var myAttendance = await GetMyAttendanceAsync(userName, month);

        if (!myAttendance.Any())
            return new AttendanceStatisticsDto();

        var workingRecords = myAttendance.Where(a => a.IsWorkingDayRecord).ToList();

        return new AttendanceStatisticsDto
        {
            TotalRecords = myAttendance.Count,
            PresentCount = workingRecords.Count(a => a.IsPresent),
            AbsentCount = workingRecords.Count(a => a.IsAbsent),
            LateCount = workingRecords.Count(a => a.IsLate),
            EarlyLeaveCount = workingRecords.Count(a => a.HasEarlyLeave),
            TotalHours = workingRecords.Sum(a => a.TotalHours ?? 0),
            AverageHours = workingRecords.Where(a => a.TotalHours > 0).Any()
                ? Math.Round(workingRecords.Where(a => a.TotalHours > 0).Average(a => a.TotalHours ?? 0), 1)
                : 0,
            TotalLateMinutes = workingRecords.Sum(a => a.LateMinutes ?? 0),
            TotalPenaltyHours = workingRecords.Sum(a => a.PenaltyHours ?? 0)
        };
    }

    // ════════════════════════════════════════════════════════════
    //  Helper Methods
    // ════════════════════════════════════════════════════════════
    private sealed class ImportedBiometricRow
    {
        public int BiometricCode { get; set; }
        public DateTime LogDate { get; set; }
        public TimeOnly LogTime { get; set; }
    }

    private sealed class ParsedImport
    {
        public List<ImportedBiometricRow> Rows { get; set; } = new();
        public List<string> Errors { get; set; } = new();
        public int ExcludedByDateRows { get; set; }
        public DateTime? FileFromDate { get; set; }
        public DateTime? FileToDate { get; set; }
    }

    private async Task<ParsedImport> ParseBiometricImportRowsAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options)
    {
        var extension = Path.GetExtension(fileName)?.ToLowerInvariant();
        var parsed = extension switch
        {
            ".xlsx" or ".xls" => await ParseBiometricRowsFromExcelAsync(fileStream, options),
            ".csv" or ".txt" or ".dat" => await ParseBiometricRowsFromDelimitedAsync(fileStream, options),
            _ => throw new Exception("نوع الملف غير مدعوم. استخدم ملف البصمة dat أو xlsx أو csv أو txt")
        };
        if (parsed.Rows.Any())
        {
            parsed.FileFromDate = parsed.Rows.Min(r => r.LogDate.Date);
            parsed.FileToDate = parsed.Rows.Max(r => r.LogDate.Date);
        }
        // فلتر الفترة داخل الملف: المعاينة والاستيراد يريان الصفوف نفسها،
        // وما خارج الفترة لا يُحفظ ولا يُعالج.
        var from = options.DateFrom?.Date;
        var to = options.DateTo?.Date;
        if (from.HasValue || to.HasValue)
        {
            var kept = parsed.Rows
                .Where(r => (!from.HasValue || r.LogDate.Date >= from.Value)
                            && (!to.HasValue || r.LogDate.Date <= to.Value))
                .ToList();
            parsed.ExcludedByDateRows = parsed.Rows.Count - kept.Count;
            parsed.Rows = kept;
        }
        return parsed;
    }

    private static bool IsInvalidDateRange(BiometricImportOptionsDto options)
        => options.DateFrom.HasValue && options.DateTo.HasValue
           && options.DateFrom.Value.Date > options.DateTo.Value.Date;

    private async Task<ParsedImport> ParseBiometricRowsFromDelimitedAsync(Stream fileStream, BiometricImportOptionsDto options)
    {
        using var reader = new StreamReader(fileStream, leaveOpen: true);
        var text = await reader.ReadToEndAsync();
        if (fileStream.CanSeek) fileStream.Position = 0;
        var result = new ParsedImport();
        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var firstNonEmpty = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
        if (firstNonEmpty == null) return result;

        var separators = new[] { '\t', ',', ';', '|' };
        var separator = separators.OrderByDescending(s => firstNonEmpty.Count(c => c == s)).First();
        if (firstNonEmpty.Count(c => c == separator) == 0) separator = '\t';

        var headerCells = firstNonEmpty.Split(separator).Select(x => x.Trim()).ToList();
        var hasHeader = headerCells.Any(c => c.Equals("BiometricCode", StringComparison.OrdinalIgnoreCase)
                                          || c.Equals("Code", StringComparison.OrdinalIgnoreCase)
                                          || c.Equals("DateTime", StringComparison.OrdinalIgnoreCase)
                                          || c.Equals("LogDate", StringComparison.OrdinalIgnoreCase));
        var codeIndex = hasHeader ? FindColumnIndex(headerCells, "BiometricCode", "Code", "EmployeeCode", "UserId") : 0;
        var dateIndex = hasHeader ? FindColumnIndex(headerCells, "LogDate", "Date") : 1;
        var timeIndex = hasHeader ? FindColumnIndex(headerCells, "LogTime", "Time") : 2;
        var dateTimeIndex = hasHeader ? FindColumnIndex(headerCells, "DateTime", "Timestamp", "LogDateTime") : -1;

        var skippedHeader = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            if (hasHeader && !skippedHeader) { skippedHeader = true; continue; }
            var cells = lines[i].Split(separator).Select(x => x.Trim()).ToArray();
            var row = TryParseImportedRow(cells, codeIndex, dateIndex, timeIndex, dateTimeIndex, options);
            if (row != null) result.Rows.Add(row);
            else if (!options.SpecificBiometricCode.HasValue
                     || (cells.Length > 0 && int.TryParse(cells[0], out var c) && c == options.SpecificBiometricCode.Value))
                result.Errors.Add($"سطر {i + 1}: تعذر قراءة البصمة ({lines[i].Trim()})");
        }
        return result;
    }

    private async Task<ParsedImport> ParseBiometricRowsFromExcelAsync(Stream fileStream, BiometricImportOptionsDto options)
    {
        await Task.CompletedTask;
        using var workbook = new XLWorkbook(fileStream);
        var ws = workbook.Worksheet(1);
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 1;
        var result = new ParsedImport();
        if (lastRow < 1) return result;

        var firstRowCells = Enumerable.Range(1, lastCol).Select(c => ws.Cell(1, c).GetString().Trim()).ToList();
        var hasHeader = firstRowCells.Any(c => c.Equals("BiometricCode", StringComparison.OrdinalIgnoreCase)
                                            || c.Equals("Code", StringComparison.OrdinalIgnoreCase)
                                            || c.Equals("DateTime", StringComparison.OrdinalIgnoreCase)
                                            || c.Equals("LogDate", StringComparison.OrdinalIgnoreCase));
        int startRow = hasHeader ? 2 : 1;
        var codeIndex = hasHeader ? FindColumnIndex(firstRowCells, "BiometricCode", "Code", "EmployeeCode", "UserId") : 0;
        var dateIndex = hasHeader ? FindColumnIndex(firstRowCells, "LogDate", "Date") : 1;
        var timeIndex = hasHeader ? FindColumnIndex(firstRowCells, "LogTime", "Time") : 2;
        var dateTimeIndex = hasHeader ? FindColumnIndex(firstRowCells, "DateTime", "Timestamp", "LogDateTime") : -1;

        for (int rowNumber = startRow; rowNumber <= lastRow; rowNumber++)
        {
            var cells = Enumerable.Range(1, lastCol).Select(c => ws.Cell(rowNumber, c).GetFormattedString().Trim()).ToArray();
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            var row = TryParseImportedRow(cells, codeIndex, dateIndex, timeIndex, dateTimeIndex, options);
            if (row != null) result.Rows.Add(row);
            else result.Errors.Add($"صف {rowNumber}: تعذر قراءة البصمة.");
        }
        if (fileStream.CanSeek) fileStream.Position = 0;
        return result;
    }

    private static int FindColumnIndex(IReadOnlyList<string> headers, params string[] aliases)
    {
        for (int i = 0; i < headers.Count; i++)
        {
            if (aliases.Any(a => headers[i].Equals(a, StringComparison.OrdinalIgnoreCase)))
                return i;
        }
        return -1;
    }

    private static ImportedBiometricRow? TryParseImportedRow(string[] cells, int codeIndex, int dateIndex, int timeIndex, int dateTimeIndex, BiometricImportOptionsDto options)
    {
        if (cells.Length == 0) return null;
        int biometricCode;
        if (codeIndex >= 0 && codeIndex < cells.Length && int.TryParse(cells[codeIndex], out var parsedCode))
            biometricCode = parsedCode;
        else if (options.SpecificBiometricCode.HasValue)
            biometricCode = options.SpecificBiometricCode.Value;
        else
            return null;

        if (options.SpecificBiometricCode.HasValue && biometricCode != options.SpecificBiometricCode.Value)
            return null;

        DateTime logDate;
        TimeOnly logTime;
        // ملف جهاز البصمة attlog.dat بلا عنوان: الكود ثم التاريخ والوقت معًا ثم قيم الجهاز
        var combinedIndex = dateTimeIndex >= 0 ? dateTimeIndex : dateIndex;
        if (combinedIndex >= 0 && combinedIndex < cells.Length
            && cells[combinedIndex].Contains(':')
            && DateTime.TryParse(cells[combinedIndex],
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var combined))
        {
            logDate = combined.Date;
            logTime = TimeOnly.FromDateTime(combined);
        }
        else
        {
            var actualDateIndex = dateIndex;
            var actualTimeIndex = timeIndex;
            if (options.SpecificBiometricCode.HasValue && cells.Length == 2)
            {
                actualDateIndex = 0;
                actualTimeIndex = 1;
            }
            if (actualDateIndex < 0 || actualDateIndex >= cells.Length
                || !DateTime.TryParse(cells[actualDateIndex], out var dateValue))
                return null;
            if (actualTimeIndex < 0 || actualTimeIndex >= cells.Length)
                return null;
            if (!TimeOnly.TryParse(cells[actualTimeIndex], out var timeValue))
            {
                if (TimeSpan.TryParse(cells[actualTimeIndex], out var timeSpanValue))
                    timeValue = TimeOnly.FromTimeSpan(timeSpanValue);
                else
                    return null;
            }
            logDate = dateValue.Date;
            logTime = timeValue;
        }
        return new ImportedBiometricRow
        {
            BiometricCode = biometricCode,
            LogDate = logDate,
            LogTime = logTime
        };
    }



    // ════════════════════════════════════════════════════════════
    //  وردية الموظف لحساب التأخير والانصراف المبكر
    //  الوردية مرتبطة بالموظف برقمه (EmployeeId). البحث بكود
    //  البصمة وحده كان يلتقط وردية موظف آخر عند تكرار الكود بين
    //  فرعين، أو لا يجد الوردية إن كان كودها فارغًا/قديمًا أو
    //  تاريخ سريانها بعد يوم البصمة، فيفترض بداية 8 صباحًا ويحسب
    //  تأخيرًا على موظف ورديته العاشرة وبصم قبلها.
    // ════════════════════════════════════════════════════════════
    private sealed record ShiftWindow(TimeOnly Start, TimeOnly End, byte? OffDay1, byte? OffDay2);

    private static ShiftWindow? PickShiftWindow(IEnumerable<EmployeeShift> shifts, DateTime date)
    {
        var day = date.Date;
        var list = shifts.ToList();
        // السارية في اليوم أولًا (بالتاريخ فقط، لا بساعة إنشاء الصف)،
        // ثم آخر وردية بدأت قبله، ثم أول وردية تبدأ بعده: وردية
        // سُجلت اليوم لموظف بصماته في أول الشهر هي ورديته، ولا
        // يصح استبدالها ببداية ثابتة مخترعة.
        var picked = list
                .Where(s => s.EffectiveFrom.Date <= day
                            && (s.EffectiveTo == null || s.EffectiveTo.Value.Date >= day))
                .OrderByDescending(s => s.EffectiveFrom.Date)
                .ThenByDescending(s => s.EmployeeShiftId)
                .FirstOrDefault()
            ?? list
                .Where(s => s.EffectiveFrom.Date <= day)
                .OrderByDescending(s => s.EffectiveFrom.Date)
                .ThenByDescending(s => s.EmployeeShiftId)
                .FirstOrDefault()
            ?? list
                .OrderBy(s => s.EffectiveFrom.Date)
                .ThenBy(s => s.EmployeeShiftId)
                .FirstOrDefault();
        return picked == null
            ? null
            : new ShiftWindow(picked.StartTime, picked.EndTime, picked.OffDay1, picked.OffDay2);
    }

    private async Task<Dictionary<int, List<EmployeeShift>>> LoadShiftsByEmployeeAsync(
        IEnumerable<int> employeeIds)
    {
        var ids = employeeIds.Distinct().ToList();
        if (ids.Count == 0) return new();
        var shifts = await _db.EmployeeShifts.AsNoTracking()
            .Where(s => ids.Contains(s.EmployeeId))
            .ToListAsync();
        return shifts.GroupBy(s => s.EmployeeId)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    private async Task<Dictionary<int, ShiftWindow>> LoadShiftWindowsByEmployeeAsync(
        IEnumerable<int> employeeIds, DateTime date)
    {
        var byEmployee = await LoadShiftsByEmployeeAsync(employeeIds);
        var result = new Dictionary<int, ShiftWindow>();
        foreach (var (employeeId, shifts) in byEmployee)
        {
            var window = PickShiftWindow(shifts, date);
            if (window != null) result[employeeId] = window;
        }
        return result;
    }

    private async Task<ShiftWindow?> ResolveShiftWindowForCodeAsync(int biometricCode, DateTime date)
    {
        var ownerIds = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId == biometricCode)
            .Select(e => e.EmployeeId)
            .ToListAsync();
        if (ownerIds.Count == 0)
        {
            // كود بلا موظف حالي: صفوف وردية تحمل الكود ولا تخص إلا
            // موظفًا واحدًا يمكن نسبتها إليه، غير ذلك غامض.
            var codeShifts = await _db.EmployeeShifts.AsNoTracking()
                .Where(s => s.BiometricCode == biometricCode)
                .ToListAsync();
            return codeShifts.Select(s => s.EmployeeId).Distinct().Count() == 1
                ? PickShiftWindow(codeShifts, date)
                : null;
        }
        var windows = await LoadShiftWindowsByEmployeeAsync(ownerIds, date);
        var resolved = ownerIds
            .Select(id => windows.TryGetValue(id, out var w) ? w : null)
            .ToList();
        // كود مكرر: لا ننسب وردية أحدهم للآخر؛ لا تأخير إلا إن
        // اتفقت ورديات أصحاب الكود جميعًا.
        return resolved.All(w => w != null) && resolved.Distinct().Count() == 1
            ? resolved[0]
            : null;
    }

    public async Task<(TimeOnly? Start, TimeOnly? End)> GetEmployeeShiftWindowAsync(
        int employeeId, DateTime date)
    {
        var windows = await LoadShiftWindowsByEmployeeAsync(new[] { employeeId }, date);
        return windows.TryGetValue(employeeId, out var window)
            ? (window.Start, window.End)
            : (null, null);
    }

    private static void ApplyAttendanceEditValues(Attendance attendance, AttendanceEditDto dto, ShiftWindow? shiftWindow)
    {
        var status = dto.Status ?? AttendanceStatus.Present;
        attendance.Status = status;
        attendance.TimeIn = dto.TimeIn;
        attendance.TimeOut = dto.TimeOut;

        if (status == AttendanceStatus.Absent || status == AttendanceStatus.Holiday || status == AttendanceStatus.OffDay || status == AttendanceStatus.Weekend)
        {
            attendance.TimeIn = null;
            attendance.TimeOut = null;
            attendance.TotalHours = null;
            attendance.LateMinutes = 0;
            attendance.EarlyLeaveMinutes = 0;
            attendance.PenaltyHours = 0;
            return;
        }

        attendance.TotalHours = null;
        attendance.LateMinutes = 0;
        attendance.EarlyLeaveMinutes = 0;
        attendance.PenaltyHours = 0;

        if (attendance.TimeIn.HasValue && shiftWindow != null)
        {
            attendance.LateMinutes = attendance.TimeIn.Value > shiftWindow.Start
                ? (int)(attendance.TimeIn.Value - shiftWindow.Start).TotalMinutes
                : 0;
        }

        if (attendance.TimeIn.HasValue && attendance.TimeOut.HasValue)
        {
            var duration = attendance.TimeOut.Value.ToTimeSpan() - attendance.TimeIn.Value.ToTimeSpan();
            if (duration < TimeSpan.Zero) duration += TimeSpan.FromHours(24);
            attendance.TotalHours = (decimal)duration.TotalHours;

            attendance.EarlyLeaveMinutes = shiftWindow != null && attendance.TimeOut.Value < shiftWindow.End
                ? (int)(shiftWindow.End - attendance.TimeOut.Value).TotalMinutes
                : 0;
        }

        if (status == AttendanceStatus.Present || status == AttendanceStatus.Late)
            attendance.Status = attendance.LateMinutes > 0 ? AttendanceStatus.Late : AttendanceStatus.Present;
    }

    private async Task FillEmployeeData(List<AttendanceListDto> items)
    {
        var biometricCodes = items.Select(i => i.BiometricCode).Distinct().ToList();
        
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId.HasValue && biometricCodes.Contains(e.BioEmployeeId.Value))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department })
            .ToListAsync();

        foreach (var item in items)
        {
            var emp = employees.FirstOrDefault(e => e.BioEmployeeId == item.BiometricCode);
            item.EmployeeId = emp?.EmployeeId;
            item.EmployeeName = emp?.FullName ?? $"كود: {item.BiometricCode}";
            item.Department = emp?.Department;
        }
    }

    private static bool IsPresentAttendanceRecord(Attendance attendance)
    {
        return attendance.TimeIn != null
            || attendance.Status == AttendanceStatus.Present
            || attendance.Status == AttendanceStatus.Late
            || attendance.Status == AttendanceStatus.Errand
            || attendance.Status == AttendanceStatus.EarlyLeave;
    }

    private static bool IsAbsentAttendanceRecord(Attendance attendance)
    {
        return attendance.Status == AttendanceStatus.Absent;
    }

    private static bool IsWorkingAttendanceRecord(Attendance attendance)
    {
        return attendance.Status != AttendanceStatus.OffDay
            && attendance.Status != AttendanceStatus.Weekend
            && attendance.Status != AttendanceStatus.Holiday;
    }

    private static bool IsEmployeeOffDay(DateTime date, byte? offDay1, byte? offDay2)
    {
        var offDays = new List<DayOfWeek>();
        if (offDay1.HasValue) offDays.Add((DayOfWeek)offDay1.Value);
        if (offDay2.HasValue) offDays.Add((DayOfWeek)offDay2.Value);

        if (!offDays.Any())
            offDays.AddRange(new[] { DayOfWeek.Friday, DayOfWeek.Saturday });

        return offDays.Contains(date.DayOfWeek);
    }

    private int GetWorkingDays(DateTime from, DateTime to, bool includeWeekends)
    {
        // Fallback عام للشاشات التي لا تعتمد على شيفت موظف بعينه
        var holidayDates = _db.Calendars.AsNoTracking()
            .Where(c => c.CalendarDate >= from.Date && c.CalendarDate <= to.Date && c.IsHoliday == true)
            .Select(c => c.CalendarDate.Date)
            .ToList();
        var holidaySet = holidayDates.ToHashSet();

        int count = 0;
        for (var date = from.Date; date <= to.Date; date = date.AddDays(1))
        {
            var isWeekend = date.DayOfWeek == DayOfWeek.Friday || date.DayOfWeek == DayOfWeek.Saturday;
            if ((includeWeekends || !isWeekend) && !holidaySet.Contains(date))
                count++;
        }
        return count;
    }

    // ════════════════════════════════════════════════════════════
    //  أيام العمل حسب راحات الشفت (OffDay1/OffDay2)
    // ════════════════════════════════════════════════════════════
    public async Task<int> GetWorkingDaysForEmployeeAsync(int employeeId, DateTime from, DateTime to)
    {
        // جيب شيفت الموظف الفعال
        var shift = await _db.EmployeeShifts.AsNoTracking()
            .Where(s => s.EmployeeId == employeeId
                     && s.EffectiveFrom <= to
                     && (s.EffectiveTo == null || s.EffectiveTo >= from))
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(s => new { s.OffDay1, s.OffDay2 })
            .FirstOrDefaultAsync();

        var offDays = new List<DayOfWeek>();
        if (shift?.OffDay1 != null) offDays.Add((DayOfWeek)shift.OffDay1.Value);
        if (shift?.OffDay2 != null) offDays.Add((DayOfWeek)shift.OffDay2.Value);

        var holidayDates = await _db.Calendars.AsNoTracking()
            .Where(c => c.CalendarDate >= from.Date && c.CalendarDate <= to.Date && c.IsHoliday == true)
            .Select(c => c.CalendarDate.Date)
            .ToListAsync();

        var holidaySet = holidayDates.ToHashSet();
        int count = 0;
        for (var date = from.Date; date <= to.Date; date = date.AddDays(1))
        {
            if (!offDays.Contains(date.DayOfWeek) && !holidaySet.Contains(date))
                count++;
        }
        return count;
    }

    // ════════════════════════════════════════════════════════════
    //  الاستثناءات - CRUD كامل مع Status workflow
    // ════════════════════════════════════════════════════════════
    public async Task<PagedResult<ExemptionListDto>> GetExemptionsAsync(ExemptionFilterDto filter)
    {
        var query = await BuildExemptionsQueryAsync(filter);

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(e => e.ExemptionDate)
            .ThenByDescending(e => e.ExemptionId)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync();

        var employeeIds = items
            .Where(i => i.EmployeeId.HasValue)
            .Select(i => i.EmployeeId!.Value)
            .Distinct()
            .ToList();

        var allBioCodes = items.Select(i => i.BioEmployeeId).Distinct().ToList();

        var employees = await _db.Employees.AsNoTracking()
            .Where(e => employeeIds.Contains(e.EmployeeId) ||
                        (e.BioEmployeeId.HasValue && allBioCodes.Contains(e.BioEmployeeId.Value)))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department })
            .ToListAsync();

        var dtos = items.Select(item =>
        {
            var emp = item.EmployeeId.HasValue
                ? employees.FirstOrDefault(e => e.EmployeeId == item.EmployeeId.Value)
                : employees.FirstOrDefault(e => e.BioEmployeeId == item.BioEmployeeId);

            var normalizedStatus = ExemptionStatus.InferStatus(item.Status, item.ApprovedBy);

            return new ExemptionListDto
            {
                ExemptionId = item.ExemptionId,
                BioEmployeeId = item.BioEmployeeId,
                EmployeeId = item.EmployeeId ?? emp?.EmployeeId,
                EmployeeName = emp?.FullName ?? $"كود: {item.BioEmployeeId}",
                Department = emp?.Department,
                ExemptionDate = item.ExemptionDate,
                ReasonCode = item.ReasonCode,
                Description = item.Description,
                ApprovedBy = item.ApprovedBy,
                CreatedDate = item.CreatedDate,
                IsFullDay = item.IsFullDay,
                Hours = item.Hours,
                IsDeducted = item.IsDeducted,
                Notes = item.Notes,
                CreatedBy = item.CreatedBy,
                Status = normalizedStatus
            };
        }).ToList();

        return new PagedResult<ExemptionListDto>
        {
            Items = dtos,
            TotalCount = totalCount,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize
        };
    }

    public async Task<ExemptionStatsDto> GetExemptionStatsAsync(ExemptionFilterDto filter)
    {
        var query = await BuildExemptionsQueryAsync(filter);

        var all = await query
            .Select(e => new
            {
                e.ReasonCode,
                e.IsDeducted,
                e.Status,
                e.ApprovedBy
            })
            .ToListAsync();

        var normalized = all
            .Select(e => new
            {
                e.ReasonCode,
                e.IsDeducted,
                Status = ExemptionStatus.InferStatus(e.Status, e.ApprovedBy)
            })
            .ToList();

        return new ExemptionStatsDto
        {
            TotalCount = normalized.Count,
            ApprovedCount = normalized.Count(e => e.Status == ExemptionStatus.Approved),
            PendingCount = normalized.Count(e => e.Status == ExemptionStatus.Pending),
            RejectedCount = normalized.Count(e => e.Status == ExemptionStatus.Rejected),
            PermissionCount = normalized.Count(e => ExemptionReasonCodes.IsPermissionType(e.ReasonCode)),
            ErrandCount = normalized.Count(e => ExemptionReasonCodes.IsErrandType(e.ReasonCode)),
            EarlyLeaveCount = normalized.Count(e => ExemptionReasonCodes.IsEarlyLeaveType(e.ReasonCode)),
            DeductedCount = normalized.Count(e => e.IsDeducted),
            NotDeductedCount = normalized.Count(e => !e.IsDeducted)
        };
    }

    private async Task<IQueryable<DailyExemption>> BuildExemptionsQueryAsync(ExemptionFilterDto filter)
    {
        var query = _db.DailyExemptions.AsNoTracking().AsQueryable();
        if (filter.ExemptionId.HasValue)
            query = query.Where(e => e.ExemptionId == filter.ExemptionId.Value);

        if (filter.DateFrom.HasValue)
        {
            var fromDate = filter.DateFrom.Value.Date;
            query = query.Where(e => e.ExemptionDate >= fromDate);
        }

        if (filter.DateTo.HasValue)
        {
            var toExclusive = filter.DateTo.Value.Date.AddDays(1);
            query = query.Where(e => e.ExemptionDate < toExclusive);
        }

        if (!string.IsNullOrWhiteSpace(filter.ReasonCode))
        {
            var reasonCode = filter.ReasonCode.Trim();
            query = query.Where(e => e.ReasonCode.Contains(reasonCode));
        }

        if (filter.IsDeducted.HasValue)
            query = query.Where(e => e.IsDeducted == filter.IsDeducted.Value);

        var desiredStatus = !string.IsNullOrWhiteSpace(filter.Status)
            ? filter.Status!.Trim()
            : filter.IsApproved == true
                ? ExemptionStatus.Approved
                : filter.IsApproved == false
                    ? ExemptionStatus.Pending
                    : null;

        if (!string.IsNullOrWhiteSpace(desiredStatus))
        {
            if (desiredStatus == ExemptionStatus.Pending)
            {
                query = query.Where(e =>
                    e.Status == ExemptionStatus.Pending ||
                    ((e.Status == null || e.Status == "") && (e.ApprovedBy == null || e.ApprovedBy == "")));
            }
            else if (desiredStatus == ExemptionStatus.Approved)
            {
                query = query.Where(e =>
                    e.Status == ExemptionStatus.Approved ||
                    ((e.Status == null || e.Status == "") && (e.ApprovedBy != null && e.ApprovedBy != "")));
            }
            else if (desiredStatus == ExemptionStatus.Rejected)
            {
                query = query.Where(e => e.Status == ExemptionStatus.Rejected);
            }
            else
            {
                query = query.Where(e => e.Status == desiredStatus);
            }
        }

        if (filter.EmployeeId.HasValue ||
            !string.IsNullOrWhiteSpace(filter.SearchText) ||
            !string.IsNullOrWhiteSpace(filter.Department))
        {
            var employeesQuery = _db.Employees.AsNoTracking().AsQueryable();

            if (filter.EmployeeId.HasValue)
                employeesQuery = employeesQuery.Where(e => e.EmployeeId == filter.EmployeeId.Value);

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var searchText = filter.SearchText.Trim();
                var code = int.TryParse(searchText.PhoneDigits(), out var parsedCode) ? parsedCode : (int?)null;
                employeesQuery = employeesQuery.Where(StringExtensions.NormalizedContains<Employee>(x => x.FullName, StringExtensions.SearchLikePattern(searchText))
                    .Or(StringExtensions.NormalizedContains<Employee>(x => x.Department, StringExtensions.SearchLikePattern(searchText)))
                    .Or(StringExtensions.NormalizedContains<Employee>(x => x.NationalId, StringExtensions.SearchLikePattern(searchText)))
                    .Or(StringExtensions.PhoneContains<Employee>(x => x.NationalId, searchText.PhoneDigits()))
                    .Or(e => code.HasValue && (e.BioEmployeeId == code.Value || e.EmployeeId == code.Value)));
            }

            if (!string.IsNullOrWhiteSpace(filter.Department))
                employeesQuery = employeesQuery.Where(e => e.Department == filter.Department);

            var employees = await employeesQuery
                .Select(e => new { e.EmployeeId, e.BioEmployeeId })
                .ToListAsync();

            if (!employees.Any())
                return query.Where(e => false);

            var employeeIds = employees.Select(e => e.EmployeeId).Distinct().ToList();
            var bioIds = employees
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .Distinct()
                .ToList();

            query = query.Where(e =>
                (e.EmployeeId.HasValue && employeeIds.Contains(e.EmployeeId.Value)) ||
                bioIds.Contains(e.BioEmployeeId));
        }

        return query;
    }

    public async Task<(bool Success, string Message)> CreateExemptionAsync(
        ExemptionCreateDto dto, string currentUserName)
    {
        // جلب بيانات الموظف
        var employee = await _db.Employees.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeId == dto.EmployeeId);
        if (employee == null)
            return (false, "الموظف غير موجود.");

        if (employee.BioEmployeeId == null)
            return (false, "الموظف ليس لديه كود بصمة.");

        // التحقق من عدم وجود استثناء لنفس اليوم (مش المرفوض)
        var exists = await _db.DailyExemptions.AnyAsync(e =>
            e.BioEmployeeId == employee.BioEmployeeId.Value &&
            e.ExemptionDate.Date == dto.ExemptionDate.Date &&
            e.Status != ExemptionStatus.Rejected);
        if (exists)
            return (false, "يوجد طلب مسجل بالفعل لهذا الموظف في هذا اليوم.");

        // التحقق من أن اليوم ليس راحة للموظف
        var shift = await _db.EmployeeShifts.AsNoTracking()
            .Where(s => s.EmployeeId == dto.EmployeeId
                     && s.EffectiveFrom <= dto.ExemptionDate
                     && (s.EffectiveTo == null || s.EffectiveTo >= dto.ExemptionDate))
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(s => new { s.OffDay1, s.OffDay2 })
            .FirstOrDefaultAsync();

        var offDays = new List<DayOfWeek>();
        if (shift?.OffDay1 != null) offDays.Add((DayOfWeek)shift.OffDay1.Value);
        if (shift?.OffDay2 != null) offDays.Add((DayOfWeek)shift.OffDay2.Value);
        if (offDays.Contains(dto.ExemptionDate.DayOfWeek))
            return (false, "هذا اليوم هو راحة أسبوعية للموظف - لا حاجة لطلب إذن أو إجازة.");

        // تحديد IsDeducted
        var isDeducted = dto.IsDeducted ?? ExemptionReasonCodes.DefaultIsDeducted(dto.ReasonCode);

        // التحقق من Hours لو مش يوم كامل
        if (!dto.IsFullDay && (!dto.Hours.HasValue || dto.Hours.Value <= 0))
            return (false, "يرجى تحديد عدد الساعات للطلب الجزئي.");

        // ✅ Admin + AccountManager + HrManager → معتمد مباشرة
        // غير كده → Pending (قيد الاعتماد)
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == currentUserName);
        var canAutoApprove = IsExemptionManagerRole(user?.Role);

        var status = canAutoApprove ? ExemptionStatus.Approved : ExemptionStatus.Pending;
        var approvedBy = canAutoApprove ? currentUserName : null;

        // إنشاء الاستثناء
        var exemption = new DailyExemption
        {
            EmployeeId = dto.EmployeeId,
            BioEmployeeId = employee.BioEmployeeId.Value,
            ExemptionDate = dto.ExemptionDate.Date,
            ReasonCode = dto.ReasonCode,
            Description = dto.Description,
            IsFullDay = dto.IsFullDay,
            Hours = dto.IsFullDay ? null : dto.Hours,
            IsDeducted = isDeducted,
            Notes = dto.Notes,
            CreatedBy = currentUserName,
            Status = status,
            ApprovedBy = approvedBy,
            CreatedDate = DateTime.Now
        };

        _db.DailyExemptions.Add(exemption);
        await _db.SaveChangesAsync();

        // ✅ لو معتمد مباشرة → إنشاء/تحديث سجل الحضور
        if (status == ExemptionStatus.Approved)
        {
            await CreateOrUpdateExemptionAttendanceAsync(exemption);
            await _db.SaveChangesAsync();
        }

        await _audit.LogAsync("DailyExemption", "Create",
            exemption.ExemptionId.ToString(), null,
            new { BioEmployeeId = exemption.BioEmployeeId, exemption.ExemptionDate, exemption.ReasonCode, Status = status, exemption.IsDeducted },
            currentUserName);

        if (status == ExemptionStatus.Pending)
            await NotifyPendingExemptionAsync(exemption, employee.FullName, currentUserName);
        else
            await NotifyAutoApprovedExemptionAsync(exemption, employee.FullName, currentUserName);

        return (true, status == ExemptionStatus.Approved
            ? " تم تسجيل الطلب واعتماده بنجاح."
            : " تم تسجيل الطلب وهو قيد الاعتماد من المدير.");
    }

    // ════════════════════════════════════════════════════════════
    //  اعتماد استثناء
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> ApproveExemptionAsync(
        int exemptionId, string currentUserName)
    {
        var approver = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == currentUserName);
        if (!IsExemptionManagerRole(approver?.Role))
            return (false, "ليس لديك صلاحية اعتماد الطلبات.");

        var exemption = await _db.DailyExemptions.FindAsync(exemptionId);
        if (exemption == null)
            return (false, "الطلب غير موجود.");

        if (exemption.Status == ExemptionStatus.Approved)
            return (false, "الطلب معتمد بالفعل.");

        if (exemption.Status == ExemptionStatus.Rejected)
            return (false, "لا يمكن اعتماد طلب مرفوض.");

        exemption.Status = ExemptionStatus.Approved;
        exemption.ApprovedBy = currentUserName;

        // ✅ إنشاء/تحديث سجل الحضور
        await CreateOrUpdateExemptionAttendanceAsync(exemption);
        await _db.SaveChangesAsync();

        await _audit.LogAsync<object>("DailyExemption", "Approve",
    exemptionId.ToString(),
    new { Status = ExemptionStatus.Pending },
    new { Status = ExemptionStatus.Approved, ApprovedBy = currentUserName },
    currentUserName);

        var employeeName = await GetEmployeeNameForExemptionAsync(exemption);
        await NotifyExemptionDecisionAsync(exemption, employeeName, true, currentUserName);

        return (true, "تم اعتماد الطلب بنجاح.");
    }

    // ════════════════════════════════════════════════════════════
    //  رفض استثناء
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> RejectExemptionAsync(
        int exemptionId, string currentUserName, string? reason = null)
    {
        var approver = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == currentUserName);
        if (!IsExemptionManagerRole(approver?.Role))
            return (false, "ليس لديك صلاحية رفض الطلبات.");

        var exemption = await _db.DailyExemptions.FindAsync(exemptionId);
        if (exemption == null)
            return (false, "الطلب غير موجود.");

        if (exemption.Status == ExemptionStatus.Rejected)
            return (false, "الطلب مرفوض بالفعل.");

        if (exemption.Status == ExemptionStatus.Approved)
            return (false, "لا يمكن رفض طلب معتمد. احذفه بدلاً من ذلك.");

        exemption.Status = ExemptionStatus.Rejected;
        // صاحب القرار (اعتماد أو رفض) يتسجل في نفس الحقل ApprovedBy
        exemption.ApprovedBy = currentUserName;
        // نحفظ سبب الرفض في Notes
        if (!string.IsNullOrWhiteSpace(reason))
            exemption.Notes = string.IsNullOrWhiteSpace(exemption.Notes)
                ? $"[سبب الرفض: {reason}]"
                : $"{exemption.Notes}\n[سبب الرفض: {reason}]";

        await _db.SaveChangesAsync();

        await _audit.LogAsync<object>("DailyExemption", "Reject",
    exemptionId.ToString(),
    new { Status = ExemptionStatus.Pending },
    new { Status = ExemptionStatus.Rejected, RejectionReason = reason },
    currentUserName);

        var employeeName = await GetEmployeeNameForExemptionAsync(exemption);
        await NotifyExemptionDecisionAsync(exemption, employeeName, false, currentUserName, reason);

        return (true, "تم رفض الطلب.");
    }

    public async Task<(bool Success, string Message)> DeleteExemptionAsync(
        int exemptionId, string currentUserName)
    {
        var exemption = await _db.DailyExemptions.FindAsync(exemptionId);
        if (exemption == null)
            return (false, "الطلب غير موجود.");

        // لو معتمد، شيل سجل الحضور المرتبط بيه
        var normalizedStatus = ExemptionStatus.InferStatus(exemption.Status, exemption.ApprovedBy);
        if (normalizedStatus == ExemptionStatus.Approved)
        {
            var relatedAttendance = await _db.Attendances.FirstOrDefaultAsync(a =>
                a.BiometricCode == exemption.BioEmployeeId &&
                a.LogDate.Date == exemption.ExemptionDate.Date &&
                (a.Status == AttendanceStatus.Errand ||
                 a.Status == AttendanceStatus.Permission ||
                 a.Status == AttendanceStatus.EarlyLeave));

            if (relatedAttendance != null)
                _db.Attendances.Remove(relatedAttendance);
        }

        _db.DailyExemptions.Remove(exemption);
        await _db.SaveChangesAsync();

        await _audit.LogAsync("DailyExemption", "Delete",
            exemptionId.ToString(),
            new { exemption.BioEmployeeId, exemption.ExemptionDate, exemption.ReasonCode, exemption.Status }, null,
            currentUserName);

        return (true, "✅ تم حذف الطلب.");
    }

    // ════════════════════════════════════════════════════════════
    //  Helper: إنشاء/تحديث سجل حضور للاستثناء
    // ════════════════════════════════════════════════════════════
    private async Task CreateOrUpdateExemptionAttendanceAsync(DailyExemption exemption)
    {
        var date = exemption.ExemptionDate.Date;

        // جيب شيفت الموظف نفسه برقمه لا بكود البصمة المكرر
        var shiftWindow = await ResolveShiftWindowForCodeAsync(exemption.BioEmployeeId, date);

        var startTime = shiftWindow?.Start ?? new TimeOnly(8, 0);
        var endTime = shiftWindow?.End ?? new TimeOnly(17, 0);

        // هل في سجل حضور موجود بالفعل (من البصمة)؟
        var existing = await _db.Attendances.FirstOrDefaultAsync(a =>
            a.BiometricCode == exemption.BioEmployeeId &&
            a.LogDate.Date == date);

        var isErrand = ExemptionReasonCodes.IsErrandType(exemption.ReasonCode);
        var isPermission = ExemptionReasonCodes.IsPermissionType(exemption.ReasonCode);
        var isEarlyLeave = ExemptionReasonCodes.IsEarlyLeaveType(exemption.ReasonCode);
        var isDeducted = exemption.IsDeducted;

        if (existing != null)
        {
            // لو في سجل حضور فعلي (من البصمة)، نعدّل الحالة
            if (existing.TimeIn != null)
            {
                if (isErrand)
                {
                    existing.Status = AttendanceStatus.Errand;
                }
                else if (isPermission && !isDeducted)
                {
                    // إذن بدون خصم → نعتبره حاضر
                    existing.Status = AttendanceStatus.Present;
                    existing.LateMinutes = 0;
                }
                else if (isEarlyLeave)
                {
                    // انصراف مبكر → نشيل خصم الانصراف
                    existing.EarlyLeaveMinutes = 0;
                    existing.Status = AttendanceStatus.EarlyLeave;
                }
                // إذن مع خصم → نسيب سجل البصمة زي هو
            }
            else
            {
                ApplyExemptionToAttendanceRecord(existing, isErrand, isPermission, isEarlyLeave, isDeducted, startTime, endTime);
            }
        }
        else
        {
            // مفيش سجل حضور → نعمل سجل جديد
            var attendance = new Attendance
            {
                BiometricCode = exemption.BioEmployeeId,
                LogDate = date,
                LateMinutes = 0,
                EarlyLeaveMinutes = 0
            };

            ApplyExemptionToAttendanceRecord(attendance, isErrand, isPermission, isEarlyLeave, isDeducted, startTime, endTime);
            _db.Attendances.Add(attendance);
        }
    }

    private static void ApplyExemptionToAttendanceRecord(
        Attendance attendance,
        bool isErrand,
        bool isPermission,
        bool isEarlyLeave,
        bool isDeducted,
        TimeOnly startTime,
        TimeOnly endTime)
    {
        attendance.LateMinutes = 0;
        attendance.EarlyLeaveMinutes = 0;
        attendance.PenaltyHours = 0;

        if (isErrand)
        {
            attendance.TimeIn = startTime;
            attendance.TimeOut = endTime;
            attendance.TotalHours = (decimal)(endTime.ToTimeSpan() - startTime.ToTimeSpan()).TotalHours;
            attendance.Status = AttendanceStatus.Errand;
        }
        else if (isPermission && !isDeducted)
        {
            attendance.TimeIn = startTime;
            attendance.TimeOut = endTime;
            attendance.TotalHours = (decimal)(endTime.ToTimeSpan() - startTime.ToTimeSpan()).TotalHours;
            attendance.Status = AttendanceStatus.Permission;
        }
        else if (isPermission && isDeducted)
        {
            attendance.TimeIn = null;
            attendance.TimeOut = null;
            attendance.TotalHours = null;
            attendance.Status = AttendanceStatus.Permission;
        }
        else if (isEarlyLeave)
        {
            attendance.TimeIn = startTime;
            attendance.TimeOut = endTime;
            attendance.TotalHours = (decimal)(endTime.ToTimeSpan() - startTime.ToTimeSpan()).TotalHours;
            attendance.Status = AttendanceStatus.EarlyLeave;
        }
        else
        {
            attendance.TimeIn = null;
            attendance.TimeOut = null;
            attendance.TotalHours = null;
            attendance.Status = AttendanceStatus.Permission;
        }
    }

    private static bool IsExemptionManagerRole(string? role)
    {
        if (string.IsNullOrWhiteSpace(role)) return false;

        return role == SystemRoles.Admin
            || role == SystemRoles.GeneralManager
            || role == SystemRoles.AccountManager
            || role == SystemRoles.HrManager
            || role == "HRManager";
    }

    private async Task<string> GetEmployeeNameForExemptionAsync(DailyExemption exemption)
    {
        var employeeName = await _db.Employees.AsNoTracking()
            .Where(e => (exemption.EmployeeId.HasValue && e.EmployeeId == exemption.EmployeeId.Value)
                     || (e.BioEmployeeId.HasValue && e.BioEmployeeId.Value == exemption.BioEmployeeId))
            .Select(e => e.FullName)
            .FirstOrDefaultAsync();

        return string.IsNullOrWhiteSpace(employeeName)
            ? $"كود: {exemption.BioEmployeeId}"
            : employeeName!;
    }

    private async Task NotifyExemptionManagersAsync(string title, string message, string actor, int exemptionId)
    {
        var roles = new[] { SystemRoles.Admin, SystemRoles.GeneralManager, SystemRoles.AccountManager, SystemRoles.HrManager }
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct();

        foreach (var role in roles)
        {
            await _notify.NotifyRoleAsync(title, message, role, actor,
                "frmDailyExemptions", "DailyExemptions", exemptionId);
        }
    }

    private async Task NotifyPendingExemptionAsync(DailyExemption exemption, string employeeName, string actor)
    {
        var title = "📝 طلب إذن/إجازة جديد قيد الاعتماد";
        var message = $"تم تسجيل طلب جديد للموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
                      $"بسبب ({exemption.ReasonCode}) وهو الآن قيد الاعتماد.";

        await NotifyExemptionManagersAsync(title, message, actor, exemption.ExemptionId);
    }

    private async Task NotifyAutoApprovedExemptionAsync(DailyExemption exemption, string employeeName, string actor)
    {
        var title = "✅ تم اعتماد الطلب مباشرة";
        var message = $"تم تسجيل واعتماد طلب للموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
                      $"بسبب ({exemption.ReasonCode}) بواسطة {actor}.";

        await NotifyExemptionManagersAsync(title, message, actor, exemption.ExemptionId);
    }

    private async Task NotifyExemptionDecisionAsync(DailyExemption exemption, string employeeName, bool isApproved, string actor, string? reason = null)
    {
        if (string.IsNullOrWhiteSpace(exemption.CreatedBy))
            return;

        var title = isApproved ? "✅ تم اعتماد الطلب" : "❌ تم رفض الطلب";
        var message = isApproved
            ? $"تم اعتماد الطلب الخاص بالموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
              $"بسبب ({exemption.ReasonCode}) بواسطة {actor}."
            : $"تم رفض الطلب الخاص بالموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
              $"بسبب ({exemption.ReasonCode}) بواسطة {actor}." +
              (!string.IsNullOrWhiteSpace(reason) ? $" سبب الرفض: {reason}" : string.Empty);

        await _notify.AddAsync(title, message, exemption.CreatedBy, actor,
            "my-exemptions", "DailyExemptions", exemption.ExemptionId);
    }

}