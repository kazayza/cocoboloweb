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
}

/// <summary>
/// طابور إرسال إشعارات الهاتف: الكتابة فيه فورية ولا تنتظر أي إدخال/إخراج،
/// فينتهي إجراء المستخدم بمجرد حفظ الإشعارات في قاعدة البيانات.
/// </summary>
public sealed class NotificationPushQueue
{
    private readonly Channel<NotificationPushJob> _channel =
        Channel.CreateUnbounded<NotificationPushJob>();

    public ChannelReader<NotificationPushJob> Reader => _channel.Reader;

    public void Enqueue(NotificationPushJob job) => _channel.Writer.TryWrite(job);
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
                _logger.LogWarning(ex, "Mobile push send failed for {Recipient}", job.RecipientUser);
            }
        }
    }

    private async Task SendAsync(NotificationPushJob job, CancellationToken stoppingToken)
    {
        var apiBase = Environment.GetEnvironmentVariable("MOBILE_API_BASE_URL");
        if (string.IsNullOrWhiteSpace(apiBase)) return;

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
            // بلازور حفظ الإشعار في قاعدة البيانات بالفعل
            // فنخبر الـ Node API ألا يحفظه مرة أخرى (نفس الـ DB)
            skipSave = true
        };
        await http.PostAsJsonAsync($"{apiBase.TrimEnd('/')}/api/notifications", payload, stoppingToken);
    }
}
