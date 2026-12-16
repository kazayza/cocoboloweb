using System;

namespace COCOBOLOERPNEW.Models;

/// <summary>بند تكلفة أمر صيانة: خامات/مصنعية/نقل/أخرى — مجموعها RepairCost.</summary>
public partial class MaintenanceCostLine
{
    public int Id { get; set; }
    public int MaintenanceId { get; set; }
    public string LineType { get; set; } = null!;
    public string? Description { get; set; }
    public decimal Amount { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }

    public virtual DeliveryMaintenanceItem Maintenance { get; set; } = null!;
}
