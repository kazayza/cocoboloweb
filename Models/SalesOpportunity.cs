using System;
using System.Collections.Generic;

namespace COCOBOLOERPNEW.Models;

public partial class SalesOpportunity
{
    public int OpportunityId { get; set; }

    public int PartyId { get; set; }

    public int? EmployeeId { get; set; }

    public int? BranchId { get; set; }

    public int? SourceId { get; set; }

    public int? AdTypeId { get; set; }

    public int StageId { get; set; }

    public int? StatusId { get; set; }

    public int? CategoryId { get; set; }

    public string? InterestedProduct { get; set; }

    public decimal? ExpectedValue { get; set; }
    public decimal? ActualValue { get; set; }

    public string? Location { get; set; }

    public DateTime FirstContactDate { get; set; }

    public DateTime? NextFollowUpDate { get; set; }

    public DateTime? LastContactDate { get; set; }

    public int? LostReasonId { get; set; }

    public string? LostNotes { get; set; }

    // ⭐ حقول استرداد الفرص الخاسرة (قسم خدمة العملاء)
    // false = غير مرشحة (وضع طبيعي يظهر في الاسترداد) / true = مرشحة "⭐"
    public bool IsRecoveryCandidate { get; set; }
    public string? RecoveryNotes { get; set; }

    // true = رفض نهائي من العميل — مستبعدة نهائيًا من الاسترداد
    // (منفصلة عن IsRecoveryCandidate حتى لا يحبس الـ false الافتراضي الفرص)
    // ملاحظة: bool? لتحمّل صفوف قديمة قيمتها NULL في قاعدة البيانات
    public bool? IsRecoveryRejected { get; set; }

    // 🏢 B2B: علامة أن هذه الفرصة تخص ملفات B2B (الشركات) — تُحفظ تلقائياً من عميل B2B.
    // موديول B2B المعتمد يعتمد على العميل كمصدر حقيقة، وهذه نسخة مُنزّلة للفرز السريع.
    public bool IsB2B { get; set; }

    public string? Notes { get; set; }

    public string? Guidance { get; set; }

    public int? QuotationId { get; set; }

    public int? TransactionId { get; set; }

    public bool IsActive { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? LastUpdatedBy { get; set; }

    public DateTime? LastUpdatedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public string? ClosedBy { get; set; }

    public virtual AdType? AdType { get; set; }

    public virtual InterestCategory? Category { get; set; }

    public virtual ICollection<Complaint> Complaints { get; set; } = new List<Complaint>();

    public virtual ICollection<CrmTask> CrmTasks { get; set; } = new List<CrmTask>();

    public virtual ICollection<CustomerInteraction> CustomerInteractions { get; set; } = new List<CustomerInteraction>();

    public virtual Employee? Employee { get; set; }

    public virtual LostReason? LostReason { get; set; }

    public virtual Party Party { get; set; } = null!;

    public virtual Quotation? Quotation { get; set; }

    public virtual ContactSource? Source { get; set; }

    public virtual SalesStage Stage { get; set; } = null!;

    public virtual ContactStatus? Status { get; set; }

    public virtual Transaction? Transaction { get; set; }
}
