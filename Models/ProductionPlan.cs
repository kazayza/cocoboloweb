using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace COCOBOLOERPNEW.Models;

[Table("ProductionPlans")]
public class ProductionPlan
{
    [Key]
    public int PlanId { get; set; }
    public int ExecutionOrderId { get; set; }
    // نوع الخطة: Production لأمر تنفيذ، Maintenance لأمر صيانة (ExecutionOrderId = 0).
    [MaxLength(20)]
    public string PlanKind { get; set; } = "Production";
    public int? MaintenanceId { get; set; }
    public string Status { get; set; } = "Draft";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? SavedBy { get; set; }
    public DateTime? SavedAt { get; set; }
}

[Table("ProductionStages")]
public class ProductionStage
{
    [Key]
    public int StageId { get; set; }
    public int PlanId { get; set; }
    public string StageName { get; set; } = "";
    [MaxLength(20)]
    public string? StageKind { get; set; }
    public int DurationDays { get; set; }
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
    public DateTime? ActualStart { get; set; }
    public DateTime? ActualEnd { get; set; }
    public string Status { get; set; } = "Pending";
    public string QualityStatus { get; set; } = "Pending";
    public string? QualityBy { get; set; }
    public DateTime? QualityAt { get; set; }
    public int? WorkerUserId { get; set; }
    [MaxLength(200)]
    public string? WorkerName { get; set; }
    public int? QualityUserId { get; set; }
    [MaxLength(200)]
    public string? QualityUserName { get; set; }
    [MaxLength(1000)]
    public string? Instructions { get; set; }
    [MaxLength(500)]
    public string? Note { get; set; }
    [MaxLength(20)]
    public string? SampleType { get; set; }
    public int SortOrder { get; set; }
    [MaxLength(100)]
    public string? QualitySubstituteBy { get; set; }
    public DateTime? QualitySubstituteAt { get; set; }
    [MaxLength(100)]
    public string? ProductionApprovedBy { get; set; }
    public DateTime? ProductionApprovedAt { get; set; }
    [MaxLength(100)]
    public string? FactoryApprovedBy { get; set; }
    public DateTime? FactoryApprovedAt { get; set; }
    [MaxLength(100)]
    public string? ExecutionApprovedBy { get; set; }
    public DateTime? ExecutionApprovedAt { get; set; }
    [MaxLength(20)]
    public string? OverlapChoice { get; set; }
    [MaxLength(100)]
    public string? OverlapChosenBy { get; set; }
    public DateTime? OverlapChosenAt { get; set; }
    [MaxLength(300)]
    public string? OverlapNote { get; set; }
    public DateTime? WarningAt { get; set; }
    [MaxLength(100)]
    public string? DatesSetBy { get; set; }
    public DateTime? DatesSetAt { get; set; }
    public DateTime? DeadlineNoticeAt { get; set; }
    public DateTime? Penalty1At { get; set; }
    public DateTime? Penalty2At { get; set; }
    public DateTime? Penalty4At { get; set; }
}

[Table("ProductionStageDependencies")]
public class ProductionStageDependency
{
    [Key]
    public int DependencyId { get; set; }
    public int StageId { get; set; }
    public int DependsOnStageId { get; set; }
}

[Table("ProductionMaterialIssues")]
public class ProductionMaterialIssue
{
    [Key]
    public int IssueId { get; set; }
    public int StageId { get; set; }
    // تجهيز المرحلة الثانية: الخامة المرمّزة المصروفة ومخزن الصرف (اختياريان).
    public int? MaterialId { get; set; }
    public int? WarehouseId { get; set; }
    // ربط الصرف بصف الخامة المتوقعة وبطلب الصرف الذي سلّمه أمين المخزن.
    public int? ExpectedRequestId { get; set; }
    public int? IssueRequestId { get; set; }
    [MaxLength(200)]
    public string MaterialName { get; set; } = "";
    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }
    [MaxLength(50)]
    public string? Unit { get; set; }
    [MaxLength(500)]
    public string? Note { get; set; }
    public string IssuedBy { get; set; } = "";
    public DateTime IssuedAt { get; set; }
}

