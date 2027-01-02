using COCOBOLOERPNEW.Components;
using COCOBOLOERPNEW.Models;
using COCOBOLOERPNEW.Services;
using COCOBOLOERPNEW.DTOs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using MudBlazor.Services;
using ApexCharts;
using COCOBOLOERPNEW.Helpers;
using COCOBOLOERPNEW.Services.Assistant;
using COCOBOLOERPNEW.Endpoints;
using QuestPDF.Infrastructure;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Caching.Memory;
QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// نسخة التجربة لا تشغّل الساعات والتنبيهات والجزاءات ولا ترسل إشعارات هاتف.
// تُفعَّل تلقائيًا في بيئة Staging، أو صراحةً بـ App:DisableBackgroundServices=true.
var disableBackgroundServices = builder.Environment.IsStaging()
    || builder.Configuration.GetValue<bool>("App:DisableBackgroundServices");

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "DataProtection-Keys")))
    .SetApplicationName("COCOBOLOERP");
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        // يظهر سبب أي استثناء داخل الدائرة في الكونسول وقت التطوير فقط
        options.DetailedErrors = builder.Environment.IsDevelopment();
        // تبويب في الخلفية/سكرين نايم: الدائرة تفضل محفوظة 10 دقايق بدل 3 للرجوع
        options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(10);
    })
    .AddHubOptions(options =>
    {
        // تحمّل صمت العميل لحد دقيقتين (الافتراضي 30 ث) قبل ما السيرفر يقفل الاتصال
        options.ClientTimeoutInterval = TimeSpan.FromMinutes(2);
        options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        // الحالة المحفوظة من البناء المسبق بتتبعت مع بداية الدائرة وكانت أكبر من حد SignalR الافتراضي 32KB
        // فالسيرفر كان يقفل الدائرة بعد ثانية من الاتصال. نرفع الحد لـ 2MB.
        options.MaximumReceiveMessageSize = 2 * 1024 * 1024;
    });

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddMudServices();
builder.Services.AddApexCharts();
builder.Services.AddScoped<Radzen.DialogService>();
builder.Services.AddScoped<Radzen.TooltipService>();
builder.Services.AddScoped<Radzen.ContextMenuService>();
builder.Services.AddScoped<Radzen.ThemeService>();


// ⭐ Rate Limiting - حماية من Brute Force
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429; // Too Many Requests
    
    // 🔐 قاعدة استيراد الليدز: 120 طلبًا كل دقيقة لكل IP
    // (سكربت Google Sheets قد يرسل دفعات متتالية؛ السقف يمنع الإغراق لا الاستخدام الطبيعي)
    options.AddPolicy("lead-import", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 120,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // قاعدة الـ Login: 5 محاولات كل دقيقة لكل IP
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,                          // 5 محاولات
                Window = TimeSpan.FromMinutes(1),         // كل دقيقة
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

// ✅ Memory Cache
builder.Services.AddMemoryCache();
builder.Services.AddScoped<CacheService>();

builder.Services.AddDbContextFactory<db24804Context>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
});

builder.Services.AddScoped(sp => 
    sp.GetRequiredService<IDbContextFactory<db24804Context>>().CreateDbContext());

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.LoginPath         = "/login";
        options.AccessDeniedPath  = "/access-denied";
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
       // options.ExpireTimeSpan    = TimeSpan.FromHours(8);
        

        options.Cookie.Name         = "COCOBOLO.Auth";
        options.Cookie.HttpOnly     = true;
        options.Cookie.IsEssential  = true;
        //options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        //options.Cookie.SameSite     = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;
    
