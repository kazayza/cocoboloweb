using System.Data;
using COCOBOLOERPNEW.DTOs;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>The three names the index page prints at its foot.</summary>
public sealed class JobOrderSheetNames
{
    public string Design { get; init; } = "";
    public string Execution { get; init; } = "";
    public string Sales { get; init; } = "";
}

/// <summary>
/// The one place that decides where the index page's three names come from, so the layout never
/// has to know. Each name is read on its own and a missing one never fails the sheet.
///
/// Design and Execution: the two seats of dbo.JobOrderEngineers for this customer, read at print
/// time, the same rows the job-spec screen shows.
/// Sales: derived from the creators of the customer's sale invoices today, the same rule the
/// job-spec screen uses. When it becomes a stored field per customer, only SalesAsync changes.
/// </summary>
public static class JobOrderSheetNameSource
{
    public static async Task<JobOrderSheetNames> ReadAsync(db24804Context db, int partyId)
    {
        if (partyId <= 0) return new JobOrderSheetNames();
        return new JobOrderSheetNames
        {
            Design = await EngineerAsync(db, partyId, "DesignEmployeeId"),
            Execution = await EngineerAsync(db, partyId, "ExecutionEmployeeId"),
            Sales = await SalesAsync(db, partyId)
        };
    }

    /// <summary>One engineer seat of the customer's job order: the employee's full name, or "".</summary>
    private static async Task<string> EngineerAsync(db24804Context db, int partyId, string column)
    {
        try
        {
            var connection = db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open) await connection.OpenAsync();

            await using var exists = connection.CreateCommand();
            exists.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.JobOrderEngineers', N'U') IS NULL THEN 0 ELSE 1 END";
            if (Convert.ToInt32(await exists.ExecuteScalarAsync() ?? 0) == 0) return "";

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = $@"SELECT TOP 1 e.FullName
FROM dbo.JobOrderEngineers j
JOIN dbo.Employees e ON e.EmployeeId = j.{column}
WHERE j.PartyId = @party AND j.{column} IS NOT NULL";
            var party = cmd.CreateParameter();
            party.ParameterName = "@party";
            party.Value = partyId;
            cmd.Parameters.Add(party);
            return (await cmd.ExecuteScalarAsync() as string ?? "").Trim();
        }
        catch
        {
            // an older database without the seats table still prints a sheet
            return "";
        }
    }

    /// <summary>
    /// Sales: the distinct creators of the customer's sale invoices as full names, joined with "، ".
    /// Swap point for a stored per-customer field: replace this method's body only.
    /// </summary>
    private static async Task<string> SalesAsync(db24804Context db, int partyId)
    {
        try
        {
            var creators = await (
                from detail in db.TransactionDetails.AsNoTracking()
                join invoice in db.Transactions.AsNoTracking() on detail.TransactionId equals invoice.TransactionId
                join product in db.Products.AsNoTracking() on detail.ProductId equals product.ProductId
                where product.Customer == partyId
                    && invoice.TransactionType == TransactionTypes.Sale
                    && (invoice.InvoiceStatus == null || invoice.InvoiceStatus != InvoiceStatuses.Cancelled)
                select invoice.CreatedBy).Distinct().ToListAsync();

            creators = creators.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToList();
            if (creators.Count == 0) return "";

            // Only an account linked to an employee names a sales person on paper. An admin login
            // that is not tied to an employee prints nothing at all.
            var linked = await db.Users.AsNoTracking()
                .Where(user => user.Username != null && creators.Contains(user.Username) && user.EmployeeId != null)
                .Select(user => user.EmployeeId!.Value)
                .Distinct()
                .ToListAsync();
            if (linked.Count == 0) return "";

            var employees = await db.Employees.AsNoTracking()
                .Where(employee => linked.Contains(employee.EmployeeId))
                .Select(employee => new { employee.EmployeeId, employee.FullName })
                .ToListAsync();

            return string.Join("، ", employees
                .Select(employee => employee.FullName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct());
        }
        catch
        {
            return "";
        }
    }
}
