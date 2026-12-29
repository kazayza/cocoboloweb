namespace COCOBOLOERPNEW.Services;

/// <summary>
/// كود البصمة الظاهر للموظف هو كوده داخل فرعه، وقد يتكرر في فرع آخر.
/// سجلات الحضور القديمة مفتاحها الكود وحده، لذلك تُحفظ السجلات الجديدة
/// بمفتاح داخلي ثابت مشتق من رقم الموظف حتى لا تختلط الفروع.
/// </summary>
public static class AttendanceIdentity
{
    public const int InternalCodeOffset = 10_000_000;

    public static int InternalCode(int employeeId) => InternalCodeOffset + employeeId;

    public static bool IsInternalCode(int code) => code > InternalCodeOffset;

    public static int? EmployeeIdFromInternalCode(int code)
        => IsInternalCode(code) ? code - InternalCodeOffset : null;

    public static List<int> CodesForEmployee(int employeeId, int? biometricCode)
    {
        var codes = new List<int> { InternalCode(employeeId) };
        if (biometricCode.HasValue && biometricCode.Value != codes[0])
            codes.Add(biometricCode.Value);
        return codes;
    }
}