options.Cookie.SameSite = builder.Environment.IsDevelopment()
    ? SameSiteMode.Lax
    : SameSiteMode.Strict;

        options.Events = new CookieAuthenticationEvents
        {
            OnRedirectToLogin = context =>
            {
                if (IsApiRequest(context.Request))
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                else
                    context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            },
            OnRedirectToAccessDenied = context =>
            {
                if (IsApiRequest(context.Request))
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                else
                    context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
    .Configure<IMemoryCache>((options, cache) =>
    {
        options.SessionStore = new MemoryCacheTicketStore(cache);
    });

// 🔐 F-02: سياسات تفويض حقيقية للـ endpoints الحساسة (كانت RequireAuthorization فقط،
// فأي مستخدم مُصادَق — بما فيه مستخدم بوابة B2B بنفس الكوكي — كان يصل إليها).
// القواعد نفسها في AppAuthorization وتُستخدم أيضًا كحرّاس في طبقة الخدمات.
// ⚠️ لا توجد أي سياسة احتياطية شاملة: كل endpoint بلا سياسة صريحة يبقى على سلوكه
// الحالي (العام يبقى عامًا: الدخول/بوابة B2B/روابط العروض/نقل Blazor لا يُمسّ).
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AppAuthorization.InternalUserPolicy, policy =>
        policy.RequireAssertion(context => AppAuthorization.IsInternalUser(context.User)));
    options.AddPolicy(AppAuthorization.CompanyAddPolicy, policy =>
        policy.RequireAssertion(context => AppAuthorization.CanWriteCompany(context.User, "Add")));
    options.AddPolicy(AppAuthorization.CompanyEditPolicy, policy =>
        policy.RequireAssertion(context => AppAuthorization.CanWriteCompany(context.User, "Edit")));
    options.AddPolicy(AppAuthorization.CompanyDeletePolicy, policy =>
        policy.RequireAssertion(context => AppAuthorization.CanWriteCompany(context.User, "Delete")));
    options.AddPolicy(AppAuthorization.QuotationExportPolicy, policy =>
        policy.RequireAssertion(context => AppAuthorization.CanExportQuotations(context.User)));
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();

// 🤖 زكي (المساعد الذكي) — الإعدادات + مزود Groq
builder.Services.Configure<AssistantOptions>(builder.Configuration.GetSection("Assistant"));
builder.Services.AddHttpClient<IAiProvider, GroqAiProvider>();
builder.Services.AddScoped<ZakiToolExecutor>();
builder.Services.AddScoped<ZakiAssistantService>();
builder.Services.AddScoped<ZakiActionService>(); // زكي المنفذ: اقتراح + تأكيد صريح + تدقيق
builder.Services.AddScoped<ZakiUserContext>();
builder.Services.AddScoped<ZakiLogService>();
builder.Services.AddScoped<ZakiEmployeeActivityService>();
builder.Services.AddScoped<ZakiSalesDataService>();
builder.Services.AddScoped<ZakiInventoryService>();
builder.Services.AddScoped<ZakiCustomerCareService>();
builder.Services.AddScoped<ZakiNotificationService>();
builder.Services.AddScoped<ZakiSalesDocumentsService>();
builder.Services.AddScoped<ZakiFinanceInvoicesService>();
builder.Services.AddScoped<ZakiEmployeeTasksService>();
builder.Services.AddScoped<ZakiGeneralTasksService>();
builder.Services.AddScoped<ZakiApprovalsService>();
builder.Services.AddScoped<ZakiHrService>();
builder.Services.AddScoped<ZakiKnowledgeService>();
builder.Services.AddScoped<ZakiFinancialStatementsService>();
if (!disableBackgroundServices) builder.Services.AddHostedService<ZakiRetentionService>();
builder.Services.AddSingleton<ZakiDigestPreferences>();
builder.Services.AddSingleton<ZakiDailyDigestService>();
if (!disableBackgroundServices) builder.Services.AddHostedService(sp => sp.GetRequiredService<ZakiDailyDigestService>());
if (!disableBackgroundServices) builder.Services.AddHostedService<DeliveryReminderService>(); // ⏰ تنبيه التسليم قبل الموعد بأسبوع (حسب فئة التاريخ)
builder.Services.AddScoped<ExecutionSampleService>();
if (!disableBackgroundServices) builder.Services.AddHostedService<ExecutionSampleClockService>();
builder.Services.AddScoped<ProductionStageScheduleService>();
builder.Services.AddScoped<FactoryReportsService>();
builder.Services.AddScoped<AnnouncementService>(); // ما الجديد والمناسبات: شارة ونافذة وتهنئات
builder.Services.AddSingleton<PerformanceMonitor>(); // قياس أداء الخادم في الذاكرة، يعرضه الأدمن فقط
builder.Services.AddScoped<ManufacturingDashboardService>();
builder.Services.AddScoped<PartyStatementService>(); // كشف حساب العملاء والموردين
builder.Services.AddScoped<MaintenanceStagePlanService>(); // خطة مراحل الصيانة // 📊 مركز تقارير المصنع
builder.Services.AddScoped<InternalBranchOrderService>(); // طلب الفرع الداخلي من المصنع: فاتورة الشراء تدخل دورة التصنيع
builder.Services.AddScoped<IProductionStageImageService, ProductionStageImageService>(); // 📷 إرفاق صورة المرحلة (نجارة/منتج نهائي)
if (!disableBackgroundServices) builder.Services.AddHostedService<ProductionStageClockService>();
if (!disableBackgroundServices) builder.Services.AddHostedService<GeneralTaskReminderService>(); // ⏰ تذكير التكليفات العامة قبل الموعد + تنبيه التأخر + تصعيد ٣ أيام للمدير العام
if (!disableBackgroundServices) builder.Services.AddHostedService<CrmFollowUpReminderService>(); // ⏰ تذكير متابعات CRM (Leads + فرص) المستحقة/المتأخرة + تصعيد لمدير المبيعات بعد ٣ أيام
if (!disableBackgroundServices) builder.Services.AddHostedService<MaintenanceDeadlineReminderService>(); // ⏰ صيانة: تذكير قبل الموعد بيومين + تصعيد عند التجاوز
builder.Services.AddSingleton<NotificationPushQueue>();
if (!disableBackgroundServices) builder.Services.AddHostedService<NotificationPushWorker>(); // 📲 إرسال إشعارات الهاتف في الخلفية بدل مسار طلب المستخدم
builder.Services.AddScoped<ZakiUsageReportService>();
builder.Services.AddScoped<ZakiGoldenSetService>();
builder.Services.AddScoped<ZakiBalancesService>();
builder.Services.AddScoped<ZakiCashboxService>();
builder.Services.AddScoped<ZakiStockAlertsService>();
builder.Services.AddScoped<ZakiReturnsAdvancesService>();
builder.Services.AddScoped<ZakiReportPdfService>();
builder.Services.AddScoped<ZakiFeedbackService>();
builder.Services.AddScoped<ZakiFinanceExtraService>();
builder.Services.AddScoped<ZakiJobOrdersService>();
builder.Services.AddScoped<ZakiDeliveriesService>();
builder.Services.AddScoped<ZakiWebInfoService>();
builder.Services.AddScoped<ZakiHrExtraService>();
builder.Services.AddScoped<ZakiFactoryService>();
builder.Services.AddScoped<ZakiChatState>();
builder.Services.AddHttpClient<ZakiVoiceService>();

// ── Services ────────────────────────────────────────────────
builder.Services.AddScoped<IProductService,           ProductService>();
builder.Services.AddScoped<ISpecService,             SpecService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<RecoveryService>(); // 🔁 استرداد الفرص الخاسرة (خدمة العملاء)
builder.Services.AddScoped<IAuditService,             AuditService>();
builder.Services.AddScoped<PartyService>();
builder.Services.AddScoped<IInvoiceService,           InvoiceService>();
builder.Services.AddScoped<IPaymentService,           PaymentService>();
builder.Services.AddScoped<IAdditionalChargeService,  AdditionalChargeService>();
builder.Services.AddScoped<ICashBoxService,           CashBoxService>();
builder.Services.AddScoped<CashBoxReviewService>(); // 🔎 مراجعة الخزينة — أختام خفيفة بكشف تغيير (بلا قفل)
builder.Services.AddScoped<IPersonalAccountService,   PersonalAccountService>();
builder.Services.AddScoped<IExpenseService,           ExpenseService>();
builder.Services.AddScoped<IFinancialReportsService,  FinancialReportsService>();
builder.Services.AddScoped<ICashFlowService,          CashFlowService>();
builder.Services.AddScoped<IFinancialDashboardService,FinancialDashboardService>();
builder.Services.AddScoped<IEmployeeLoanService, EmployeeLoanService>();
builder.Services.AddScoped<IEmployeeService, EmployeeService>();
builder.Services.AddScoped<IEmployeeShiftService, EmployeeShiftService>();
builder.Services.AddScoped<IAttendanceService, AttendanceService>();
builder.Services.AddScoped<IPayrollService, PayrollService>();
builder.Services.AddScoped<IEmployeePenaltyService, EmployeePenaltyService>();
builder.Services.AddScoped<IQuotationService, QuotationService>();
builder.Services.AddScoped<JobOrderEngineerService>();
builder.Services.AddScoped<JobOrderReviewService>();
builder.Services.AddScoped<JobOrderEngineerTaskService>();
builder.Services.AddScoped<SystemTasksService>(); // مهامي من النظام — تجميع من المصادر الأصلية
builder.Services.AddScoped<MyProfileService>(); // بروفايل الموظف الذاتي — بيانات صاحب الحساب وحده
builder.Services.AddScoped<FactoryCostCatalog>();
builder.Services.AddScoped<FactoryCostOrderExport>();
builder.Services.AddSingleton<ShareTokenService>();
builder.Services.AddScoped<IQuotationExportService, QuotationExportService>();
builder.Services.AddScoped<ISalesDeliveryStatusService, SalesDeliveryStatusService>();
builder.Services.AddScoped<IDeliveryMaintenanceService, DeliveryMaintenanceService>();
builder.Services.AddScoped<IComplaintService, ComplaintService>();
builder.Services.AddScoped<ICustomerCareService, CustomerCareService>(); // 🎧 خدمة العملاء (فيدباك ما بعد البيع)
builder.Services.AddScoped<B2bCrmService>(); // 🏢 B2B CRM (شاشات /crm/b2b/* المنفصلة)
builder.Services.AddScoped<IPasswordService, PasswordService>();
builder.Services.AddScoped<ICompanyInfoService, CompanyInfoService>();
builder.Services.AddScoped<IBranchService, BranchService>();
builder.Services.AddScoped<IPriceListService,        PriceListService>();
builder.Services.AddScoped<IProductImportService,    ProductImportService>(); // 🌐 استيراد منتجات الموقع
builder.Services.AddScoped<IWarehouseService, WarehouseService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<IMaterialService, MaterialService>(); // 🧱 وحدة الخامات — المرحلة الأولى
builder.Services.AddScoped<IMaterialPurchaseService, MaterialPurchaseService>(); // 🧾 فواتير شراء الخامات واستلامها
builder.Services.AddScoped<IMaterialPurchaseRequestService, MaterialPurchaseRequestService>(); // 📝 طلبات شراء الخامات واعتماد كمياتها
builder.Services.AddScoped<IMaterialPurchaseAttachmentService, MaterialPurchaseAttachmentService>(); // 📎 مرفقات فواتير شراء الخامات
builder.Services.AddScoped<IMaterialIssueService, MaterialIssueService>(); // 📦 صرف خامات المراحل ومرتجعاتها
builder.Services.AddScoped<GlobalSearchService>();
builder.Services.AddScoped<ICrmDashboardService, CrmDashboardService>();
builder.Services.AddScoped<IMarketingDashboardService, MarketingDashboardService>();
builder.Services.AddScoped<IExecutiveCockpitService, ExecutiveCockpitService>();
builder.Services.AddScoped<ExecutiveCockpitSnapshotService>();
builder.Services.AddScoped<ISalesAnalyticsService, SalesAnalyticsService>();
builder.Services.AddScoped<IOpportunityService, OpportunityService>();
builder.Services.AddScoped<IInteractionService, InteractionService>();
builder.Services.AddScoped<ITaskService, TaskService>();
builder.Services.AddScoped<ICrmSettingsService, CrmSettingsService>();
builder.Services.AddScoped<ILeadsCrmService, LeadsCrmService>();
builder.Services.AddScoped<IB2BAuthService, B2BAuthService>();
builder.Services.AddScoped<IB2BPortalUserService, B2BPortalUserService>();
builder.Services.AddScoped<IB2BRequestService, B2BRequestService>();
builder.Services.AddScoped<IB2BPortalService, B2BPortalService>();
builder.Services.AddScoped<IPurchaseReceiptStatusService, PurchaseReceiptStatusService>();




builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseRateLimiter();

app.UseHttpsRedirection();
app.UseResponseCompression();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        var path = context.Context.Request.Path.Value ?? string.Empty;
        var versioned = context.Context.Request.Query.ContainsKey("v")
            || path.StartsWith("/_content/", StringComparison.OrdinalIgnoreCase);
        context.Context.Response.Headers.CacheControl = versioned
            ? "public,max-age=31536000,immutable"
            : "public,max-age=3600";
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// قياس زمن الخادم لكل شاشة وعملية في الذاكرة المؤقتة (صفحة «قياس
// الأداء» للأدمن): مسار بلا أرقام تعريف ولا سلسلة استعلام ولا اسم
// مستخدم. تُستثنى الملفات الثابتة وقناة Blazor الحية لأن زمنها عمر
// الجلسة لا زمن تحميل، وقياس داخل الشاشات يأتي من الخدمات نفسها.
var performanceMonitor = app.Services.GetRequiredService<PerformanceMonitor>();
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "/";
    var isStatic = path.Contains('.')
        && !path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
    if (isStatic || path.StartsWith("/_blazor", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/_content", StringComparison.OrdinalIgnoreCase))
    {
        await next();
        return;
    }
    var watch = System.Diagnostics.Stopwatch.StartNew();
    try { await next(); }
    finally
    {
        watch.Stop();
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.All(char.IsDigit) || Guid.TryParse(s, out _) ? "{id}" : s);
        var name = "/" + string.Join("/", segments);
        if (name.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("/auth/", StringComparison.OrdinalIgnoreCase))
            name = $"{context.Request.Method} {name}";
        performanceMonitor.Record(name, watch.ElapsedMilliseconds);
    }
});

