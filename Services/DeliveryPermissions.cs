using System.Security.Claims;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// مرجع موحّد لصلاحيات شاشات التسليم — Single Source of Truth.
/// أي تعديل على الصلاحيات يحصل هنا فقط.
/// </summary>
public static class DeliveryPermissions
{
    // ─── أسماء الأدوار (متناسقة مع باقي المشروع) ─────────────
    private const string RoleAdmin           = "Admin";
    private const string RoleAccountManager  = "AccountManager";
    private const string RoleAccount         = "Account";
    private const string RoleSales           = "Sales";
    private const string RoleUser            = "User";   // المندوب
    private const string RoleGeneralManager  = "GeneralManager";
    private const string RoleDeliveryOfficer = "DeliveryOfficer";   // مسئول التسليمات
    private const string RoleProductionManager = "ProductionManager";
    private const string RoleProductionOfficer = "ProductionOfficer";   // مسئول الإنتاج
    private const string RoleFactoryManager    = "FactoryManager";
    private const string RoleHrManager         = "HrManager";
    private const string RoleHrOperation       = "HrOperation";
    private const string RoleFactory           = "factory";
    private const string RoleAccountant        = "Account";

    // ─── الصلاحيات (Claims) ─────────────────────────────────
    public const string PermView     = "frmInvoiceDeliveryStatus:View";
    public const string PermEdit     = "frmInvoiceDeliveryStatus:Edit";
    public const string PermDeliver  = "frmInvoiceDeliveryStatus:Deliver";

    // ─── صيانة التسليمات (القسم 11.5/11.6) ──────────────────
    public const string PermMaintenanceView = "frmDeliveryMaintenance:View";
    public const string PermMaintenanceEdit = "frmDeliveryMaintenance:Edit";

    // ════════════════════════════════════════════════════════
    //                      السماحيات
    // ════════════════════════════════════════════════════════

    /// <summary>هل المستخدم يقدر يفتح الشاشة أصلاً؟</summary>
    public static bool CanView(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole(RoleAdmin)
         || user.IsInRole(RoleAccountManager)
         || user.IsInRole(RoleAccount)
         || user.IsInRole(RoleSales)
         || user.IsInRole(RoleUser)
         || user.IsInRole(RoleDeliveryOfficer)
         || user.HasClaim("Permission", PermView));

    /// <summary>هل يقدر يشوف المبالغ المالية (إجمالي / مدفوع / متبقي / أسعار)؟</summary>
    public static bool CanSeeAmounts(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleAccountManager)
        || user.IsInRole(RoleAccount)
        || user.IsInRole(RoleSales);

    /// <summary>هل يقدر يعدّل المندوب والملاحظات والحالة الكاملة؟</summary>
    public static bool CanEditFull(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleAccountManager)
        || user.IsInRole(RoleSales)
        || user.HasClaim("Permission", PermEdit);

    /// <summary>هل يقدر يأكد التسليم (زرار "تم التسليم" السريع)؟</summary>
    public static bool CanConfirmDelivery(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleSales)
        || user.IsInRole(RoleUser)
        || user.IsInRole(RoleDeliveryOfficer)
        || user.HasClaim("Permission", PermDeliver);

    /// <summary>
    /// هل يرى تاريخ الاستحقاق الحقيقي المتفق عليه مع العميل؟
    /// من عداه يرى التاريخ منقوصًا هامش الأيام (Delivery:DateBufferDays) كضغط تنفيذي —
    /// الإخفاء في طبقة خدمة التسليمات عند العرض فقط، ولا يُكتب أي تاريخ مخفي في قاعدة البيانات.
    /// </summary>
    public static bool CanSeeRealDeliveryDate(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleAccountManager)
        || user.IsInRole(RoleSales)
        || user.IsInRole(RoleGeneralManager)
        || user.IsInRole(RoleDeliveryOfficer);

    /// <summary>هل يقدر يطبع إذن التسليم؟</summary>
    public static bool CanPrint(ClaimsPrincipal user) =>
        CanView(user);

    /// <summary>
    /// الموافقة على تسليم فاتورة عليها مبالغ متبقية (أو منح إذن التسليم للمندوب) — المدير ومدير الحسابات فقط.
    /// </summary>
    public static bool CanOverrideRemaining(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin) || user.IsInRole(RoleAccountManager);

    // ════════════════════════════════════════════════════════
    //        طلبات تعديل مواعيد التسليم (تعديل/تقسيم)
    // ════════════════════════════════════════════════════════

