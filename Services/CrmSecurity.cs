using System.Security.Claims;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// 🔐 CRM Security (Step 1) — بوابات صلاحية وملكية موحّدة لخدمات وشاشات CRM.
///
/// القواعد:
///  - مستخدم بوابة B2B (B2BPortal) ممنوع نهائيًا من كل CRM الداخلي.
///  - نداء بلا مستخدم مُصادَق (خدمة خلفية/داخلية) = موثوق، بنفس نمط
///    B2bViewScope.KindOf القائم في المشروع — لا توجد نقطة HTTP عامة
///    تستدعي هذه الخدمات.
///  - المدراء يرون ويديرون الكل؛ غير المدير يدير سجلاته فقط
///    (المسندة إليه أو التي أنشأها) إضافة إلى غير المسندة (حوض الاستلام).
///  - القراءة لأصحاب صلاحية العرض (لوحة الفريق كما هي اليوم)،
///    والكتابة مقيدة بالصلاحية + الملكية.
///  - الصلاحيات والأدوار كلها قائمة أصلًا في النظام — لم تُخترع أسماء جديدة.
/// </summary>
public static class CrmSecurity
{
    public const string DeniedMessage = "غير مصرح لك بتنفيذ هذا الإجراء.";
    public const string NotOwnedMessage = "هذا السجل مسند إلى موظف آخر، ولا يمكنك تعديله. تواصل مع مديرك عند الحاجة.";

    // ─── أساسيات ─────────────────────────────────────────────

    /// <summary>نداء داخلي/خلفي بلا مستخدم مُصادَق — موثوق (نمط B2bViewScope).</summary>
    public static bool IsTrustedInternal(ClaimsPrincipal? user)
        => user?.Identity?.IsAuthenticated != true;

    /// <summary>مستخدم داخلي مُصادَق وليس بوابة B2B.</summary>
    public static bool IsInternal(ClaimsPrincipal? user)
        => AppAuthorization.IsInternalUser(user);

    /// <summary>حارس خدمة: موثوق داخلي، أو داخلي مُصادَق يحقق الشرط.</summary>
    public static bool Allowed(ClaimsPrincipal? user, Func<ClaimsPrincipal, bool> rule)
        => IsTrustedInternal(user) || (IsInternal(user) && rule(user!));

    private static bool Has(ClaimsPrincipal user, string claim)
        => user.HasClaim("Permission", claim);

    private static bool AnyRole(ClaimsPrincipal user, params string[] roles)
        => roles.Any(user.IsInRole);

    // ─── مجموعات المدراء ─────────────────────────────────────

    /// <summary>مدراء الليدز: إدارة كاملة لكل الليدز.</summary>
    public static bool IsLeadManager(ClaimsPrincipal user)
        => AnyRole(user, "Admin", "SalesManager", "GeneralManager", "SocialManager", "AccountManager");

    /// <summary>مدراء الفرص: إدارة كاملة لكل الفرص (مع بقاء نطاق B2B كما هو).</summary>
    public static bool IsOpportunityManager(ClaimsPrincipal user)
        => AnyRole(user, "Admin", "SalesManager", "GeneralManager", "AccountManager");

    // ─── الليدز ──────────────────────────────────────────────

    public static bool CanViewLeads(ClaimsPrincipal user)
        => IsLeadManager(user) || Has(user, LeadsCrmPermissions.PermView);

    public static bool CanCreateLead(ClaimsPrincipal user)
        => IsLeadManager(user) || Has(user, LeadsCrmPermissions.PermAdd) || Has(user, LeadsCrmPermissions.PermEdit);

    public static bool CanEditLeads(ClaimsPrincipal user)
        => IsLeadManager(user) || Has(user, LeadsCrmPermissions.PermEdit);

    public static bool CanDeleteLeads(ClaimsPrincipal user)
        => IsLeadManager(user) || Has(user, LeadsCrmPermissions.PermDelete);

    // ─── الفرص والتفاعلات ────────────────────────────────────

    public static bool CanViewOpportunities(ClaimsPrincipal user)
        => IsOpportunityManager(user)
           || Has(user, "frmNewInteraction:View")
           || B2bCrmPermissions.CanView(user);

    public static bool CanCreateOpportunity(ClaimsPrincipal user)
        => IsOpportunityManager(user)
           || Has(user, "frmNewInteraction:Add")
           || Has(user, "frmNewInteraction:Edit")
           || B2bCrmPermissions.IsB2bSpecialist(user);

    public static bool CanEditOpportunities(ClaimsPrincipal user)
        => IsOpportunityManager(user)
           || Has(user, "frmNewInteraction:Edit")
           || B2bCrmPermissions.IsB2bSpecialist(user);

    public static bool CanDeleteOpportunities(ClaimsPrincipal user)
        => IsOpportunityManager(user)
           || Has(user, "frmNewInteraction:Delete")
           || B2bCrmPermissions.IsB2bSpecialist(user);

    /// <summary>معتمدو إغلاق الفرص (نفس أدوار الشاشة القائمة).</summary>
    public static bool CanApproveClosures(ClaimsPrincipal user)
        => AnyRole(user, "Admin", "SalesManager", "GeneralManager");

    // ─── الشاشات ─────────────────────────────────────────────

    /// <summary>تقارير CRM الاثنا عشر + فهرسها: مدراء أو صلاحية لوحة CRM القائمة.</summary>
    public static bool CanViewCrmReports(ClaimsPrincipal? user)
        => IsInternal(user)
           && (IsLeadManager(user!)
               || Has(user!, "frmCRM_Dashboard:View")
               || Has(user!, "frmCrmDashboard:View"));

    /// <summary>سجل التواصلات: صلاحية الشاشة القائمة في القائمة أو صلاحية الفرص أو مدراء/B2B.</summary>
    public static bool CanViewInteractionsLog(ClaimsPrincipal? user)
        => IsInternal(user)
           && (IsLeadManager(user!)
               || Has(user!, "frmInteractionsLog:View")
               || Has(user!, "frmNewInteraction:View")
               || B2bCrmPermissions.CanView(user!));

    /// <summary>مهام المتابعة: صلاحية الشاشة القائمة في القائمة أو مدراء/استرداد/خدمة عملاء.</summary>
    public static bool CanViewCrmTasks(ClaimsPrincipal? user)
        => IsInternal(user)
           && (IsLeadManager(user!)
               || Has(user!, "frmDailyTasks:View")
               || Has(user!, "frmCrmTasks:View")
               || Has(user!, "frm_LostRecovery:View")
               || user!.IsInRole("CustomerService")
               || B2bCrmPermissions.IsB2bSpecialist(user!));

    // ─── الملكية ─────────────────────────────────────────────

    /// <summary>
    /// هل يحق لغير المدير إدارة هذا السجل؟
    /// نعم إن كان غير مسند (حوض استلام)، أو مسندًا لموظفه، أو من إنشائه.
    /// </summary>
    public static bool OwnsRecord(ClaimsPrincipal user, int? assignedEmployeeId, string? createdBy, int myEmployeeId)
    {
        if (!assignedEmployeeId.HasValue) return true;
        if (myEmployeeId > 0 && assignedEmployeeId.Value == myEmployeeId) return true;
        var name = user.Identity?.Name;
        return !string.IsNullOrWhiteSpace(name)
               && string.Equals(createdBy, name, StringComparison.OrdinalIgnoreCase);
    }
}