// ============================================================
// 📎 مرفق فاتورة شراء خامات — معاينة وتنزيل ببوابة رؤية الفاتورة نفسها
//    الملف خارج مجلد الويب، فلا فتح برابط مباشر؛ الخدمة تفحص الدور،
//    والمعرض يرجع له «غير موجود» كما لو لم يكن المرفق أصلًا.
// ============================================================
app.MapGet("/api/material-purchase-attachments/{attachmentId:int}", async (
    int attachmentId,
    HttpContext http,
    IMaterialPurchaseAttachmentService attachments) =>
{
    var file = await attachments.GetAttachmentFileAsync(attachmentId);
    if (file == null)
        return Results.NotFound();

    var download = http.Request.Query.TryGetValue("download", out var flag)
                   && flag.ToString() == "1";
    http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    http.Response.Headers["Cache-Control"] = "private, no-store";
    http.Response.Headers["Content-Disposition"] =
        $"{(download ? "attachment" : "inline")}; filename*=UTF-8''{Uri.EscapeDataString(file.Value.FileName)}";
    return Results.File(file.Value.Content, file.Value.MimeType);
}).RequireAuthorization(AppAuthorization.InternalUserPolicy);

// ============================================================
// 🏢 Company Info API
// ============================================================

// جلب بيانات الشركة
app.MapGet("/api/company-info", async (ICompanyInfoService service) =>
{
    var info = await service.GetCompanyInfoAsync();
    return info is not null ? Results.Ok(info) : Results.NotFound("لا توجد بيانات للشركة");
}).RequireAuthorization(AppAuthorization.InternalUserPolicy);

