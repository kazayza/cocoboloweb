using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

// سجلات البصمة الخام: عرض وتصدير قراءة فقط.
// البوابة نفسها التي تفتح الشاشة، مفروضة هنا في الخدمة قبل أي قراءة:
// Admin أو Account أو AccountManager أو HrManager أو صلاحية rpt_empAttendance:View.
// لا كتابة حضور أو بصمة في هذا الملف إطلاقًا.
public partial class AttendanceService
{
    private const int BiometricLogsExportMaxRows = 20000;

    private static bool CanViewBiometricLogs(ClaimsPrincipal? user)
        => AppAuthorization.HasClaimOrRole(user,
            new[] { "rpt_empAttendance:View" },
            new[] { "Account", "AccountManager", "HrManager", "HRManager" });

    private async Task<IQueryable<BiometricLog>?> BuildBiometricLogsQueryAsync(BiometricLogFilterDto filter)
    {
        var query = _db.BiometricLogs.AsNoTracking().AsQueryable();

        var from = filter.DateFrom?.Date;
        var to = filter.DateTo?.Date;
        if (from.HasValue && to.HasValue && to.Value < from.Value)
            (from, to) = (to, from);
        if (from.HasValue)
            query = query.Where(b => b.LogDate >= from.Value);
        if (to.HasValue)
            query = query.Where(b => b.LogDate <= to.Value);
        if (filter.BiometricCode.HasValue)
            query = query.Where(b => b.BiometricCode == filter.BiometricCode.Value);

        // البحث بالاسم أو القسم كما يقول عنوان الحقل، دون مطابقة الرقم
        // القومي حتى لا يتحول البحث إلى وسيلة لاستنتاج بيانات حساسة.
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var matchingCodes = (await MatchEmployeesAsync(
                    filter.SearchText, null, null, null, includeNationalId: false))
                .Where(e => e.BioEmployeeId.HasValue)
                .Select(e => e.BioEmployeeId!.Value)
                .Distinct()
                .ToList();
            if (matchingCodes.Count == 0)
                return null;
            query = query.Where(b => matchingCodes.Contains(b.BiometricCode));
        }