    /// <summary>
    /// طلب تعديل مواعيد تسليم فاتورة (تأجيل/تقسيم على دفعات): مسئول التسليمات
    /// ومدير الإنتاج — من يعرفان الحقيقة التشغيلية للمواعيد. التعديل نفسه لا يتم
    /// إلا باعتماد (CanDecideScheduleChange) الذي يطبّق القيم النهائية.
    /// </summary>
    public static bool CanRequestScheduleChange(ClaimsPrincipal user) =>
        user.IsInRole(RoleDeliveryOfficer) || user.IsInRole(RoleProductionManager);

    /// <summary>
    /// البتّ في طلبات تعديل المواعيد (اعتماد يطبّق المواعيد النهائية / رفض بسبب) —
    /// نفس ثنائي CanOverrideRemaining: المدير ومدير الحسابات فقط.
    /// </summary>
    public static bool CanDecideScheduleChange(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin) || user.IsInRole(RoleGeneralManager) || user.IsInRole(RoleAccountManager);

    // ════════════════════════════════════════════════════════
    //        صيانة التسليمات — حلقة المرتجعات (القسم 11.6)
    // ════════════════════════════════════════════════════════

    /// <summary>
    /// عرض شاشة صيانة التسليمات: إدارة/حسابات/إنتاج/مصنع/مسئول تسليمات أو Claim العرض.
    /// مسئول الإنتاج ضمنها: تُسند إليه أوامر صيانة ويُنشئ خطط مراحلها، فلا
    /// تفتح مهمته على «غير مصرح». العرض فقط — التكلفة والمبالغ والانتقالات
    /// والجزاء تبقى ببوابات أصحابها أدناه دون أي توسيع.
    /// </summary>
    public static bool CanViewMaintenance(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole(RoleAdmin)
         || user.IsInRole(RoleAccountManager)
         || user.IsInRole(RoleProductionManager)
         || user.IsInRole(RoleProductionOfficer)
         || user.IsInRole(RoleFactoryManager)
         || user.IsInRole(RoleDeliveryOfficer)
         || user.IsInRole(RoleHrManager)
         || user.IsInRole(RoleHrOperation)
         || user.IsInRole(RoleFactory)
         || user.IsInRole(RoleSales)
         || user.HasClaim("Permission", PermMaintenanceView));

    /// <summary>انتقالات حالات الصيانة (بدء/جاهزية/تعذّر): مصنع/إنتاج/مدير أو Claim التعديل.</summary>
    public static bool CanTransitionMaintenance(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleProductionManager)
        || user.IsInRole(RoleFactoryManager)
        || user.HasClaim("Permission", PermMaintenanceEdit);

    /// <summary>إغلاق باستبدال: أدوار الانتقالات + مدير الحسابات.</summary>
    public static bool CanCloseMaintenanceByReplacement(ClaimsPrincipal user) =>
        CanTransitionMaintenance(user) || user.IsInRole(RoleAccountManager);

    /// <summary>إغلاق بردّ نهائي/رصيد — قرار مالي الأثر: المدير ومدير الحسابات فقط (قرار المالك D11).</summary>
    public static bool CanCloseMaintenanceByCredit(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin) || user.IsInRole(RoleAccountManager);

    /// <summary>إعادة تصنيف سبب الرجوع (قرار المالك D12): مدير/مدير حسابات/مدير إنتاج — بسبب إلزامي وبتدقيق.</summary>
    public static bool CanReclassifyMaintenance(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleAccountManager)
        || user.IsInRole(RoleProductionManager);

    /// <summary>
    /// رؤية التكلفة الداخلية للإصلاح: إدارة/حسابات/إنتاج/مصنع فقط —
    /// لا تُعرض للمناديب ولا للمبيعات أبدًا (تكلفة داخلية — القسم 11.6).
    /// </summary>
    public static bool CanSeeRepairCost(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleAccountManager)
        || user.IsInRole(RoleProductionManager)
        || user.IsInRole(RoleFactoryManager)
        || user.IsInRole(RoleFactory);


    // ════════════════════════════════════════════════════════
    //   نظام الصيانة 2026-12-16 — أوامر من شكوى/مباشر وتكلفة وجزاء
    // ════════════════════════════════════════════════════════

