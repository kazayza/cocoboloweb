using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public partial class AttendanceService : IAttendanceService
{
    private readonly db24804Context _db;
    private readonly IAuditService _audit;
    private readonly NotificationService _notify;

    public AttendanceService(db24804Context db, IAuditService audit, NotificationService notify)
    {
        _db = db;
        _audit = audit;
        _notify = notify;
    }

    // أعمدة ربط البصمة بالفرع والموظف أُضيفت للكود قبل أن تصل لقاعدة
    // البيانات الحية، فكانت شاشة البصمات الخام تفشل برسالة أعمدة غير
    // موجودة. الإصلاح إضافة فقط: يضيف العمود الناقص عند أول استخدام،
    // ولا يحذف ولا يعدل أي بصمة قائمة، فلا يتوقف العمل على تشغيل سكربت.
    private static readonly SemaphoreSlim BiometricSchemaLock = new(1, 1);
    private static bool _biometricSchemaVerified;
    private static DateTime _biometricSchemaRetryAfterUtc = DateTime.MinValue;

    private async Task EnsureBiometricLogSchemaAsync()
    {
        if (_biometricSchemaVerified)
            return;
        if (DateTime.UtcNow < _biometricSchemaRetryAfterUtc)
            throw new InvalidOperationException("تعذر تجهيز سجلات البصمة حاليًا. تواصل مع مدير النظام.");

        await BiometricSchemaLock.WaitAsync();
        try
        {
            if (_biometricSchemaVerified)
                return;

            // كل خطوة في أمر مستقل حتى يرى SQL Server الأعمدة المضافة
            // قبل إنشاء العلاقات والقيد عليها.
            string[] steps =
            {
                @"IF COL_LENGTH('dbo.BiometricLog', 'DeviceBiometricCode') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD DeviceBiometricCode INT NULL;",
                @"IF COL_LENGTH('dbo.BiometricLog', 'EmployeeID') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD EmployeeID INT NULL;",
                @"IF COL_LENGTH('dbo.BiometricLog', 'BranchID') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD BranchID INT NULL;",
                @"IF COL_LENGTH('dbo.BiometricLog', 'SourceFile') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD SourceFile NVARCHAR(260) NULL;",
                @"IF COL_LENGTH('dbo.BiometricLog', 'ImportedBy') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD ImportedBy NVARCHAR(100) NULL;",
                @"IF COL_LENGTH('dbo.BiometricLog', 'ImportedAt') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD ImportedAt DATETIME NULL;",
                @"IF COL_LENGTH('dbo.BiometricLog', 'ImportStatus') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD ImportStatus NVARCHAR(30) NULL;",
                @"IF COL_LENGTH('dbo.BiometricLog', 'ImportError') IS NULL
                      ALTER TABLE dbo.BiometricLog ADD ImportError NVARCHAR(500) NULL;"
            };
            foreach (var step in steps)
                await _db.Database.ExecuteSqlRawAsync(step);

            // العلاقات وقيد منع التكرار تحسينات: فشل أي منها (بيانات
            // قديمة مكررة مثلًا) لا يوقف الشاشة، ومنع التكرار موجود
            // أيضًا في كود الاستيراد.
            string[] optionalSteps =
            {
                @"IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Employees')
                      ALTER TABLE dbo.BiometricLog WITH NOCHECK
                          ADD CONSTRAINT FK_BiometricLog_Employees
                          FOREIGN KEY (EmployeeID) REFERENCES dbo.Employees(EmployeeID);",
                @"IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Branches')
                      ALTER TABLE dbo.BiometricLog WITH NOCHECK
                          ADD CONSTRAINT FK_BiometricLog_Branches
                          FOREIGN KEY (BranchID) REFERENCES dbo.Branches(BranchID);",
                @"IF NOT EXISTS (SELECT 1 FROM sys.indexes
                                 WHERE name = N'UX_BiometricLog_Branch_Code_DateTime'
                                   AND object_id = OBJECT_ID(N'dbo.BiometricLog'))
                      CREATE UNIQUE INDEX UX_BiometricLog_Branch_Code_DateTime
                          ON dbo.BiometricLog(BranchID, DeviceBiometricCode, LogDate, LogTime)
                          WHERE BranchID IS NOT NULL AND DeviceBiometricCode IS NOT NULL;"
            };
            foreach (var step in optionalSteps)
            {
                try { await _db.Database.ExecuteSqlRawAsync(step); }
                catch { /* لا تصل رسالة قاعدة البيانات للمستخدم */ }
            }

            await BackfillBiometricLogIdentityAsync();

            _biometricSchemaVerified = true;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch
        {
            _biometricSchemaRetryAfterUtc = DateTime.UtcNow.AddMinutes(5);
            throw new InvalidOperationException("تعذر تجهيز سجلات البصمة حاليًا. تواصل مع مدير النظام.");
        }
        finally
        {
            BiometricSchemaLock.Release();
        }
    }

    // تعبئة آمنة للبصمات القديمة التي لا تحمل كود الموظف داخل الفرع
    // أو فرعه أو موظفه (استُوردت قبل وجود هذه الأعمدة). القواعد:
    // - لا نكتب فوق هوية موجودة أبدًا، ولا نمس الحضور أو الرواتب.
    // - الكود المكرر بين فروع وبصمة بلا فرع: لا نخمن صاحبها؛ تبقى
    //   «تحتاج حسمًا» ليربطها المسؤول موظفًا موظفًا من مراجعة
    //   البصمات الخام باختيار الفرع والموظف.
    // - التعبئة فقط عند صاحب وحيد: موظف واحد بالكود كله، أو موظف
    //   واحد بالكود داخل فرع البصمة.
    // - بصمة تصطدم بقيد منع التكرار (نفس الفرع والكود والوقت لبصمة
    //   أخرى) تُترك كما هي مع سبب واضح بدل إفشال الشاشة.
    private async Task BackfillBiometricLogIdentityAsync()
    {
        try
        {
            var incomplete = await _db.BiometricLogs
                .Where(b => b.BranchBiometricCode == null
                            || b.BranchId == null
                            || b.EmployeeId == null
                            || b.ImportStatus == null
                            || b.ImportStatus == "Unlinked"
                            || b.ImportStatus == "Ambiguous")
                .OrderBy(b => b.BiometricLogId)
                .ToListAsync();
            if (incomplete.Count == 0)
                return;

            var employees = await _db.Employees.AsNoTracking()
                .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.BranchId })
                .ToListAsync();
            var employeeById = employees.ToDictionary(e => e.EmployeeId);
            var ownersByCode = employees
                .Where(e => e.BioEmployeeId.HasValue)
                .GroupBy(e => e.BioEmployeeId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            // مفاتيح محجوزة فعلًا بقيد منع التكرار.
            var occupied = (await _db.BiometricLogs.AsNoTracking()
                    .Where(b => b.BranchId.HasValue && b.BranchBiometricCode.HasValue)
                    .Select(b => new { b.BiometricLogId, b.BranchId, b.BranchBiometricCode, b.LogDate, b.LogTime })
                    .ToListAsync())
                .GroupBy(b => $"{b.BranchId}|{b.BranchBiometricCode}|{b.LogDate.Date:yyyyMMdd}|{b.LogTime:HHmmss}")
                .ToDictionary(g => g.Key, g => g.First().BiometricLogId);

            var changed = false;
            foreach (var log in incomplete)
            {
                var internalEmployeeId = AttendanceIdentity.EmployeeIdFromInternalCode(log.BiometricCode);
                var knownEmployeeId = log.EmployeeId ?? internalEmployeeId;
                var knownEmployee = knownEmployeeId.HasValue
                    && employeeById.TryGetValue(knownEmployeeId.Value, out var found)
                        ? found : null;

                int? deviceCode = log.BranchBiometricCode
                    ?? (internalEmployeeId.HasValue
                        ? knownEmployee?.BioEmployeeId
                        : log.BiometricCode);

                var owners = deviceCode.HasValue
                    && ownersByCode.TryGetValue(deviceCode.Value, out var list)
                        ? list : new();
                var branchOwners = log.BranchId.HasValue
                    ? owners.Where(e => e.BranchId == log.BranchId.Value).ToList()
                    : new();

                var employee = knownEmployee
                    ?? (branchOwners.Count == 1 ? branchOwners[0]
                        : owners.Count == 1
                          && (!log.BranchId.HasValue
                              || !owners[0].BranchId.HasValue
                              || owners[0].BranchId == log.BranchId.Value)
                            ? owners[0] : null);

                var branchId = log.BranchId ?? employee?.BranchId;
                deviceCode ??= employee?.BioEmployeeId;

                // اصطدام بقيد منع التكرار: لا نعبئ هوية تصطدم ببصمة أخرى.
                if (branchId.HasValue && deviceCode.HasValue
                    && occupied.TryGetValue(
                        $"{branchId}|{deviceCode}|{log.LogDate.Date:yyyyMMdd}|{log.LogTime:HHmmss}",
                        out var occupantId)
                    && occupantId != log.BiometricLogId)
                {
                    if (log.ImportStatus != "Linked" && log.ImportError == null)
                    {
                        log.ImportStatus = "Ambiguous";
                        log.ImportError =
                            $"بصمة مكررة بالكود {deviceCode} في نفس الفرع والوقت؛ راجعها قبل الربط.";
                        changed = true;
                    }
                    continue;
                }

                if (log.BranchBiometricCode != deviceCode && deviceCode.HasValue)
                { log.BranchBiometricCode = deviceCode; changed = true; }
                if (log.BranchId != branchId && branchId.HasValue)
                { log.BranchId = branchId; changed = true; }
                if (branchId.HasValue && deviceCode.HasValue)
                    occupied[$"{branchId}|{deviceCode}|{log.LogDate.Date:yyyyMMdd}|{log.LogTime:HHmmss}"]
                        = log.BiometricLogId;

                if (employee != null)
                {
                    if (log.EmployeeId != employee.EmployeeId)
                    { log.EmployeeId = employee.EmployeeId; changed = true; }
                    var internalCode = AttendanceIdentity.InternalCode(employee.EmployeeId);
                    if (log.BiometricCode != internalCode)
                    { log.BiometricCode = internalCode; changed = true; }
                    if (log.ImportStatus != "Linked")
                    { log.ImportStatus = "Linked"; changed = true; }
                    if (log.ImportError != null)
                    { log.ImportError = null; changed = true; }
                }
                else if (log.ImportStatus != "Linked")
                {
                    var ambiguous = branchOwners.Count > 1
                        || (!log.BranchId.HasValue && owners.Count > 1);
                    var status = ambiguous ? "Ambiguous" : "Unlinked";
                    var error = ambiguous
                        ? $"كود {deviceCode} مكرر بين أكثر من موظف أو فرع ولم يُحدد صاحب هذه البصمة؛ اختر الفرع والموظف من زر «ربط بموظف»."
                        : log.BranchId.HasValue
                            ? $"كود {deviceCode} غير مرتبط بموظف في هذا الفرع."
                            : $"كود {deviceCode} غير مرتبط بموظف، ولم يُحدد فرع هذه البصمة.";
                    if (log.ImportStatus != status)
                    { log.ImportStatus = status; changed = true; }
                    if (log.ImportError != error)
                    { log.ImportError = error; changed = true; }
                }
            }

            if (changed)
                await _db.SaveChangesAsync();
        }
        catch
        {
            // التعبئة تحسين للبيانات القديمة؛ فشلها لا يوقف الشاشة،
            // ونفصل أي تعديل معلق حتى لا يلوث حفظًا لاحقًا في الطلب نفسه.
            foreach (var entry in _db.ChangeTracker.Entries<BiometricLog>().ToList())
                entry.State = EntityState.Detached;
        }
    }

    private sealed record EmployeeMatch(
        int EmployeeId, int? BioEmployeeId, string FullName,
        string? Department, int? BranchId, string? NationalId);

    // مطابقة اسم الموظف في الذاكرة بتوحيد عربي، نفس إصلاح بحث
    // البصمات الخام: كل كلمة في البحث يجب أن توجد في الاسم أو
    // القسم أو الرقم القومي، فلا تمنع المسافات الزائدة أو ترتيب
    // الكلمات أو «ى/ي» و«ة/ه» والهمزات ظهور الموظف، ولا نعتمد
    // على ترجمة LIKE/التوحيد داخل قاعدة البيانات (جدول الموظفين
    // صغير). تُستخدم في سجل الحضور وإحصائياته واقتراحات البحث.
    private async Task<List<EmployeeMatch>> MatchEmployeesAsync(
        string? searchText, string? department, int? employeeId, int? branchId,
        bool includeNationalId = true, CancellationToken cancellationToken = default)
    {
        var employees = await _db.Employees.AsNoTracking()
            .Select(e => new EmployeeMatch(
                e.EmployeeId, e.BioEmployeeId, e.FullName,
                e.Department, e.BranchId, e.NationalId))
            .ToListAsync(cancellationToken);

        IEnumerable<EmployeeMatch> matched = employees;
        if (employeeId.HasValue)
            matched = matched.Where(e => e.EmployeeId == employeeId.Value);
        if (!string.IsNullOrWhiteSpace(department))
            matched = matched.Where(e => e.Department == department);
        if (branchId.HasValue)
            matched = matched.Where(e => e.BranchId == branchId.Value);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var searchTokens = searchText.Trim()
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.NormalizeForSearch())
                .Where(t => t.Length > 0)
                .Distinct()
                .ToList();
            if (searchTokens.Count == 0)
                return new List<EmployeeMatch>();
            matched = matched.Where(e => searchTokens.All(token =>
                e.FullName.NormalizeForSearch().Contains(token)
                || (e.Department ?? "").NormalizeForSearch().Contains(token)
                || (includeNationalId
                    && ((e.NationalId ?? "").NormalizeForSearch().Contains(token)
                        || (token.PhoneDigits().Length >= 3
                            && (e.NationalId ?? "").PhoneDigits().Contains(token.PhoneDigits()))))));
        }

        return matched.ToList();
    }

    // اقتراحات أسماء الموظفين أثناء الكتابة في حقل بحث سجل
    // الحضور بالاسم أو القسم، وكل الموظفين لا النشطين
    // فقط لأن السجل يعرض حضور من ترك العمل أيضًا. لا تُعاد
    // بيانات حساسة (رقم قومي/راتب) مع الاقتراح.
    public async Task<List<EmployeeListDto>> SearchAttendanceEmployeesAsync(
        string searchText, ClaimsPrincipal? user, int? branchId = null, int maxResults = 20,
        CancellationToken cancellationToken = default)
    {
        // نفس بوابة عرض سجل الحضور في الشاشة، مفروضة في الخدمة:
        // الاقتراحات لا تكشف أسماء الموظفين لمن لا يرى السجل أصلًا.
        if (string.IsNullOrWhiteSpace(searchText)
            || !AppAuthorization.HasClaimOrRole(user,
                new[] { "frm_Attendance:View" },
                new[] { "Account", "AccountManager", "HrManager", "HRManager" }))
            return new List<EmployeeListDto>();
        cancellationToken.ThrowIfCancellationRequested();

        // عنوان الحقل «بحث (اسم / قسم)»: الاقتراحات بالاسم والقسم
        // فقط، ولا يُطابَق الرقم القومي هنا.
        var matched = await MatchEmployeesAsync(
            searchText, null, null, branchId,
            includeNationalId: false, cancellationToken: cancellationToken);
        var items = matched
            .OrderBy(e => e.FullName)
            .Take(maxResults)
            .Select(e => new EmployeeListDto
            {
                EmployeeId = e.EmployeeId,
                FullName = e.FullName,
                Department = e.Department,
                BioEmployeeId = e.BioEmployeeId,
                BranchId = e.BranchId
            })
            .ToList();

        if (items.Any(x => x.BranchId.HasValue))
        {
            var branchIds = items.Where(x => x.BranchId.HasValue)
                .Select(x => x.BranchId!.Value).Distinct().ToList();
            var names = await _db.Branches.AsNoTracking()
                .Where(b => branchIds.Contains(b.BranchId))
                .Select(b => new { b.BranchId, b.BranchNameAr })
                .ToDictionaryAsync(b => b.BranchId, b => b.BranchNameAr, cancellationToken);
            foreach (var item in items)
            {
                if (item.BranchId.HasValue && names.TryGetValue(item.BranchId.Value, out var name))
                    item.BranchName = name;
            }
        }

        return items;
    }

    // أكواد سجلات الحضور للموظفين المطابقين: الكود الداخلي دائمًا،
    // أما كود البصمة الخام فيُضاف فقط إذا كان كل مالكيه داخل
    // المطابقين. الكود قد يتكرر بين الفروع وسجل الحضور لا يحمل
    // فرعًا، فإضافته عند اختيار موظف واحد تسحب حضور موظف فرع آخر
    // بنفس الكود؛ عندها يبقى الكود الداخلي وحده هو المفتاح الآمن.
    private async Task<List<int>> ResolveAttendanceCodesAsync(List<EmployeeMatch> matchingEmployees)
    {
        var codes = matchingEmployees
            .Select(e => AttendanceIdentity.InternalCode(e.EmployeeId))
            .ToHashSet();
        var rawCodes = matchingEmployees
            .Where(e => e.BioEmployeeId.HasValue)
            .Select(e => e.BioEmployeeId!.Value)
            .Distinct()
            .ToList();
        if (rawCodes.Count == 0)
            return codes.ToList();

        var owners = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId.HasValue && rawCodes.Contains(e.BioEmployeeId.Value))
            .Select(e => new { e.EmployeeId, Bio = e.BioEmployeeId!.Value })
            .ToListAsync();
        var matchingIds = matchingEmployees.Select(e => e.EmployeeId).ToHashSet();
        foreach (var group in owners.GroupBy(o => o.Bio))
        {
            if (group.All(o => matchingIds.Contains(o.EmployeeId)))
                codes.Add(group.Key);
        }
        return codes.ToList();
    }

    // ════════════════════════════════════════════════════════════
    //  جلب قائمة الحضور
    // ════════════════════════════════════════════════════════════
    public async Task<PagedResult<AttendanceListDto>> GetAttendanceAsync(AttendanceFilterDto filter)
    {
        var query = _db.Attendances.AsNoTracking().AsQueryable();

        // === الفلاتر ===
        if (filter.DateFrom.HasValue)
            query = query.Where(a => a.LogDate >= filter.DateFrom.Value.Date);

        if (filter.DateTo.HasValue)
            query = query.Where(a => a.LogDate <= filter.DateTo.Value.Date);

        if (filter.BiometricCode.HasValue)
        {
            var codeEmployees = await _db.Employees.AsNoTracking()
                .Where(e => e.BioEmployeeId == filter.BiometricCode.Value
                            && (!filter.BranchId.HasValue || e.BranchId == filter.BranchId.Value))
                .Select(e => e.EmployeeId)
                .ToListAsync();
            var codes = codeEmployees.Select(AttendanceIdentity.InternalCode).ToList();
            codes.Add(filter.BiometricCode.Value);
            query = query.Where(a => codes.Contains(a.BiometricCode));
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
            query = query.Where(a => a.Status == filter.Status);

        if (filter.LateOnly == true)
            query = query.Where(a => a.LateMinutes > 0);

        if (filter.AbsentOnly == true)
            query = query.Where(a => a.Status == AttendanceStatus.Absent ||
                                     ((a.Status == null || a.Status == "") && a.TimeIn == null && a.TimeOut == null));

        // === البحث بالاسم أو القسم أو الفرع ===
        List<int>? matchingBiometricCodes = null;
        if (!string.IsNullOrWhiteSpace(filter.SearchText) ||
            !string.IsNullOrWhiteSpace(filter.Department) ||
            filter.EmployeeId.HasValue ||
            filter.BranchId.HasValue)
        {
            // المطابقة في الذاكرة بتوحيد عربي (نفس بحث البصمات
            // الخام والاقتراحات)، وتشمل فلتر الفرع الاختياري.
            var matchingEmployees = await MatchEmployeesAsync(
                filter.SearchText, filter.Department, filter.EmployeeId, filter.BranchId);
            matchingBiometricCodes = await ResolveAttendanceCodesAsync(matchingEmployees);

            if (matchingBiometricCodes.Any())
                query = query.Where(a => matchingBiometricCodes.Contains(a.BiometricCode));
            else
                return new PagedResult<AttendanceListDto> { Items = new(), TotalCount = 0 };
        }

        // === العدد الكلي ===
        var totalCount = await query.CountAsync();

        // === الترتيب ===
        query = filter.SortDescending
            ? query.OrderByDescending(a => a.LogDate).ThenByDescending(a => a.AttendanceId)
            : query.OrderBy(a => a.LogDate).ThenBy(a => a.AttendanceId);

        // === الصفحات ===
        var items = await query
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(a => new AttendanceListDto
            {
                AttendanceId = a.AttendanceId,
                BiometricCode = a.BiometricCode,
                LogDate = a.LogDate,
                TimeIn = a.TimeIn,
                TimeOut = a.TimeOut,
                Status = a.Status,
                TotalHours = a.TotalHours,
                LateMinutes = a.LateMinutes,
                EarlyLeaveMinutes = a.EarlyLeaveMinutes,
                PenaltyHours = a.PenaltyHours
            })
            .ToListAsync();

        // === ربط بيانات الموظفين ===
        await FillEmployeeData(items);

        return new PagedResult<AttendanceListDto>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize
        };
    }

    // ════════════════════════════════════════════════════════════
    //  جلب سجل حضور واحد
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceListDto?> GetAttendanceByIdAsync(int attendanceId)
    {
        var attendance = await _db.Attendances.AsNoTracking()
            .FirstOrDefaultAsync(a => a.AttendanceId == attendanceId);

        if (attendance == null) return null;

        var dto = new AttendanceListDto
        {
            AttendanceId = attendance.AttendanceId,
            BiometricCode = attendance.BiometricCode,
            LogDate = attendance.LogDate,
            TimeIn = attendance.TimeIn,
            TimeOut = attendance.TimeOut,
            Status = attendance.Status,
            TotalHours = attendance.TotalHours,
            LateMinutes = attendance.LateMinutes,
            EarlyLeaveMinutes = attendance.EarlyLeaveMinutes,
            PenaltyHours = attendance.PenaltyHours
        };

        await FillEmployeeData(new List<AttendanceListDto> { dto });
        return dto;
    }

    // ════════════════════════════════════════════════════════════
    //  الإحصائيات
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceStatisticsDto> GetStatisticsAsync(AttendanceFilterDto filter)
    {
        var query = _db.Attendances.AsNoTracking().AsQueryable();

        if (filter.DateFrom.HasValue)
            query = query.Where(a => a.LogDate >= filter.DateFrom.Value.Date);

        if (filter.DateTo.HasValue)
            query = query.Where(a => a.LogDate <= filter.DateTo.Value.Date);

        if (filter.BiometricCode.HasValue)
        {
            var codeEmployees = await _db.Employees.AsNoTracking()
                .Where(e => e.BioEmployeeId == filter.BiometricCode.Value
                            && (!filter.BranchId.HasValue || e.BranchId == filter.BranchId.Value))
                .Select(e => e.EmployeeId)
                .ToListAsync();
            var codes = codeEmployees.Select(AttendanceIdentity.InternalCode).ToList();
            codes.Add(filter.BiometricCode.Value);
            query = query.Where(a => codes.Contains(a.BiometricCode));
        }

        // الإحصائيات تتبع نفس بحث السجل واختيار الموظف والقسم
        // والفرع، بنفس المطابقة في الذاكرة، حتى لا تعرض بطاقات
        // الشاشة أرقام كل الموظفين والسجل يعرض موظفًا واحدًا.
        if (!string.IsNullOrWhiteSpace(filter.SearchText) ||
            !string.IsNullOrWhiteSpace(filter.Department) ||
            filter.EmployeeId.HasValue ||
            filter.BranchId.HasValue)
        {
            var matchingEmployees = await MatchEmployeesAsync(
                filter.SearchText, filter.Department, filter.EmployeeId, filter.BranchId);
            var matchingBiometricCodes = await ResolveAttendanceCodesAsync(matchingEmployees);

            if (!matchingBiometricCodes.Any())
                return new AttendanceStatisticsDto();

            query = query.Where(a => matchingBiometricCodes.Contains(a.BiometricCode));
        }

        var records = await query.ToListAsync();

        if (!records.Any())
            return new AttendanceStatisticsDto();

        var totalRecords = records.Count;
        var totalEmployees = records.Select(r => r.BiometricCode).Distinct().Count();
        var totalDays = records.Select(r => r.LogDate.Date).Distinct().Count();

        var workingRecords = records.Where(IsWorkingAttendanceRecord).ToList();
        var presentCount = workingRecords.Count(IsPresentAttendanceRecord);
        var absentCount = workingRecords.Count(IsAbsentAttendanceRecord);
        var lateCount = workingRecords.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0);
        var earlyLeaveCount = workingRecords.Count(a => a.Status == AttendanceStatus.EarlyLeave || (a.EarlyLeaveMinutes ?? 0) > 0);

        var totalHours = workingRecords.Sum(a => a.TotalHours ?? 0);
        var totalLateMinutes = workingRecords.Sum(a => a.LateMinutes ?? 0);
        var totalPenaltyHours = workingRecords.Sum(a => a.PenaltyHours ?? 0);
        var attendanceBase = workingRecords.Count;

        return new AttendanceStatisticsDto
        {
            TotalRecords = totalRecords,
            TotalEmployees = totalEmployees,
            TotalDays = totalDays,
            PresentCount = presentCount,
            AbsentCount = absentCount,
            LateCount = lateCount,
            EarlyLeaveCount = earlyLeaveCount,
            TotalHours = totalHours,
            AverageHours = presentCount > 0 ? Math.Round(totalHours / presentCount, 1) : 0,
            AverageHoursPerEmployee = totalEmployees > 0 ? Math.Round(totalHours / totalEmployees, 1) : 0,
            TotalLateMinutes = totalLateMinutes,
            TotalPenaltyHours = totalPenaltyHours,
            AttendanceRate = attendanceBase > 0 ? Math.Round((decimal)presentCount / attendanceBase * 100, 1) : 0,
            AbsenceRate = attendanceBase > 0 ? Math.Round((decimal)absentCount / attendanceBase * 100, 1) : 0,
            LateRate = presentCount > 0 ? Math.Round((decimal)lateCount / presentCount * 100, 1) : 0
        };
    }
    public async Task<AttendanceStatisticsDto> GetTodayStatisticsAsync(int? branchId = null)
    {
        var today = DateTime.Today;

        var todayRecords = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate == today)
            .ToListAsync();

        var workingToday = todayRecords.Where(IsWorkingAttendanceRecord).ToList();

        var trackedEmployeesQuery = _db.Employees.AsNoTracking()
            .Where(e => (e.Status == "نشط" || e.Status == "Active") && e.BioEmployeeId.HasValue);

        if (branchId.HasValue)
            trackedEmployeesQuery = trackedEmployeesQuery.Where(e => e.BranchId == branchId.Value);

        var trackedEmployees = await trackedEmployeesQuery.CountAsync();

        var presentCount = workingToday.Count(IsPresentAttendanceRecord);
        var lateCount = workingToday.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0);
        var absentCount = workingToday.Count(IsAbsentAttendanceRecord);

        return new AttendanceStatisticsDto
        {
            TotalRecords = todayRecords.Count,
            TotalEmployees = trackedEmployees,
            TotalDays = 1,
            PresentCount = presentCount,
            AbsentCount = absentCount,
            LateCount = lateCount,
            TodayPresent = presentCount,
            TodayAbsent = absentCount,
            TodayLate = lateCount,
            TotalHours = workingToday.Sum(a => a.TotalHours ?? 0),
            AverageHours = presentCount > 0 ? Math.Round(workingToday.Sum(a => a.TotalHours ?? 0) / presentCount, 1) : 0,
            AttendanceRate = workingToday.Count > 0 ? Math.Round((decimal)presentCount / workingToday.Count * 100, 1) : 0,
            LateRate = presentCount > 0 ? Math.Round((decimal)lateCount / presentCount * 100, 1) : 0
        };
    }

    // ════════════════════════════════════════════════════════════
    //  Dashboard Data
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceDashboardDto> GetDashboardDataAsync(DateTime? dateFrom = null, DateTime? dateTo = null, int? branchId = null)
    {
        var fromDate = dateFrom ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var toDate = dateTo ?? DateTime.Today;

        var dashboard = new AttendanceDashboardDto();

        // 1. الإحصائيات العامة
        dashboard.Statistics = await GetStatisticsAsync(new AttendanceFilterDto
        {
            DateFrom = fromDate,
            DateTo = toDate,
            BranchId = branchId
        });

        // إضافة إحصائيات اليوم
        var todayStats = await GetTodayStatisticsAsync(branchId);
        dashboard.Statistics.TodayPresent = todayStats.TodayPresent;
        dashboard.Statistics.TodayAbsent = todayStats.TodayAbsent;
        dashboard.Statistics.TodayLate = todayStats.TodayLate;

        // (12-H10) متوسط وقت الوصول اليوم — بديل الرقم الثابت (08:12) اللي كان مكتوب في الشاشة
        var todayArrivals = (await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate == DateTime.Today && a.TimeIn != null)
            .Select(a => a.TimeIn)
            .ToListAsync())
            .Where(t => t.HasValue)
            .Select(t => t!.Value)
            .ToList();

        if (todayArrivals.Count > 0)
        {
            var avgMinutes = todayArrivals.Average(t => t.Hour * 60 + t.Minute);
            dashboard.Statistics.AvgArrivalTime = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Round(avgMinutes)));
        }

        // 2. الاتجاه اليومي
        var dailyData = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= fromDate && a.LogDate <= toDate)
            .GroupBy(a => a.LogDate)
            .Select(g => new DailyAttendanceSummary
            {
                Date = g.Key,
                PresentCount = g.Count(a => (a.TimeIn != null) || a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.Late || a.Status == AttendanceStatus.Errand || a.Status == AttendanceStatus.EarlyLeave),
                AbsentCount = g.Count(a => a.Status == AttendanceStatus.Absent),
                LateCount = g.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0)
            })
            .OrderBy(d => d.Date)
            .ToListAsync();

        foreach (var day in dailyData)
        {
            day.DayName = day.Date.ToString("ddd", new System.Globalization.CultureInfo("ar-EG"));
            var total = day.PresentCount + day.AbsentCount;
            day.AttendanceRate = total > 0 ? Math.Round((decimal)day.PresentCount / total * 100, 1) : 0;
        }
        dashboard.DailyTrend = dailyData;

        // 3. حسب القسم
        var employeesWithDept = await _db.Employees.AsNoTracking()
            .Where(e => e.Status == "نشط" && e.BioEmployeeId.HasValue)
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.Department })
            .ToListAsync();

        var attendanceInPeriod = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= fromDate && a.LogDate <= toDate)
            .ToListAsync();

        var byDepartment = employeesWithDept
            .GroupBy(e => e.Department ?? "بدون قسم")
            .Select(g =>
            {
                var deptCodes = g.SelectMany(e => AttendanceIdentity.CodesForEmployee(e.EmployeeId, e.BioEmployeeId)).ToHashSet();
                var deptAttendance = attendanceInPeriod.Where(a => deptCodes.Contains(a.BiometricCode)).ToList();
                var workingRecords = deptAttendance.Where(IsWorkingAttendanceRecord).ToList();
                var presentCount = workingRecords.Count(IsPresentAttendanceRecord);
                var absentCount = workingRecords.Count(IsAbsentAttendanceRecord);
                var totalRecords = workingRecords.Count;

                return new DepartmentAttendanceSummary
                {
                    Department = g.Key,
                    EmployeeCount = g.Count(),
                    PresentCount = presentCount,
                    AbsentCount = absentCount,
                    AttendanceRate = totalRecords > 0 ? Math.Round((decimal)presentCount / totalRecords * 100, 1) : 0,
                    AverageHours = presentCount > 0 ? Math.Round(workingRecords.Sum(a => a.TotalHours ?? 0) / presentCount, 1) : 0
                };
            })
            .OrderByDescending(d => d.AttendanceRate)
            .ToList();

        dashboard.ByDepartment = byDepartment;

        // 4. أفضل الموظفين
        var employeeRanks = await GetEmployeeRanksAsync(fromDate, toDate);
        dashboard.TopEmployees = employeeRanks.OrderByDescending(e => e.AttendanceRate).Take(5).ToList();
        dashboard.BottomEmployees = employeeRanks.Where(e => e.AttendanceRate < 100).OrderBy(e => e.AttendanceRate).Take(5).ToList();

        // 5. آخر البصمات
        dashboard.RecentLogs = await GetRecentLogsAsync();

        // 6. توزيع ساعات اليوم
        dashboard.TodayHourlyDistribution = await GetTodayHourlyDistributionAsync();

        return dashboard;
    }

    private async Task<List<EmployeeAttendanceRank>> GetEmployeeRanksAsync(DateTime fromDate, DateTime toDate)
    {
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.Status == "نشط" && e.BioEmployeeId.HasValue)
            .Select(e => new { e.EmployeeId, e.FullName, e.Department, e.BioEmployeeId })
            .ToListAsync();

        var attendanceData = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= fromDate && a.LogDate <= toDate)
            .ToListAsync();

        var workingDays = GetWorkingDays(fromDate, toDate, false);

        var ranks = employees.Select(emp =>
        {
            var empCodes = AttendanceIdentity.CodesForEmployee(emp.EmployeeId, emp.BioEmployeeId).ToHashSet();
            var empAttendance = attendanceData.Where(a => empCodes.Contains(a.BiometricCode))
                .GroupBy(a => a.LogDate.Date)
                .Select(g => g.OrderByDescending(a => AttendanceIdentity.IsInternalCode(a.BiometricCode)).First())
                .ToList();
            var presentDays = empAttendance.Count(IsPresentAttendanceRecord);
            var explicitAbsence = empAttendance.Count(IsAbsentAttendanceRecord);

            return new EmployeeAttendanceRank
            {
                EmployeeId = emp.EmployeeId,
                EmployeeName = emp.FullName,
                Department = emp.Department,
                PresentDays = presentDays,
                AbsentDays = Math.Max(explicitAbsence, workingDays - presentDays),
                LateDays = empAttendance.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0),
                AttendanceRate = workingDays > 0 ? Math.Round((decimal)presentDays / workingDays * 100, 1) : 0,
                TotalHours = empAttendance.Sum(a => a.TotalHours ?? 0)
            };
        }).ToList();

        return ranks;
    }

    private async Task<List<RecentAttendanceLog>> GetRecentLogsAsync()
    {
        await EnsureBiometricLogSchemaAsync();
        var today = DateTime.Today;
        
        var logs = await _db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate == today)
            .OrderByDescending(b => b.LogTime)
            .Take(10)
            .ToListAsync();

        var employeeIds = logs.Where(l => l.EmployeeId.HasValue).Select(l => l.EmployeeId!.Value).Distinct().ToList();
        var biometricCodes = logs.Select(l => l.BranchBiometricCode ?? l.BiometricCode).Distinct().ToList();
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => employeeIds.Contains(e.EmployeeId)
                        || (e.BioEmployeeId.HasValue && biometricCodes.Contains(e.BioEmployeeId.Value)))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.BranchId, e.FullName, e.Department })
            .ToListAsync();

        var result = logs.Select(l =>
        {
            var branchCode = l.BranchBiometricCode ?? l.BiometricCode;
            var emp = l.EmployeeId.HasValue
                ? employees.FirstOrDefault(e => e.EmployeeId == l.EmployeeId.Value)
                : employees.Where(e => e.BioEmployeeId == branchCode
                                       && (!l.BranchId.HasValue || e.BranchId == l.BranchId.Value)).ToList() is { Count: 1 } one ? one[0] : null;
            var isFirstLog = !logs.Any(x => x.EmployeeId == l.EmployeeId && x.BranchId == l.BranchId
                                            && (x.BranchBiometricCode ?? x.BiometricCode) == branchCode && x.LogTime < l.LogTime);
            
            return new RecentAttendanceLog
            {
                BiometricCode = branchCode,
                EmployeeName = emp?.FullName ?? $"كود: {branchCode}",
                Department = emp?.Department,
                LogTime = l.LogTime,
                LogType = isFirstLog ? "حضور" : "انصراف",
                IsLate = isFirstLog && l.LogTime > new TimeOnly(8, 0)
            };
        }).ToList();

        return result;
    }

    private async Task<List<HourlyDistribution>> GetTodayHourlyDistributionAsync()
    {
        await EnsureBiometricLogSchemaAsync();
        var today = DateTime.Today;
        
        var logs = await _db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate == today)
            .ToListAsync();

        var distribution = Enumerable.Range(6, 12) // من 6 صباحاً حتى 6 مساءً
            .Select(hour => new HourlyDistribution
            {
                Hour = hour,
                Count = logs.Count(l => l.LogTime.Hour == hour)
            })
            .ToList();

        return distribution;
    }

    // ════════════════════════════════════════════════════════════
    //  تعديل سجل حضور
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> UpdateAttendanceAsync(AttendanceEditDto dto, string currentUserName)
    {
        var attendance = await _db.Attendances.FindAsync(dto.AttendanceId);
        if (attendance == null)
            return (false, "سجل الحضور غير موجود.");

        try
        {
            var oldData = new
            {
                attendance.TimeIn,
                attendance.TimeOut,
                attendance.Status,
                attendance.TotalHours,
                attendance.LateMinutes,
                attendance.EarlyLeaveMinutes
            };

            var employeeId = dto.EmployeeId ?? AttendanceIdentity.EmployeeIdFromInternalCode(attendance.BiometricCode);
            var (expectedIn, expectedOut) = await GetExpectedShiftWindowAsync(employeeId, dto.BiometricCode, dto.LogDate);
            ApplyAttendanceEditValues(attendance, dto, expectedIn, expectedOut);

            await _db.SaveChangesAsync();

            // تسجيل في الـ Audit
            await _audit.LogAsync<object?>("Attendance", "Update",
                dto.AttendanceId.ToString(),
                oldData,
                new
                {
                    dto.TimeIn,
                    dto.TimeOut,
                    dto.Status,
                    attendance.TotalHours,
                    dto.EditReason
                },
                currentUserName);

            return (true, "تم تعديل سجل الحضور بنجاح.");
        }
        catch (Exception ex)
        {
            return (false, $"حدث خطأ: {ex.Message}");
        }
    }

    public async Task<(bool Success, string Message, int? AttendanceId)> UpsertAttendanceAsync(AttendanceEditDto dto, string currentUserName)
    {
        if (!dto.EmployeeId.HasValue && dto.BiometricCode <= 0)
            return (false, "اختر الموظف أولًا.", null);

        var employees = await _db.Employees.AsNoTracking()
            .Where(e => (dto.EmployeeId.HasValue && e.EmployeeId == dto.EmployeeId.Value)
                        || (!dto.EmployeeId.HasValue && e.BioEmployeeId == dto.BiometricCode))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.BranchId })
            .ToListAsync();
        if (employees.Count == 0)
            return (false, "الموظف غير موجود.", null);
        if (employees.Count > 1)
            return (false, "كود البصمة مكرر بين أكثر من فرع؛ اختر الموظف نفسه حتى لا يختلط الحضور.", null);

        var employee = employees[0];
        var internalCode = AttendanceIdentity.InternalCode(employee.EmployeeId);
        var codes = AttendanceIdentity.CodesForEmployee(employee.EmployeeId, employee.BioEmployeeId);

        try
        {
            var attendance = dto.AttendanceId > 0
                ? await _db.Attendances.FirstOrDefaultAsync(a => a.AttendanceId == dto.AttendanceId)
                : (await _db.Attendances
                    .Where(a => codes.Contains(a.BiometricCode) && a.LogDate.Date == dto.LogDate.Date)
                    .ToListAsync())
                    .OrderByDescending(a => a.BiometricCode == internalCode)
                    .FirstOrDefault();

            var isNew = attendance == null;
            object? oldData = null;

            if (attendance == null)
            {
                attendance = new Attendance
                {
                    BiometricCode = internalCode,
                    LogDate = dto.LogDate.Date
                };
                _db.Attendances.Add(attendance);
            }
            else
            {
                oldData = new
                {
                    attendance.TimeIn,
                    attendance.TimeOut,
                    attendance.Status,
                    attendance.TotalHours,
                    attendance.LateMinutes,
                    attendance.EarlyLeaveMinutes
                };
            }

            attendance.BiometricCode = internalCode;
            attendance.LogDate = dto.LogDate.Date;

            var (expectedIn, expectedOut) = await GetExpectedShiftWindowAsync(employee.EmployeeId, employee.BioEmployeeId ?? dto.BiometricCode, dto.LogDate);
            ApplyAttendanceEditValues(attendance, dto, expectedIn, expectedOut);

            await _db.SaveChangesAsync();

            await _audit.LogAsync("Attendance", isNew ? "Insert" : "Update",
                attendance.AttendanceId.ToString(),
                oldData,
                new
                {
                    attendance.BiometricCode,
                    attendance.LogDate,
                    attendance.TimeIn,
                    attendance.TimeOut,
                    attendance.Status,
                    attendance.TotalHours,
                    attendance.LateMinutes,
                    attendance.EarlyLeaveMinutes,
                    dto.EditReason,
                    Source = "ManualDailyEntry"
                },
                currentUserName);

            return (true,
                isNew ? "تم إنشاء سجل الحضور اليدوي بنجاح." : "تم تحديث سجل الحضور اليدوي بنجاح.",
                attendance.AttendanceId);
        }
        catch (Exception ex)
        {
            return (false, $"حدث خطأ: {ex.Message}", null);
        }
    }

    // ════════════════════════════════════════════════════════════
    //  حذف سجل حضور
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> DeleteAttendanceAsync(int attendanceId, string currentUserName)
    {
        var attendance = await _db.Attendances.FindAsync(attendanceId);
        if (attendance == null)
            return (false, "سجل الحضور غير موجود.");

        try
        {
            var oldData = new
            {
                attendance.BiometricCode,
                attendance.LogDate,
                attendance.TimeIn,
                attendance.TimeOut,
                attendance.Status
            };

            _db.Attendances.Remove(attendance);
            await _db.SaveChangesAsync();

            await _audit.LogAsync<object?>("Attendance", "Delete",
                attendanceId.ToString(), oldData, null, currentUserName);

            return (true, "تم حذف سجل الحضور بنجاح.");
        }
        catch (Exception ex)
        {
            return (false, $"حدث خطأ: {ex.Message}");
        }
    }

    // ════════════════════════════════════════════════════════════
    //  تقرير الحضور الشهري
    // ════════════════════════════════════════════════════════════
    public async Task<List<AttendanceReportDto>> GetAttendanceReportAsync(AttendanceReportFilterDto filter)
    {
        // جلب الموظفين
        var employeesQuery = _db.Employees.AsNoTracking()
            .Where(e => e.Status == "نشط" && e.BioEmployeeId.HasValue);

        if (filter.EmployeeId.HasValue)
            employeesQuery = employeesQuery.Where(e => e.EmployeeId == filter.EmployeeId.Value);

        if (!string.IsNullOrWhiteSpace(filter.Department))
            employeesQuery = employeesQuery.Where(e => e.Department == filter.Department);

        // ⭐ فلتر الفرع (اختياري — Null = كل الفروع)
        if (filter.BranchId.HasValue)
            employeesQuery = employeesQuery.Where(e => e.BranchId == filter.BranchId.Value);

        var employees = await employeesQuery
            .Select(e => new { e.EmployeeId, e.FullName, e.Department, e.BioEmployeeId })
            .ToListAsync();

        // جلب سجلات الحضور
        var biometricCodes = employees
            .SelectMany(e => AttendanceIdentity.CodesForEmployee(e.EmployeeId, e.BioEmployeeId))
            .Distinct().ToList();
        
        var attendanceRecords = await _db.Attendances.AsNoTracking()
            .Where(a => a.LogDate >= filter.DateFrom.Date && 
                        a.LogDate <= filter.DateTo.Date &&
                        biometricCodes.Contains(a.BiometricCode))
            .ToListAsync();

        var report = new List<AttendanceReportDto>();

        foreach (var emp in employees)
        {
            var workingDays = filter.IncludeWeekends
                ? (filter.DateTo.Date - filter.DateFrom.Date).Days + 1
                : await GetWorkingDaysForEmployeeAsync(emp.EmployeeId, filter.DateFrom, filter.DateTo);

            var empCodes = AttendanceIdentity.CodesForEmployee(emp.EmployeeId, emp.BioEmployeeId).ToHashSet();
            var empAttendance = attendanceRecords
                .Where(a => empCodes.Contains(a.BiometricCode))
                .GroupBy(a => a.LogDate.Date)
                .Select(g => g.OrderByDescending(a => AttendanceIdentity.IsInternalCode(a.BiometricCode)).First())
                .ToList();

            var presentDays = empAttendance.Count(IsPresentAttendanceRecord);
            var explicitAbsence = empAttendance.Count(IsAbsentAttendanceRecord);
            var dto = new AttendanceReportDto
            {
                EmployeeId = emp.EmployeeId,
                BiometricCode = emp.BioEmployeeId!.Value,
                EmployeeName = emp.FullName,
                Department = emp.Department,
                WorkingDays = workingDays,
                PresentDays = presentDays,
                AbsentDays = Math.Max(explicitAbsence, workingDays - presentDays),
                LateDays = empAttendance.Count(a => a.Status == AttendanceStatus.Late || (a.LateMinutes ?? 0) > 0),
                EarlyLeaveDays = empAttendance.Count(a => a.Status == AttendanceStatus.EarlyLeave || (a.EarlyLeaveMinutes ?? 0) > 0),
                TotalHours = empAttendance.Sum(a => a.TotalHours ?? 0),
                RequiredHours = workingDays * 8, // افتراضي 8 ساعات
                TotalLateMinutes = empAttendance.Sum(a => a.LateMinutes ?? 0),
                TotalEarlyLeaveMinutes = empAttendance.Sum(a => a.EarlyLeaveMinutes ?? 0),
                TotalPenaltyHours = empAttendance.Sum(a => a.PenaltyHours ?? 0)
            };

            dto.OvertimeHours = Math.Max(0, dto.TotalHours - dto.RequiredHours);
            dto.ShortageHours = Math.Max(0, dto.RequiredHours - dto.TotalHours);

            report.Add(dto);
        }

        return report.OrderBy(r => r.EmployeeName).ToList();
    }

    // ════════════════════════════════════════════════════════════
    //  تصدير الحضور إلى Excel
    // ════════════════════════════════════════════════════════════
    public async Task<byte[]> ExportAttendanceToExcelAsync(AttendanceFilterDto filter)
    {
        var exportFilter = new AttendanceFilterDto
        {
            DateFrom = filter.DateFrom,
            DateTo = filter.DateTo,
            BiometricCode = filter.BiometricCode,
            EmployeeId = filter.EmployeeId,
            Department = filter.Department,
            Status = filter.Status,
            SearchText = filter.SearchText,
            BranchId = filter.BranchId,
            PageNumber = 1,
            PageSize = 100000
        };

        var result = await GetAttendanceAsync(exportFilter);

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("سجل الحضور");

        // Headers
        var headers = new[] { "م", "الموظف", "القسم", "كود البصمة", "التاريخ", "اليوم", "الحضور", "الانصراف", "الساعات", "التأخير", "خروج مبكر", "الحالة" };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x23, 0x7E);
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // Data
        for (int i = 0; i < result.Items.Count; i++)
        {
            var item = result.Items[i];
            var row = i + 2;

            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = item.EmployeeName;
            ws.Cell(row, 3).Value = item.Department ?? "";
            ws.Cell(row, 4).Value = item.BiometricCode;
            ws.Cell(row, 5).Value = item.LogDateDisplay;
            ws.Cell(row, 6).Value = item.DayName;
            ws.Cell(row, 7).Value = item.TimeInDisplay;
            ws.Cell(row, 8).Value = item.TimeOutDisplay;
            ws.Cell(row, 9).Value = item.TotalHoursDisplay;
            ws.Cell(row, 10).Value = item.LateDisplay;
            ws.Cell(row, 11).Value = item.EarlyLeaveDisplay;
            ws.Cell(row, 12).Value = item.Status ?? "";

            // تلوين الحالة
            if (item.IsAbsent)
                ws.Cell(row, 12).Style.Font.FontColor = XLColor.Red;
            else if (item.IsLate)
                ws.Cell(row, 12).Style.Font.FontColor = XLColor.Orange;

            for (int col = 1; col <= headers.Length; col++)
                ws.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);
        ws.RightToLeft = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ════════════════════════════════════════════════════════════
    //  تصدير التقرير إلى Excel
    // ════════════════════════════════════════════════════════════
    public async Task<byte[]> ExportReportToExcelAsync(AttendanceReportFilterDto filter)
    {
        var report = await GetAttendanceReportAsync(filter);

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("تقرير الحضور");

        // العنوان
        ws.Cell(1, 1).Value = $"تقرير الحضور والانصراف من {filter.DateFrom:yyyy/MM/dd} إلى {filter.DateTo:yyyy/MM/dd}";
        ws.Range(1, 1, 1, 12).Merge();
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        // Headers
        var headers = new[] { "م", "الموظف", "القسم", "أيام العمل", "حضور", "غياب", "تأخير", "خروج مبكر", "الساعات", "نسبة الحضور", "دقائق التأخير", "الجزاءات" };
        var headerRow = 3;

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(headerRow, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x23, 0x7E);
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // Data
        for (int i = 0; i < report.Count; i++)
        {
            var item = report[i];
            var row = headerRow + i + 1;

            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = item.EmployeeName;
            ws.Cell(row, 3).Value = item.Department ?? "";
            ws.Cell(row, 4).Value = item.WorkingDays;
            ws.Cell(row, 5).Value = item.PresentDays;
            ws.Cell(row, 6).Value = item.AbsentDays;
            ws.Cell(row, 7).Value = item.LateDays;
            ws.Cell(row, 8).Value = item.EarlyLeaveDays;
            ws.Cell(row, 9).Value = Math.Round(item.TotalHours, 1);
            ws.Cell(row, 10).Value = $"{item.AttendancePercentage}%";
            ws.Cell(row, 11).Value = item.TotalLateMinutes;
            ws.Cell(row, 12).Value = Math.Round(item.TotalPenaltyHours, 2);

            // تلوين نسبة الحضور
            if (item.AttendancePercentage < 80)
                ws.Cell(row, 10).Style.Font.FontColor = XLColor.Red;
            else if (item.AttendancePercentage < 95)
                ws.Cell(row, 10).Style.Font.FontColor = XLColor.Orange;
            else
                ws.Cell(row, 10).Style.Font.FontColor = XLColor.Green;

            for (int col = 1; col <= headers.Length; col++)
                ws.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        // الإجماليات
        var totalRow = headerRow + report.Count + 1;
        ws.Cell(totalRow, 1).Value = "الإجمالي";
        ws.Cell(totalRow, 5).Value = report.Sum(r => r.PresentDays);
        ws.Cell(totalRow, 6).Value = report.Sum(r => r.AbsentDays);
        ws.Cell(totalRow, 7).Value = report.Sum(r => r.LateDays);
        ws.Cell(totalRow, 9).Value = Math.Round(report.Sum(r => r.TotalHours), 1);
        ws.Cell(totalRow, 11).Value = report.Sum(r => r.TotalLateMinutes);
        ws.Row(totalRow).Style.Font.Bold = true;
        ws.Row(totalRow).Style.Fill.BackgroundColor = XLColor.LightGray;

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(headerRow);
        ws.RightToLeft = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ════════════════════════════════════════════════════════════
    //  سجلات البصمة الخام
    // ════════════════════════════════════════════════════════════
    public async Task<PagedResult<BiometricLogDto>> GetBiometricLogsAsync(BiometricLogFilterDto filter)
    {
        await EnsureBiometricLogSchemaAsync();
        var query = _db.BiometricLogs.AsNoTracking().AsQueryable();
        if (filter.DateFrom.HasValue)
            query = query.Where(b => b.LogDate >= filter.DateFrom.Value.Date);
        if (filter.DateTo.HasValue)
            query = query.Where(b => b.LogDate <= filter.DateTo.Value.Date);
        if (filter.BiometricCode.HasValue)
            query = query.Where(b => b.BranchBiometricCode == filter.BiometricCode.Value
                                     || (b.BranchBiometricCode == null && b.BiometricCode == filter.BiometricCode.Value));
        // بصمة قديمة بلا موظف/فرع لا تُنسب إلا إذا كان كودها غير مكرر.
        var uniqueLegacyCodes = (await _db.Employees.AsNoTracking()
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .ToListAsync())
            .GroupBy(c => c).Where(g => g.Count() == 1).Select(g => g.Key).ToList();
        if (filter.BranchId.HasValue)
        {
            var branchEmployees = await _db.Employees.AsNoTracking()
                .Where(e => e.BranchId == filter.BranchId.Value)
                .Select(e => new { e.EmployeeId, e.BioEmployeeId })
                .ToListAsync();
            var branchEmployeeIds = branchEmployees.Select(e => e.EmployeeId).ToList();
            var branchUniqueCodes = branchEmployees
                .Where(e => e.BioEmployeeId.HasValue && uniqueLegacyCodes.Contains(e.BioEmployeeId.Value))
                .Select(e => e.BioEmployeeId!.Value).ToList();
            query = query.Where(b => b.BranchId == filter.BranchId.Value
                                     || (b.BranchId == null && b.EmployeeId.HasValue
                                         && branchEmployeeIds.Contains(b.EmployeeId.Value))
                                     || (b.BranchId == null && !b.EmployeeId.HasValue
                                         && branchUniqueCodes.Contains(b.BranchBiometricCode ?? b.BiometricCode)));
        }
        if (filter.Status == "Linked")
            query = query.Where(b => b.ImportStatus == "Linked" || b.EmployeeId.HasValue
                                     || (b.ImportStatus == null
                                         && uniqueLegacyCodes.Contains(b.BranchBiometricCode ?? b.BiometricCode)));
        else if (filter.Status == "Unlinked")
            query = query.Where(b => b.ImportStatus == "Unlinked" || b.ImportStatus == "Ambiguous"
                                     || (b.ImportStatus == null && !b.EmployeeId.HasValue
                                         && !uniqueLegacyCodes.Contains(b.BranchBiometricCode ?? b.BiometricCode)));

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var searchText = filter.SearchText.Trim();
            // كل كلمة في البحث يجب أن توجد في الاسم أو القسم، بتوحيد عربي؛
            // فلا تمنع المسافات الزائدة أو «ى/ي» و«ة/ه» والهمزات ظهور الموظف.
            var searchTokens = searchText
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.NormalizeForSearch())
                .Where(t => t.Length > 0)
                .Distinct()
                .ToList();
            // مطابقة الاسم في الذاكرة لا بـLIKE داخل قاعدة البيانات: جدول
            // الموظفين صغير، والبحث الحي أرجع صفرًا لموظف ظاهر في القائمة
            // نفسها، فلا نعتمد على ترجمة LIKE/التوحيد في SQL هنا.
            var employeeCandidates = await _db.Employees.AsNoTracking()
                .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.BranchId, e.FullName, e.Department })
                .ToListAsync();
            var matchedEmployees = employeeCandidates
                .Where(e => searchTokens.All(token =>
                    e.FullName.NormalizeForSearch().Contains(token)
                    || (e.Department ?? "").NormalizeForSearch().Contains(token)))
                .ToList();
            var empIds = matchedEmployees.Select(e => e.EmployeeId).ToList();
            var matchedCodes = matchedEmployees
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .Distinct()
                .ToList();

            // البصمات القديمة قد لا تحمل EmployeeId؛ تُنسب بالكود داخل فرعها فقط،
            // أو بالكود وحده إن لم يكن مكررًا بين الموظفين.
            var legacyLogIds = new List<int>();
            if (matchedCodes.Count > 0)
            {
                var codeOwners = await _db.Employees.AsNoTracking()
                    .Where(e => e.BioEmployeeId.HasValue && matchedCodes.Contains(e.BioEmployeeId.Value))
                    .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.BranchId })
                    .ToListAsync();
                var candidates = await query
                    .Where(b => !b.EmployeeId.HasValue
                                && matchedCodes.Contains(b.BranchBiometricCode ?? b.BiometricCode))
                    .Select(b => new { b.BiometricLogId, b.BranchId, Code = b.BranchBiometricCode ?? b.BiometricCode })
                    .ToListAsync();
                foreach (var candidate in candidates)
                {
                    // الموظف الذي لا فرع له في بياناته صاحب محتمل لكوده في فرع
                    // البصمة؛ وإن وُجد صاحب آخر محسوم يبقى الكود غامضًا فلا يُنسب.
                    var owners = codeOwners.Where(e => e.BioEmployeeId == candidate.Code
                                                       && (!candidate.BranchId.HasValue
                                                           || !e.BranchId.HasValue
                                                           || e.BranchId == candidate.BranchId.Value))
                        .ToList();
                    if (owners.Count == 1 && empIds.Contains(owners[0].EmployeeId))
                        legacyLogIds.Add(candidate.BiometricLogId);
                }
            }

            var internalCodes = empIds
                .Select(id => AttendanceIdentity.InternalCode(id)).ToList();
            var branchIds = (await _db.Branches.AsNoTracking()
                    .Select(b => new { b.BranchId, b.BranchNameAr })
                    .ToListAsync())
                .Where(b => searchTokens.All(token =>
                    b.BranchNameAr.NormalizeForSearch().Contains(token)))
                .Select(b => b.BranchId)
                .ToList();
            query = query.Where(b =>
                (b.EmployeeId.HasValue && empIds.Contains(b.EmployeeId.Value))
                || internalCodes.Contains(b.BiometricCode)
                || legacyLogIds.Contains(b.BiometricLogId)
                || (b.BranchId.HasValue && branchIds.Contains(b.BranchId.Value))
                || (b.SourceFile != null && b.SourceFile.Contains(searchText))
                || (b.ImportError != null && b.ImportError.Contains(searchText)));
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(b => b.LogDate)
            .ThenByDescending(b => b.LogTime)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(b => new BiometricLogDto
            {
                BiometricLogId = b.BiometricLogId,
                BiometricCode = b.BranchBiometricCode ?? b.BiometricCode,
                BranchBiometricCode = b.BranchBiometricCode,
                EmployeeId = b.EmployeeId,
                BranchId = b.BranchId,
                LogDate = b.LogDate,
                LogTime = b.LogTime,
                ImportStatus = b.ImportStatus,
                ImportError = b.ImportError,
                SourceFile = b.SourceFile
            })
            .ToListAsync();

        var employeeIds = items.Where(i => i.EmployeeId.HasValue).Select(i => i.EmployeeId!.Value).Distinct().ToList();
        var legacyCodes = items.Where(i => !i.EmployeeId.HasValue).Select(i => i.BiometricCode).Distinct().ToList();
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => employeeIds.Contains(e.EmployeeId)
                        || (e.BioEmployeeId.HasValue && legacyCodes.Contains(e.BioEmployeeId.Value)))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department, e.BranchId })
            .ToListAsync();
        var branchIds2 = items.Where(i => i.BranchId.HasValue).Select(i => i.BranchId!.Value)
            .Concat(employees.Where(e => e.BranchId.HasValue).Select(e => e.BranchId!.Value))
            .Distinct().ToList();
        var branches = await _db.Branches.AsNoTracking()
            .Where(b => branchIds2.Contains(b.BranchId))
            .Select(b => new { b.BranchId, b.BranchNameAr })
            .ToDictionaryAsync(b => b.BranchId, b => b.BranchNameAr);

        foreach (var item in items)
        {
            var emp = item.EmployeeId.HasValue
                ? employees.FirstOrDefault(e => e.EmployeeId == item.EmployeeId.Value)
                : employees.Where(e => e.BioEmployeeId == item.BiometricCode
                                       && (!item.BranchId.HasValue || !e.BranchId.HasValue
                                           || e.BranchId == item.BranchId.Value))
                    .ToList() is { Count: 1 } one ? one[0] : null;
            if (emp != null)
            {
                item.EmployeeId = emp.EmployeeId;
                item.EmployeeName = emp.FullName;
                item.Department = emp.Department;
                item.BranchId ??= emp.BranchId;
                if (item.ImportStatus == null)
                    item.ImportStatus = "Linked";
            }
            if (item.BranchId.HasValue && branches.TryGetValue(item.BranchId.Value, out var branchName))
                item.BranchName = branchName;
            if (item.EmployeeName == null)
            {
                item.ImportStatus ??= "Unlinked";
                item.ImportError ??= item.BranchId.HasValue
                    ? $"كود {item.BiometricCode} غير مرتبط بموظف في هذا الفرع."
                    : $"كود {item.BiometricCode} غير مرتبط بموظف، ولم يُحدد فرعه.";
            }
        }

        return new PagedResult<BiometricLogDto>
        {
            Items = items,
            TotalCount = totalCount,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize
        };
    }

    // ════════════════════════════════════════════════════════════
    //  معالجة سجلات البصمة (تحويل الخام إلى حضور)
    //  يوم واحد لكل الموظفين — مسار الاستيراد والمعالجة القديمة
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> ProcessBiometricLogsAsync(DateTime date, string currentUserName)
    {
        var day = await ProcessDayCoreAsync(date, null, includeManual: false, generateCoverage: true, payrollConfirmed: false, currentUserName);
        return (day.Success, day.Message);
    }

    public async Task<BiometricProcessPreview> PreviewBiometricProcessAsync(DateTime from, DateTime to, int? employeeId)
    {
        var range = NormalizeProcessRange(from, to);
        if (!range.Ok)
            return new BiometricProcessPreview { Ok = false, Message = range.Message };

        var employees = await LoadTrackedEmployeesAsync(employeeId);
        if (!string.IsNullOrEmpty(employees.Error))
            return new BiometricProcessPreview { Ok = false, Message = employees.Error };

        var locked = await GetLockedPayrollMonthsAsync(range.From, range.To, employeeId);

        return new BiometricProcessPreview
        {
            Ok = true,
            From = range.From,
            To = range.To,
            DayCount = range.DayCount,
            EmployeeCount = employees.Items.Count,
            EmployeeName = employees.Items.Count == 1 && employeeId.HasValue ? employees.Items[0].FullName : null,
            LockedPayrollMonths = locked,
            Message = locked.Count == 0
                ? $"المعاينة: {range.DayCount} يوم، {employees.Items.Count} موظف."
                : $"يوجد مسيّر رواتب للأشهر التالية: {string.Join("، ", locked)}. لن تتغير جداول الرواتب، لكن يلزم تأكيدك قبل بدء المعالجة."
        };
    }

    public Task<BiometricProcessDayResult> ProcessBiometricDayAsync(
        DateTime date, int? employeeId, bool includeManual, bool payrollConfirmed, string currentUserName)
        => ProcessDayCoreAsync(date, employeeId, includeManual, generateCoverage: true, payrollConfirmed, currentUserName);

    private async Task<BiometricProcessDayResult> ProcessDayCoreAsync(
        DateTime date,
        int? employeeId,
        bool includeManual,
        bool generateCoverage,
        bool payrollConfirmed,
        string currentUserName,
        IReadOnlyCollection<int>? onlyEmployeeIds = null)
    {
        var result = new BiometricProcessDayResult { Date = date.Date };
        if (date.Date > DateTime.Today)
        {
            result.Message = "لا يمكن معالجة تاريخ في المستقبل.";
            return result;
        }

        var month = date.ToString("yyyy-MM");
        if (!payrollConfirmed && await IsPayrollMonthLockedAsync(month, employeeId))
        {
            result.NeedsPayrollConfirmation = true;
            result.Message = $"لشهر {month} مسيّر رواتب قائم. توقفت المعالجة حتى تؤكد المتابعة، ولم تتغير جداول الرواتب.";
            return result;
        }

        try
        {
            await EnsureBiometricLogSchemaAsync();
            var tracked = await LoadTrackedEmployeesAsync(employeeId);
            if (!string.IsNullOrEmpty(tracked.Error))
            {
                result.Message = tracked.Error;
                return result;
            }

            var employees = tracked.Items;
            if (onlyEmployeeIds is { Count: > 0 })
            {
                var set = onlyEmployeeIds.ToHashSet();
                employees = employees.Where(e => set.Contains(e.EmployeeId)).ToList();
            }

            if (employees.Count == 0)
            {
                result.Success = true;
                result.Message = "لا يوجد موظفون مرتبطون بالبصمة في هذا النطاق.";
                return result;
            }

            var employeeIds = employees.Select(e => e.EmployeeId).ToList();
            var bioCodes = employees.Select(e => e.BioEmployeeId).Distinct().ToList();
            var allCodes = employees
                .SelectMany(e => AttendanceIdentity.CodesForEmployee(e.EmployeeId, e.BioEmployeeId))
                .Distinct().ToList();

            // البصمة الجديدة مرتبطة بالموظف وفرعه. البصمة القديمة بلا موظف
            // لا تُنسب إلا إذا حسمها الفرع أو كان كودها غير مكرر.
            var rawLogs = await _db.BiometricLogs.AsNoTracking()
                .Where(b => b.LogDate.Date == date.Date
                        && (b.ImportStatus == null || b.ImportStatus == "Linked")
                        && ((b.EmployeeId.HasValue && employeeIds.Contains(b.EmployeeId.Value))
                            || (!b.EmployeeId.HasValue && bioCodes.Contains(b.BranchBiometricCode ?? b.BiometricCode))))
                .OrderBy(b => b.LogTime)
                .ToListAsync();
            var logsByEmployee = new Dictionary<int, List<BiometricLog>>();
            foreach (var log in rawLogs)
            {
                int? ownerId = log.EmployeeId;
                if (!ownerId.HasValue)
                {
                    var branchCode = log.BranchBiometricCode ?? log.BiometricCode;
                    var candidates = employees.Where(e => e.BioEmployeeId == branchCode
                        && (!log.BranchId.HasValue || e.BranchId == log.BranchId.Value)).ToList();
                    if (candidates.Count == 1)
                        ownerId = candidates[0].EmployeeId;
                }
                if (!ownerId.HasValue || !employeeIds.Contains(ownerId.Value))
                    continue;
                if (!logsByEmployee.TryGetValue(ownerId.Value, out var list))
                    logsByEmployee[ownerId.Value] = list = new List<BiometricLog>();
                list.Add(log);
            }

            var shifts = await _db.EmployeeShifts.AsNoTracking()
                .Where(s => employeeIds.Contains(s.EmployeeId)
                         && s.EffectiveFrom <= date
                         && (s.EffectiveTo == null || s.EffectiveTo >= date))
                .OrderByDescending(s => s.EffectiveFrom)
                .Select(s => new { s.EmployeeId, s.StartTime, s.EndTime, s.OffDay1, s.OffDay2, s.EffectiveFrom })
                .ToListAsync();

            var approvedExemptions = (await _db.DailyExemptions
                    .Where(x => x.ExemptionDate.Date == date.Date
                        && ((x.EmployeeId.HasValue && employeeIds.Contains(x.EmployeeId.Value))
                            || (!x.EmployeeId.HasValue && bioCodes.Contains(x.BioEmployeeId))))
                    .ToListAsync())
                .Where(x => ExemptionStatus.InferStatus(x.Status, x.ApprovedBy) == ExemptionStatus.Approved)
                .ToList();
            var exemptionEmployeeIds = new HashSet<int>();
            foreach (var exemption in approvedExemptions)
            {
                if (exemption.EmployeeId.HasValue)
                    exemptionEmployeeIds.Add(exemption.EmployeeId.Value);
                else
                {
                    var candidates = employees.Where(e => e.BioEmployeeId == exemption.BioEmployeeId).ToList();
                    if (candidates.Count == 1)
                    {
                        exemption.EmployeeId = candidates[0].EmployeeId;
                        exemptionEmployeeIds.Add(candidates[0].EmployeeId);
                    }
                }
            }

            var existingRecords = await _db.Attendances
                .Where(a => a.LogDate.Date == date.Date && allCodes.Contains(a.BiometricCode))
                .ToListAsync();
            var existingByEmployee = new Dictionary<int, Attendance>();
            foreach (var employee in employees)
            {
                var internalCode = AttendanceIdentity.InternalCode(employee.EmployeeId);
                var existing = existingRecords
                    .Where(a => a.BiometricCode == internalCode
                                || (a.BiometricCode == employee.BioEmployeeId
                                    && employees.Count(e => e.BioEmployeeId == employee.BioEmployeeId) == 1))
                    .OrderByDescending(a => a.BiometricCode == internalCode)
                    .ThenBy(a => a.AttendanceId)
                    .FirstOrDefault();
                if (existing != null)
                    existingByEmployee[employee.EmployeeId] = existing;
            }
            var manualIds = includeManual
                ? new HashSet<int>()
                : await GetManualAttendanceIdsAsync(existingRecords.Select(a => a.AttendanceId));

            var punched = new HashSet<int>();

            foreach (var employee in employees)
            {
                if (!logsByEmployee.TryGetValue(employee.EmployeeId, out var dayLogs) || dayLogs.Count == 0)
                    continue;

                existingByEmployee.TryGetValue(employee.EmployeeId, out var existing);
                if (existing != null && manualIds.Contains(existing.AttendanceId))
                {
                    result.ManualSkipped++;
                    punched.Add(employee.EmployeeId);
                    continue;
                }

                dayLogs = dayLogs.OrderBy(l => l.LogTime).ToList();
                var timeIn = dayLogs.First().LogTime;
                var timeOut = dayLogs.Count > 1 ? dayLogs.Last().LogTime : (TimeOnly?)null;
                var shift = shifts.FirstOrDefault(s => s.EmployeeId == employee.EmployeeId);
                var expectedIn = shift?.StartTime ?? new TimeOnly(8, 0);
                var expectedOut = shift?.EndTime ?? new TimeOnly(17, 0);
                var lateMinutes = timeIn > expectedIn ? (int)(timeIn - expectedIn).TotalMinutes : 0;
                var earlyLeaveMinutes = timeOut.HasValue && timeOut.Value < expectedOut
                    ? (int)(expectedOut - timeOut.Value).TotalMinutes
                    : 0;
                decimal? totalHours = null;
                if (timeOut.HasValue)
                {
                    var dur = timeOut.Value.ToTimeSpan() - timeIn.ToTimeSpan();
                    if (dur < TimeSpan.Zero) dur += TimeSpan.FromHours(24);
                    totalHours = (decimal)dur.TotalHours;
                }

                if (existing == null)
                {
                    existing = new Attendance
                    {
                        BiometricCode = AttendanceIdentity.InternalCode(employee.EmployeeId),
                        LogDate = date.Date
                    };
                    _db.Attendances.Add(existing);
                    existingByEmployee[employee.EmployeeId] = existing;
                }

                existing.BiometricCode = AttendanceIdentity.InternalCode(employee.EmployeeId);
                existing.TimeIn = timeIn;
                existing.TimeOut = timeOut;
                existing.TotalHours = totalHours;
                existing.LateMinutes = lateMinutes;
                existing.EarlyLeaveMinutes = earlyLeaveMinutes;
                existing.Status = lateMinutes > 0 ? AttendanceStatus.Late : AttendanceStatus.Present;
                result.PunchUpdated++;
                punched.Add(employee.EmployeeId);
            }

            if (generateCoverage)
            {
                var isHoliday = await _db.Calendars.AsNoTracking()
                    .AnyAsync(c => c.CalendarDate.Date == date.Date && c.IsHoliday == true);

                foreach (var employee in employees)
                {
                    if (punched.Contains(employee.EmployeeId))
                        continue;

                    existingByEmployee.TryGetValue(employee.EmployeeId, out var existing);
                    if (existing != null && manualIds.Contains(existing.AttendanceId))
                    {
                        result.ManualSkipped++;
                        continue;
                    }

                    if (existing != null && exemptionEmployeeIds.Contains(employee.EmployeeId)
                        && existing.Status is AttendanceStatus.Errand or AttendanceStatus.Permission or AttendanceStatus.EarlyLeave)
                    {
                        continue;
                    }

                    var shift = shifts.FirstOrDefault(s => s.EmployeeId == employee.EmployeeId);
                    var isOffDay = IsEmployeeOffDay(date, shift?.OffDay1, shift?.OffDay2);
                    var status = isHoliday
                        ? AttendanceStatus.Holiday
                        : isOffDay ? AttendanceStatus.OffDay : AttendanceStatus.Absent;

                    if (existing == null)
                    {
                        existing = new Attendance
                        {
                            BiometricCode = AttendanceIdentity.InternalCode(employee.EmployeeId),
                            LogDate = date.Date
                        };
                        _db.Attendances.Add(existing);
                        existingByEmployee[employee.EmployeeId] = existing;
                        result.CoverageCreated++;
                    }
                    else
                    {
                        result.CoverageUpdated++;
                    }

                    existing.BiometricCode = AttendanceIdentity.InternalCode(employee.EmployeeId);
                    existing.TimeIn = null;
                    existing.TimeOut = null;
                    existing.TotalHours = null;
                    existing.LateMinutes = 0;
                    existing.EarlyLeaveMinutes = 0;
                    existing.PenaltyHours = 0;
                    existing.Status = status;
                }
            }

            await _db.SaveChangesAsync();

            foreach (var exemption in approvedExemptions)
            {
                if (exemption.EmployeeId.HasValue
                    && existingByEmployee.TryGetValue(exemption.EmployeeId.Value, out var row)
                    && manualIds.Contains(row.AttendanceId))
                    continue;
                await CreateOrUpdateExemptionAttendanceAsync(exemption);
            }

            await _db.SaveChangesAsync();

            await _audit.LogAsync("Attendance", "Process", date.ToString("yyyy-MM-dd"), null, new
            {
                result.PunchUpdated,
                result.CoverageCreated,
                result.CoverageUpdated,
                result.ManualSkipped,
                EmployeeId = employeeId,
                Date = date.Date
            }, currentUserName);

            result.Success = true;
            result.Message =
                $"تمت معالجة {date:yyyy/MM/dd}: {result.PunchUpdated} من البصمة، " +
                $"{result.CoverageCreated} سجل جديد، {result.CoverageUpdated} محدّث (غياب/راحة/إجازة)" +
                (result.ManualSkipped > 0 ? $"، وتخطي {result.ManualSkipped} تعديل يدوي" : "");
            return result;
        }
        catch (Exception)
        {
            result.Message = $"تعذر معالجة بصمات {date:yyyy/MM/dd} حاليًا. تواصل مع مدير النظام.";
            return result;
        }
    }

    private static (bool Ok, string Message, DateTime From, DateTime To, int DayCount) NormalizeProcessRange(DateTime from, DateTime to)
    {
        var start = from.Date;
        var end = to.Date;
        if (end < start)
            (start, end) = (end, start);
        if (start > DateTime.Today)
            return (false, "الفترة كلها في المستقبل.", start, end, 0);
        if (end > DateTime.Today)
            end = DateTime.Today;
        var days = (end - start).Days + 1;
        if (days > 31)
            return (false, "الحد 31 يوم في المرة الواحدة. قسّم الفترة أو اختار شهر واحد.", start, end, days);
        return (true, "", start, end, days);
    }

    private async Task<List<string>> GetLockedPayrollMonthsAsync(DateTime from, DateTime to, int? employeeId)
    {
        var months = new List<string>();
        for (var cursor = new DateTime(from.Year, from.Month, 1); cursor <= to; cursor = cursor.AddMonths(1))
            months.Add(cursor.ToString("yyyy-MM"));

        var locked = new List<string>();
        foreach (var month in months.Distinct())
        {
            if (await IsPayrollMonthLockedAsync(month, employeeId))
                locked.Add(month);
        }
        return locked;
    }

    private async Task<bool> IsPayrollMonthLockedAsync(string month, int? employeeId)
    {
        var closed = new[] { PayrollPaymentStatuses.Cancelled, PayrollPaymentStatuses.Rejected };
        var payrolls = _db.Payrolls.AsNoTracking().Where(p => p.PayrollMonth == month);
        if (employeeId.HasValue)
            payrolls = payrolls.Where(p => p.EmployeeId == employeeId.Value);

        var hasPayroll = await payrolls.AnyAsync(p => p.PaymentStatus == null || !closed.Contains(p.PaymentStatus));
        if (hasPayroll)
            return true;

        if (employeeId.HasValue)
            return false;

        return await _db.PayrollRuns.AsNoTracking().AnyAsync(r =>
            r.PayrollMonth == month && r.Status != "Cancelled" && r.Status != "Rejected");
    }

    private async Task<(List<(int EmployeeId, int BioEmployeeId, string FullName, int? BranchId)> Items, string? Error)> LoadTrackedEmployeesAsync(int? employeeId)
    {
        // ⭐ استبعاد المعفيين من البصمة نهائيًا (IsPermanentlyExempt) من المصدر نفسه:
        // كل مسارات المعالجة التلقائية (يوم واحد/فترة/استيراد) تمر من هنا، فلا يُنشأ
        // للمعفى أي سجل تغطية (غائب/إجازة/راحة) ولا تُعالج له بصمات — نفس القاعدة
        // المطبقة في الكوكبيت وزكي، لكن من الخدمة المشتركة نفسها (F-23).
        var query = _db.Employees.AsNoTracking()
            .Where(e => (e.Status == "نشط" || e.Status == "Active") && e.BioEmployeeId.HasValue
                        && e.IsPermanentlyExempt != true);
        if (employeeId.HasValue)
            query = query.Where(e => e.EmployeeId == employeeId.Value);

        var items = await query
            .Select(e => new { e.EmployeeId, Bio = e.BioEmployeeId!.Value, e.FullName, e.BranchId })
            .ToListAsync();

        if (employeeId.HasValue && items.Count == 0)
        {
            var isExempt = await _db.Employees.AsNoTracking()
                .AnyAsync(e => e.EmployeeId == employeeId.Value && e.IsPermanentlyExempt == true);
            if (isExempt)
                return (new(), "الموظف معفى من البصمة نهائيًا — لا تتم معالجة حضور له من البصمة.");

            return (new(), "الموظف غير موجود، أو غير نشط، أو غير مربوط بكود بصمة.");
        }

        return (items.Select(e => (e.EmployeeId, e.Bio, e.FullName, e.BranchId)).ToList(), null);
    }

    private async Task<HashSet<int>> GetManualAttendanceIdsAsync(IEnumerable<int> attendanceIds)
    {
        var ids = attendanceIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0)
            return new HashSet<int>();

        var keys = ids.Select(id => id.ToString()).ToList();
        var logged = await _db.AuditLogs.AsNoTracking()
            .Where(a => a.TableName == "Attendance"
                     && a.PrimaryKeyValue != null
                     && keys.Contains(a.PrimaryKeyValue)
                     && (a.ActionType == "Update" || a.ActionType == "Insert"))
            .Select(a => a.PrimaryKeyValue)
            .ToListAsync();

        var manual = new HashSet<int>();
        foreach (var key in logged)
        {
            if (int.TryParse(key, out var id))
                manual.Add(id);
        }
        return manual;
    }

    private sealed class ResolvedCode
    {
        public int? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string Status { get; set; } = "Unlinked";
    }

    private async Task<(Branch? Branch, Dictionary<int, ResolvedCode> Map)> ResolveCodesAsync(
        List<int> codes, BiometricImportOptionsDto options)
    {
        Branch? branch = null;
        if (options.BranchId.HasValue)
            branch = await _db.Branches.AsNoTracking()
                .FirstOrDefaultAsync(b => b.BranchId == options.BranchId.Value && b.IsActive);

        var linkMap = (options.Links ?? new())
            .GroupBy(l => l.BiometricCode)
            .ToDictionary(g => g.Key, g => g.Last().EmployeeId);
        var linkedEmployeeIds = linkMap.Values.Distinct().ToList();
        var linkedEmployees = await _db.Employees.AsNoTracking()
            .Where(e => linkedEmployeeIds.Contains(e.EmployeeId))
            .Select(e => new { e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId })
            .ToDictionaryAsync(e => e.EmployeeId);
        var codeOwners = (await _db.Employees.AsNoTracking()
                .Where(e => e.BioEmployeeId.HasValue && codes.Contains(e.BioEmployeeId.Value))
                .Select(e => new { e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId })
                .ToListAsync())
                .Select(e => (e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId)).ToList();
        var branchEmployees = branch == null
            ? new List<(int EmployeeId, string FullName, int? BioEmployeeId, int? BranchId)>()
            : codeOwners.Where(e => e.BranchId == branch.BranchId).ToList();

        var map = new Dictionary<int, ResolvedCode>();
        foreach (var code in codes)
        {
            if (branch == null)
            {
                map[code] = new ResolvedCode { Status = "Unlinked" };
                continue;
            }

            if (linkMap.TryGetValue(code, out var linkedId))
            {
                if (!linkedEmployees.TryGetValue(linkedId, out var linked))
                {
                    map[code] = new ResolvedCode { Status = "Unlinked" };
                    continue;
                }
                if (linked.BranchId.HasValue && linked.BranchId.Value != branch.BranchId)
                {
                    map[code] = new ResolvedCode
                    {
                        EmployeeId = linked.EmployeeId,
                        EmployeeName = linked.FullName,
                        Status = "BranchMismatch"
                    };
                    continue;
                }
                var conflict = branchEmployees.Any(e => e.BioEmployeeId == code && e.EmployeeId != linkedId);
                map[code] = conflict
                    ? new ResolvedCode { Status = "Ambiguous" }
                    : new ResolvedCode
                    {
                        EmployeeId = linked.EmployeeId,
                        EmployeeName = linked.FullName,
                        Status = "Linked"
                    };
                continue;
            }

            var candidates = branchEmployees.Where(e => e.BioEmployeeId == code).ToList();
            if (candidates.Count == 0)
            {
                // موظف وحيد بالكود كله وبلا فرع في بياناته: يُقترح
                // لفرع الملف ويُثبّت فرعه عند الاستيراد. إن كان الكود
                // لموظفين في فروع أخرى فلا نخمن.
                var owners = codeOwners.Where(e => e.BioEmployeeId == code).ToList();
                if (owners.Count == 1 && !owners[0].BranchId.HasValue)
                    candidates = owners;
            }
            map[code] = candidates.Count switch
            {
                1 => new ResolvedCode
                {
                    EmployeeId = candidates[0].EmployeeId,
                    EmployeeName = candidates[0].FullName,
                    Status = "Suggested"
                },
                > 1 => new ResolvedCode { Status = "Ambiguous" },
                _ => new ResolvedCode { Status = "Unlinked" }
            };
        }
        return (branch, map);
    }

    private async Task<HashSet<string>> ExistingPunchKeysAsync(
        List<ImportedBiometricRow> rows, int? branchId, Dictionary<int, ResolvedCode> resolved)
    {
        if (!rows.Any() || !branchId.HasValue) return new HashSet<string>();
        await EnsureBiometricLogSchemaAsync();
        var codes = rows.Select(r => r.BiometricCode).Distinct().ToList();
        var min = rows.Min(r => r.LogDate.Date);
        var max = rows.Max(r => r.LogDate.Date);
        var existing = await _db.BiometricLogs.AsNoTracking()
            .Where(b => b.LogDate >= min && b.LogDate <= max
                        && ((b.BranchId == branchId.Value
                             && b.BranchBiometricCode.HasValue
                             && codes.Contains(b.BranchBiometricCode.Value))
                            || (b.BranchId == null
                                && codes.Contains(b.BranchBiometricCode ?? b.BiometricCode))))
            .Select(b => new
            {
                Code = b.BranchBiometricCode ?? b.BiometricCode,
                Date = b.LogDate.Date,
                b.LogTime,
                b.BranchId,
                b.EmployeeId
            })
            .ToListAsync();
        // بصمة قديمة بلا فرع تُعد موجودة فقط إن كان كودها محسومًا
        // لموظف في فرع الملف ولم تكن منسوبة لموظف آخر؛ عند الاستيراد
        // تُضم لهذا الفرع والموظف بدل إنشاء بصمة مكررة.
        return existing
            .Where(x => x.BranchId.HasValue
                        || (resolved.TryGetValue(x.Code, out var res)
                            && res.EmployeeId.HasValue
                            && res.Status is "Linked" or "Suggested"
                            && (!x.EmployeeId.HasValue || x.EmployeeId == res.EmployeeId.Value)))
            .Select(x => $"{x.Code}|{x.Date:yyyyMMdd}|{x.LogTime:HHmmss}")
            .ToHashSet();
    }

    private static string PunchKey(ImportedBiometricRow r)
        => $"{r.BiometricCode}|{r.LogDate:yyyyMMdd}|{r.LogTime:HHmmss}";

    // الموظف المحدد في شاشة الاستيراد يقيّد النطاق كله: فرعه
    // وكوده يجب أن يطابقا اختيار الشاشة، ولا يتسع الاستيراد أو
    // المعالجة إلى موظف آخر يحمل الكود نفسه في فرع آخر.
    private async Task<string?> PrepareImportSelectionAsync(BiometricImportOptionsDto options)
    {
        if (!options.SelectedEmployeeId.HasValue)
            return null;
        var employee = await _db.Employees.AsNoTracking()
            .Where(e => e.EmployeeId == options.SelectedEmployeeId.Value)
            .Select(e => new { e.EmployeeId, e.FullName, e.BioEmployeeId, e.BranchId })
            .FirstOrDefaultAsync();
        if (employee == null)
            return "الموظف المحدد غير موجود.";
        if (!employee.BioEmployeeId.HasValue)
            return "الموظف المحدد غير مربوط بكود بصمة.";
        if (options.BranchId.HasValue
            && employee.BranchId.HasValue
            && employee.BranchId.Value != options.BranchId.Value)
            return "الموظف المحدد لا ينتمي إلى فرع الملف المختار.";
        if (options.SpecificBiometricCode.HasValue
            && options.SpecificBiometricCode.Value != employee.BioEmployeeId.Value)
            return "كود البصمة المختار لا يخص الموظف المحدد.";
        options.SpecificBiometricCode ??= employee.BioEmployeeId.Value;
        options.Links ??= new List<BiometricCodeLinkDto>();
        options.Links.RemoveAll(l => l.BiometricCode == employee.BioEmployeeId.Value);
        options.Links.Add(new BiometricCodeLinkDto
        {
            BiometricCode = employee.BioEmployeeId.Value,
            EmployeeId = employee.EmployeeId
        });
        return null;
    }

    public async Task<BiometricImportPreviewDto> PreviewBiometricImportAsync(
        Stream fileStream, string fileName, BiometricImportOptionsDto options)
    {
        var preview = new BiometricImportPreviewDto();
        try
        {
            await EnsureBiometricLogSchemaAsync();
            if (IsInvalidDateRange(options))
            {
                preview.Warnings.Add("تاريخ البداية بعد تاريخ النهاية؛ صحّح الفترة أولًا.");
                return preview;
            }
            var selectionError = await PrepareImportSelectionAsync(options);
            if (selectionError != null)
            {
                preview.Warnings.Add(selectionError);
                return preview;
            }
            var parsed = await ParseBiometricImportRowsAsync(fileStream, fileName, options);
            preview.TotalRows = parsed.Rows.Count + parsed.ExcludedByDateRows + parsed.Errors.Count;
            preview.ValidRows = parsed.Rows.Count;
            preview.ExcludedByDateRows = parsed.ExcludedByDateRows;
            preview.FileFromDate = parsed.FileFromDate;
            preview.FileToDate = parsed.FileToDate;
            preview.ParseErrorCount = parsed.Errors.Count;
            preview.Errors = parsed.Errors.Take(20).ToList();
            if (parsed.ExcludedByDateRows > 0)
                preview.Warnings.Add($"استُبعدت {parsed.ExcludedByDateRows} بصمة خارج الفترة المختارة؛ لن تُستورد ولن تُعالج.");

            var unique = parsed.Rows.GroupBy(PunchKey).Select(g => g.First()).ToList();
            preview.DuplicateInFile = parsed.Rows.Count - unique.Count;
            if (!unique.Any())
            {
                preview.Warnings.Add(parsed.ExcludedByDateRows > 0
                    ? "لا توجد بصمات داخل الفترة المختارة."
                    : "لا توجد بصمات صالحة في الملف.");
                return preview;
            }
            preview.FromDate = unique.Min(r => r.LogDate.Date);
            preview.ToDate = unique.Max(r => r.LogDate.Date);

            var codes = unique.Select(r => r.BiometricCode).Distinct().ToList();
            var (branch, resolved) = await ResolveCodesAsync(codes, options);
            if (!options.BranchId.HasValue)
                preview.Warnings.Add("اختر فرع الملف أولًا؛ كود البصمة يُحسم داخل الفرع لأن الكود نفسه قد يتكرر في فرع آخر.");
            else if (branch == null)
                preview.Warnings.Add("الفرع المختار غير موجود أو غير نشط.");

            var existing = await ExistingPunchKeysAsync(unique, branch?.BranchId, resolved);
            preview.AlreadyExisting = unique.Count(r => existing.Contains(PunchKey(r)));
            preview.NewRows = unique.Count - preview.AlreadyExisting;

            foreach (var group in unique.GroupBy(r => r.BiometricCode).OrderBy(g => g.Key))
            {
                var res = resolved[group.Key];
                preview.Codes.Add(new BiometricImportPreviewCodeDto
                {
                    BiometricCode = group.Key,
                    Count = group.Count(),
                    EmployeeId = res.EmployeeId,
                    EmployeeName = res.EmployeeName,
                    Status = res.Status,
                    FirstPunch = group.Min(r => r.LogDate.Date + r.LogTime.ToTimeSpan()),
                    LastPunch = group.Max(r => r.LogDate.Date + r.LogTime.ToTimeSpan())
                });
                if (res.Status is "Linked" or "Suggested") preview.LinkedRows += group.Count();
                else if (res.Status is "Ambiguous" or "BranchMismatch") preview.AmbiguousRows += group.Count();
                else preview.UnlinkedRows += group.Count();
            }
            var linkedDays = unique
                .Where(r => resolved[r.BiometricCode].EmployeeId.HasValue
                            && resolved[r.BiometricCode].Status is "Linked" or "Suggested")
                .GroupBy(r => (resolved[r.BiometricCode].EmployeeId!.Value, r.LogDate.Date))
                .ToList();
            preview.LinkedEmployeeCount = linkedDays
                .Select(g => g.Key.Item1).Distinct().Count();
            preview.EmployeeDayCount = linkedDays.Count;
            preview.MultiPunchDayCount = linkedDays.Count(g => g.Count() > 1);
            preview.SinglePunchDayCount = linkedDays.Count(g => g.Count() == 1);
            if (preview.MultiPunchDayCount > 0)
                preview.Warnings.Add(
                    $"يوجد {preview.MultiPunchDayCount} يوم موظف به بصمات متعددة؛ " +
                    "بعد الاستيراد ستظهر كل بصماته لاختيار الدخول والانصراف قبل مغادرة الصفحة.");
            if (preview.UnlinkedRows > 0)
                preview.Warnings.Add($"يوجد {preview.UnlinkedRows} بصمة بأكواد غير مرتبطة بموظف في هذا الفرع؛ اربط كل كود بموظفه من المعاينة أو ستُحفظ للمراجعة دون معالجة.");
            if (preview.AmbiguousRows > 0)
                preview.Warnings.Add("يوجد كود يحتاج حسمًا داخل الفرع؛ اختر الموظف الصحيح من موظفي هذا الفرع قبل الاستيراد.");
        }
        catch (Exception)
        {
            preview.Errors.Add("تعذرت معاينة ملف البصمة حاليًا. تواصل مع مدير النظام.");
            preview.ParseErrorCount++;
        }
        return preview;
    }

    // ربط كود داخل فرع بموظف. البصمات بلا فرع لا تُضم إلا باختيار
    // صريح: بصمة واحدة محددة، أو كل بصمات الكود بلا فرع، لأن الكود
    // نفسه قد يخص موظفًا آخر في فرع آخر.
    public async Task<(bool Success, string Message, int UpdatedLogs)> LinkBiometricCodeAsync(
        int branchId, int biometricCode, int employeeId, string currentUserName,
        int? onlyBiometricLogId = null, bool includeBranchless = false)
    {
        await EnsureBiometricLogSchemaAsync();
        var branch = await _db.Branches.AsNoTracking()
            .FirstOrDefaultAsync(b => b.BranchId == branchId && b.IsActive);
        if (branch == null) return (false, "الفرع غير موجود.", 0);
        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.EmployeeId == employeeId);
        if (employee == null) return (false, "الموظف غير موجود.", 0);
        if (employee.BranchId.HasValue && employee.BranchId.Value != branchId)
            return (false, "الموظف مرتبط بفرع آخر؛ اختر موظفًا من هذا الفرع.", 0);
        var conflict = await _db.Employees.AsNoTracking().AnyAsync(e =>
            e.BranchId == branchId && e.BioEmployeeId == biometricCode && e.EmployeeId != employeeId);
        if (conflict)
            return (false, "كود البصمة مرتبط بموظف آخر في نفس الفرع.", 0);

        employee.BranchId ??= branchId;
        employee.BioEmployeeId = biometricCode;

        var logs = await _db.BiometricLogs
            .Where(b => (b.BranchBiometricCode == biometricCode
                         || (b.BranchBiometricCode == null && b.BiometricCode == biometricCode))
                        && b.ImportStatus != "Linked"
                        && (b.BranchId == branchId
                            || (includeBranchless && b.BranchId == null
                                && (!onlyBiometricLogId.HasValue
                                    || b.BiometricLogId == onlyBiometricLogId.Value))))
            .OrderBy(b => b.BiometricLogId)
            .ToListAsync();

        // لا نضم بصمة تصطدم ببصمة موجودة بنفس الفرع والكود والوقت.
        var occupied = (await _db.BiometricLogs.AsNoTracking()
                .Where(b => b.BranchId == branchId && b.BranchBiometricCode == biometricCode)
                .Select(b => new { b.BiometricLogId, b.LogDate, b.LogTime })
                .ToListAsync())
            .ToDictionary(b => $"{b.LogDate.Date:yyyyMMdd}|{b.LogTime:HHmmss}", b => b.BiometricLogId);
        var updated = new List<BiometricLog>();
        var skippedDuplicates = 0;
        foreach (var log in logs)
        {
            var key = $"{log.LogDate.Date:yyyyMMdd}|{log.LogTime:HHmmss}";
            if (occupied.TryGetValue(key, out var occupantId) && occupantId != log.BiometricLogId)
            {
                skippedDuplicates++;
                continue;
            }
            occupied[key] = log.BiometricLogId;
            log.EmployeeId = employeeId;
            log.BiometricCode = AttendanceIdentity.InternalCode(employeeId);
            log.BranchBiometricCode = biometricCode;
            log.BranchId = branchId;
            log.ImportStatus = "Linked";
            log.ImportError = null;
            updated.Add(log);
        }
        await _db.SaveChangesAsync();
        await _audit.LogAsync("BiometricCode", "Link", $"{branchId}:{biometricCode}", null,
            new { branchId, biometricCode, employeeId, UpdatedLogs = updated.Count, skippedDuplicates, onlyBiometricLogId, includeBranchless }, currentUserName);
        var message = $"تم ربط الكود {biometricCode} في فرع {branch.BranchNameAr} بالموظف {employee.FullName} وتحديث {updated.Count} بصمة.";
        if (skippedDuplicates > 0)
            message += $" وتُركت {skippedDuplicates} بصمة مكررة بنفس الوقت للمراجعة.";
        return (true, message, updated.Count);
    }

    public async Task<BiometricImportResultDto> ImportBiometricLogsAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options, string currentUserName)
    {
        var result = new BiometricImportResultDto();
        try
        {
            await EnsureBiometricLogSchemaAsync();
            if (!options.BranchId.HasValue)
            {
                result.Errors.Add("اختر فرع الملف قبل الاستيراد.");
                result.ErrorCount++;
                return result;
            }
            if (IsInvalidDateRange(options))
            {
                result.Errors.Add("تاريخ البداية بعد تاريخ النهاية؛ صحّح الفترة أولًا.");
                result.ErrorCount++;
                return result;
            }
            var selectionError = await PrepareImportSelectionAsync(options);
            if (selectionError != null)
            {
                result.Errors.Add(selectionError);
                result.ErrorCount++;
                return result;
            }

            var parsed = await ParseBiometricImportRowsAsync(fileStream, fileName, options);
            result.TotalRows = parsed.Rows.Count + parsed.ExcludedByDateRows + parsed.Errors.Count;
            result.ExcludedByDateRows = parsed.ExcludedByDateRows;
            result.SkippedCount += parsed.ExcludedByDateRows;
            if (parsed.ExcludedByDateRows > 0)
                result.Warnings.Add($"استُبعدت {parsed.ExcludedByDateRows} بصمة خارج الفترة المختارة؛ لم تُستورد ولم تُعالج.");
            result.Errors.AddRange(parsed.Errors.Take(20));
            result.ErrorCount += parsed.Errors.Count;
            if (!parsed.Rows.Any())
            {
                result.Warnings.Add(parsed.ExcludedByDateRows > 0
                    ? "لا توجد بصمات داخل الفترة المختارة."
                    : "لم يتم العثور على أي بصمات صالحة داخل الملف.");
                return result;
            }

            var uniqueRows = parsed.Rows.GroupBy(PunchKey).Select(g => g.First()).ToList();
            result.SkippedCount += parsed.Rows.Count - uniqueRows.Count;
            if (parsed.Rows.Count != uniqueRows.Count)
                result.Warnings.Add("تم تجاهل بصمات مكررة داخل الملف نفسه.");

            var codes = uniqueRows.Select(x => x.BiometricCode).Distinct().ToList();
            var (branch, resolved) = await ResolveCodesAsync(codes, options);
            if (branch == null)
            {
                result.Errors.Add("الفرع المختار غير موجود أو غير نشط.");
                result.ErrorCount++;
                return result;
            }

            // تثبيت ربط الموظف بفرعه وكوده داخل الفرع من اختيارات المعاينة
            // أو من موظف الفرع صاحب الكود نفسه.
            foreach (var code in codes)
            {
                var res = resolved[code];
                if (!res.EmployeeId.HasValue || res.Status is not ("Linked" or "Suggested"))
                    continue;
                var employee = await _db.Employees.FirstOrDefaultAsync(e => e.EmployeeId == res.EmployeeId.Value);
                if (employee == null)
                {
                    res.EmployeeId = null;
                    res.EmployeeName = null;
                    res.Status = "Unlinked";
                    continue;
                }
                employee.BranchId ??= branch.BranchId;
                employee.BioEmployeeId = code;
            }

            var existingSet = await ExistingPunchKeysAsync(uniqueRows, branch.BranchId, resolved);
            // بصمات قديمة بلا فرع بنفس الكود والوقت: تُضم لفرع الملف
            // وموظفه المحسوم بدل تكرارها، إن لم تكن منسوبة لغيره.
            var claimable = (await _db.BiometricLogs
                    .Where(b => b.BranchId == null
                                && b.LogDate >= uniqueRows.Min(r => r.LogDate.Date)
                                && b.LogDate <= uniqueRows.Max(r => r.LogDate.Date)
                                && codes.Contains(b.BranchBiometricCode ?? b.BiometricCode))
                    .OrderBy(b => b.BiometricLogId)
                    .ToListAsync())
                .GroupBy(b => $"{b.BranchBiometricCode ?? b.BiometricCode}|{b.LogDate.Date:yyyyMMdd}|{b.LogTime:HHmmss}")
                .ToDictionary(g => g.Key, g => g.First());
            var branchPunchKeys = (await _db.BiometricLogs.AsNoTracking()
                    .Where(b => b.BranchId == branch.BranchId
                                && b.BranchBiometricCode.HasValue
                                && codes.Contains(b.BranchBiometricCode.Value)
                                && b.LogDate >= uniqueRows.Min(r => r.LogDate.Date)
                                && b.LogDate <= uniqueRows.Max(r => r.LogDate.Date))
                    .Select(b => new { Code = b.BranchBiometricCode!.Value, b.LogDate, b.LogTime })
                    .ToListAsync())
                .Select(b => $"{b.Code}|{b.LogDate.Date:yyyyMMdd}|{b.LogTime:HHmmss}")
                .ToHashSet();
            var claimedCount = 0;
            var claimedDates = new List<DateTime>();
            var toInsert = new List<BiometricLog>();
            foreach (var row in uniqueRows)
            {
                var key = PunchKey(row);
                var res = resolved[row.BiometricCode];
                var linked = res.EmployeeId.HasValue && res.Status is "Linked" or "Suggested";
                if (linked && !branchPunchKeys.Contains(key)
                    && claimable.TryGetValue(key, out var legacy)
                    && (!legacy.EmployeeId.HasValue || legacy.EmployeeId == res.EmployeeId.Value)
                    && legacy.ImportStatus != "Linked")
                {
                    legacy.EmployeeId = res.EmployeeId;
                    legacy.BiometricCode = AttendanceIdentity.InternalCode(res.EmployeeId!.Value);
                    legacy.BranchBiometricCode = row.BiometricCode;
                    legacy.BranchId = branch.BranchId;
                    legacy.ImportStatus = "Linked";
                    legacy.ImportError = null;
                    claimable.Remove(key);
                    claimedCount++;
                    claimedDates.Add(legacy.LogDate.Date);
                    continue;
                }
                if (existingSet.Contains(key))
                {
                    result.SkippedCount++;
                    continue;
                }
                existingSet.Add(key);
                toInsert.Add(new BiometricLog
                {
                    BiometricCode = linked
                        ? AttendanceIdentity.InternalCode(res.EmployeeId!.Value)
                        : row.BiometricCode,
                    BranchBiometricCode = row.BiometricCode,
                    EmployeeId = linked ? res.EmployeeId : null,
                    BranchId = branch.BranchId,
                    LogDate = row.LogDate.Date,
                    LogTime = row.LogTime,
                    SourceFile = fileName.Length > 260 ? fileName[..260] : fileName,
                    ImportedBy = currentUserName,
                    ImportedAt = DateTime.Now,
                    ImportStatus = linked ? "Linked" : res.Status,
                    ImportError = linked ? null
                        : res.Status == "Ambiguous"
                            ? $"كود {row.BiometricCode} مرتبط بأكثر من موظف في هذا الفرع ولم يُحسم."
                            : res.Status == "BranchMismatch"
                                ? $"الكود {row.BiometricCode} رُبط بموظف من فرع آخر؛ اختر موظفًا من هذا الفرع."
                                : $"كود {row.BiometricCode} غير مرتبط بموظف في هذا الفرع."
                });
                if (!linked)
                {
                    result.UnlinkedCount++;
                    if (!result.UnlinkedCodes.Contains(row.BiometricCode))
                        result.UnlinkedCodes.Add(row.BiometricCode);
                }
            }

            if (toInsert.Any() || _db.ChangeTracker.HasChanges())
                await _db.SaveChangesAsync();
            if (toInsert.Any())
            {
                _db.BiometricLogs.AddRange(toInsert);
                await _db.SaveChangesAsync();
            }
            result.ImportedCount = toInsert.Count + claimedCount;
            if (claimedCount > 0)
                result.Warnings.Add($"ضُمت {claimedCount} بصمة قديمة بلا فرع إلى فرع الملف وموظفها بدل تكرارها.");
            result.ImportedDates = toInsert.Select(x => x.LogDate.Date)
                .Concat(claimedDates).Distinct().OrderBy(x => x).ToList();
            if (result.UnlinkedCount > 0)
                result.Warnings.Add($"حُفظت {result.UnlinkedCount} بصمة غير مرتبطة للمراجعة (أكواد: {string.Join("، ", result.UnlinkedCodes)}) ولم تُعالج في الحضور.");

            // نطاق المعالجة هو اختيار الاستيراد نفسه: الفرع والفترة
            // والموظف أو الكود المحدد والموظفون المرتبطون في الملف.
            // أيام البصمة الواحدة تُعالج تلقائيًا إن اخترت ذلك، أما
            // الأيام متعددة البصمات فتتوقف للاختيار في لوحة المراجعة
            // قبل مغادرة الصفحة، ولا تُحسم أولى/أخيرة من نفسها.
            var linkedRows = uniqueRows
                .Where(r => resolved[r.BiometricCode].EmployeeId.HasValue
                            && resolved[r.BiometricCode].Status is "Linked" or "Suggested")
                .ToList();
            var processingScope = new BiometricProcessingScopeDto
            {
                DateFrom = options.DateFrom?.Date ?? uniqueRows.Min(r => r.LogDate.Date),
                DateTo = options.DateTo?.Date ?? uniqueRows.Max(r => r.LogDate.Date),
                BranchId = branch.BranchId,
                EmployeeId = options.SelectedEmployeeId,
                RestrictToEmployeeIds = true,
                EmployeeIds = linkedRows
                    .Select(r => resolved[r.BiometricCode].EmployeeId!.Value)
                    .Distinct().ToList(),
                BiometricCode = options.SpecificBiometricCode,
                GenerateDailyCoverage = options.GenerateDailyCoverage,
                ExcludedBiometricCodes = uniqueRows
                    .Where(r => !(resolved[r.BiometricCode].EmployeeId.HasValue
                                  && resolved[r.BiometricCode].Status is "Linked" or "Suggested"))
                    .Select(r => r.BiometricCode).Distinct().ToList(),
                CoverageDates = linkedRows.Select(r => r.LogDate.Date)
                    .Distinct().OrderBy(d => d).ToList()
            };
            result.ProcessingScope = processingScope;

            var reviewBeforeAuto = await GetBiometricProcessingReviewAsync(processingScope);
            if (options.ProcessAfterImport && reviewBeforeAuto.CanProcess)
            {
                var singleChoices = reviewBeforeAuto.Days
                    .Where(d => d.Punches.Count == 1 && d.IsPending)
                    .Select(d => new BiometricPunchChoiceDto
                    {
                        EmployeeId = d.EmployeeId,
                        Date = d.Date,
                        CheckInLogId = d.SelectedCheckInLogId,
                        CheckOutLogId = null
                    })
                    .ToList();
                if (singleChoices.Count > 0 || options.GenerateDailyCoverage)
                {
                    var autoResult = await ApplyBiometricProcessingAsync(
                        new BiometricProcessingApplyRequestDto
                        {
                            Scope = processingScope,
                            Choices = singleChoices,
                            IncludeManual = false,
                            PayrollConfirmed = false
                        }, currentUserName);
                    result.AutoProcessedDayCount = autoResult.PunchUpdated;
                    result.ProcessingMessage = autoResult.Message;
                    if (!autoResult.Success)
                        result.Warnings.Add(autoResult.Message);
                }
                else
                {
                    result.ProcessingMessage =
                        "لا توجد أيام بصمة واحدة جديدة للمعالجة التلقائية في هذا النطاق.";
                }
            }
            else if (!options.ProcessAfterImport)
            {
                result.ProcessingMessage =
                    "لم تُعالج البصمات تلقائيًا؛ راجع الأيام في لوحة المعالجة وطبّق اختياراتك قبل مغادرة الصفحة.";
            }
            else if (!reviewBeforeAuto.CanProcess)
            {
                result.ProcessingMessage = reviewBeforeAuto.Message;
            }

            result.ProcessingReview =
                await GetBiometricProcessingReviewAsync(processingScope);
            result.DeferredMultiPunchDayCount = result.ProcessingReview.Days
                .Count(d => d.HasMultiplePunches && d.IsPending);
            if (result.DeferredMultiPunchDayCount > 0)
            {
                result.Warnings.Add(
                    $"يوجد {result.DeferredMultiPunchDayCount} يوم موظف به بصمات متعددة بانتظار اختيار الدخول والانصراف في لوحة المعالجة أدناه.");
            }

            await _audit.LogAsync("BiometricLog", "Import", fileName, null,
                new
                {
                    fileName,
                    BranchId = branch.BranchId,
                    result.TotalRows,
                    result.ImportedCount,
                    result.SkippedCount,
                    result.ErrorCount,
                    result.UnlinkedCount,
                    options.ProcessAfterImport,
                    options.GenerateDailyCoverage,
                    options.SpecificBiometricCode,
                    options.SelectedEmployeeId,
                    options.DateFrom,
                    options.DateTo,
                    result.ExcludedByDateRows,
                    result.AutoProcessedDayCount,
                    result.DeferredMultiPunchDayCount
                },
                currentUserName);
        }
        catch (Exception)
        {
            result.Errors.Add("تعذر استيراد ملف البصمة حاليًا. تواصل مع مدير النظام.");
            result.ErrorCount++;
        }
        return result;
    }

    public async Task<byte[]> GetBiometricImportTemplateAsync()
    {
        await Task.CompletedTask;

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("BiometricImport");
        ws.RightToLeft = true;

        ws.Cell(1, 1).Value = "BiometricCode";
        ws.Cell(1, 2).Value = "LogDate";
        ws.Cell(1, 3).Value = "LogTime";

        ws.Cell(2, 1).Value = 101;
        ws.Cell(2, 2).Value = DateTime.Today.ToString("yyyy/MM/dd");
        ws.Cell(2, 3).Value = "08:55:00";
        ws.Cell(3, 1).Value = 101;
        ws.Cell(3, 2).Value = DateTime.Today.ToString("yyyy/MM/dd");
        ws.Cell(3, 3).Value = "17:04:00";

        ws.Row(1).Style.Font.Bold = true;
        ws.Row(1).Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x23, 0x7E);
        ws.Row(1).Style.Font.FontColor = XLColor.White;
        ws.Columns().AdjustToContents();

        var help = workbook.Worksheets.Add("Instructions");
        help.RightToLeft = true;
        help.Cell(1, 1).Value = "تعليمات استيراد البصمة";
        help.Cell(1, 1).Style.Font.Bold = true;
        help.Cell(3, 1).Value = "1) الأعمدة الافتراضية: BiometricCode, LogDate, LogTime";
        help.Cell(4, 1).Value = "2) يمكن أيضًا استخدام عمود واحد باسم DateTime أو Timestamp";
        help.Cell(5, 1).Value = "3) إذا كان الملف لموظف واحد فقط يمكنك تحديد كود البصمة من الشاشة";
        help.Cell(6, 1).Value = "4) لو فعلت خيار إنشاء تغطية يومية سيقوم النظام بإنشاء غياب/راحة/إجازة لباقي الموظفين في نفس اليوم";
        help.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // ════════════════════════════════════════════════════════════
    //  بصمتي الشخصية
    // ════════════════════════════════════════════════════════════
    // ════════════════════════════════════════════════════════════
    //  بيانات الموظف المرتبط بالمستخدم الحالي (لصفحة طلباتي)
    // ════════════════════════════════════════════════════════════
    public async Task<(int EmployeeId, string FullName)?> GetMyEmployeeInfoAsync(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return null;

        var appUser = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == userName);

        if (appUser?.EmployeeId == null)
            return null;

        var emp = await _db.Employees.AsNoTracking()
            .Where(e => e.EmployeeId == appUser.EmployeeId.Value)
            .Select(e => new { e.EmployeeId, e.FullName })
            .FirstOrDefaultAsync();

        if (emp == null)
            return null;

        return (emp.EmployeeId, emp.FullName);
    }

    public async Task<List<AttendanceListDto>> GetMyAttendanceAsync(string userName, DateTime? month = null)
    {
        if (string.IsNullOrWhiteSpace(userName))
            return new List<AttendanceListDto>();

        // جلب الموظف من اليوزر
        var appUser = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == userName);

        if (appUser?.EmployeeId == null)
            return new List<AttendanceListDto>();

        var employee = await _db.Employees.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeId == appUser.EmployeeId.Value);

        if (employee == null)
            return new List<AttendanceListDto>();

        var targetMonth = month ?? DateTime.Today;
        var startDate = new DateTime(targetMonth.Year, targetMonth.Month, 1);
        var endDate = startDate.AddMonths(1).AddDays(-1);

        var codes = AttendanceIdentity.CodesForEmployee(employee.EmployeeId, employee.BioEmployeeId);
        var records = await _db.Attendances.AsNoTracking()
            .Where(a => codes.Contains(a.BiometricCode) &&
                        a.LogDate >= startDate &&
                        a.LogDate <= endDate)
            .OrderByDescending(a => a.LogDate)
            .ToListAsync();
        var items = records
            .GroupBy(a => a.LogDate.Date)
            .Select(g => g.OrderByDescending(a => AttendanceIdentity.IsInternalCode(a.BiometricCode)).First())
            .OrderByDescending(a => a.LogDate)
            .Select(a => new AttendanceListDto
            {
                AttendanceId = a.AttendanceId,
                BiometricCode = employee.BioEmployeeId ?? a.BiometricCode,
                EmployeeId = employee.EmployeeId,
                EmployeeName = employee.FullName,
                Department = employee.Department,
                LogDate = a.LogDate,
                TimeIn = a.TimeIn,
                TimeOut = a.TimeOut,
                Status = a.Status,
                TotalHours = a.TotalHours,
                LateMinutes = a.LateMinutes,
                EarlyLeaveMinutes = a.EarlyLeaveMinutes,
                PenaltyHours = a.PenaltyHours
            })
            .ToList();

        return items;
    }

    // ════════════════════════════════════════════════════════════
    //  إحصائياتي الشخصية
    // ════════════════════════════════════════════════════════════
    public async Task<AttendanceStatisticsDto> GetMyStatisticsAsync(string userName, DateTime? month = null)
    {
        var myAttendance = await GetMyAttendanceAsync(userName, month);

        if (!myAttendance.Any())
            return new AttendanceStatisticsDto();

        var workingRecords = myAttendance.Where(a => a.IsWorkingDayRecord).ToList();

        return new AttendanceStatisticsDto
        {
            TotalRecords = myAttendance.Count,
            PresentCount = workingRecords.Count(a => a.IsPresent),
            AbsentCount = workingRecords.Count(a => a.IsAbsent),
            LateCount = workingRecords.Count(a => a.IsLate),
            EarlyLeaveCount = workingRecords.Count(a => a.HasEarlyLeave),
            TotalHours = workingRecords.Sum(a => a.TotalHours ?? 0),
            AverageHours = workingRecords.Where(a => a.TotalHours > 0).Any()
                ? Math.Round(workingRecords.Where(a => a.TotalHours > 0).Average(a => a.TotalHours ?? 0), 1)
                : 0,
            TotalLateMinutes = workingRecords.Sum(a => a.LateMinutes ?? 0),
            TotalPenaltyHours = workingRecords.Sum(a => a.PenaltyHours ?? 0)
        };
    }

    // ════════════════════════════════════════════════════════════
    //  Helper Methods
    // ════════════════════════════════════════════════════════════
    private sealed class ImportedBiometricRow
    {
        public int BiometricCode { get; set; }
        public DateTime LogDate { get; set; }
        public TimeOnly LogTime { get; set; }
    }

    private sealed class ParsedImport
    {
        public List<ImportedBiometricRow> Rows { get; set; } = new();
        public List<string> Errors { get; set; } = new();
        public int ExcludedByDateRows { get; set; }
        public DateTime? FileFromDate { get; set; }
        public DateTime? FileToDate { get; set; }
    }

    private async Task<ParsedImport> ParseBiometricImportRowsAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options)
    {
        var extension = Path.GetExtension(fileName)?.ToLowerInvariant();
        var parsed = extension switch
        {
            ".xlsx" or ".xls" => await ParseBiometricRowsFromExcelAsync(fileStream, options),
            ".csv" or ".txt" or ".dat" => await ParseBiometricRowsFromDelimitedAsync(fileStream, options),
            _ => throw new Exception("نوع الملف غير مدعوم. استخدم ملف البصمة dat أو xlsx أو csv أو txt")
        };
        if (parsed.Rows.Any())
        {
            parsed.FileFromDate = parsed.Rows.Min(r => r.LogDate.Date);
            parsed.FileToDate = parsed.Rows.Max(r => r.LogDate.Date);
        }
        // فلتر الفترة داخل الملف: المعاينة والاستيراد يريان الصفوف نفسها،
        // وما خارج الفترة لا يُحفظ ولا يُعالج.
        var from = options.DateFrom?.Date;
        var to = options.DateTo?.Date;
        if (from.HasValue || to.HasValue)
        {
            var kept = parsed.Rows
                .Where(r => (!from.HasValue || r.LogDate.Date >= from.Value)
                            && (!to.HasValue || r.LogDate.Date <= to.Value))
                .ToList();
            parsed.ExcludedByDateRows = parsed.Rows.Count - kept.Count;
            parsed.Rows = kept;
        }
        return parsed;
    }

    private static bool IsInvalidDateRange(BiometricImportOptionsDto options)
        => options.DateFrom.HasValue && options.DateTo.HasValue
           && options.DateFrom.Value.Date > options.DateTo.Value.Date;

    private async Task<ParsedImport> ParseBiometricRowsFromDelimitedAsync(Stream fileStream, BiometricImportOptionsDto options)
    {
        using var reader = new StreamReader(fileStream, leaveOpen: true);
        var text = await reader.ReadToEndAsync();
        if (fileStream.CanSeek) fileStream.Position = 0;
        var result = new ParsedImport();
        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var firstNonEmpty = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
        if (firstNonEmpty == null) return result;

        var separators = new[] { '\t', ',', ';', '|' };
        var separator = separators.OrderByDescending(s => firstNonEmpty.Count(c => c == s)).First();
        if (firstNonEmpty.Count(c => c == separator) == 0) separator = '\t';

        var headerCells = firstNonEmpty.Split(separator).Select(x => x.Trim()).ToList();
        var hasHeader = headerCells.Any(c => c.Equals("BiometricCode", StringComparison.OrdinalIgnoreCase)
                                          || c.Equals("Code", StringComparison.OrdinalIgnoreCase)
                                          || c.Equals("DateTime", StringComparison.OrdinalIgnoreCase)
                                          || c.Equals("LogDate", StringComparison.OrdinalIgnoreCase));
        var codeIndex = hasHeader ? FindColumnIndex(headerCells, "BiometricCode", "Code", "EmployeeCode", "UserId") : 0;
        var dateIndex = hasHeader ? FindColumnIndex(headerCells, "LogDate", "Date") : 1;
        var timeIndex = hasHeader ? FindColumnIndex(headerCells, "LogTime", "Time") : 2;
        var dateTimeIndex = hasHeader ? FindColumnIndex(headerCells, "DateTime", "Timestamp", "LogDateTime") : -1;

        var skippedHeader = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            if (hasHeader && !skippedHeader) { skippedHeader = true; continue; }
            var cells = lines[i].Split(separator).Select(x => x.Trim()).ToArray();
            var row = TryParseImportedRow(cells, codeIndex, dateIndex, timeIndex, dateTimeIndex, options);
            if (row != null) result.Rows.Add(row);
            else if (!options.SpecificBiometricCode.HasValue
                     || (cells.Length > 0 && int.TryParse(cells[0], out var c) && c == options.SpecificBiometricCode.Value))
                result.Errors.Add($"سطر {i + 1}: تعذر قراءة البصمة ({lines[i].Trim()})");
        }
        return result;
    }

    private async Task<ParsedImport> ParseBiometricRowsFromExcelAsync(Stream fileStream, BiometricImportOptionsDto options)
    {
        await Task.CompletedTask;
        using var workbook = new XLWorkbook(fileStream);
        var ws = workbook.Worksheet(1);
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 1;
        var result = new ParsedImport();
        if (lastRow < 1) return result;

        var firstRowCells = Enumerable.Range(1, lastCol).Select(c => ws.Cell(1, c).GetString().Trim()).ToList();
        var hasHeader = firstRowCells.Any(c => c.Equals("BiometricCode", StringComparison.OrdinalIgnoreCase)
                                            || c.Equals("Code", StringComparison.OrdinalIgnoreCase)
                                            || c.Equals("DateTime", StringComparison.OrdinalIgnoreCase)
                                            || c.Equals("LogDate", StringComparison.OrdinalIgnoreCase));
        int startRow = hasHeader ? 2 : 1;
        var codeIndex = hasHeader ? FindColumnIndex(firstRowCells, "BiometricCode", "Code", "EmployeeCode", "UserId") : 0;
        var dateIndex = hasHeader ? FindColumnIndex(firstRowCells, "LogDate", "Date") : 1;
        var timeIndex = hasHeader ? FindColumnIndex(firstRowCells, "LogTime", "Time") : 2;
        var dateTimeIndex = hasHeader ? FindColumnIndex(firstRowCells, "DateTime", "Timestamp", "LogDateTime") : -1;

        for (int rowNumber = startRow; rowNumber <= lastRow; rowNumber++)
        {
            var cells = Enumerable.Range(1, lastCol).Select(c => ws.Cell(rowNumber, c).GetFormattedString().Trim()).ToArray();
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            var row = TryParseImportedRow(cells, codeIndex, dateIndex, timeIndex, dateTimeIndex, options);
            if (row != null) result.Rows.Add(row);
            else result.Errors.Add($"صف {rowNumber}: تعذر قراءة البصمة.");
        }
        if (fileStream.CanSeek) fileStream.Position = 0;
        return result;
    }

    private static int FindColumnIndex(IReadOnlyList<string> headers, params string[] aliases)
    {
        for (int i = 0; i < headers.Count; i++)
        {
            if (aliases.Any(a => headers[i].Equals(a, StringComparison.OrdinalIgnoreCase)))
                return i;
        }
        return -1;
    }

    private static ImportedBiometricRow? TryParseImportedRow(string[] cells, int codeIndex, int dateIndex, int timeIndex, int dateTimeIndex, BiometricImportOptionsDto options)
    {
        if (cells.Length == 0) return null;
        int biometricCode;
        if (codeIndex >= 0 && codeIndex < cells.Length && int.TryParse(cells[codeIndex], out var parsedCode))
            biometricCode = parsedCode;
        else if (options.SpecificBiometricCode.HasValue)
            biometricCode = options.SpecificBiometricCode.Value;
        else
            return null;

        if (options.SpecificBiometricCode.HasValue && biometricCode != options.SpecificBiometricCode.Value)
            return null;

        DateTime logDate;
        TimeOnly logTime;
        // ملف جهاز البصمة attlog.dat بلا عنوان: الكود ثم التاريخ والوقت معًا ثم قيم الجهاز
        var combinedIndex = dateTimeIndex >= 0 ? dateTimeIndex : dateIndex;
        if (combinedIndex >= 0 && combinedIndex < cells.Length
            && cells[combinedIndex].Contains(':')
            && DateTime.TryParse(cells[combinedIndex],
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var combined))
        {
            logDate = combined.Date;
            logTime = TimeOnly.FromDateTime(combined);
        }
        else
        {
            var actualDateIndex = dateIndex;
            var actualTimeIndex = timeIndex;
            if (options.SpecificBiometricCode.HasValue && cells.Length == 2)
            {
                actualDateIndex = 0;
                actualTimeIndex = 1;
            }
            if (actualDateIndex < 0 || actualDateIndex >= cells.Length
                || !DateTime.TryParse(cells[actualDateIndex], out var dateValue))
                return null;
            if (actualTimeIndex < 0 || actualTimeIndex >= cells.Length)
                return null;
            if (!TimeOnly.TryParse(cells[actualTimeIndex], out var timeValue))
            {
                if (TimeSpan.TryParse(cells[actualTimeIndex], out var timeSpanValue))
                    timeValue = TimeOnly.FromTimeSpan(timeSpanValue);
                else
                    return null;
            }
            logDate = dateValue.Date;
            logTime = timeValue;
        }
        return new ImportedBiometricRow
        {
            BiometricCode = biometricCode,
            LogDate = logDate,
            LogTime = logTime
        };
    }



    private async Task<(TimeOnly StartTime, TimeOnly EndTime)> GetExpectedShiftWindowAsync(
        int? employeeId, int biometricCode, DateTime date)
    {
        var query = _db.EmployeeShifts.AsNoTracking()
            .Where(s => s.EffectiveFrom <= date
                     && (s.EffectiveTo == null || s.EffectiveTo >= date));
        query = employeeId.HasValue
            ? query.Where(s => s.EmployeeId == employeeId.Value)
            : query.Where(s => s.BiometricCode == biometricCode);
        var shift = await query
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(s => new { s.StartTime, s.EndTime })
            .FirstOrDefaultAsync();

        return (shift?.StartTime ?? new TimeOnly(8, 0), shift?.EndTime ?? new TimeOnly(17, 0));
    }

    private static void ApplyAttendanceEditValues(Attendance attendance, AttendanceEditDto dto, TimeOnly expectedIn, TimeOnly expectedOut)
    {
        var status = dto.Status ?? AttendanceStatus.Present;
        attendance.Status = status;
        attendance.TimeIn = dto.TimeIn;
        attendance.TimeOut = dto.TimeOut;

        if (status == AttendanceStatus.Absent || status == AttendanceStatus.Holiday || status == AttendanceStatus.OffDay || status == AttendanceStatus.Weekend)
        {
            attendance.TimeIn = null;
            attendance.TimeOut = null;
            attendance.TotalHours = null;
            attendance.LateMinutes = 0;
            attendance.EarlyLeaveMinutes = 0;
            attendance.PenaltyHours = 0;
            return;
        }

        attendance.TotalHours = null;
        attendance.LateMinutes = 0;
        attendance.EarlyLeaveMinutes = 0;
        attendance.PenaltyHours = 0;

        if (attendance.TimeIn.HasValue)
        {
            attendance.LateMinutes = attendance.TimeIn.Value > expectedIn
                ? (int)(attendance.TimeIn.Value - expectedIn).TotalMinutes
                : 0;
        }

        if (attendance.TimeIn.HasValue && attendance.TimeOut.HasValue)
        {
            var duration = attendance.TimeOut.Value.ToTimeSpan() - attendance.TimeIn.Value.ToTimeSpan();
            if (duration < TimeSpan.Zero) duration += TimeSpan.FromHours(24);
            attendance.TotalHours = (decimal)duration.TotalHours;

            attendance.EarlyLeaveMinutes = attendance.TimeOut.Value < expectedOut
                ? (int)(expectedOut - attendance.TimeOut.Value).TotalMinutes
                : 0;
        }

        if (status == AttendanceStatus.Present || status == AttendanceStatus.Late)
            attendance.Status = attendance.LateMinutes > 0 ? AttendanceStatus.Late : AttendanceStatus.Present;
    }

    private async Task FillEmployeeData(List<AttendanceListDto> items)
    {
        var internalEmployeeIds = items
            .Select(i => AttendanceIdentity.EmployeeIdFromInternalCode(i.BiometricCode))
            .Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        var legacyCodes = items.Where(i => !AttendanceIdentity.IsInternalCode(i.BiometricCode))
            .Select(i => i.BiometricCode).Distinct().ToList();
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => internalEmployeeIds.Contains(e.EmployeeId)
                        || (e.BioEmployeeId.HasValue && legacyCodes.Contains(e.BioEmployeeId.Value)))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department })
            .ToListAsync();

        foreach (var item in items)
        {
            var internalId = AttendanceIdentity.EmployeeIdFromInternalCode(item.BiometricCode);
            var emp = internalId.HasValue
                ? employees.FirstOrDefault(e => e.EmployeeId == internalId.Value)
                : employees.Where(e => e.BioEmployeeId == item.BiometricCode).ToList() is { Count: 1 } one ? one[0] : null;
            item.EmployeeId = emp?.EmployeeId;
            item.EmployeeName = emp?.FullName ?? $"كود: {item.BiometricCode}";
            item.Department = emp?.Department;
            if (emp?.BioEmployeeId.HasValue == true)
                item.BiometricCode = emp.BioEmployeeId.Value;
        }
    }

    private static bool IsPresentAttendanceRecord(Attendance attendance)
    {
        return attendance.TimeIn != null
            || attendance.Status == AttendanceStatus.Present
            || attendance.Status == AttendanceStatus.Late
            || attendance.Status == AttendanceStatus.Errand
            || attendance.Status == AttendanceStatus.EarlyLeave;
    }

    private static bool IsAbsentAttendanceRecord(Attendance attendance)
    {
        return attendance.Status == AttendanceStatus.Absent;
    }

    private static bool IsWorkingAttendanceRecord(Attendance attendance)
    {
        return attendance.Status != AttendanceStatus.OffDay
            && attendance.Status != AttendanceStatus.Weekend
            && attendance.Status != AttendanceStatus.Holiday;
    }

    private static bool IsEmployeeOffDay(DateTime date, byte? offDay1, byte? offDay2)
    {
        var offDays = new List<DayOfWeek>();
        if (offDay1.HasValue) offDays.Add((DayOfWeek)offDay1.Value);
        if (offDay2.HasValue) offDays.Add((DayOfWeek)offDay2.Value);

        if (!offDays.Any())
            offDays.AddRange(new[] { DayOfWeek.Friday, DayOfWeek.Saturday });

        return offDays.Contains(date.DayOfWeek);
    }

    private int GetWorkingDays(DateTime from, DateTime to, bool includeWeekends)
    {
        // Fallback عام للشاشات التي لا تعتمد على شيفت موظف بعينه
        var holidayDates = _db.Calendars.AsNoTracking()
            .Where(c => c.CalendarDate >= from.Date && c.CalendarDate <= to.Date && c.IsHoliday == true)
            .Select(c => c.CalendarDate.Date)
            .ToList();
        var holidaySet = holidayDates.ToHashSet();

        int count = 0;
        for (var date = from.Date; date <= to.Date; date = date.AddDays(1))
        {
            var isWeekend = date.DayOfWeek == DayOfWeek.Friday || date.DayOfWeek == DayOfWeek.Saturday;
            if ((includeWeekends || !isWeekend) && !holidaySet.Contains(date))
                count++;
        }
        return count;
    }

    // ════════════════════════════════════════════════════════════
    //  أيام العمل حسب راحات الشفت (OffDay1/OffDay2)
    // ════════════════════════════════════════════════════════════
    public async Task<int> GetWorkingDaysForEmployeeAsync(int employeeId, DateTime from, DateTime to)
    {
        // جيب شيفت الموظف الفعال
        var shift = await _db.EmployeeShifts.AsNoTracking()
            .Where(s => s.EmployeeId == employeeId
                     && s.EffectiveFrom <= to
                     && (s.EffectiveTo == null || s.EffectiveTo >= from))
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(s => new { s.OffDay1, s.OffDay2 })
            .FirstOrDefaultAsync();

        var offDays = new List<DayOfWeek>();
        if (shift?.OffDay1 != null) offDays.Add((DayOfWeek)shift.OffDay1.Value);
        if (shift?.OffDay2 != null) offDays.Add((DayOfWeek)shift.OffDay2.Value);

        var holidayDates = await _db.Calendars.AsNoTracking()
            .Where(c => c.CalendarDate >= from.Date && c.CalendarDate <= to.Date && c.IsHoliday == true)
            .Select(c => c.CalendarDate.Date)
            .ToListAsync();

        var holidaySet = holidayDates.ToHashSet();
        int count = 0;
        for (var date = from.Date; date <= to.Date; date = date.AddDays(1))
        {
            if (!offDays.Contains(date.DayOfWeek) && !holidaySet.Contains(date))
                count++;
        }
        return count;
    }

    // ════════════════════════════════════════════════════════════
    //  الاستثناءات - CRUD كامل مع Status workflow
    // ════════════════════════════════════════════════════════════
    public async Task<PagedResult<ExemptionListDto>> GetExemptionsAsync(ExemptionFilterDto filter)
    {
        var query = await BuildExemptionsQueryAsync(filter);

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(e => e.ExemptionDate)
            .ThenByDescending(e => e.ExemptionId)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync();

        var employeeIds = items
            .Where(i => i.EmployeeId.HasValue)
            .Select(i => i.EmployeeId!.Value)
            .Distinct()
            .ToList();

        var allBioCodes = items.Select(i => i.BioEmployeeId).Distinct().ToList();

        var employees = await _db.Employees.AsNoTracking()
            .Where(e => employeeIds.Contains(e.EmployeeId) ||
                        (e.BioEmployeeId.HasValue && allBioCodes.Contains(e.BioEmployeeId.Value)))
            .Select(e => new { e.EmployeeId, e.BioEmployeeId, e.FullName, e.Department })
            .ToListAsync();

        var dtos = items.Select(item =>
        {
            var emp = item.EmployeeId.HasValue
                ? employees.FirstOrDefault(e => e.EmployeeId == item.EmployeeId.Value)
                : employees.Where(e => e.BioEmployeeId == item.BioEmployeeId).ToList() is { Count: 1 } one ? one[0] : null;

            var normalizedStatus = ExemptionStatus.InferStatus(item.Status, item.ApprovedBy);

            return new ExemptionListDto
            {
                ExemptionId = item.ExemptionId,
                BioEmployeeId = item.BioEmployeeId,
                EmployeeId = item.EmployeeId ?? emp?.EmployeeId,
                EmployeeName = emp?.FullName ?? $"كود: {item.BioEmployeeId}",
                Department = emp?.Department,
                ExemptionDate = item.ExemptionDate,
                ReasonCode = item.ReasonCode,
                Description = item.Description,
                ApprovedBy = item.ApprovedBy,
                CreatedDate = item.CreatedDate,
                IsFullDay = item.IsFullDay,
                Hours = item.Hours,
                IsDeducted = item.IsDeducted,
                Notes = item.Notes,
                CreatedBy = item.CreatedBy,
                Status = normalizedStatus
            };
        }).ToList();

        return new PagedResult<ExemptionListDto>
        {
            Items = dtos,
            TotalCount = totalCount,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize
        };
    }

    public async Task<ExemptionStatsDto> GetExemptionStatsAsync(ExemptionFilterDto filter)
    {
        var query = await BuildExemptionsQueryAsync(filter);

        var all = await query
            .Select(e => new
            {
                e.ReasonCode,
                e.IsDeducted,
                e.Status,
                e.ApprovedBy
            })
            .ToListAsync();

        var normalized = all
            .Select(e => new
            {
                e.ReasonCode,
                e.IsDeducted,
                Status = ExemptionStatus.InferStatus(e.Status, e.ApprovedBy)
            })
            .ToList();

        return new ExemptionStatsDto
        {
            TotalCount = normalized.Count,
            ApprovedCount = normalized.Count(e => e.Status == ExemptionStatus.Approved),
            PendingCount = normalized.Count(e => e.Status == ExemptionStatus.Pending),
            RejectedCount = normalized.Count(e => e.Status == ExemptionStatus.Rejected),
            PermissionCount = normalized.Count(e => ExemptionReasonCodes.IsPermissionType(e.ReasonCode)),
            ErrandCount = normalized.Count(e => ExemptionReasonCodes.IsErrandType(e.ReasonCode)),
            EarlyLeaveCount = normalized.Count(e => ExemptionReasonCodes.IsEarlyLeaveType(e.ReasonCode)),
            DeductedCount = normalized.Count(e => e.IsDeducted),
            NotDeductedCount = normalized.Count(e => !e.IsDeducted)
        };
    }

    private async Task<IQueryable<DailyExemption>> BuildExemptionsQueryAsync(ExemptionFilterDto filter)
    {
        var query = _db.DailyExemptions.AsNoTracking().AsQueryable();

        if (filter.DateFrom.HasValue)
        {
            var fromDate = filter.DateFrom.Value.Date;
            query = query.Where(e => e.ExemptionDate >= fromDate);
        }

        if (filter.DateTo.HasValue)
        {
            var toExclusive = filter.DateTo.Value.Date.AddDays(1);
            query = query.Where(e => e.ExemptionDate < toExclusive);
        }

        if (!string.IsNullOrWhiteSpace(filter.ReasonCode))
        {
            var reasonCode = filter.ReasonCode.Trim();
            query = query.Where(e => e.ReasonCode.Contains(reasonCode));
        }

        if (filter.IsDeducted.HasValue)
            query = query.Where(e => e.IsDeducted == filter.IsDeducted.Value);

        var desiredStatus = !string.IsNullOrWhiteSpace(filter.Status)
            ? filter.Status!.Trim()
            : filter.IsApproved == true
                ? ExemptionStatus.Approved
                : filter.IsApproved == false
                    ? ExemptionStatus.Pending
                    : null;

        if (!string.IsNullOrWhiteSpace(desiredStatus))
        {
            if (desiredStatus == ExemptionStatus.Pending)
            {
                query = query.Where(e =>
                    e.Status == ExemptionStatus.Pending ||
                    ((e.Status == null || e.Status == "") && (e.ApprovedBy == null || e.ApprovedBy == "")));
            }
            else if (desiredStatus == ExemptionStatus.Approved)
            {
                query = query.Where(e =>
                    e.Status == ExemptionStatus.Approved ||
                    ((e.Status == null || e.Status == "") && (e.ApprovedBy != null && e.ApprovedBy != "")));
            }
            else if (desiredStatus == ExemptionStatus.Rejected)
            {
                query = query.Where(e => e.Status == ExemptionStatus.Rejected);
            }
            else
            {
                query = query.Where(e => e.Status == desiredStatus);
            }
        }

        if (filter.EmployeeId.HasValue ||
            !string.IsNullOrWhiteSpace(filter.SearchText) ||
            !string.IsNullOrWhiteSpace(filter.Department))
        {
            var employeesQuery = _db.Employees.AsNoTracking().AsQueryable();

            if (filter.EmployeeId.HasValue)
                employeesQuery = employeesQuery.Where(e => e.EmployeeId == filter.EmployeeId.Value);

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var searchText = filter.SearchText.Trim();
                employeesQuery = employeesQuery.Where(StringExtensions.NormalizedContains<Employee>(x => x.FullName, StringExtensions.SearchLikePattern(searchText))
                    .Or(StringExtensions.NormalizedContains<Employee>(x => x.Department, StringExtensions.SearchLikePattern(searchText)))
                    .Or(StringExtensions.NormalizedContains<Employee>(x => x.NationalId, StringExtensions.SearchLikePattern(searchText)))
                    .Or(StringExtensions.PhoneContains<Employee>(x => x.NationalId, searchText.PhoneDigits())));
            }

            if (!string.IsNullOrWhiteSpace(filter.Department))
                employeesQuery = employeesQuery.Where(e => e.Department == filter.Department);

            var employees = await employeesQuery
                .Select(e => new { e.EmployeeId, e.BioEmployeeId })
                .ToListAsync();

            if (!employees.Any())
                return query.Where(e => false);

            var employeeIds = employees.Select(e => e.EmployeeId).Distinct().ToList();
            var bioIds = employees
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .Distinct()
                .ToList();

            query = query.Where(e =>
                (e.EmployeeId.HasValue && employeeIds.Contains(e.EmployeeId.Value)) ||
                (!e.EmployeeId.HasValue && bioIds.Contains(e.BioEmployeeId)));
        }

        return query;
    }

    public async Task<(bool Success, string Message)> CreateExemptionAsync(
        ExemptionCreateDto dto, string currentUserName)
    {
        // جلب بيانات الموظف
        var employee = await _db.Employees.AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeId == dto.EmployeeId);
        if (employee == null)
            return (false, "الموظف غير موجود.");

        if (employee.BioEmployeeId == null)
            return (false, "الموظف ليس لديه كود بصمة.");

        // التحقق من عدم وجود استثناء لنفس اليوم (مش المرفوض)
        var exists = await _db.DailyExemptions.AnyAsync(e =>
            ((e.EmployeeId.HasValue && e.EmployeeId.Value == dto.EmployeeId)
             || (!e.EmployeeId.HasValue && e.BioEmployeeId == employee.BioEmployeeId.Value)) &&
            e.ExemptionDate.Date == dto.ExemptionDate.Date &&
            e.Status != ExemptionStatus.Rejected);
        if (exists)
            return (false, "يوجد طلب مسجل بالفعل لهذا الموظف في هذا اليوم.");

        // التحقق من أن اليوم ليس راحة للموظف
        var shift = await _db.EmployeeShifts.AsNoTracking()
            .Where(s => s.EmployeeId == dto.EmployeeId
                     && s.EffectiveFrom <= dto.ExemptionDate
                     && (s.EffectiveTo == null || s.EffectiveTo >= dto.ExemptionDate))
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(s => new { s.OffDay1, s.OffDay2 })
            .FirstOrDefaultAsync();

        var offDays = new List<DayOfWeek>();
        if (shift?.OffDay1 != null) offDays.Add((DayOfWeek)shift.OffDay1.Value);
        if (shift?.OffDay2 != null) offDays.Add((DayOfWeek)shift.OffDay2.Value);
        if (offDays.Contains(dto.ExemptionDate.DayOfWeek))
            return (false, "هذا اليوم هو راحة أسبوعية للموظف - لا حاجة لطلب إذن أو إجازة.");

        // تحديد IsDeducted
        var isDeducted = dto.IsDeducted ?? ExemptionReasonCodes.DefaultIsDeducted(dto.ReasonCode);

        // التحقق من Hours لو مش يوم كامل
        if (!dto.IsFullDay && (!dto.Hours.HasValue || dto.Hours.Value <= 0))
            return (false, "يرجى تحديد عدد الساعات للطلب الجزئي.");

        // ✅ Admin + AccountManager + HrManager → معتمد مباشرة
        // غير كده → Pending (قيد الاعتماد)
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == currentUserName);
        var canAutoApprove = IsExemptionManagerRole(user?.Role);

        var status = canAutoApprove ? ExemptionStatus.Approved : ExemptionStatus.Pending;
        var approvedBy = canAutoApprove ? currentUserName : null;

        // إنشاء الاستثناء
        var exemption = new DailyExemption
        {
            EmployeeId = dto.EmployeeId,
            BioEmployeeId = employee.BioEmployeeId.Value,
            ExemptionDate = dto.ExemptionDate.Date,
            ReasonCode = dto.ReasonCode,
            Description = dto.Description,
            IsFullDay = dto.IsFullDay,
            Hours = dto.IsFullDay ? null : dto.Hours,
            IsDeducted = isDeducted,
            Notes = dto.Notes,
            CreatedBy = currentUserName,
            Status = status,
            ApprovedBy = approvedBy,
            CreatedDate = DateTime.Now
        };

        _db.DailyExemptions.Add(exemption);
        await _db.SaveChangesAsync();

        // ✅ لو معتمد مباشرة → إنشاء/تحديث سجل الحضور
        if (status == ExemptionStatus.Approved)
        {
            await CreateOrUpdateExemptionAttendanceAsync(exemption);
            await _db.SaveChangesAsync();
        }

        await _audit.LogAsync("DailyExemption", "Create",
            exemption.ExemptionId.ToString(), null,
            new { BioEmployeeId = exemption.BioEmployeeId, exemption.ExemptionDate, exemption.ReasonCode, Status = status, exemption.IsDeducted },
            currentUserName);

        if (status == ExemptionStatus.Pending)
            await NotifyPendingExemptionAsync(exemption, employee.FullName, currentUserName);
        else
            await NotifyAutoApprovedExemptionAsync(exemption, employee.FullName, currentUserName);

        return (true, status == ExemptionStatus.Approved
            ? " تم تسجيل الطلب واعتماده بنجاح."
            : " تم تسجيل الطلب وهو قيد الاعتماد من المدير.");
    }

    // ════════════════════════════════════════════════════════════
    //  اعتماد استثناء
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> ApproveExemptionAsync(
        int exemptionId, string currentUserName)
    {
        var approver = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == currentUserName);
        if (!IsExemptionManagerRole(approver?.Role))
            return (false, "ليس لديك صلاحية اعتماد الطلبات.");

        var exemption = await _db.DailyExemptions.FindAsync(exemptionId);
        if (exemption == null)
            return (false, "الطلب غير موجود.");

        if (exemption.Status == ExemptionStatus.Approved)
            return (false, "الطلب معتمد بالفعل.");

        if (exemption.Status == ExemptionStatus.Rejected)
            return (false, "لا يمكن اعتماد طلب مرفوض.");

        exemption.Status = ExemptionStatus.Approved;
        exemption.ApprovedBy = currentUserName;

        // ✅ إنشاء/تحديث سجل الحضور
        await CreateOrUpdateExemptionAttendanceAsync(exemption);
        await _db.SaveChangesAsync();

        await _audit.LogAsync<object>("DailyExemption", "Approve",
    exemptionId.ToString(),
    new { Status = ExemptionStatus.Pending },
    new { Status = ExemptionStatus.Approved, ApprovedBy = currentUserName },
    currentUserName);

        var employeeName = await GetEmployeeNameForExemptionAsync(exemption);
        await NotifyExemptionDecisionAsync(exemption, employeeName, true, currentUserName);

        return (true, "تم اعتماد الطلب بنجاح.");
    }

    // ════════════════════════════════════════════════════════════
    //  رفض استثناء
    // ════════════════════════════════════════════════════════════
    public async Task<(bool Success, string Message)> RejectExemptionAsync(
        int exemptionId, string currentUserName, string? reason = null)
    {
        var approver = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == currentUserName);
        if (!IsExemptionManagerRole(approver?.Role))
            return (false, "ليس لديك صلاحية رفض الطلبات.");

        var exemption = await _db.DailyExemptions.FindAsync(exemptionId);
        if (exemption == null)
            return (false, "الطلب غير موجود.");

        if (exemption.Status == ExemptionStatus.Rejected)
            return (false, "الطلب مرفوض بالفعل.");

        if (exemption.Status == ExemptionStatus.Approved)
            return (false, "لا يمكن رفض طلب معتمد. احذفه بدلاً من ذلك.");

        exemption.Status = ExemptionStatus.Rejected;
        // صاحب القرار (اعتماد أو رفض) يتسجل في نفس الحقل ApprovedBy
        exemption.ApprovedBy = currentUserName;
        // نحفظ سبب الرفض في Notes
        if (!string.IsNullOrWhiteSpace(reason))
            exemption.Notes = string.IsNullOrWhiteSpace(exemption.Notes)
                ? $"[سبب الرفض: {reason}]"
                : $"{exemption.Notes}\n[سبب الرفض: {reason}]";

        await _db.SaveChangesAsync();

        await _audit.LogAsync<object>("DailyExemption", "Reject",
    exemptionId.ToString(),
    new { Status = ExemptionStatus.Pending },
    new { Status = ExemptionStatus.Rejected, RejectionReason = reason },
    currentUserName);

        var employeeName = await GetEmployeeNameForExemptionAsync(exemption);
        await NotifyExemptionDecisionAsync(exemption, employeeName, false, currentUserName, reason);

        return (true, "تم رفض الطلب.");
    }

    public async Task<(bool Success, string Message)> DeleteExemptionAsync(
        int exemptionId, string currentUserName)
    {
        var exemption = await _db.DailyExemptions.FindAsync(exemptionId);
        if (exemption == null)
            return (false, "الطلب غير موجود.");

        // لو معتمد، شيل سجل الحضور المرتبط بيه
        var normalizedStatus = ExemptionStatus.InferStatus(exemption.Status, exemption.ApprovedBy);
        if (normalizedStatus == ExemptionStatus.Approved)
        {
            var codes = exemption.EmployeeId.HasValue
                ? AttendanceIdentity.CodesForEmployee(exemption.EmployeeId.Value, exemption.BioEmployeeId)
                : new List<int> { exemption.BioEmployeeId };
            var relatedAttendance = (await _db.Attendances
                .Where(a => codes.Contains(a.BiometricCode) &&
                    a.LogDate.Date == exemption.ExemptionDate.Date &&
                    (a.Status == AttendanceStatus.Errand ||
                     a.Status == AttendanceStatus.Permission ||
                     a.Status == AttendanceStatus.EarlyLeave))
                .ToListAsync())
                .OrderByDescending(a => AttendanceIdentity.IsInternalCode(a.BiometricCode))
                .FirstOrDefault();

            if (relatedAttendance != null)
                _db.Attendances.Remove(relatedAttendance);
        }

        _db.DailyExemptions.Remove(exemption);
        await _db.SaveChangesAsync();

        await _audit.LogAsync("DailyExemption", "Delete",
            exemptionId.ToString(),
            new { exemption.BioEmployeeId, exemption.ExemptionDate, exemption.ReasonCode, exemption.Status }, null,
            currentUserName);

        return (true, "✅ تم حذف الطلب.");
    }

    // ════════════════════════════════════════════════════════════
    //  Helper: إنشاء/تحديث سجل حضور للاستثناء
    // ════════════════════════════════════════════════════════════
    private async Task CreateOrUpdateExemptionAttendanceAsync(DailyExemption exemption)
    {
        var date = exemption.ExemptionDate.Date;

        // جيب شيفت الموظف نفسه؛ الكود وحده قد يتكرر بين الفروع
        var shiftQuery = _db.EmployeeShifts.AsNoTracking()
            .Where(s => s.EffectiveFrom <= date
                     && (s.EffectiveTo == null || s.EffectiveTo >= date));
        shiftQuery = exemption.EmployeeId.HasValue
            ? shiftQuery.Where(s => s.EmployeeId == exemption.EmployeeId.Value)
            : shiftQuery.Where(s => s.BiometricCode == exemption.BioEmployeeId);
        var shift = await shiftQuery
            .OrderByDescending(s => s.EffectiveFrom)
            .Select(s => new { s.StartTime, s.EndTime })
            .FirstOrDefaultAsync();

        var startTime = shift?.StartTime ?? new TimeOnly(8, 0);
        var endTime = shift?.EndTime ?? new TimeOnly(17, 0);

        var codes = exemption.EmployeeId.HasValue
            ? AttendanceIdentity.CodesForEmployee(exemption.EmployeeId.Value, exemption.BioEmployeeId)
            : new List<int> { exemption.BioEmployeeId };
        var existing = (await _db.Attendances
            .Where(a => codes.Contains(a.BiometricCode) && a.LogDate.Date == date)
            .ToListAsync())
            .OrderByDescending(a => AttendanceIdentity.IsInternalCode(a.BiometricCode))
            .FirstOrDefault();
        if (existing != null && exemption.EmployeeId.HasValue)
            existing.BiometricCode = AttendanceIdentity.InternalCode(exemption.EmployeeId.Value);

        var isErrand = ExemptionReasonCodes.IsErrandType(exemption.ReasonCode);
        var isPermission = ExemptionReasonCodes.IsPermissionType(exemption.ReasonCode);
        var isEarlyLeave = ExemptionReasonCodes.IsEarlyLeaveType(exemption.ReasonCode);
        var isDeducted = exemption.IsDeducted;

        if (existing != null)
        {
            // لو في سجل حضور فعلي (من البصمة)، نعدّل الحالة
            if (existing.TimeIn != null)
            {
                if (isErrand)
                {
                    existing.Status = AttendanceStatus.Errand;
                }
                else if (isPermission && !isDeducted)
                {
                    // إذن بدون خصم → نعتبره حاضر
                    existing.Status = AttendanceStatus.Present;
                    existing.LateMinutes = 0;
                }
                else if (isEarlyLeave)
                {
                    // انصراف مبكر → نشيل خصم الانصراف
                    existing.EarlyLeaveMinutes = 0;
                    existing.Status = AttendanceStatus.EarlyLeave;
                }
                // إذن مع خصم → نسيب سجل البصمة زي هو
            }
            else
            {
                ApplyExemptionToAttendanceRecord(existing, isErrand, isPermission, isEarlyLeave, isDeducted, startTime, endTime);
            }
        }
        else
        {
            // مفيش سجل حضور → نعمل سجل جديد
            var attendance = new Attendance
            {
                BiometricCode = exemption.EmployeeId.HasValue
                    ? AttendanceIdentity.InternalCode(exemption.EmployeeId.Value)
                    : exemption.BioEmployeeId,
                LogDate = date,
                LateMinutes = 0,
                EarlyLeaveMinutes = 0
            };

            ApplyExemptionToAttendanceRecord(attendance, isErrand, isPermission, isEarlyLeave, isDeducted, startTime, endTime);
            _db.Attendances.Add(attendance);
        }
    }

    private static void ApplyExemptionToAttendanceRecord(
        Attendance attendance,
        bool isErrand,
        bool isPermission,
        bool isEarlyLeave,
        bool isDeducted,
        TimeOnly startTime,
        TimeOnly endTime)
    {
        attendance.LateMinutes = 0;
        attendance.EarlyLeaveMinutes = 0;
        attendance.PenaltyHours = 0;

        if (isErrand)
        {
            attendance.TimeIn = startTime;
            attendance.TimeOut = endTime;
            attendance.TotalHours = (decimal)(endTime.ToTimeSpan() - startTime.ToTimeSpan()).TotalHours;
            attendance.Status = AttendanceStatus.Errand;
        }
        else if (isPermission && !isDeducted)
        {
            attendance.TimeIn = startTime;
            attendance.TimeOut = endTime;
            attendance.TotalHours = (decimal)(endTime.ToTimeSpan() - startTime.ToTimeSpan()).TotalHours;
            attendance.Status = AttendanceStatus.Permission;
        }
        else if (isPermission && isDeducted)
        {
            attendance.TimeIn = null;
            attendance.TimeOut = null;
            attendance.TotalHours = null;
            attendance.Status = AttendanceStatus.Permission;
        }
        else if (isEarlyLeave)
        {
            attendance.TimeIn = startTime;
            attendance.TimeOut = endTime;
            attendance.TotalHours = (decimal)(endTime.ToTimeSpan() - startTime.ToTimeSpan()).TotalHours;
            attendance.Status = AttendanceStatus.EarlyLeave;
        }
        else
        {
            attendance.TimeIn = null;
            attendance.TimeOut = null;
            attendance.TotalHours = null;
            attendance.Status = AttendanceStatus.Permission;
        }
    }

    private static bool IsExemptionManagerRole(string? role)
    {
        if (string.IsNullOrWhiteSpace(role)) return false;

        return role == SystemRoles.Admin
            || role == SystemRoles.GeneralManager
            || role == SystemRoles.AccountManager
            || role == SystemRoles.HrManager
            || role == "HRManager";
    }

    private async Task<string> GetEmployeeNameForExemptionAsync(DailyExemption exemption)
    {
        if (exemption.EmployeeId.HasValue)
        {
            var name = await _db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == exemption.EmployeeId.Value)
                .Select(e => e.FullName)
                .FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        var names = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId == exemption.BioEmployeeId)
            .Select(e => e.FullName)
            .ToListAsync();
        return names.Count == 1 ? names[0] : $"كود: {exemption.BioEmployeeId}";
    }

    private async Task NotifyExemptionManagersAsync(string title, string message, string actor, int exemptionId)
    {
        var roles = new[] { SystemRoles.Admin, SystemRoles.GeneralManager, SystemRoles.AccountManager, SystemRoles.HrManager }
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct();

        foreach (var role in roles)
        {
            await _notify.NotifyRoleAsync(title, message, role, actor,
                "frmDailyExemptions", "DailyExemptions", exemptionId);
        }
    }

    private async Task NotifyPendingExemptionAsync(DailyExemption exemption, string employeeName, string actor)
    {
        var title = "📝 طلب إذن/إجازة جديد قيد الاعتماد";
        var message = $"تم تسجيل طلب جديد للموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
                      $"بسبب ({exemption.ReasonCode}) وهو الآن قيد الاعتماد.";

        await NotifyExemptionManagersAsync(title, message, actor, exemption.ExemptionId);
    }

    private async Task NotifyAutoApprovedExemptionAsync(DailyExemption exemption, string employeeName, string actor)
    {
        var title = "✅ تم اعتماد الطلب مباشرة";
        var message = $"تم تسجيل واعتماد طلب للموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
                      $"بسبب ({exemption.ReasonCode}) بواسطة {actor}.";

        await NotifyExemptionManagersAsync(title, message, actor, exemption.ExemptionId);
    }

    private async Task NotifyExemptionDecisionAsync(DailyExemption exemption, string employeeName, bool isApproved, string actor, string? reason = null)
    {
        if (string.IsNullOrWhiteSpace(exemption.CreatedBy))
            return;

        var title = isApproved ? "✅ تم اعتماد الطلب" : "❌ تم رفض الطلب";
        var message = isApproved
            ? $"تم اعتماد الطلب الخاص بالموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
              $"بسبب ({exemption.ReasonCode}) بواسطة {actor}."
            : $"تم رفض الطلب الخاص بالموظف {employeeName} بتاريخ {exemption.ExemptionDate:yyyy/MM/dd} " +
              $"بسبب ({exemption.ReasonCode}) بواسطة {actor}." +
              (!string.IsNullOrWhiteSpace(reason) ? $" سبب الرفض: {reason}" : string.Empty);

        await _notify.AddAsync(title, message, exemption.CreatedBy, actor,
            "my-exemptions", "DailyExemptions", exemption.ExemptionId);
    }

}