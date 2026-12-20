using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public class CompanyInfoService : ICompanyInfoService
{
    private readonly IDbContextFactory<db24804Context> _dbFactory;
    private readonly IAuditService _audit;
    private readonly IHttpContextAccessor _httpContext;
    private readonly AuthenticationStateProvider _authProvider;

    public CompanyInfoService(IDbContextFactory<db24804Context> dbFactory, IAuditService audit, IHttpContextAccessor httpContext, AuthenticationStateProvider authProvider)
    {
        _dbFactory = dbFactory;
        _audit = audit;
        _httpContext = httpContext;
        _authProvider = authProvider;
    }

    /// <summary>نفس مصدر مستخدم الصفحة: حالة المصادقة أولًا (دائرة Blazor)، وHttpContext احتياطًا.</summary>
    private async Task<ClaimsPrincipal?> CurrentUserAsync()
    {
        try
        {
            var state = await _authProvider.GetAuthenticationStateAsync();
            if (state.User.Identity?.IsAuthenticated == true) return state.User;
        }
        catch { /* خارج دائرة Blazor: نرجع إلى HttpContext */ }
        return _httpContext.HttpContext?.User;
    }

    /// <summary>
    /// F-02 (دفاع في العمق): كتابات بيانات الشركة/الفروع مسموحة فقط لمستخدم داخلي
    /// Admin أو حامل صلاحية frm_CompanyInfo حسب نوع العملية (Add/Edit/Delete) —
    /// نفس قواعد سياسات الـ endpoints وبوابات واجهة الصفحة نفسها، حتى لو استُدعيت
    /// الخدمة مباشرة من أي صفحة. القراءات غير محروسة: GetCompanyInfoAsync يُستخدم
    /// كترويسة في PayslipDialog لعموم مستخدمي الرواتب الداخليين، وتقييدها قد يكسر
    /// مسارًا شرعيًا أوسع من قاعدة الكتابة.
    /// الرفض بـ UnauthorizedAccessException يلتقطه تدفق أخطاء الصفحة الحالي (Snackbar).
    /// </summary>
    private async Task EnsureCompanyWriteAsync(string action)
    {
        if (!AppAuthorization.CanWriteCompany(await CurrentUserAsync(), action))
            throw new UnauthorizedAccessException("غير مصرح لك بتعديل بيانات الشركة.");
    }

    /// <summary>
    /// جلب بيانات الشركة
    /// </summary>
    public async Task<CompanyInfoDto?> GetCompanyInfoAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var company = await db.CompanyInfos.AsNoTracking().FirstOrDefaultAsync();
        if (company is null) return null;

        var locationsCount = await db.CompanyLocations.AsNoTracking().CountAsync();

        return new CompanyInfoDto
        {
            CompanyId = company.CompanyId,
            CompanyName = company.CompanyName,
            LogoBase64 = company.Logo != null && company.Logo.Length > 0
                ? Convert.ToBase64String(company.Logo)
                : null,
            LogoPath = company.LogoPath,
            Address = company.Address,
            Phone1 = company.Phone1,
            Phone2 = company.Phone2,
            SalesEmail = company.SalesEmail,
            InfoEmail = company.InfoEmail,
            Website = company.Website,
            TocDropBox = company.TocDropBox,
            CurrentVersion = company.CurrentVersion,
            LocationsCount = locationsCount
        };
    }

    /// <summary>
    /// تحديث بيانات الشركة
    /// </summary>
    public async Task<CompanyInfoDto> UpdateCompanyInfoAsync(CompanyInfoUpdateDto dto)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureCompanyWriteAsync("Edit");
        var company = await db.CompanyInfos.FirstOrDefaultAsync(c => c.CompanyId == dto.CompanyId);
        if (company is null)
            throw new KeyNotFoundException("لم يتم العثور على بيانات الشركة");

        // حفظ البيانات القديمة للأوديت
        var oldData = new
        {
            company.CompanyName,
            company.Address,
            company.Phone1,
            company.Phone2,
            company.SalesEmail,
            company.InfoEmail,
            company.Website,
            company.TocDropBox,
            company.CurrentVersion
        };

        company.CompanyName = dto.CompanyName;
        company.Address = dto.Address;
        company.Phone1 = dto.Phone1;
        company.Phone2 = dto.Phone2;
        company.SalesEmail = dto.SalesEmail;
        company.InfoEmail = dto.InfoEmail;
        company.Website = dto.Website;
        company.TocDropBox = dto.TocDropBox;
        company.CurrentVersion = dto.CurrentVersion;

        // لو فيه شعار جديد Base64
        if (!string.IsNullOrEmpty(dto.LogoBase64))
        {
            try
            {
                company.Logo = Convert.FromBase64String(dto.LogoBase64);
            }
            catch
            {
                // تجاهل لو الـ Base64 مش صالح
            }
        }

        await db.SaveChangesAsync();

        // حفظ البيانات الجديدة للأوديت
        var newData = new
        {
            company.CompanyName,
            company.Address,
            company.Phone1,
            company.Phone2,
            company.SalesEmail,
            company.InfoEmail,
            company.Website,
            company.TocDropBox,
            company.CurrentVersion
        };

        await _audit.LogAsync("CompanyInfo", "Edit", company.CompanyId.ToString(), oldData, newData, "System");

        return await GetCompanyInfoAsync() ?? throw new InvalidOperationException("فشل في استرجاع البيانات بعد التحديث");
    }

    /// <summary>
    /// رفع شعار الشركة
    /// </summary>
    public async Task<string> UploadLogoAsync(int companyId, string base64Image)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureCompanyWriteAsync("Edit");
        var company = await db.CompanyInfos.FirstOrDefaultAsync(c => c.CompanyId == companyId);
        if (company is null)
            throw new KeyNotFoundException("لم يتم العثور على بيانات الشركة");

        var oldData = new { company.LogoPath, HasLogo = company.Logo != null };

        company.Logo = Convert.FromBase64String(base64Image);
        await db.SaveChangesAsync();

        var newData = new { company.LogoPath, HasLogo = company.Logo != null };

        await _audit.LogAsync("CompanyInfo", "Edit", company.CompanyId.ToString(), oldData, newData, "System");

        return "تم رفع الشعار بنجاح";
    }

    /// <summary>
    /// جلب كل فروع الشركة
    /// </summary>
    public async Task<List<CompanyLocationDto>> GetLocationsAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.CompanyLocations
            .AsNoTracking()
            .Select(l => new CompanyLocationDto
            {
                LocationId = l.LocationId,
                LocationName = l.LocationName,
                Latitude = l.Latitude,
                Longitude = l.Longitude,
                AllowedRadius = l.AllowedRadius,
                IsActive = l.IsActive
            })
            .OrderBy(l => l.LocationName)
            .ToListAsync();
    }

    /// <summary>
    /// إضافة فرع جديد
    /// </summary>
    public async Task<CompanyLocationDto> AddLocationAsync(CompanyLocationFormDto dto)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureCompanyWriteAsync("Add");
        var location = new CompanyLocation
        {
            LocationName = dto.LocationName,
            Latitude = dto.Latitude,
            Longitude = dto.Longitude,
            AllowedRadius = dto.AllowedRadius,
            IsActive = dto.IsActive
        };

        db.CompanyLocations.Add(location);
        await db.SaveChangesAsync();

        var newData = new
        {
            location.LocationName,
            location.Latitude,
            location.Longitude,
            location.AllowedRadius,
            location.IsActive
        };

        await _audit.LogAsync("CompanyLocation", "Add", location.LocationId.ToString(), 
            (object?)null, newData, "System");

        return new CompanyLocationDto
        {
            LocationId = location.LocationId,
            LocationName = location.LocationName,
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            AllowedRadius = location.AllowedRadius,
            IsActive = location.IsActive
        };
    }

    /// <summary>
    /// تعديل فرع
    /// </summary>
    public async Task<CompanyLocationDto> UpdateLocationAsync(CompanyLocationFormDto dto)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureCompanyWriteAsync("Edit");
        if (!dto.LocationId.HasValue)
            throw new ArgumentException("معرف الفرع مطلوب للتعديل");

        var location = await db.CompanyLocations.FirstOrDefaultAsync(l => l.LocationId == dto.LocationId.Value);
        if (location is null)
            throw new KeyNotFoundException("لم يتم العثور على الفرع");

        var oldData = new
        {
            location.LocationName,
            location.Latitude,
            location.Longitude,
            location.AllowedRadius,
            location.IsActive
        };

        location.LocationName = dto.LocationName;
        location.Latitude = dto.Latitude;
        location.Longitude = dto.Longitude;
        location.AllowedRadius = dto.AllowedRadius;
        location.IsActive = dto.IsActive;

        await db.SaveChangesAsync();

        var newData = new
        {
            location.LocationName,
            location.Latitude,
            location.Longitude,
            location.AllowedRadius,
            location.IsActive
        };

        await _audit.LogAsync("CompanyLocation", "Edit", location.LocationId.ToString(), oldData, newData, "System");

        return new CompanyLocationDto
        {
            LocationId = location.LocationId,
            LocationName = location.LocationName,
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            AllowedRadius = location.AllowedRadius,
            IsActive = location.IsActive
        };
    }

    /// <summary>
    /// حذف فرع
    /// </summary>
    public async Task<bool> DeleteLocationAsync(int locationId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await EnsureCompanyWriteAsync("Delete");
        var location = await db.CompanyLocations.FirstOrDefaultAsync(l => l.LocationId == locationId);
        if (location is null) return false;

        var oldData = new
        {
            location.LocationName,
            location.Latitude,
            location.Longitude,
            location.AllowedRadius,
            location.IsActive
        };

        db.CompanyLocations.Remove(location);
        await db.SaveChangesAsync();

        await _audit.LogAsync("CompanyLocation", "Delete", locationId.ToString(), oldData, (object?)null, "System");

        return true;
    }
}
