using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public interface IAttendanceService
{
    // ═══════════════ الحضور ═══════════════
    Task<PagedResult<AttendanceListDto>> GetAttendanceAsync(AttendanceFilterDto filter);
    Task<List<EmployeeListDto>> SearchAttendanceEmployeesAsync(string searchText, ClaimsPrincipal? user, int? branchId = null, int maxResults = 20, CancellationToken cancellationToken = default);
    Task<AttendanceListDto?> GetAttendanceByIdAsync(int attendanceId);
    Task<AttendanceStatisticsDto> GetStatisticsAsync(AttendanceFilterDto filter);
    Task<(bool Success, string Message)> UpdateAttendanceAsync(AttendanceEditDto dto, string currentUserName);
    Task<(bool Success, string Message, int? AttendanceId)> UpsertAttendanceAsync(AttendanceEditDto dto, string currentUserName);
    Task<(bool Success, string Message)> DeleteAttendanceAsync(int attendanceId, string currentUserName);
    
    // ═══════════════ التقارير ═══════════════
    Task<List<AttendanceReportDto>> GetAttendanceReportAsync(AttendanceReportFilterDto filter);
    Task<byte[]> ExportAttendanceToExcelAsync(AttendanceFilterDto filter);
    Task<byte[]> ExportReportToExcelAsync(AttendanceReportFilterDto filter);
    
    // ═══════════════ سجلات البصمة الخام ═══════════════
    Task<PagedResult<BiometricLogDto>> GetBiometricLogsAsync(BiometricLogFilterDto filter, ClaimsPrincipal? user);
    Task<BiometricLogsExportResultDto> ExportBiometricLogsToExcelAsync(BiometricLogFilterDto filter, ClaimsPrincipal? user);
    Task<(bool Success, string Message)> ProcessBiometricLogsAsync(DateTime date, string currentUserName);
    // بداية ونهاية وردية الموظف نفسه في يوم، لمعاينة التأخير قبل الحفظ
    Task<(TimeOnly? Start, TimeOnly? End)> GetEmployeeShiftWindowAsync(int employeeId, DateTime date);
    Task<BiometricProcessPreview> PreviewBiometricProcessAsync(DateTime from, DateTime to, int? employeeId);
    Task<BiometricProcessDayResult> ProcessBiometricDayAsync(DateTime date, int? employeeId, bool includeManual, bool payrollConfirmed, string currentUserName);
    Task<BiometricProcessingReviewDto> GetBiometricProcessingReviewAsync(BiometricProcessingScopeDto scope);
    Task<BiometricProcessingApplyResultDto> ApplyBiometricProcessingAsync(BiometricProcessingApplyRequestDto request, string currentUserName);
    Task<BiometricImportResultDto> ImportBiometricLogsAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options, string currentUserName);
    Task<BiometricImportPreviewDto> PreviewBiometricImportAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options);
    Task<byte[]> GetBiometricImportTemplateAsync();
    
    // ═══════════════ بصمتي ═══════════════
    Task<List<AttendanceListDto>> GetMyAttendanceAsync(string userName, DateTime? month = null);
    Task<AttendanceStatisticsDto> GetMyStatisticsAsync(string userName, DateTime? month = null);

    /// <summary>بيانات الموظف المرتبط بالمستخدم الحالي (لصفحة طلباتي)</summary>
    Task<(int EmployeeId, string FullName)?> GetMyEmployeeInfoAsync(string userName);
    
    // ═══════════════ Dashboard ═══════════════
    Task<AttendanceDashboardDto> GetDashboardDataAsync(DateTime? dateFrom = null, DateTime? dateTo = null, int? branchId = null);
    Task<AttendanceStatisticsDto> GetTodayStatisticsAsync(int? branchId = null);

    // ═══════════════ الاستثناءات ═══════════════
    Task<PagedResult<ExemptionListDto>> GetExemptionsAsync(ExemptionFilterDto filter);
    Task<ExemptionStatsDto> GetExemptionStatsAsync(ExemptionFilterDto filter);
    Task<(bool Success, string Message)> CreateExemptionAsync(ExemptionCreateDto dto, string currentUserName);
    Task<(bool Success, string Message)> DeleteExemptionAsync(int exemptionId, string currentUserName);
    Task<(bool Success, string Message)> ApproveExemptionAsync(int exemptionId, string currentUserName);
    Task<(bool Success, string Message)> RejectExemptionAsync(int exemptionId, string currentUserName, string? reason = null);

    // ═══════════════ أيام العمل ═══════════════
    Task<int> GetWorkingDaysForEmployeeAsync(int employeeId, DateTime from, DateTime to);
}