// تحديث بيانات الشركة
app.MapPut("/api/company-info", async (
    CompanyInfoUpdateDto dto,
    ICompanyInfoService service) =>
{
    try
    {
        var result = await service.UpdateCompanyInfoAsync(dto);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(ex.Message);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(ex.Message);
    }
}).RequireAuthorization(AppAuthorization.CompanyEditPolicy);

// رفع شعار الشركة
app.MapPost("/api/company-info/logo", async (
    int companyId,
    string base64Image,
    ICompanyInfoService service) =>
{
    try
    {
        var result = await service.UploadLogoAsync(companyId, base64Image);
        return Results.Ok(new { message = result });
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(ex.Message);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(ex.Message);
    }
}).RequireAuthorization(AppAuthorization.CompanyEditPolicy);

// جلب فروع الشركة
app.MapGet("/api/company-locations", async (ICompanyInfoService service) =>
{
    var locations = await service.GetLocationsAsync();
    return Results.Ok(locations);
}).RequireAuthorization(AppAuthorization.InternalUserPolicy);

// إضافة فرع جديد
app.MapPost("/api/company-locations", async (
    CompanyLocationFormDto dto,
    ICompanyInfoService service) =>
{
    try
    {
        var result = await service.AddLocationAsync(dto);
        return Results.Ok(result);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(ex.Message);
    }
}).RequireAuthorization(AppAuthorization.CompanyAddPolicy);

// تعديل فرع
app.MapPut("/api/company-locations", async (
    CompanyLocationFormDto dto,
    ICompanyInfoService service) =>
{
    try
    {
        var result = await service.UpdateLocationAsync(dto);
        return Results.Ok(result);
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(ex.Message);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(ex.Message);
    }
}).RequireAuthorization(AppAuthorization.CompanyEditPolicy);

// حذف فرع
app.MapDelete("/api/company-locations/{locationId:int}", async (
    int locationId,
    ICompanyInfoService service) =>
{
    var success = await service.DeleteLocationAsync(locationId);
    return success ? Results.Ok(new { message = "تم الحذف بنجاح" }) : Results.NotFound("لم يتم العثور على الفرع");
}).RequireAuthorization(AppAuthorization.CompanyDeletePolicy);


app.MapRazorComponents<COCOBOLOERPNEW.Components.App>()
    .AddInteractiveServerRenderMode();

