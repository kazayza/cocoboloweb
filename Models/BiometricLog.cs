using System;
using System.Collections.Generic;

namespace COCOBOLOERPNEW.Models;

public partial class BiometricLog
{
    public int BiometricLogId { get; set; }

    // مفتاح الحضور الداخلي للموظف المرتبط، أو كود الفرع قبل الربط.
    public int BiometricCode { get; set; }

    public DateTime LogDate { get; set; }

    public TimeOnly LogTime { get; set; }

    // كود الموظف داخل الفرع كما جاء في ملف البصمة.
    // العمود الفيزيائي الحالي اسمه DeviceBiometricCode.
    public int? BranchBiometricCode { get; set; }
    public int? EmployeeId { get; set; }
    public int? BranchId { get; set; }
    public string? SourceFile { get; set; }
    public string? ImportedBy { get; set; }
    public DateTime? ImportedAt { get; set; }
    public string? ImportStatus { get; set; }
    public string? ImportError { get; set; }
    public virtual Employee? Employee { get; set; }
    public virtual Branch? Branch { get; set; }
}
