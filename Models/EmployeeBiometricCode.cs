namespace COCOBOLOERPNEW.Models;
public partial class EmployeeBiometricCode
{
    public int Id { get; set; }
    public int DeviceId { get; set; }
    public int DeviceBiometricCode { get; set; }
    public int EmployeeId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public virtual BiometricDevice? Device { get; set; }
    public virtual Employee? Employee { get; set; }
}