// ============================================================
// 🔐 Login
// ============================================================
app.MapPost("/auth/login", async (
    [FromBody] LoginRequest request,
    HttpContext http,
    db24804Context db,
    IDbContextFactory<db24804Context> dbFactory) =>
{
    var username = request.Username?.Trim();
    var password = request.Password ?? string.Empty;

    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        return Results.BadRequest("يرجى إدخال اسم المستخدم وكلمة المرور.");

    // استعلام واحد يجلب المستخدم وصلاحياته معًا (كانا استعلامين متتابعين)،
    // وبإسقاط الحقول اللازمة فقط وبلا تتبع تغييرات.
    var user = await db.Users.AsNoTracking()
        .Where(u => u.Username == username)
        .Select(u => new
        {
            u.UserId,
            u.Username,
            u.Role,
            u.IsActive,
            u.Password,
            u.HashedPassword,
            u.CrmAccessFromDate,
            Permissions = (from up in db.UserPermissions.AsNoTracking()
                           join p in db.Permissions.AsNoTracking() on up.PermissionId equals p.PermissionId
                           where up.UserId == u.UserId
                           select new { p.FormName, up.CanView, up.CanAdd, up.CanEdit, up.CanDelete }).ToList()
        })
        .SingleOrDefaultAsync();

    if (user is null) return Results.BadRequest("بيانات الدخول غير صحيحة.");
    if (user.IsActive == false) return Results.BadRequest("بيانات الدخول غير صحيحة.");

    // ✅ تحقق ذكي - BCrypt أو Plain Text (Migration تلقائي)
    // قوة BCrypt (عامل عمل 12) مقصودة أمنيًا ولا تُضعف لتسريع الدخول.
    bool passwordValid;
    bool needsMigration = false;

    if (!string.IsNullOrEmpty(user.HashedPassword) && PasswordHasher.IsBcryptHash(user.HashedPassword))
    {
        passwordValid = PasswordHasher.VerifyPassword(password, user.HashedPassword);
    }
    else
    {
        passwordValid   = string.Equals(user.Password, password, StringComparison.Ordinal);
        needsMigration  = passwordValid;
    }

    if (!passwordValid)
        return Results.BadRequest("بيانات الدخول غير صحيحة.");

    // تسجيل آخر دخول وترحيل كلمة السر القديمة إلى BCrypt لا يحتاجان أن
    // ينتظرهما المستخدم: كانا حفظًا (وتجزئة كاملة عند الترحيل) قبل الرد.
    // يعملان الآن في الخلفية بسياق مستقل، وفشلهما لا يمنع الدخول ويُعاد
    // الترحيل تلقائيًا في الدخول التالي.
    var userId = user.UserId;
    _ = Task.Run(async () =>
    {
        try
        {
            await using var bgDb = await dbFactory.CreateDbContextAsync();
            if (needsMigration)
            {
                var hash = PasswordHasher.HashPassword(password);
                await bgDb.Users.Where(u => u.UserId == userId)
                    .ExecuteUpdateAsync(set => set
                        .SetProperty(u => u.HashedPassword, hash)
                        .SetProperty(u => u.LastLogin, DateTime.Now));
            }
            else
            {
                await bgDb.Users.Where(u => u.UserId == userId)
                    .ExecuteUpdateAsync(set => set.SetProperty(u => u.LastLogin, DateTime.Now));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Login] تعذر تسجيل آخر دخول للمستخدم {userId}: {ex.Message}");
        }
    });

    // ✅ Claims
    var claims = new List<Claim>
    {
        new(ClaimTypes.Name, user.Username),
        new(ClaimTypes.Role, string.IsNullOrWhiteSpace(user.Role) ? "User" : user.Role),
        new("UserId", user.UserId.ToString())
    };

    // ⭐ CRM Data Scoping — تاريخ بدء الاطلاع للمستخدم
    if (user.CrmAccessFromDate.HasValue)
        claims.Add(new Claim("CrmAccessFrom", user.CrmAccessFromDate.Value.ToString("yyyy-MM-dd")));

    foreach (var item in user.Permissions)
    {
        if (item.CanView)   claims.Add(new Claim("Permission", $"{item.FormName}:View"));
        if (item.CanAdd)    claims.Add(new Claim("Permission", $"{item.FormName}:Add"));
        if (item.CanEdit)   claims.Add(new Claim("Permission", $"{item.FormName}:Edit"));
        if (item.CanDelete) claims.Add(new Claim("Permission", $"{item.FormName}:Delete"));
    }

    var principal = new ClaimsPrincipal(
        new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));

    await http.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties
        {
            IsPersistent = false,
            AllowRefresh  = true,
        });

    return Results.Ok(new { message = "Authenticated" });

}).RequireRateLimiting("login"); 

// ============================================================
// Logout
// ============================================================
app.MapPost("/auth/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok(new { message = "Logged out" });
});

// ============================================================
// Current User Info
// ============================================================
app.MapGet("/auth/current-user", (ClaimsPrincipal user) => Results.Ok(new
{
    Username    = user.Identity?.Name,
    Role        = user.FindFirst(ClaimTypes.Role)?.Value,
    UserId      = user.FindFirst("UserId")?.Value,
    Permissions = user.Claims
                      .Where(c => c.Type == "Permission")
                      .Select(c => c.Value)
                      .ToList()
})).RequireAuthorization();

// ============================================================
// 🔐 B2B Portal Auth
// ============================================================
app.MapPost("/b2b/auth/login", async (
    [FromBody] LoginRequest request,
    HttpContext http,
    IB2BAuthService b2bAuth,
    db24804Context db) =>
{
    var username = request.Username?.Trim();
    var password = request.Password ?? string.Empty;

    if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        return Results.BadRequest("يرجى إدخال اسم المستخدم وكلمة المرور.");

    var result = await b2bAuth.ValidateLoginAsync(username, password);
    if (result is null)
        return Results.BadRequest("بيانات الدخول غير صحيحة.");

    var claims = new List<Claim>
    {
        new(ClaimTypes.Name, result.UserName),
        new(ClaimTypes.Role, B2BPermissions.PortalRole),
        new("UserId", "0"),
        new("PortalUserId", result.PortalUserId.ToString()),
        new("PartyId", result.PartyId.ToString()),
        new("PortalDisplayName", result.FullName)
    };

    if (result.ResponsibleEmployeeId.HasValue)
        claims.Add(new Claim("ResponsibleEmployeeId", result.ResponsibleEmployeeId.Value.ToString()));

    var principal = new ClaimsPrincipal(
        new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));

    await http.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties
        {
            IsPersistent = false,
            AllowRefresh = true
        });

    var portalUser = await db.B2BPortalUsers.FirstOrDefaultAsync(x => x.PortalUserId == result.PortalUserId);
    if (portalUser != null)
    {
        portalUser.LastLogin = DateTime.Now;
        await db.SaveChangesAsync();
    }

    return Results.Ok(new { message = "Authenticated" });
}).RequireRateLimiting("login");

app.MapPost("/b2b/auth/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok(new { message = "Logged out" });
});

