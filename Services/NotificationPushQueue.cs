using System.Net.Http.Json;
using System.Threading.Channels;

namespace COCOBOLOERPNEW.Services;

/// <summary>طلب إرسال إشعار هاتف واحد عبر واجهة الموبايل — يُعالج في الخلفية.</summary>
public sealed class NotificationPushJob
{
    public required string Title { get; init; }
    public required string Message { get; init; }
    public required string RecipientUser { get; init; }
    public string? FormName { get; init; }
    public string? RelatedTable { get; init; }
    public int? RelatedId { get; init; }
    public required string CreatedBy { get; init; }

    /// <summary>معرّف صف الإشعار المحفوظ — بدونه لا يستطيع التطبيق تعليمه مقروءًا عند الضغط.</summary>
    public int? NotificationId { get; init; }
}

/// <summary>
/// طابور إرسال إشعارات الهاتف: الكتابة فيه فورية ولا تنتظر أي إدخال/إخراج،
/// فينتهي إجراء المستخدم بمجرد حفظ الإشعارات في قاعدة البيانات.
/// </summary>
public sealed class NotificationPushQueue
{
    private const int Capacity = 1000;
    private readonly ILogger<NotificationPushQueue>? _logger;
    private readonly Channel<NotificationPushJob> _channel =
        Channel.CreateBounded<NotificationPushJob>(new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public NotificationPushQueue(ILogger<NotificationPushQueue>? logger = null)
        => _logger = logger;

    public ChannelReader<NotificationPushJob> Reader => _channel.Reader;

    public bool Enqueue(NotificationPushJob job)
    {
        if (_channel.Writer.TryWrite(job)) return true;
        // لا إسقاط صامت: صف الإشعار نفسه محفوظ في قاعدة البيانات،
        // لكن دفع الهاتف لم يدخل الطابور الممتلئ ويجب أن يظهر ذلك.
        _logger?.LogWarning(
            "Mobile push queue is full ({Capacity}); push was not queued. Notification row remains saved.",
            Capacity);
        return false;
    }
}

/// <summary>
/// عامل خلفي يرسل إشعارات الهاتف واحدًا واحدًا بنفس الترتيب، خارج مسار طلب
/// المستخدم — بنفس الحمولة والترويسة والمهلة (8 ثوانٍ) التي كانت تُرسل بها
/// خدمة الإشعارات مباشرة، وبعميل HTTP من المصنع بدل عميل جديد كل مرة.
/// </summary>
public sealed class NotificationPushWorker : BackgroundService
{
    private readonly NotificationPushQueue _queue;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<NotificationPushWorker> _logger;
    private bool _missingBaseLogged;

    public NotificationPushWorker(
        NotificationPushQueue queue,
        IHttpClientFactory httpFactory,
        IConfiguration config,
        ILogger<NotificationPushWorker> logger)
    {
        _queue = queue;
        _httpFactory = httpFactory;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await SendAsync(job, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // الإرسال اختياري أصلًا — أي فشل لا يؤثر في أي إجراء
                _logger.LogWarning(ex, "Mobile push send failed");
            }
        }
    }

    private async Task SendAsync(NotificationPushJob job, CancellationToken stoppingToken)
    {
        var apiBase = Environment.GetEnvironmentVariable("MOBILE_API_BASE_URL");
        if (string.IsNullOrWhiteSpace(apiBase))
        {
            // لا صمت بعد اليوم: غياب متغير الجسر يعني موت كل دفعات الهاتف،
            // ويجب أن يظهر في السجل بدل أن يُكتشف من شكوى المستخدمين.
            if (!_missingBaseLogged)
            {
                _missingBaseLogged = true;
                _logger.LogWarning(
                    "إشعارات الهاتف معطلة: متغير MOBILE_API_BASE_URL غير مضبوط على خادم Blazor، ولن يصل أي دفع إلى الهواتف حتى يُضبط.");
            }
            return;
        }

        using var http = _httpFactory.CreateClient();
        http.Timeout = TimeSpan.FromSeconds(8);

        // مصادقة خدمة-إلى-خدمة: الـ API يشترط توكن الخدمة على هذا المسار فقط.
        // يُقرأ من الإعدادات Api:ServiceToken أو من متغير البيئة API_SERVICE_TOKEN،
        // وإن لم يُضبط لا تُرسل أي ترويسة ويبقى السلوك كما هو تمامًا.
        var serviceToken = _config["Api:ServiceToken"];
        if (string.IsNullOrWhiteSpace(serviceToken))
            serviceToken = Environment.GetEnvironmentVariable("API_SERVICE_TOKEN");
        if (!string.IsNullOrWhiteSpace(serviceToken))
            http.DefaultRequestHeaders.Add("x-service-token", serviceToken.Trim());

        var payload = new
        {
            title = job.Title,
            message = job.Message,
            recipientUser = job.RecipientUser,
            relatedTable = job.RelatedTable,
            relatedId = job.RelatedId,
            formName = job.FormName,
            createdBy = job.CreatedBy,
            notificationId = job.NotificationId,
            // بلازور حفظ الإشعار في قاعدة البيانات بالفعل
            // فنخبر الـ Node API ألا يحفظه مرة أخرى (نفس الـ DB)
            skipSave = true
        };
        var response = await http.PostAsJsonAsync($"{apiBase.TrimEnd('/')}/api/notifications", payload, stoppingToken);
        if (!response.IsSuccessStatusCode)
        {
            // رمز الحالة فقط — لا تُسجَّل قيمة توكن الخدمة أبدًا.
            _logger.LogWarning(
                "رفضت واجهة الموبايل دفع إشعار برمز الحالة {StatusCode}. تحقق من تطابق توكن الخدمة بين الخادمين.",
                (int)response.StatusCode);
        }
    }
}
