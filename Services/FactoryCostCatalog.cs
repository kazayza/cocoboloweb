using System.Data;
using System.Data.Common;
using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

public sealed class FactoryCostItemName
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public class FactoryCostCatalog
{
    public static readonly string[] Defaults = ["قماش", "دهان", "نجارة", "إسفنج", "خشب", "إكسسوار"];
    private readonly IDbContextFactory<db24804Context> _db;

    public FactoryCostCatalog(IDbContextFactory<db24804Context> db) => _db = db;

    public async Task<IReadOnlyList<FactoryCostItemName>> ListAsync()
    {
        await using var db = await _db.CreateDbContextAsync();
        if (!await TableExistsAsync(db))
            return Defaults.Select(name => new FactoryCostItemName { Name = name }).ToList();
        var rows = await ReadAsync(db);
        return rows.Count == 0
            ? Defaults.Select(name => new FactoryCostItemName { Name = name }).ToList()
            : rows;
    }

    public async Task<(bool Ok, string Message)> AddAsync(string? name, string? user)
    {
        var text = Clean(name);
        if (text.Length == 0)
            return (false, "اكتب اسم البند.");
        await using var db = await _db.CreateDbContextAsync();
        if (!await TableExistsAsync(db))
            return (false, "القائمة المشتركة لسه مش محفوظة. البند يتضاف على المنتج بس.");
        var exists = await ScalarAsync<int>(db, "SELECT COUNT(1) FROM dbo.FactoryCostItems WHERE IsActive = 1 AND ItemName = @name", ("@name", text));
        if (exists > 0)
            return (false, "البند موجود في القائمة.");
        var sort = await ScalarAsync<int>(db, "SELECT ISNULL(MAX(SortOrder), 0) + 1 FROM dbo.FactoryCostItems");
        await ExecAsync(db,
            "INSERT INTO dbo.FactoryCostItems (ItemName, SortOrder, IsActive, CreatedBy, CreatedAt) VALUES (@name, @sort, 1, @user, GETDATE())",
            ("@name", text), ("@sort", sort), ("@user", string.IsNullOrWhiteSpace(user) ? "System" : user));
        return (true, "اتضاف للقائمة.");
    }

    public async Task<(bool Ok, string Message)> RenameAsync(int id, string? name)
    {
        var text = Clean(name);
        if (id <= 0 || text.Length == 0)
            return (false, "اكتب الاسم الجديد.");
        await using var db = await _db.CreateDbContextAsync();
        if (!await TableExistsAsync(db))
            return (false, "القائمة المشتركة لسه مش محفوظة.");
        var exists = await ScalarAsync<int>(db,
            "SELECT COUNT(1) FROM dbo.FactoryCostItems WHERE IsActive = 1 AND ItemName = @name AND FactoryCostItemId <> @id",
            ("@name", text), ("@id", id));
        if (exists > 0)
            return (false, "الاسم موجود في القائمة.");
        await ExecAsync(db, "UPDATE dbo.FactoryCostItems SET ItemName = @name WHERE FactoryCostItemId = @id AND IsActive = 1",
            ("@name", text), ("@id", id));
        return (true, "اتعدل الاسم.");
    }

    public async Task<(bool Ok, string Message)> HideAsync(int id)
    {
        if (id <= 0)
            return (false, "البند ده من الأسماء الثابتة.");
        await using var db = await _db.CreateDbContextAsync();
        if (!await TableExistsAsync(db))
            return (false, "القائمة المشتركة لسه مش محفوظة.");
        await ExecAsync(db, "UPDATE dbo.FactoryCostItems SET IsActive = 0 WHERE FactoryCostItemId = @id", ("@id", id));
        return (true, "البند اختفى من القائمة. الشيتات القديمة ما اتغيرتش.");
    }

    private static string Clean(string? name)
    {
        var text = (name ?? "").Replace('¦', ' ').Trim();
        return text.Length <= 40 ? text : text[..40];
    }

    private static async Task<List<FactoryCostItemName>> ReadAsync(db24804Context db)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT FactoryCostItemId, ItemName FROM dbo.FactoryCostItems WHERE IsActive = 1 ORDER BY SortOrder, FactoryCostItemId";
            await using var reader = await cmd.ExecuteReaderAsync();
            var list = new List<FactoryCostItemName>();
            while (await reader.ReadAsync())
                list.Add(new FactoryCostItemName { Id = reader.GetInt32(0), Name = reader.GetString(1) });
            return list;
        });
    }

    private static async Task<bool> TableExistsAsync(db24804Context db)
    {
        var value = await ScalarAsync<int>(db, "SELECT CASE WHEN OBJECT_ID(N'dbo.FactoryCostItems', N'U') IS NULL THEN 0 ELSE 1 END");
        return value == 1;
    }

    private static async Task<T?> ScalarAsync<T>(db24804Context db, string sql, params (string Name, object Value)[] parameters)
    {
        return await WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            var value = await cmd.ExecuteScalarAsync();
            if (value == null || value == DBNull.Value)
                return default;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        });
    }

    private static Task<int> ExecAsync(db24804Context db, string sql, params (string Name, object Value)[] parameters)
        => WithConnectionAsync(db, async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var parameter in parameters)
                Add(cmd, parameter.Name, parameter.Value);
            return await cmd.ExecuteNonQueryAsync();
        });

    private static void Add(DbCommand cmd, string name, object value)
    {
        var parameter = cmd.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(parameter);
    }

    private static async Task<T> WithConnectionAsync<T>(db24804Context db, Func<DbConnection, Task<T>> action)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
            await connection.OpenAsync();
        try
        {
            return await action(connection);
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }
    }
}