app.MapGet("/b2b/auth/current-user", (ClaimsPrincipal user) =>
{
    if (!B2BPermissions.IsPortalUser(user))
        return Results.Unauthorized();

    return Results.Ok(new
    {
        Username = user.Identity?.Name,
        DisplayName = user.FindFirst("PortalDisplayName")?.Value,
        PartyId = user.FindFirst("PartyId")?.Value,
        PortalUserId = user.FindFirst("PortalUserId")?.Value,
        ResponsibleEmployeeId = user.FindFirst("ResponsibleEmployeeId")?.Value
    });
}).RequireAuthorization();
// ============================================================
// 🖼️ Product Image API
// ============================================================
app.MapGet("/api/product-images/{productId:int}", async (
    int productId,
    db24804Context db,
    IWebHostEnvironment env, HttpContext http) =>
{
    http.Response.Headers.CacheControl = "private,max-age=300,must-revalidate";
    // 1) جيب الصورة الرئيسية أولاً، وإلا الأحدث
    var image = await db.ProductImages
        .AsNoTracking()
        .Where(im => im.ProductId == productId)
        .OrderByDescending(im => im.IsPrimary)
        .ThenByDescending(im => im.CreatedAt)
        .ThenByDescending(im => im.ProductImagesId)
        .Select(im => new { im.ProductImagesId, im.ImagePath, im.IsPrimary, im.CreatedAt })
        .FirstOrDefaultAsync();

    if (image == null)
        return await GetDefaultProductImageResultAsync(env);

    // 2) لو فيه ImagePath والملف موجود فعلاً
    if (!string.IsNullOrEmpty(image.ImagePath))
    {
        var relativePath = image.ImagePath.TrimStart('/');
        var fullPath = Path.Combine(env.WebRootPath, relativePath);

        if (File.Exists(fullPath))
        {
            var mimeType = GetMimeTypeFromExtension(fullPath);
            var fileInfo = new FileInfo(fullPath);
            var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Results.Stream(stream, mimeType,
                lastModified: fileInfo.LastWriteTimeUtc,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + fileInfo.Length.ToString("x") + "-" + fileInfo.LastWriteTimeUtc.Ticks.ToString("x") + "\""),
                enableRangeProcessing: true);
        }
    }

    // 3) لو فيه ImageProduct (صورة قديمة من الداتابيز)
    var imageBlob = await db.ProductImages
        .AsNoTracking()
        .Where(im => im.ProductImagesId == image.ProductImagesId)
        .Select(im => im.ImageProduct)
        .FirstOrDefaultAsync();

    if (imageBlob != null && imageBlob.Length > 0)
    {
        var mimeType = DetectMimeType(imageBlob);
        return Results.File(imageBlob, mimeType,
            lastModified: image.CreatedAt,
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + image.ProductImagesId.ToString("x") + "-" + imageBlob.Length.ToString("x") + "-" + (image.CreatedAt?.Ticks ?? 0).ToString("x") + "\""),
            enableRangeProcessing: true);
    }

    // 4) مفيش صورة صالحة
    return await GetDefaultProductImageResultAsync(env);
}).RequireAuthorization();

// ⭐ Public endpoint للصور - للعميل من عرض السعر العام
app.MapGet("/api/public/product-images/{productId:int}", async (
    int productId,
    db24804Context db,
    IWebHostEnvironment env, HttpContext http) =>
{
    http.Response.Headers.CacheControl = "public,max-age=300,must-revalidate";
    var image = await db.ProductImages
        .AsNoTracking()
        .Where(im => im.ProductId == productId)
        .OrderByDescending(im => im.IsPrimary)
        .ThenByDescending(im => im.CreatedAt)
        .ThenByDescending(im => im.ProductImagesId)
        .Select(im => new { im.ProductImagesId, im.ImagePath, im.IsPrimary, im.CreatedAt })
        .FirstOrDefaultAsync();

    if (image == null)
        return await GetDefaultProductImageResultAsync(env);

    if (!string.IsNullOrEmpty(image.ImagePath))
    {
        var relativePath = image.ImagePath.TrimStart('/');
        var fullPath = Path.Combine(env.WebRootPath, relativePath);

        if (File.Exists(fullPath))
        {
            var mimeType = GetMimeTypeFromExtension(fullPath);
            var fileInfo = new FileInfo(fullPath);
            var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Results.Stream(stream, mimeType,
                lastModified: fileInfo.LastWriteTimeUtc,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + fileInfo.Length.ToString("x") + "-" + fileInfo.LastWriteTimeUtc.Ticks.ToString("x") + "\""),
                enableRangeProcessing: true);
        }
    }

    var imageBlob = await db.ProductImages
        .AsNoTracking()
        .Where(im => im.ProductImagesId == image.ProductImagesId)
        .Select(im => im.ImageProduct)
        .FirstOrDefaultAsync();

    if (imageBlob != null && imageBlob.Length > 0)
    {
        var mimeType = DetectMimeType(imageBlob);
        return Results.File(imageBlob, mimeType,
            lastModified: image.CreatedAt,
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + image.ProductImagesId.ToString("x") + "-" + imageBlob.Length.ToString("x") + "-" + (image.CreatedAt?.Ticks ?? 0).ToString("x") + "\""),
            enableRangeProcessing: true);
    }

    return await GetDefaultProductImageResultAsync(env);
});
// ============================================================
// 🖼️ Product Image By ID (للحصول على صورة معينة)
// ============================================================
app.MapGet("/api/product-image-by-id/{productImagesId:int}", async (
    int productImagesId,
    db24804Context db,
    IWebHostEnvironment env, HttpContext http) =>
{
    http.Response.Headers.CacheControl = "private,max-age=300,must-revalidate";
    // جيب الصورة بالـ ID
    var image = await db.ProductImages
        .AsNoTracking()
        .Where(im => im.ProductImagesId == productImagesId)
        .Select(im => new { im.ProductImagesId, im.ImagePath, im.IsPrimary, im.CreatedAt })
        .FirstOrDefaultAsync();

    if (image == null)
        return Results.NotFound();

    // 1) لو فيه ImagePath والملف موجود
    if (!string.IsNullOrEmpty(image.ImagePath))
    {
        var relativePath = image.ImagePath.TrimStart('/');
        var fullPath = Path.Combine(env.WebRootPath, relativePath);

        if (File.Exists(fullPath))
        {
            var mimeType = GetMimeTypeFromExtension(fullPath);
            var fileInfo = new FileInfo(fullPath);
            var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Results.Stream(stream, mimeType,
                lastModified: fileInfo.LastWriteTimeUtc,
                entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + fileInfo.Length.ToString("x") + "-" + fileInfo.LastWriteTimeUtc.Ticks.ToString("x") + "\""),
                enableRangeProcessing: true);
        }
    }

    // 2) لو فيه ImageProduct (صورة قديمة من الداتابيز)
    var imageBlob = await db.ProductImages
        .AsNoTracking()
        .Where(im => im.ProductImagesId == image.ProductImagesId)
        .Select(im => im.ImageProduct)
        .FirstOrDefaultAsync();

    if (imageBlob != null && imageBlob.Length > 0)
    {
        var mimeType = DetectMimeType(imageBlob);
        return Results.File(imageBlob, mimeType,
            lastModified: image.CreatedAt,
            entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + image.ProductImagesId.ToString("x") + "-" + imageBlob.Length.ToString("x") + "-" + (image.CreatedAt?.Ticks ?? 0).ToString("x") + "\""),
            enableRangeProcessing: true);
    }

    // 3) مفيش صورة صالحة
    return await GetDefaultProductImageResultAsync(env);
});