    /// <summary>إنشاء أمر صيانة من شكوى أو مباشر: إدارة/حسابات/إنتاج/مصنع/مبيعات/تسليمات.</summary>
    public static bool CanCreateMaintenanceOrder(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole(RoleAdmin)
         || user.IsInRole(RoleAccountManager)
         || user.IsInRole(RoleProductionManager)
         || user.IsInRole(RoleFactoryManager)
         || user.IsInRole(RoleDeliveryOfficer)
         || user.IsInRole(RoleSales)
         || user.HasClaim("Permission", PermMaintenanceEdit));

    /// <summary>تحديد متحمّل التكلفة والمتسبب: إدارة/حسابات/إنتاج/مصنع.</summary>
    public static bool CanSetMaintenanceBearer(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleAccountManager)
        || user.IsInRole(RoleProductionManager)
        || user.IsInRole(RoleFactoryManager);

    /// <summary>تحديد المتسبب للجزاء: مدير الإنتاج وعمليات الموارد البشرية، والمدير.</summary>
    public static bool CanSetMaintenanceCauser(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleProductionManager)
        || user.IsInRole(RoleHrOperation);

    /// <summary>بنود التكلفة: أصحاب رؤية التكلفة الداخلية فقط.</summary>
    public static bool CanEditMaintenanceCost(ClaimsPrincipal user) => CanSeeRepairCost(user);

    /// <summary>عرض سعر العميل وإصدار فاتورة الصيانة: الحسابات.</summary>
    public static bool CanQuoteMaintenance(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleAccountManager)
        || user.IsInRole(RoleAccountant);

    /// <summary>تسجيل موافقة/رفض العميل على عرض السعر: مبيعات/حسابات/إدارة.</summary>
    public static bool CanRecordQuoteDecision(ClaimsPrincipal user) =>
        CanQuoteMaintenance(user) || user.IsInRole(RoleSales);

