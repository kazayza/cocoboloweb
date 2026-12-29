using System;
using System.Collections.Generic;

namespace COCOBOLOERPNEW.Models;

public partial class BiometricLog
{
    public int BiometricLogId { get; set; }

    public int BiometricCode { get; set; }

    public DateTime LogDate { get; set; }

    public TimeOnly LogTime { get; set; }
    public int? DeviceId { get; set; }
    public int? DeviceBiometricCode { get; set; }
    public int? EmployeeId { get; set; }
    public int? BranchId { get; set; }
    public string? SourceFile { get; set; }
    public string? ImportedBy { get; set; }
    public DateTime? ImportedAt { get; set; }
    public string? ImportStatus { get; set; }
    public string? ImportError { get; set; }
    public virtual BiometricDevice? Device { get; set; }
    public virtual Employee? Employee { get; set; }
    public virtual Branch? Branch { get; set; }
}
