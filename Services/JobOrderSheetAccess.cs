using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// Who may view/print the job order sheet (owner decision 2026-12-11, AccountManager
/// added 2026-12-26): Admin, AccountManager, ProductionManager, FactoryManager,
/// ProductionOfficer, DesignEngineer, ExecutionEngineer — and the client's own sales
/// employee. Nobody else, even when signed in. Used by the sheet page and both print
/// entries (job-spec file and job orders list) so the gate is the same everywhere.
/// View and print share this one gate; there is no separate view-only list.
/// </summary>
public static class JobOrderSheetAccess
{
    public static bool HasSheetRole(ClaimsPrincipal user) =>
        ScreenPermissions.Has(user, ScreenPermissions.JobOrderSheetView)
        || user.IsInRole(SystemRoles.Admin)
        || user.IsInRole(SystemRoles.AccountManager)
        || user.IsInRole(SystemRoles.ProductionManager)
        || user.IsInRole(SystemRoles.FactoryManager)
        || user.IsInRole(SystemRoles.ProductionOfficer)
        || user.IsInRole(SystemRoles.DesignEngineer)
        || user.IsInRole(SystemRoles.ExecutionEngineer);

    /// <summary>True when the user holds a sheet role, or is the sales employee of this client/invoice.</summary>
    public static async Task<bool> CanPrintAsync(
        db24804Context db, ClaimsPrincipal user, int partyId, int? invoiceId = null)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        if (HasSheetRole(user)) return true;
        if (!user.IsInRole(SystemRoles.Sales)) return false;

        var username = user.Identity.Name ?? "";
        if (username.Length == 0) return false;
        var employeeId = await db.Users.AsNoTracking()
            .Where(u => u.Username == username)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();

        if (invoiceId is int id && id > 0)
        {
            var invoice = await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionId == id)
                .Select(t => new { t.EmpId, t.CreatedBy })
                .FirstOrDefaultAsync();
            if (invoice == null) return false;
            if (employeeId is int emp && invoice.EmpId == emp) return true;
            return string.Equals(invoice.CreatedBy, username, StringComparison.OrdinalIgnoreCase);
        }

        if (partyId <= 0) return false;
        return await db.Transactions.AsNoTracking().AnyAsync(t =>
            t.PartyId == partyId
            && t.TransactionType == TransactionTypes.Sale
            && ((employeeId != null && t.EmpId == employeeId) || t.CreatedBy == username));
    }
}
