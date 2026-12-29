using System.Security.Claims;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// Who may view/print the job order sheet (owner decision 2026-12-11, AccountManager
/// added 2026-12-26, factory added 2026-12-29): Admin, AccountManager,
/// ProductionManager, FactoryManager, factory, ProductionOfficer — plus the
/// assigned design/execution seat holder for that
/// client and the client's own sales employee. Engineer role alone is not
/// enough. Used by the sheet page and both print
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
        || user.IsInRole(SystemRoles.Factory)
        || user.IsInRole(SystemRoles.ProductionOfficer);

    public static bool IsEngineerRole(ClaimsPrincipal user) =>
        user.IsInRole(SystemRoles.DesignEngineer)
        || user.IsInRole(SystemRoles.ExecutionEngineer);

    /// <summary>Assigned design/execution seat party ids for this account.</summary>
    public static async Task<HashSet<int>> AssignedPartyIdsAsync(
        db24804Context db, ClaimsPrincipal user)
    {
        var result = new HashSet<int>();
        var username = user.Identity?.Name ?? "";
        if (username.Length == 0) return result;
        var employeeId = await db.Users.AsNoTracking()
            .Where(u => u.Username == username && u.IsActive != false)
            .Select(u => u.EmployeeId)
            .FirstOrDefaultAsync();
        if (employeeId is not int id) return result;
        try
        {
            var ids = await db.Database.SqlQueryRaw<int>(
                "SELECT PartyId AS Value FROM dbo.JobOrderEngineers WHERE DesignEmployeeId = {0} OR ExecutionEmployeeId = {0}",
                id).ToListAsync();
            foreach (var partyId in ids) result.Add(partyId);
        }
        catch { }
        return result;
    }

    /// <summary>True for a sheet role, assigned engineer seat, or client's sales employee.</summary>
    public static async Task<bool> CanPrintAsync(
        db24804Context db, ClaimsPrincipal user, int partyId, int? invoiceId = null)
    {
        if (user.Identity?.IsAuthenticated != true) return false;
        if (HasSheetRole(user)) return true;
        var assigned = await AssignedPartyIdsAsync(db, user);
        if (invoiceId is int assignedInvoiceId && assignedInvoiceId > 0)
        {
            var invoiceParty = await db.Transactions.AsNoTracking()
                .Where(t => t.TransactionId == assignedInvoiceId)
                .Select(t => (int?)t.PartyId)
                .FirstOrDefaultAsync();
            if (invoiceParty is int ip && assigned.Contains(ip)) return true;
        }
        else if (partyId > 0 && assigned.Contains(partyId)) return true;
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
