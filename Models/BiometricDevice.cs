namespace COCOBOLOERPNEW.Models;
public partial class BiometricDevice
{
    public int DeviceId { get; set; }
    public string DeviceName { get; set; } = null!;
    public int? BranchId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public virtual Branch? Branch { get; set; }
}