    /// <summary>حسم جزاء الصيانة على الشركة: مدير الموارد البشرية أو مدير الإنتاج (قرار المالك) + المدير.</summary>
    public static bool CanDecideMaintenancePenalty(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole(RoleHrManager)
        || user.IsInRole(RoleProductionManager);

    /// <summary>تجاوز شرط سداد فاتورة الصيانة عند التسليم: المدير ومدير الحسابات.</summary>
    public static bool CanOverrideMaintenancePayment(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin) || user.IsInRole(RoleAccountManager);

    // ════════════════════════════════════════════════════════
    //   فواتير البيع والشراء — بوابتان منفصلتان، والمبالغ غير الرابط
    // ════════════════════════════════════════════════════════

    public const string PermSalesInvoiceView = "frm_PartiesInvoices:View";
    public const string PermPurchaseInvoiceView = "frm_SupplierInvoices:View";

    /// <summary>طاقم التوريد: يشوف فواتير الشراء فقط، حتى لو اتعلم له عرض فواتير البيع.</summary>
    public static bool IsSupplyCrew(ClaimsPrincipal user) =>
        user.IsInRole("factory")
        || user.IsInRole(RoleProductionManager)
        || user.IsInRole(RoleFactoryManager);

    /// <summary>
    /// فتح فاتورة بيع. المدير، أو صلاحية فواتير البيع، بشرط ألا يكون من طاقم التوريد.
    /// </summary>
    public static bool CanOpenSalesInvoice(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && (user.IsInRole(RoleAdmin)
            || (user.HasClaim("Permission", PermSalesInvoiceView) && !IsSupplyCrew(user)));

    /// <summary>
    /// فتح فاتورة شراء. المدير، أو صلاحية فواتير الشراء، أو طاقم التوريد.
    /// </summary>
    public static bool CanOpenPurchaseInvoice(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && (user.IsInRole(RoleAdmin)
            || user.HasClaim("Permission", PermPurchaseInvoiceView)
            || IsSupplyCrew(user));

    // ════════════════════════════════════════════════════════
    //   استلامات شراء المصنع (فواتير شراء المعرض المباشرة من المصنع —
    //   ليست المرآة ولا شراء الخامات المحجوب) — نفس بوابات الشاشة
    //   القديمة حرفيًا بلا أي توسيع، صارت هنا مرجعًا واحدًا للواجهة والخدمات.
    // ════════════════════════════════════════════════════════

    public const string PermPurchaseReceiptView = "frm_PurchaseReceiptStatus:View";
    public const string PermPurchaseReceiptEdit = "frm_PurchaseReceiptStatus:Edit";

    /// <summary>دخول تبويب استلامات شراء المصنع.</summary>
    public static bool CanViewPurchaseReceipts(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole(RoleAdmin)
         || user.IsInRole(RoleGeneralManager)
         || user.IsInRole("AccountManager")
         || user.IsInRole(RoleSales)
         || user.IsInRole(RoleUser)
         || user.IsInRole("factory")
         || user.IsInRole(RoleProductionManager)
         || user.IsInRole(RoleFactoryManager)
         || user.HasClaim("Permission", PermPurchaseReceiptView)
         || user.HasClaim("Permission", PermPurchaseInvoiceView));

    /// <summary>مبالغ شراء المصنع: الإدارة والحسابات والمصنع فقط.</summary>
    public static bool CanSeePurchaseAmounts(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole("AccountManager")
        || user.IsInRole("factory")
        || user.IsInRole(RoleProductionManager)
        || user.IsInRole(RoleFactoryManager)
        || user.HasClaim("Permission", PermPurchaseInvoiceView);

    /// <summary>
    /// تأكيد استلام شراء المصنع: دائرة الشاشة القديمة، مضافًا إليها حامل
    /// صلاحية فواتير الشراء لأنه يؤكد اليوم فعلًا من شاشة مشتريات المصنع —
    /// فلا تضييق لكسر مسار قائم ولا توسيع عن مجموع السطحين الحاليين.
    /// </summary>
    public static bool CanConfirmPurchaseReceipt(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole(RoleAdmin)
         || user.IsInRole(RoleGeneralManager)
         || user.IsInRole("factory")
         || user.IsInRole(RoleProductionManager)
         || user.IsInRole(RoleFactoryManager)
         || user.HasClaim("Permission", PermPurchaseReceiptEdit)
         || user.HasClaim("Permission", PermPurchaseInvoiceView));

    /// <summary>
    /// تأكيد استلام شراء المصنع من تبويب الاستلامات المدمج — حرفيًا كما كانت
    /// الشاشة القديمة: دخول التبويب أولًا، ثم دور مؤكِّد أو صلاحية التعديل.
    /// فحامل التعديل وحده لا يدخل ولا يؤكد، وحامل صلاحية فواتير الشراء وحده
    /// لا يؤكد من هنا.
    /// </summary>
    public static bool CanConfirmPurchaseReceiptStrict(ClaimsPrincipal user) =>
        CanViewPurchaseReceipts(user) &&
        (user.IsInRole(RoleAdmin)
         || user.IsInRole(RoleGeneralManager)
         || user.IsInRole("factory")
         || user.IsInRole(RoleProductionManager)
         || user.IsInRole(RoleFactoryManager)
         || user.HasClaim("Permission", PermPurchaseReceiptEdit));

    /// <summary>
    /// بوابة خدمة استلام فاتورة الشراء: دائرة شاشة الاستلامات أعلاه، أو
    /// دائرة شاشة مشتريات المصنع كما كانت حرفيًا (صلاحية فواتير الشراء أو
    /// Admin أو المصنع) — فلا ينكسر مسار قائم ولا يتسع مجموع السطحين.
    /// </summary>
    public static bool CanReceivePurchaseInvoice(ClaimsPrincipal user) =>
        CanConfirmPurchaseReceiptStrict(user)
        || (user.Identity?.IsAuthenticated == true
            && (user.IsInRole(RoleAdmin)
                || user.IsInRole("factory")
                || user.HasClaim("Permission", PermPurchaseInvoiceView)));

    /// <summary>فتح أمر التشغيل — نفس بوابة صفحته حرفيًا حتى لا يظهر زر ميت.</summary>
    public static bool CanOpenJobOrder(ClaimsPrincipal user) =>
        user.IsInRole(RoleAdmin)
        || user.IsInRole("SalesManager")
        || user.IsInRole(RoleSales)
        || user.IsInRole("AccountManager")
        || user.IsInRole("HrManager")
        || user.IsInRole(RoleProductionManager)
        || user.IsInRole(RoleFactoryManager)
        || user.IsInRole("factory");

    /// <summary>
    /// مبالغ العميل على شاشات التسليم: البائع والإدارة والحسابات فقط.
    /// طاقم التوريد ومسئول التسليمات لا يرونها حتى لو فُتحت لهم شاشة الصيانة.
    /// </summary>
    public static bool CanSeeSalesAmounts(ClaimsPrincipal user) =>
        CanSeeAmounts(user) && (user.IsInRole(RoleAdmin) || !IsSupplyCrew(user));
}
