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
            cmd.CommandText = $"SELECT TOP 1 {column} FROM dbo.JobOrderEngineers WHERE PartyId = @party AND {column} IS NOT NULL";
            var party = cmd.CreateParameter();
            party.ParameterName = "@party";
            party.Value = partyId;
            cmd.Parameters.Add(party);
            var seat = await cmd.ExecuteScalarAsync();
            if (seat == null || seat == DBNull.Value) return "";
            var employeeId = Convert.ToInt32(seat);
            // Name through EF: the live Employees key column is EmployeeID and the database
            // collation is case-sensitive, so a raw join on EmployeeId silently matched nothing.
            var name = await db.Employees.AsNoTracking()
                .Where(e => e.EmployeeId == employeeId).Select(e => e.FullName).FirstOrDefaultAsync();
            return (name ?? "").Trim();
        }
        catch
        {
            // an older database without the seats table still prints a sheet
            return "";
        }
    }

    /// <summary>
    /// Sales name is filled by the builder from the invoice's own EmpId (the client's sales
    /// employee on that invoice). The old scan of every sale invoice of the customer was one of
    /// the sheet's slow queries and could name the wrong person, so it is gone.
    /// </summary>
    private static Task<string> SalesAsync(db24804Context db, int partyId)
        => Task.FromResult("");
}