[Table("ProductionExcuses")]
public class ProductionExcuse
{
    [Key]
    public int ExcuseId { get; set; }
    public int StageId { get; set; }
    [MaxLength(500)]
    public string Note { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public DateTime RequestedAt { get; set; }
    public string Status { get; set; } = "Pending";
    public string? ClosedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
}

[Table("ProductionStageDateRequests")]
public class ProductionStageDateRequest
{
    [Key]
    public int RequestId { get; set; }
    public int StageId { get; set; }
    public DateTime OldStart { get; set; }
    public DateTime OldEnd { get; set; }
    public DateTime NewStart { get; set; }
    public DateTime NewEnd { get; set; }
    [MaxLength(500)]
    public string Reason { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public DateTime RequestedAt { get; set; }
    public string Status { get; set; } = "Pending";
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
}

[Table("ProductionPlanMeetings")]
public class ProductionPlanMeeting
{
    [Key]
    public int MeetingId { get; set; }
    public int ExecutionOrderId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime? MeetingAt { get; set; }
}

[Table("ProductionPlanAttendees")]
public class ProductionPlanAttendee
{
    [Key]
    public int AttendeeId { get; set; }
    public int MeetingId { get; set; }
    public int UserId { get; set; }
    [MaxLength(200)]
    public string EmployeeName { get; set; } = "";
    [MaxLength(100)]
    public string? Department { get; set; }
    [MaxLength(100)]
    public string? JobTitle { get; set; }
    public string Status { get; set; } = "Invited";
    [MaxLength(500)]
    public string? Note { get; set; }
    public DateTime? DecidedAt { get; set; }
    [MaxLength(500)]
    public string? PostponeNote { get; set; }
    public DateTime? PostponeAt { get; set; }
}

[Table("ProductionPlanMaterialRequests")]
public class ProductionPlanMaterialRequest
{
    [Key]
    public int RequestId { get; set; }
    public int MeetingId { get; set; }
    [MaxLength(200)]
    public string MaterialName { get; set; } = "";
    [Column(TypeName = "decimal(18,3)")]
    public decimal Quantity { get; set; }
    [MaxLength(50)]
    public string? Unit { get; set; }
    public int? OwnerUserId { get; set; }
    [MaxLength(200)]
    public string OwnerName { get; set; } = "";
    [MaxLength(500)]
    public string? Note { get; set; }
    public int? StageId { get; set; }
    [MaxLength(200)]
    public string? SourceKey { get; set; }
    // تجهيز المرحلة الثانية: الخامة المرمّزة المرتبطة من كتالوج الخامات (اختياري).
    public int? MaterialId { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

[Table("ProductionPlanSampleBatches")]
public class ProductionPlanSampleBatch
{
    [Key]
    public int BatchId { get; set; }
    public int ExecutionOrderId { get; set; }
    public DateTime SentAt { get; set; }
    public DateTime DueAt { get; set; }
    [MaxLength(20)]
    public string Status { get; set; } = "Pending";
    [MaxLength(100)]
    public string SentBy { get; set; } = "";
    public DateTime? DecidedAt { get; set; }
    [MaxLength(100)]
    public string? DecidedBy { get; set; }
    [MaxLength(500)]
    public string? Note { get; set; }
}

[Table("ProductionCarpentryTypes")]
public class ProductionCarpentryType
{
    [Key]
    [MaxLength(30)]
    public string TypeCode { get; set; } = "";
    [MaxLength(100)]
    public string TypeName { get; set; } = "";
    public int? DefaultDays { get; set; }
    [MaxLength(100)]
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

[Table("ProductionCarpentryLines")]
public class ProductionCarpentryLine
{
    [Key]
    public int LineId { get; set; }
    public int StageId { get; set; }
    public int ProductId { get; set; }
    [MaxLength(200)]
    public string ProductName { get; set; } = "";
    [MaxLength(30)]
    public string TypeCode { get; set; } = "";
    public int DurationDays { get; set; }
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
}

// فرعيتا النجارة (نوم وسفرة / صالونات وأنتريهات): لكل فرعية بداية ونهاية
// داخل نافذة مرحلة النجارة الأساسية حتمًا — الشرط يُفرض في الخدمة عند الحفظ.
[Table("ProductionCarpentrySubStages")]
public class ProductionCarpentrySubStage
{
    [Key]
    public int SubStageId { get; set; }
    public int StageId { get; set; }
    [MaxLength(30)]
    public string TypeCode { get; set; } = "";
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
    [MaxLength(100)]
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

[Table("ProductionCarpentryLineComponents")]
public class ProductionCarpentryLineComponent
{
    [Key]
    public int ComponentRowId { get; set; }
    public int LineId { get; set; }
    public int ComponentId { get; set; }
    [MaxLength(200)]
    public string ComponentName { get; set; } = "";
    public int Quantity { get; set; }
}

[Table("ProductionStageReturns")]
public class ProductionStageReturn
{
    [Key]
    public int ReturnId { get; set; }
    public int StageId { get; set; }
    [MaxLength(500)]
    public string Reason { get; set; } = "";
    [MaxLength(100)]
    public string ReturnedBy { get; set; } = "";
    public DateTime ReturnedAt { get; set; }
}
