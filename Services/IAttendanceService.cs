using COCOBOLOERPNEW.DTOs;

namespace COCOBOLOERPNEW.Services;

public interface IAttendanceService
{
    // ═══════════════ الحضور ═══════════════
    Task<PagedResult<AttendanceListDto>> GetAttendanceAsync(AttendanceFilterDto filter);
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
    Task<PagedResult<BiometricLogDto>> GetBiometricLogsAsync(BiometricLogFilterDto filter);
    Task<(bool Success, string Message)> ProcessBiometricLogsAsync(DateTime date, string currentUserName);
    Task<BiometricProcessPreview> PreviewBiometricProcessAsync(DateTime from, DateTime to, int? employeeId);
    Task<BiometricProcessDayResult> ProcessBiometricDayAsync(DateTime date, int? employeeId, bool includeManual, bool payrollConfirmed, string currentUserName);
    Task<BiometricImportResultDto> ImportBiometricLogsAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options, string currentUserName);
    Task<List<BiometricDeviceDto>> GetBiometricDevicesAsync();
    Task<(bool Success, string Message, int? DeviceId)> CreateBiometricDeviceAsync(string deviceName, int? branchId, string currentUserName);
    Task<BiometricImportPreviewDto> PreviewBiometricImportAsync(Stream fileStream, string fileName, BiometricImportOptionsDto options);
    Task<(bool Success, string Message, int UpdatedLogs)> LinkBiometricCodeAsync(int deviceId, int deviceBiometricCode, int employeeId, string currentUserName);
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