        return query;
    }

    private async Task EnrichBiometricLogsAsync(List<BiometricLogDto> items)
    {
        if (items.Count == 0) return;

        var codes = items.Select(i => i.BiometricCode).Distinct().ToList();
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.BioEmployeeId.HasValue && codes.Contains(e.BioEmployeeId.Value))
            .OrderBy(e => e.EmployeeId)
            .Select(e => new { e.BioEmployeeId, e.FullName, e.Department, e.BranchId })
            .ToListAsync();
        var byCode = employees
            .GroupBy(e => e.BioEmployeeId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var branchIds = byCode.Values
            .Where(e => e.BranchId.HasValue)
            .Select(e => e.BranchId!.Value).Distinct().ToList();
        var branchNames = branchIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.Branches.AsNoTracking()
                .Where(b => branchIds.Contains(b.BranchId))
                .ToDictionaryAsync(b => b.BranchId, b => b.BranchNameAr);

        // النوع المتوقع من أول بصمة في اليوم كله، لا من أول بصمة في
        // الصفحة المعروضة، حتى لا تتغير النتيجة بين الصفحات.
        var dates = items.Select(i => i.LogDate.Date).Distinct().ToList();
        var dayLogs = await _db.BiometricLogs.AsNoTracking()
            .Where(b => codes.Contains(b.BiometricCode) && dates.Contains(b.LogDate))
            .Select(b => new { b.BiometricCode, b.LogDate, b.LogTime })
            .ToListAsync();
        var firstOfDay = dayLogs
            .GroupBy(b => (b.BiometricCode, b.LogDate.Date))
            .ToDictionary(g => g.Key, g => g.Min(b => b.LogTime));

        foreach (var item in items)
        {
            if (byCode.TryGetValue(item.BiometricCode, out var emp))
            {
                item.EmployeeName = emp.FullName;
                item.Department = emp.Department;
                if (emp.BranchId.HasValue && branchNames.TryGetValue(emp.BranchId.Value, out var branch))
                    item.BranchName = branch;
            }
            item.ExpectedType =
                firstOfDay.TryGetValue((item.BiometricCode, item.LogDate.Date), out var first)
                && item.LogTime > first
                    ? "انصراف"
                    : "حضور";
        }
    }

    public async Task<PagedResult<BiometricLogDto>> GetBiometricLogsAsync(
        BiometricLogFilterDto filter, ClaimsPrincipal? user)
    {
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var pageNumber = Math.Max(1, filter.PageNumber);
        var empty = new PagedResult<BiometricLogDto>
        {
            Items = new(), TotalCount = 0, PageNumber = pageNumber, PageSize = pageSize
        };
        if (!CanViewBiometricLogs(user))
            return empty;

        var query = await BuildBiometricLogsQueryAsync(filter);
        if (query == null)
            return empty;

        var totalCount = await query.CountAsync();
        var employeeCount = await query.Select(b => b.BiometricCode).Distinct().CountAsync();
        var items = await query
            .OrderByDescending(b => b.LogDate)
            .ThenByDescending(b => b.LogTime)
            .ThenByDescending(b => b.BiometricLogId)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(b => new BiometricLogDto
            {
                BiometricLogId = b.BiometricLogId,
                BiometricCode = b.BiometricCode,
                LogDate = b.LogDate,
                LogTime = b.LogTime
            })
            .ToListAsync();
        await EnrichBiometricLogsAsync(items);

        return new PagedResult<BiometricLogDto>
        {
            Items = items,
            TotalCount = totalCount,
            SecondaryCount = employeeCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async Task<BiometricLogsExportResultDto> ExportBiometricLogsToExcelAsync(
        BiometricLogFilterDto filter, ClaimsPrincipal? user)
    {
        if (!CanViewBiometricLogs(user))
            return new BiometricLogsExportResultDto
            {
                Success = false,
                Message = "لا تملك صلاحية تصدير سجلات البصمة."
            };

        var query = await BuildBiometricLogsQueryAsync(filter);
        var totalCount = query == null ? 0 : await query.CountAsync();
        if (totalCount == 0)
            return new BiometricLogsExportResultDto
            {
                Success = false,
                Message = "لا توجد سجلات بصمة مطابقة للفلاتر الحالية لتصديرها."
            };
        if (totalCount > BiometricLogsExportMaxRows)
            return new BiometricLogsExportResultDto
            {
                Success = false,
                Message = $"عدد السجلات المطابقة {totalCount:N0} ويتجاوز حد التصدير {BiometricLogsExportMaxRows:N0} سجل. ضيّق الفترة أو الفلاتر ثم حاول مرة أخرى."
            };

        var items = await query!
            .OrderBy(b => b.LogDate)
            .ThenBy(b => b.LogTime)
            .ThenBy(b => b.BiometricCode)
            .ThenBy(b => b.BiometricLogId)
            .Select(b => new BiometricLogDto
            {
                BiometricLogId = b.BiometricLogId,
                BiometricCode = b.BiometricCode,
                LogDate = b.LogDate,
                LogTime = b.LogTime
            })
            .ToListAsync();
        await EnrichBiometricLogsAsync(items);

        var content = BuildBiometricLogsWorkbook(items, filter, user);
        return new BiometricLogsExportResultDto
        {
            Success = true,
            Message = $"تم تصدير {items.Count:N0} سجل بصمة.",
            Content = content,
            RowCount = items.Count
        };
    }

    internal static byte[] BuildBiometricLogsWorkbook(
        List<BiometricLogDto> items, BiometricLogFilterDto filter, ClaimsPrincipal? user)
    {
        var navy = XLColor.FromHtml("#0A1628");
        var gold = XLColor.FromHtml("#D4AF37");
        var goldLight = XLColor.FromHtml("#F7EFD2");
        var band = XLColor.FromHtml("#F4F6F9");
        var greyText = XLColor.FromHtml("#5B6B7F");

        using var workbook = new XLWorkbook();
        workbook.Properties.Title = "سجلات البصمة";
        workbook.Properties.Author = "COCOBOLO";
        var ws = workbook.Worksheets.Add("سجلات البصمة");
        ws.RightToLeft = true;

        string[] headers = { "م", "الموظف", "كود البصمة", "القسم", "الفرع", "التاريخ", "الوقت", "النوع المتوقع" };
        var lastCol = headers.Length;

        ws.Range(1, 1, 1, lastCol).Merge();
        var title = ws.Cell(1, 1);
        title.Value = "سجلات البصمة";
        title.Style.Font.Bold = true;
        title.Style.Font.FontSize = 16;
        title.Style.Font.FontColor = XLColor.White;
        title.Style.Fill.BackgroundColor = navy;
        title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        title.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(1).Height = 34;

        var from = filter.DateFrom?.Date;
        var to = filter.DateTo?.Date;
        if (from.HasValue && to.HasValue && to.Value < from.Value)
            (from, to) = (to, from);
        var period = (from, to) switch
        {
            (not null, not null) => $"الفترة: {from:yyyy/MM/dd} إلى {to:yyyy/MM/dd}",
            (not null, null) => $"من تاريخ: {from:yyyy/MM/dd}",
            (null, not null) => $"إلى تاريخ: {to:yyyy/MM/dd}",
            _ => "كل الفترات"
        };
        var filters = new List<string> { period };
        if (!string.IsNullOrWhiteSpace(filter.SearchText))
            filters.Add($"بحث: {filter.SearchText.Trim()}");
        if (filter.BiometricCode.HasValue)
            filters.Add($"كود البصمة: {filter.BiometricCode.Value}");
        filters.Add($"عدد السجلات: {items.Count:N0}");
        filters.Add($"تاريخ التصدير: {DateTime.Now:yyyy/MM/dd HH:mm}");
        var userName = user?.Identity?.Name;
        if (!string.IsNullOrWhiteSpace(userName))
            filters.Add($"بواسطة: {userName}");

        ws.Range(2, 1, 2, lastCol).Merge();
        var subtitle = ws.Cell(2, 1);
        subtitle.Value = string.Join("  •  ", filters);
        subtitle.Style.Font.FontSize = 10;
        subtitle.Style.Font.FontColor = greyText;
        subtitle.Style.Fill.BackgroundColor = goldLight;
        subtitle.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        subtitle.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(2).Height = 24;

        const int headerRow = 3;
        for (var col = 1; col <= lastCol; col++)
        {
            var cell = ws.Cell(headerRow, col);
            cell.Value = headers[col - 1];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontSize = 11;
            cell.Style.Font.FontColor = navy;
            cell.Style.Fill.BackgroundColor = gold;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            cell.Style.Border.BottomBorderColor = navy;
        }
        ws.Row(headerRow).Height = 26;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var row = headerRow + 1 + i;
            ws.Cell(row, 1).Value = i + 1;
            ws.Cell(row, 2).Value = item.EmployeeName ?? "غير مرتبط بموظف";
            ws.Cell(row, 3).Value = item.BiometricCode;
            ws.Cell(row, 4).Value = item.Department ?? "";
            ws.Cell(row, 5).Value = item.BranchName ?? "";
            ws.Cell(row, 6).Value = item.LogDate.Date;
            ws.Cell(row, 6).Style.NumberFormat.Format = "yyyy/mm/dd";
            ws.Cell(row, 7).Value = item.LogDate.Date.Add(item.LogTime.ToTimeSpan());
            ws.Cell(row, 7).Style.NumberFormat.Format = "hh:mm:ss";
            ws.Cell(row, 8).Value = item.ExpectedType;

            for (var col = 1; col <= lastCol; col++)
            {
                var cell = ws.Cell(row, col);
                cell.Style.Font.FontSize = 11;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                cell.Style.Alignment.Horizontal = col == 2
                    ? XLAlignmentHorizontalValues.Right
                    : XLAlignmentHorizontalValues.Center;
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#E2E8F0");
                if (i % 2 == 1)
                    cell.Style.Fill.BackgroundColor = band;
            }
            if (item.EmployeeName == null)
                ws.Cell(row, 2).Style.Font.FontColor = greyText;
            ws.Cell(row, 8).Style.Font.Bold = true;
            ws.Cell(row, 8).Style.Font.FontColor =
                item.ExpectedType == "حضور" ? XLColor.FromHtml("#2E7D32") : XLColor.FromHtml("#1565C0");
        }

        var totalRow = headerRow + 1 + items.Count;
        ws.Range(totalRow, 1, totalRow, lastCol).Merge();
        var total = ws.Cell(totalRow, 1);
        var employeeCount = items.Select(i => i.BiometricCode).Distinct().Count();
        var checkIn = items.Count(i => i.ExpectedType == "حضور");
        total.Value = $"الإجمالي: {items.Count:N0} سجل  •  {employeeCount:N0} كود بصمة  •  حضور متوقع: {checkIn:N0}  •  انصراف متوقع: {items.Count - checkIn:N0}";
        total.Style.Font.Bold = true;
        total.Style.Font.FontSize = 11;
        total.Style.Font.FontColor = XLColor.White;
        total.Style.Fill.BackgroundColor = navy;
        total.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        total.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(totalRow).Height = 28;

        double[] widths = { 7, 34, 14, 20, 20, 15, 13, 16 };
        for (var col = 1; col <= lastCol; col++)
            ws.Column(col).Width = widths[col - 1];

        ws.SheetView.FreezeRows(headerRow);
        ws.Range(headerRow, 1, headerRow + items.Count, lastCol).SetAutoFilter();
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Margins.Left = 0.35;
        ws.PageSetup.Margins.Right = 0.35;
        ws.PageSetup.Margins.Top = 0.5;
        ws.PageSetup.Margins.Bottom = 0.5;
        ws.PageSetup.Header.Center.AddText("سجلات البصمة", XLHFOccurrence.AllPages);
        ws.PageSetup.Footer.Center.AddText("صفحة &P من &N", XLHFOccurrence.AllPages);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
