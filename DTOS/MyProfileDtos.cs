namespace COCOBOLOERPNEW.DTOs;

// بروفايل الموظف الذاتي: بيانات صاحب الحساب وحده، للعرض فقط.
public sealed class MyProfileDto
{
    public bool Ready { get; set; }
    public string Message { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? JobTitle { get; set; }
    public string? Department { get; set; }
    public string? BranchName { get; set; }
    public string? ManagerName { get; set; }
    public string Status { get; set; } = "";
    public string? MobilePhone { get; set; }
    public string? EmailAddress { get; set; }
    public string? Address { get; set; }
    public string? NationalIdMasked { get; set; }
    public DateTime? HireDate { get; set; }
    public int? BioEmployeeId { get; set; }
    public decimal? CurrentSalaryBase { get; set; }
    public string? ShiftType { get; set; }
    public string? ShiftTime { get; set; }
    public string? ShiftOffDays { get; set; }

    public int PresentDays { get; set; }
    public int AbsentDays { get; set; }
    public int LateDays { get; set; }
    public int LateMinutes { get; set; }
    public decimal TotalHours { get; set; }
    public int PendingRequests { get; set; }
    public int OpenTasks { get; set; }
    public decimal ActiveLoansRemaining { get; set; }
    public int ActivePenalties { get; set; }

    public List<MyProfileAttendanceDto> Attendance { get; set; } = new();
    public List<MyProfileRequestDto> Requests { get; set; } = new();
    public List<MyProfileTaskDto> Tasks { get; set; } = new();
    public List<MyProfilePayrollDto> Payrolls { get; set; } = new();
    public List<MyProfileLoanDto> Loans { get; set; } = new();
    public List<MyProfilePenaltyDto> Penalties { get; set; } = new();
}

public sealed class MyProfileAttendanceDto
{
    public DateTime Date { get; set; }
    public string Status { get; set; } = "";
    public string TimeIn { get; set; } = "—";
    public string TimeOut { get; set; } = "—";
    public decimal? TotalHours { get; set; }
    public int LateMinutes { get; set; }
}

public sealed class MyProfileRequestDto
{
    public DateTime Date { get; set; }
    public string Reason { get; set; } = "";
    public string? Description { get; set; }
    public string Duration { get; set; } = "";
    public bool IsDeducted { get; set; }
    public string Status { get; set; } = "";
}

public sealed class MyProfileTaskDto
{
    public string Title { get; set; } = "";
    public string Source { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime? DueDate { get; set; }
    public string Route { get; set; } = "/my-tasks";
    public bool IsOverdue { get; set; }
    public bool IsDueToday { get; set; }
}

public sealed class MyProfilePayrollDto
{
    public string Month { get; set; } = "";
    public decimal BasicSalary { get; set; }
    public decimal Bonus { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetSalary { get; set; }
    public string Status { get; set; } = "";
    public DateTime? PaymentDate { get; set; }
}

public sealed class MyProfileLoanDto
{
    public DateTime Date { get; set; }
    public decimal Amount { get; set; }
    public decimal MonthlyInstallment { get; set; }
    public decimal RemainingAmount { get; set; }
    public int PaidInstallments { get; set; }
    public int TotalInstallments { get; set; }
    public string Status { get; set; } = "";
}

public sealed class MyProfilePenaltyDto
{
    public DateTime? Date { get; set; }
    public string TargetMonth { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Value { get; set; } = "";
    public decimal? Amount { get; set; }
    public string Status { get; set; } = "";
}
