using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// بروفايل الموظف الذاتي. لا يقبل معرف موظف من الواجهة إطلاقًا:
/// يربط اسم الحساب المصادق عليه بصف Users ثم employeeID، وكل
/// الاستعلامات بعد ذلك مقصورة على هذا الموظف وحده. عرض فقط.
/// </summary>
public sealed class MyProfileService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly SystemTasksService _tasks;

    public MyProfileService(IDbContextFactory<db24804Context> dbFactory, SystemTasksService tasks)
    {
        _dbFactory = dbFactory;
        _tasks = tasks;
    }

    public async Task<MyProfileDto> GetAsync(ClaimsPrincipal user)
    {
        var result = new MyProfileDto();
        if (!AppAuthorization.IsInternalUser(user))
        {
            result.Message = "سجّل الدخول أولًا.";
            return result;
        }

        var username = user.Identity?.Name?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(username))
        {
            result.Message = "سجّل الدخول أولًا.";
            return result;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var employeeId = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();
        if (employeeId is not int ownId)
        {
            result.Message = "حسابك غير مربوط بموظف. تواصل مع مدير النظام.";
            return result;
        }

        var employee = await db.Employees.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeId == ownId);
        if (employee is null)
        {
            result.Message = "حسابك غير مربوط بموظف. تواصل مع مدير النظام.";
            return result;
        }

        result.Ready = true;
        result.FullName = employee.FullName;
        result.JobTitle = employee.JobTitle;
        result.Department = employee.Department;
        result.Status = employee.Status;
        result.MobilePhone = employee.MobilePhone;
        result.EmailAddress = employee.EmailAddress;
        result.Address = employee.Address;
        result.NationalIdMasked = MaskNationalId(employee.NationalId);
        result.HireDate = employee.HireDate;
        result.BioEmployeeId = employee.BioEmployeeId;
        result.CurrentSalaryBase = employee.CurrentSalaryBase;

        if (employee.BranchId is int branchId)
            result.BranchName = await db.Branches.AsNoTracking()
                .Where(b => b.BranchId == branchId)
                .Select(b => b.BranchNameAr)
                .FirstOrDefaultAsync();
        if (employee.DirectManagerId is int managerId)
            result.ManagerName = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == managerId)
                .Select(e => e.FullName)
                .FirstOrDefaultAsync();

        var today = DateTime.Today;
        var shift = await db.EmployeeShifts.AsNoTracking()
            .Where(s => s.EmployeeId == ownId && s.EffectiveFrom <= today
                        && (s.EffectiveTo == null || s.EffectiveTo >= today))
            .OrderByDescending(s => s.EffectiveFrom)
            .FirstOrDefaultAsync();
        if (shift is not null)
        {
            result.ShiftType = shift.ShiftType;
            result.ShiftTime = $"{shift.StartTime:HH:mm} - {shift.EndTime:HH:mm}";
            result.ShiftOffDays = OffDays(shift.OffDay1, shift.OffDay2);
        }

        var monthStart = new DateTime(today.Year, today.Month, 1);
        {
            // الكود الداخلي الفريد للسجلات الجديدة وكود البصمة
            // القديم للسجلات القديمة معًا (الكود قد يتكرر بين
            // الفروع، والداخلي وحده يخص هذا الموظف يقينًا).
            var attCodes = AttendanceIdentity.CodesForEmployee(ownId, employee.BioEmployeeId);
            var internalCode = AttendanceIdentity.InternalCode(ownId);
            var attendance = (await db.Attendances.AsNoTracking()
                .Where(a => attCodes.Contains(a.BiometricCode) && a.LogDate >= monthStart && a.LogDate <= today)
                .OrderByDescending(a => a.LogDate)
                .ToListAsync())
                // سجل واحد لكل يوم بتقديم الداخلي على القديم،
                // فلا تتضاعف أيام الحضور والساعات والتأخير.
                .GroupBy(a => a.LogDate.Date)
                .Select(g => g.OrderByDescending(a => a.BiometricCode == internalCode).First())
                .OrderByDescending(a => a.LogDate)
                .ToList();
            result.Attendance = attendance.Select(a => new MyProfileAttendanceDto
            {
                Date = a.LogDate,
                Status = AttendanceStatusAr(a),
                TimeIn = a.TimeIn?.ToString("HH:mm") ?? "—",
                TimeOut = a.TimeOut?.ToString("HH:mm") ?? "—",
                TotalHours = a.TotalHours,
                LateMinutes = a.LateMinutes ?? 0
            }).ToList();
            result.PresentDays = attendance.Count(a => a.TimeIn.HasValue);
            result.AbsentDays = attendance.Count(a => a.Status == AttendanceStatus.Absent);
            result.LateDays = attendance.Count(a => (a.LateMinutes ?? 0) > 0);
            result.LateMinutes = attendance.Sum(a => a.LateMinutes ?? 0);
            result.TotalHours = attendance.Sum(a => a.TotalHours ?? 0);
        }

        var requests = await db.DailyExemptions.AsNoTracking()
            .Where(x => x.EmployeeId == ownId)
            .OrderByDescending(x => x.ExemptionDate)
            .Take(20)
            .ToListAsync();
        result.Requests = requests.Select(x => new MyProfileRequestDto
        {
            Date = x.ExemptionDate,
            Reason = x.ReasonCode,
            Description = x.Description,
            Duration = x.IsFullDay ? "يوم كامل" : $"{x.Hours ?? 0:0.#} ساعة",
            IsDeducted = x.IsDeducted,
            Status = ExemptionStatus.GetArabic(
                ExemptionStatus.InferStatus(x.Status, x.ApprovedBy))
        }).ToList();
        result.PendingRequests = requests.Count(x =>
            ExemptionStatus.IsPending(ExemptionStatus.InferStatus(x.Status, x.ApprovedBy)));

        // الرواتب المعتمدة أو المصروفة أو القديمة غير المدفوعة فقط؛
        // قيد المراجعة والمرفوض والملغي لا يظهر للموظف.
        var visiblePayrollStatuses = new[]
        {
            PayrollPaymentStatuses.Approved,
            PayrollPaymentStatuses.Paid,
            PayrollPaymentStatuses.Unpaid
        };
        var payrolls = await db.Payrolls.AsNoTracking()
            .Where(p => p.EmployeeId == ownId
                        && visiblePayrollStatuses.Contains(p.PaymentStatus ?? ""))
            .OrderByDescending(p => p.PayrollMonth)
            .Take(12)
            .ToListAsync();
        result.Payrolls = payrolls.Select(p => new MyProfilePayrollDto
        {
            Month = p.PayrollMonth,
            BasicSalary = p.BasicSalary,
            Bonus = p.BonusInPayroll ?? 0,
            Deductions = (p.AbsenceDeduction ?? 0) + (p.LateDeduction ?? 0)
                         + (p.LoanDeduction ?? 0) + (p.PenaltyDeduction ?? 0),
            NetSalary = p.NetSalary ?? 0,
            Status = p.PaymentStatus ?? PayrollPaymentStatuses.Unpaid,
            PaymentDate = p.PaymentDate
        }).ToList();

        var loans = await db.EmployeeLoans.AsNoTracking()
            .Where(l => l.EmployeeId == ownId)
            .OrderByDescending(l => l.LoanDate)
            .Take(20)
            .ToListAsync();
        result.Loans = loans.Select(l => new MyProfileLoanDto
        {
            Date = l.LoanDate,
            Amount = l.LoanAmount,
            MonthlyInstallment = l.MonthlyInstallment,
            RemainingAmount = l.RemainingAmount,
            PaidInstallments = l.PaidInstallments,
            TotalInstallments = l.TotalInstallments,
            Status = l.Status switch
            {
                "Active" => "نشطة",
                "Completed" => "منتهية",
                "Cancelled" => "ملغية",
                _ => l.Status
            }
        }).ToList();
        result.ActiveLoansRemaining = loans
            .Where(l => l.Status == "Active").Sum(l => l.RemainingAmount);

        var penalties = await db.EmployeePenalties.AsNoTracking()
            .Where(p => p.EmployeeId == ownId)
            .OrderByDescending(p => p.CreatedAt)
            .Take(20)
            .ToListAsync();
        result.Penalties = penalties.Select(p => new MyProfilePenaltyDto
        {
            Date = p.CreatedAt,
            TargetMonth = p.TargetMonth,
            Reason = p.Reason,
            Value = p.PenaltyType == "Days"
                ? $"{p.DaysCount ?? 0:0.##} يوم"
                : $"{p.FixedAmount ?? p.ComputedAmount ?? 0:N0} جـ",
            Amount = p.ComputedAmount ?? p.FixedAmount,
            Status = p.Status switch
            {
                "Pending" => "قيد الاعتماد",
                "Approved" => "معتمد",
                "Applied" => "طُبّق على الراتب",
                "Rejected" => "مرفوض",
                "Cancelled" => "ملغي",
                _ => p.Status
            }
        }).ToList();
        result.ActivePenalties = penalties.Count(p => p.Status is "Pending" or "Approved");

        var tasks = await _tasks.GetAsync(user, SystemTaskScope.Mine);
        var open = tasks.Tasks.Where(t => !t.IsCompleted && !t.IsCancelled).ToList();
        result.OpenTasks = open.Count;
        result.Tasks = open.Take(10).Select(t => new MyProfileTaskDto
        {
            Title = t.Title,
            Source = t.SourceLabel,
            Detail = string.Join(" • ", new[] { t.ClientName, t.Detail }
                .Where(x => !string.IsNullOrWhiteSpace(x))),
            DueDate = t.DueDate,
            Route = string.IsNullOrWhiteSpace(t.Route) ? "/my-tasks" : t.Route,
            IsOverdue = t.IsOverdue,
            IsDueToday = t.IsDueToday
        }).ToList();

        return result;
    }

    private static string? MaskNationalId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var clean = value.Trim();
        return clean.Length <= 4 ? "****" : $"************{clean[^4..]}";
    }

    private static string AttendanceStatusAr(Attendance a)
    {
        if (a.TimeIn.HasValue && (a.LateMinutes ?? 0) > 0) return "متأخر";
        return a.Status switch
        {
            AttendanceStatus.Absent => "غائب",
            AttendanceStatus.Late => "متأخر",
            AttendanceStatus.Holiday => "إجازة رسمية",
            AttendanceStatus.OffDay => "راحة",
            AttendanceStatus.Weekend => "عطلة أسبوعية",
            AttendanceStatus.Permission => "إذن",
            AttendanceStatus.Errand => "مأمورية",
            AttendanceStatus.EarlyLeave => "انصراف مبكر",
            AttendanceStatus.Present => "حاضر",
            _ => a.TimeIn.HasValue ? "حاضر" : "غير محدد"
        };
    }

    private static string? OffDays(byte? first, byte? second)
    {
        var names = new[] { first, second }
            .Where(x => x.HasValue)
            .Select(x => x!.Value switch
            {
                0 => "الأحد", 1 => "الاثنين", 2 => "الثلاثاء", 3 => "الأربعاء",
                4 => "الخميس", 5 => "الجمعة", 6 => "السبت", _ => ""
            })
            .Where(x => x.Length > 0)
            .Distinct()
            .ToList();
        return names.Count == 0 ? null : string.Join("، ", names);
    }
}