// ============================================================
// 🖼️ Image Helper Methods
// ============================================================
static string GetMimeTypeFromExtension(string filePath)
{
    var ext = Path.GetExtension(filePath)?.ToLowerInvariant();
    return ext switch
    {
        ".png"  => "image/png",
        ".jpg"  => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".gif"  => "image/gif",
        ".webp" => "image/webp",
        ".bmp"  => "image/bmp",
        ".svg"  => "image/svg+xml",
        _       => "image/png"
    };
}

static string DetectMimeType(byte[] imageBytes)
{
    if (imageBytes.Length < 4) return "image/png";

    // PNG
    if (imageBytes[0] == 0x89 && imageBytes[1] == 0x50 &&
        imageBytes[2] == 0x4E && imageBytes[3] == 0x47)
        return "image/png";

    // JPEG
    if (imageBytes[0] == 0xFF && imageBytes[1] == 0xD8)
        return "image/jpeg";

    // GIF
    if (imageBytes[0] == 0x47 && imageBytes[1] == 0x49 &&
        imageBytes[2] == 0x46)
        return "image/gif";

    // WebP
    if (imageBytes.Length > 11 &&
        imageBytes[0] == 0x52 && imageBytes[1] == 0x49 &&
        imageBytes[2] == 0x46 && imageBytes[3] == 0x46 &&
        imageBytes[8] == 0x57 && imageBytes[9] == 0x45 &&
        imageBytes[10] == 0x42 && imageBytes[11] == 0x50)
        return "image/webp";

    // BMP
    if (imageBytes[0] == 0x42 && imageBytes[1] == 0x4D)
        return "image/bmp";

    return "image/png";
}
// ============ List Export Endpoints (للقائمة بالفلاتر) ============
app.MapPost("/api/quotations/export-excel", async (
    QuotationFilterDto filter,
    IQuotationExportService export) =>
{
    var (ok, error, xlsx, fileName) = await export.ExportQuotationsToExcelAsync(filter);
    if (!ok || xlsx == null) return Results.NotFound(new { error });
    return Results.File(xlsx,
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        fileName);
}).RequireAuthorization(AppAuthorization.QuotationExportPolicy);

app.MapPost("/api/quotations/export-pdf", async (
    QuotationFilterDto filter,
    IQuotationExportService export) =>
{
    var (ok, error, pdf, fileName) = await export.ExportQuotationsToPdfAsync(filter);
    if (!ok || pdf == null) return Results.NotFound(new { error });
    return Results.File(pdf, "application/pdf", fileName);
}).RequireAuthorization(AppAuthorization.QuotationExportPolicy);



// ============ Single Quotation Endpoints + Public Share ============

