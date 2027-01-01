using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace COCOBOLOERPNEW.Services
{
    public class NotificationService
    {
        private readonly db24804Context _db;
        private readonly NotificationPushQueue _pushQueue;
        private readonly IMemoryCache? _cache;
        private readonly IDbContextFactory<db24804Context>? _dbFactory;
        private static readonly SemaphoreSlim RoleUsersGate = new(1, 1);

        public NotificationService(db24804Context db, NotificationPushQueue pushQueue,
            IMemoryCache? cache = null, IDbContextFactory<db24804Context>? dbFactory = null)
        {
            _db = db;
            _pushQueue = pushQueue;
            _cache = cache;
            _dbFactory = dbFactory;
        }

        // جلب عدد الإشعارات غير المقروءة
        public async Task<int> GetUnreadCountAsync(string username, string? role)
        {
            var roles = new List<string>();
            if (!string.IsNullOrEmpty(role)) roles.Add(role);
            return await GetUnreadCountAsync(username, roles);
        }

        public async Task<int> GetUnreadCountAsync(string username, List<string> roles)
        {
            return await _db.Notifications.AsNoTracking()
                .Where(n => !n.IsRead && (n.RecipientUser == username || roles.Contains(n.RecipientUser)))
                .CountAsync();
        }

        // جلب آخر الإشعارات (إعطاء أولوية لغير المقروء أولاً)
        public async Task<List<Notification>> GetLatestAsync(string username, string? role, int count = 10)
        {
            var roles = new List<string>();
            if (!string.IsNullOrEmpty(role)) roles.Add(role);
            return await GetLatestAsync(username, roles, count);
        }

        public async Task<List<Notification>> GetLatestAsync(string username, List<string> roles, int count = 10)
        {
            return await BuildUserQuery(username, roles)
                .OrderBy(n => n.IsRead)
                .ThenByDescending(n => n.CreatedAt)
                .Take(count)
                .ToListAsync();
        }

        public async Task<List<Notification>> GetNotificationsPageAsync(
            string username,
            List<string> roles,
            string? searchText = null,
            bool? unreadOnly = null,
            int skip = 0,
            int take = 100)
        {
            var query = BuildUserQuery(username, roles);

            if (unreadOnly.HasValue)
                query = query.Where(n => n.IsRead != unreadOnly.Value);

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var s = searchText.Trim();
                query = query.Where(StringExtensions.NormalizedContains<Notification>(x => x.Title, StringExtensions.SearchLikePattern(s))
                    .Or(StringExtensions.NormalizedContains<Notification>(x => x.Message, StringExtensions.SearchLikePattern(s)))
                    .Or(StringExtensions.NormalizedContains<Notification>(x => x.CreatedBy, StringExtensions.SearchLikePattern(s))));
            }

            return await query
                .OrderByDescending(n => n.CreatedAt)
                .Skip(skip)
                .Take(take)
                .ToListAsync();
        }

        public async Task<int> GetNotificationsCountAsync(
            string username,
            List<string> roles,
            string? searchText = null,
            bool? unreadOnly = null)
        {
            var query = BuildUserQuery(username, roles);

            if (unreadOnly.HasValue)
                query = query.Where(n => n.IsRead != unreadOnly.Value);

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var s = searchText.Trim();
                query = query.Where(StringExtensions.NormalizedContains<Notification>(x => x.Title, StringExtensions.SearchLikePattern(s))
                    .Or(StringExtensions.NormalizedContains<Notification>(x => x.Message, StringExtensions.SearchLikePattern(s)))
                    .Or(StringExtensions.NormalizedContains<Notification>(x => x.CreatedBy, StringExtensions.SearchLikePattern(s))));
            }

            return await query.CountAsync();
        }

        public async Task MarkAllAsReadForUserAsync(string username, List<string> roles)
        {
            var unread = await _db.Notifications
                .Where(n => !n.IsRead && (n.RecipientUser == username || roles.Contains(n.RecipientUser)))
                .ToListAsync();
            foreach (var n in unread)
            {
                n.IsRead = true;
                n.ReadAt = DateTime.Now;
            }
            await _db.SaveChangesAsync();
        }

        public async Task MarkManyAsReadAsync(IReadOnlyCollection<int> notificationIds)
        {
            var ids = notificationIds.Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0) return;
            var now = DateTime.Now;
            await _db.Notifications
                .Where(n => ids.Contains(n.NotificationId) && !n.IsRead)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.ReadAt, now));
        }

        // تعليم إشعار كمقروء
        public async Task MarkAsReadAsync(int notificationId)
        {
            var notification = await _db.Notifications.FindAsync(notificationId);
            if (notification != null && !notification.IsRead)
            {
                notification.IsRead = true;
                notification.ReadAt = DateTime.Now;
                await _db.SaveChangesAsync();
            }
        }

        // إرسال إشعار جديد — صف في القاعدة ودفع للهاتف معًا، كإشعارات الأدوار.
        // كان الإدخال وحده بلا دفع، فكل إشعار شخصي (دعوة اجتماع خطة، اعتماد
        // مهندس، تكليف، صرف راتب، عينة، جزاء، شكوى) صامت على الهاتف.
        public async Task AddAsync(string title, string message, string recipientUser, string createdBy, string? formName = null, string? relatedTable = null, int? relatedId = null)
        {
            var notification = new Notification
            {
                Title = title,
                Message = message,
                RecipientUser = recipientUser,
                CreatedBy = createdBy,
                FormName = formName,
                RelatedTable = relatedTable,
                RelatedId = relatedId,
                CreatedAt = DateTime.Now
            };
            // سياق مستقل عند توفر المصنع: سياق الدائرة مشترك وقد يعمل
            // بالتوازي مع مكوّنات أخرى فيفشل الحفظ بلا ذنب للمستخدم.
            if (_dbFactory != null)
            {
                await using var fresh = await _dbFactory.CreateDbContextAsync();
                fresh.Notifications.Add(notification);
                await fresh.SaveChangesAsync();
            }
            else
            {
                _db.Notifications.Add(notification);
                await _db.SaveChangesAsync();
            }

            EnqueuePushFor(notification);
        }

        /// <summary>
        /// يُلحق دفع هاتف بإشعار محفوظ أصلًا في القاعدة (للمواقع التي تُدخل
        /// الصف مباشرة ضمن معاملتها الخاصة). يُستدعى بعد الحفظ والالتزام فقط.
        /// لا دفع للنفس: من أنشأ الإشعار لنفسه لا يُنبَّه به على هاتفه،
        /// مطابقةً لسلوك إشعارات الأدوار القائم.
        /// </summary>
        public void EnqueuePushFor(Notification notification)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(notification.RecipientUser))
                    return;
                if (string.Equals(notification.RecipientUser, notification.CreatedBy, StringComparison.OrdinalIgnoreCase))
                    return;

                _pushQueue.Enqueue(new NotificationPushJob
                {
                    Title = notification.Title,
                    Message = notification.Message,
                    RecipientUser = notification.RecipientUser,
                    FormName = notification.FormName,
                    RelatedTable = notification.RelatedTable,
                    RelatedId = notification.RelatedId,
                    CreatedBy = notification.CreatedBy ?? string.Empty,
                    NotificationId = notification.NotificationId > 0 ? notification.NotificationId : null
                });
            }
            catch
            {
                // never break business flow
            }
        }

        /// <summary>
        /// دفع هاتف فقط لصف محفوظ باسم دور حرفي (Admin/SalesManager/factory):
        /// الصف يبقى كما هو تمامًا لقراءة الويب، والدفع يتوسع إلى مستخدمي
        /// الدور النشطين بنفس منطق مطابقة NotifyRoleAsync، فلا يبقى الإشعار
        /// أعمى عن الهواتف. تعليم «مقروء» عند الضغط لا ينطبق على صف الدور
        /// المشترك، فيبقى كما هو على الويب.
        /// </summary>
        public async Task EnqueuePushForRoleAsync(Notification notification, string role)
        {
            try
            {
                var recipients = await ExpandRoleAsync(role);
                foreach (var username in recipients)
                {
                    if (string.Equals(username, notification.CreatedBy, StringComparison.OrdinalIgnoreCase))
                        continue;

                    _pushQueue.Enqueue(new NotificationPushJob
                    {
                        Title = notification.Title,
                        Message = notification.Message,
                        RecipientUser = username,
                        FormName = notification.FormName,
                        RelatedTable = notification.RelatedTable,
                        RelatedId = notification.RelatedId,
                        CreatedBy = notification.CreatedBy ?? string.Empty,
                        NotificationId = notification.NotificationId > 0 ? notification.NotificationId : null
                    });
                }
            }
            catch
            {
                // never break business flow
            }
        }

        // توسعة دور إلى أسماء مستخدميه النشطين — نفس مطابقة NotifyRoleAsync
        private async Task<List<string>> ExpandRoleAsync(string role)
        {
            var roleNorm = (role ?? string.Empty).Replace(" ", "").ToLowerInvariant();

            // قائمة مستخدمي الأدوار مشتركة بين كل الإشعارات لمدة قصيرة؛
            // كانت تُحمَّل كاملة عند كل دور وداخل حلقات كثيرة.
            const string cacheKey = "notifications:active-role-users:v1";
            List<(string Username, string Role)> users;
            if (_cache != null && _cache.TryGetValue(cacheKey, out List<(string, string)>? cached)
                && cached != null)
            {
                users = cached;
            }
            else
            {
                await RoleUsersGate.WaitAsync();
                try
                {
                    if (_cache != null && _cache.TryGetValue(cacheKey, out cached) && cached != null)
                    {
                        users = cached;
                    }
                    else
                    {
                        users = await _db.Users
                            .AsNoTracking()
                            .Where(u => u.IsActive != false && u.Role != null && u.Username != null)
                            .Select(u => new ValueTuple<string, string>(u.Username!, u.Role!))
                            .ToListAsync();
                        _cache?.Set(cacheKey, users, TimeSpan.FromSeconds(30));
                    }
                }
                finally { RoleUsersGate.Release(); }
            }

            return users
                .Where(u =>
                {
                    var r = (u.Role ?? string.Empty).Replace(" ", "").ToLowerInvariant();
                    return r == roleNorm
                           || string.Equals(u.Role, role, StringComparison.OrdinalIgnoreCase);
                })
                .Select(u => u.Username!)
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // إرسال إشعار لدور معين (زي Admin, Sales, etc.)
        public async Task NotifyRoleAsync(string title, string message, string role, string createdBy, string? formName = null, string? relatedTable = null, int? relatedId = null)
        {
            // Expand role → each active username (Flutter needs RecipientUser = username)
            var recipients = await ExpandRoleAsync(role);

            if (recipients.Count == 0)
            {
                // legacy fallback: single role row (web still matches via roles.Contains)
                _db.Notifications.Add(new Notification
                {
                    Title = title,
                    Message = message,
                    RecipientUser = role,
                    CreatedBy = createdBy,
                    FormName = formName,
                    RelatedTable = relatedTable,
                    RelatedId = relatedId,
                    CreatedAt = DateTime.Now
                });
                await _db.SaveChangesAsync();
                return;
            }

            var saved = new List<Notification>();
            foreach (var username in recipients)
            {
                if (string.Equals(username, createdBy, StringComparison.OrdinalIgnoreCase))
                    continue;

                var notification = new Notification
                {
                    Title = title,
                    Message = message,
                    RecipientUser = username,
                    CreatedBy = createdBy,
                    FormName = formName,
                    RelatedTable = relatedTable,
                    RelatedId = relatedId,
                    CreatedAt = DateTime.Now
                };
                _db.Notifications.Add(notification);
                saved.Add(notification);
            }

            await _db.SaveChangesAsync();

            // Optional FCM via mobile Node API — يُسلَّم لطابور الخلفية بدل الإرسال
            // المتسلسل داخل إجراء المستخدم (كان كل مستلم قد يعلّق الإجراء حتى 8 ثوانٍ).
            // العامل الخلفي يرسل بنفس الترتيب والحمولة والمهلة، وبمعرّف الصف
            // المحفوظ الآن حتى يُعلَّم الإشعار مقروءًا عند الضغط عليه.
            foreach (var notification in saved)
                EnqueuePushFor(notification);
        }

        // إرسال إشعار واحد لعدة مستخدمين محددين بحفظ واحد مجمّع
        // (بدل حفظ منفصل لكل مستلم كما في AddAsync داخل حلقة)
        public async Task AddToUsersAsync(string title, string message, IReadOnlyCollection<string> recipientUsers, string createdBy, string? formName = null, string? relatedTable = null, int? relatedId = null)
        {
            if (recipientUsers.Count == 0) return;

            var saved = new List<Notification>();
            foreach (var recipient in recipientUsers)
            {
                var notification = new Notification
                {
                    Title = title,
                    Message = message,
                    RecipientUser = recipient,
                    CreatedBy = createdBy,
                    FormName = formName,
                    RelatedTable = relatedTable,
                    RelatedId = relatedId,
                    CreatedAt = DateTime.Now
                };
                _db.Notifications.Add(notification);
                saved.Add(notification);
            }

            await _db.SaveChangesAsync();

            // دفع هاتف لكل مستلم كإشعارات الأدوار — كان الحفظ وحده بلا دفع
            foreach (var notification in saved)
                EnqueuePushFor(notification);
        }

        private IQueryable<Notification> BuildUserQuery(string username, List<string> roles)
        {
            return _db.Notifications
                .AsNoTracking()
                .Where(n => n.RecipientUser == username || roles.Contains(n.RecipientUser));
        }
    }

}