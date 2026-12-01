using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// فرع المستند من الموظف صاحب السجل، ثم فرع المستخدم الداخل، ثم فرع المخزن.
/// </summary>
internal static class WorkingBranch
{
    public static async Task<int?> ResolveAsync(
        db24804Context db,
        int? employeeId,
        string? userName,
        int? warehouseId)
    {
        if (employeeId is > 0)
        {
            var fromEmployee = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId.Value)
                .Select(e => e.BranchId)
                .FirstOrDefaultAsync();
            if (fromEmployee is > 0)
                return fromEmployee;
        }

        if (!string.IsNullOrWhiteSpace(userName))
        {
            var user = await db.Users.AsNoTracking()
                .Where(u => u.Username == userName)
                .Select(u => new { u.DefaultBranchId, u.EmployeeId })
                .FirstOrDefaultAsync();

            if (user?.DefaultBranchId is > 0)
                return user.DefaultBranchId;

            if (user?.EmployeeId is > 0)
            {
                var fromUserEmployee = await db.Employees.AsNoTracking()
                    .Where(e => e.EmployeeId == user.EmployeeId.Value)
                    .Select(e => e.BranchId)
                    .FirstOrDefaultAsync();
                if (fromUserEmployee is > 0)
                    return fromUserEmployee;
            }
        }

        if (warehouseId is > 0)
        {
            var fromWarehouse = await db.Warehouses.AsNoTracking()
                .Where(w => w.WarehouseId == warehouseId.Value)
                .Select(w => w.BranchId)
                .FirstOrDefaultAsync();
            if (fromWarehouse is > 0)
                return fromWarehouse;
        }

        return null;
    }
}