// ============================================================
// ⭐ Customer Response Endpoint (للصفحة العامة - بتوكن موقّع فقط)
//    دفعة 1: أُلغي مسار الرقم الخام نهائيًا. الرد مسموح فقط لعرض
//    حالته "مُرسل"، واسم المستجيب يُؤخذ من سجل العميل المرتبط
//    بالعرض — لا يُقبل أي اسم من جسم الطلب.
// ============================================================
app.MapPost("/api/public/quotations/{token}/respond", async (
    string token,
    [FromBody] CustomerResponseDto request,
    IQuotationService quotationService,
    ShareTokenService tokens,
    NotificationService notify) =>
{
    // ✅ التحقق من التوكن (التوقيع + انتهاء الصلاحية)
    var payload = tokens.ValidateToken(token);
    if (payload == null || payload.Type != "quotation")
        return Results.NotFound(new { error = "الرابط غير صحيح أو منتهي الصلاحية." });

    var quotationId = payload.Id;

    // ✅ Validation
    if (request == null)
        return Results.BadRequest(new { error = "بيانات غير صحيحة" });

    if (string.IsNullOrEmpty(request.Response))
        return Results.BadRequest(new { error = "الرد مطلوب" });

    // ✅ تأكد من أن الرد صحيح
    if (request.Response != "Accepted" && request.Response != "Rejected")
        return Results.BadRequest(new { error = "الرد يجب أن يكون Accepted أو Rejected" });

    // ✅ تحميل العرض بالمسار العام المخصص (بدون فحص صلاحية مستخدم)
    var quote = await quotationService.GetQuotationPublicAsync(quotationId);
    if (quote == null)
        return Results.NotFound(new { error = "عرض السعر غير موجود" });

    // ✅ منع الرد لو العرض متحول لفاتورة
    if (quote.IsConverted)
        return Results.BadRequest(new { error = "هذا العرض تم تحويله لفاتورة بالفعل" });

    // ✅ منع الرد المكرر
    if (quote.Status == "Accepted" || quote.Status == "Rejected")
        return Results.BadRequest(new {
            error = $"تم تسجيل ردك مسبقاً ({(quote.Status == "Accepted" ? "موافقة" : "رفض")})"
        });

    // ⭐ الرد مسموح فقط لعرض حالته "مُرسل" (Sent)
    if (quote.Status != QuotationStatuses.Sent)
        return Results.BadRequest(new { error = "هذا العرض غير متاح للرد حالياً." });

    // ✅ منع الرد بعد انتهاء الصلاحية
    if (quote.IsExpired)
        return Results.BadRequest(new { error = "انتهت صلاحية هذا العرض." });

    // ⭐ اسم المستجيب من بيانات العميل المرتبط بالعرض نفسه — أبدًا من جسم الطلب
    var responderName = $"{quote.PartyName ?? "العميل"} (Public Link)";

    // ✅ تحديث الحالة — وسبب الرفض يُمرَّر معها فيُحفظ في نفس العملية
    //    ذرّيًا (دفعة 2 — 2-8)؛ لا حفظ منفصل لاحق يمكن أن يفشل بصمت.
    var (ok, msg) = await quotationService.ChangeStatusAsync(
        quotationId, request.Response, responderName, isPublic: true,
        rejectionReason: string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim());

    if (!ok)
        return Results.BadRequest(new { error = msg });

    // ⭐ إشعار للموظف اللي عمل العرض + للأدمن + لمدير المبيعات
    try
    {
        var actionEmoji = request.Response == "Accepted" ? "✅" : "❌";
        var actionText = request.Response == "Accepted" ? "وافق على" : "رفض";
        var customerLabel = quote.PartyName ?? "العميل";

        var title = $"{actionEmoji} {actionText} العميل: {customerLabel}";

        var message = $"العميل {customerLabel} {actionText} عرض السعر {quote.ReferenceNumber} " +
                      $"بقيمة {quote.GrandTotal:N2} ج";

        if (request.Response == "Rejected" && !string.IsNullOrWhiteSpace(request.Reason))
        {
            message += $"\nالسبب: {request.Reason.Trim()}";
        }

        // إشعار للموظف اللي عمل العرض
        if (!string.IsNullOrWhiteSpace(quote.CreatedBy))
        {
            await notify.AddAsync(
                title: title,
                message: message,
                recipientUser: quote.CreatedBy,
                createdBy: "Customer",
                formName: "quotations",
                relatedTable: "Quotations",
                relatedId: quotationId);
        }

        // إشعار للأدمن
        await notify.NotifyRoleAsync(
            title: title,
            message: message,
            role: "Admin",
            createdBy: "Customer",
            formName: "quotations",
            relatedTable: "Quotations",
            relatedId: quotationId);

        // إشعار لمدير المبيعات
        await notify.NotifyRoleAsync(
            title: title,
            message: message,
            role: "SalesManager",
            createdBy: "Customer",
            formName: "quotations",
            relatedTable: "Quotations",
            relatedId: quotationId);
    }
    catch (Exception notifyEx)
    {
        // مش بنفشل العملية لو الإشعار فشل
        Console.WriteLine($"[WARN] Failed to send notification: {notifyEx.Message}");
    }

    return Results.Ok(new {
        success = true,
        message = request.Response == "Accepted"
            ? "تم تسجيل موافقتك بنجاح. سيتم التواصل معك قريباً."
            : "تم تسجيل ردك. شكراً لاهتمامك."
    });
});
// ============================================================
// 📷 صورة مرحلة (نجارة/منتج نهائي) — معاينة وتنزيل ببوابة رؤية
//    طاقم الخطة والأدوار المُشعَرة؛ الملف خارج مجلد الويب فلا فتح
//    برابط مباشر، والخدمة تفحص الدور أو تعيين المرحلة.
// ============================================================
app.MapGet("/api/stage-images/{imageId:int}", async (
    int imageId,
    HttpContext http,
    IProductionStageImageService stageImages) =>
{
    var file = await stageImages.GetImageFileAsync(imageId);
    if (file == null)
        return Results.NotFound();

    var download = http.Request.Query.TryGetValue("download", out var flag)
                   && flag.ToString() == "1";
    http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    http.Response.Headers["Cache-Control"] = "private, no-store";
    http.Response.Headers["Content-Disposition"] =
        $"{(download ? "attachment" : "inline")}; filename*=UTF-8''{Uri.EscapeDataString(file.Value.FileName)}";
    return Results.File(file.Value.Content, file.Value.MimeType);
}).RequireAuthorization(AppAuthorization.InternalUserPolicy);

// ============================================================
// 🖼️ صورة جوب أوردر خاصة بفاتورة — مستخدم داخلي، والخدمة تفحص
//    الإسناد أو الإدارة أو صلاحية العرض قبل تسليم المحتوى.
// ============================================================
app.MapGet("/api/job-order-images/{id:int}", async (
    int id,
    HttpContext http,
    JobOrderEngineerTaskService engineerTasks) =>
{
    var file = await engineerTasks.GetImageAsync(id, http.User);
    if (file == null)
        return Results.NotFound();

    var download = http.Request.Query.TryGetValue("download", out var flag)
                   && flag.ToString() == "1";
    http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    http.Response.Headers["Content-Security-Policy"] = "sandbox";
    http.Response.Headers["Cache-Control"] = "private, no-store";
    http.Response.Headers["Content-Disposition"] =
        $"{(download ? "attachment" : "inline")}; filename*=UTF-8''{Uri.EscapeDataString(file.Value.FileName)}";
    return Results.File(file.Value.Content, file.Value.MimeType);
}).RequireAuthorization(AppAuthorization.InternalUserPolicy);

// صورة مكون منسوخة من مركز مراجعة أوامر التشغيل إلى كتالوج المكونات،
// فتظهر في شاشة المنتجات والمكونات. مستخدم داخلي فقط.
app.MapGet("/api/component-images/{id:int}", async (
    int id,
    HttpContext http,
    JobOrderEngineerTaskService engineerTasks) =>
{
    var file = await engineerTasks.GetComponentImageAsync(id, http.User);
    if (file == null)
        return Results.NotFound();
    http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    http.Response.Headers["Content-Security-Policy"] = "sandbox";
    http.Response.Headers["Cache-Control"] = "private, no-store";
    return Results.File(file.Value.Content, file.Value.MimeType);
}).RequireAuthorization(AppAuthorization.InternalUserPolicy);

app.MapQuotationExports();
app.MapLeadImportEndpoints();
app.MapSystemTasksEndpoints();
app.Run();

// ============================================================
// Helpers
// ============================================================
static Task<IResult> GetDefaultProductImageResultAsync(IWebHostEnvironment env)
{
    var fullPath = Path.Combine(env.WebRootPath, "images", "no-product.svg");

    if (!File.Exists(fullPath))
        return Task.FromResult<IResult>(Results.NotFound());

    var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    return Task.FromResult<IResult>(Results.Stream(stream, "image/svg+xml", enableRangeProcessing: true));
}

static bool IsApiRequest(HttpRequest request)
{
    if (request.Path.StartsWithSegments("/auth")) return true;
    return request.Headers.Accept.Any(h =>
        h?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true);
}

// ✅ RememberMe اتضاف هنا
public sealed record LoginRequest(string Username, string Password, bool RememberMe = false);
