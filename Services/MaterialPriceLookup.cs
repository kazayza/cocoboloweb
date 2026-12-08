using COCOBOLOERPNEW.Models;
using Microsoft.EntityFrameworkCore;

namespace COCOBOLOERPNEW.Services;

/// <summary>
/// قاعدة «آخر سعر شراء» للخامة — تنفيذ واحد تستعمله خدمتا المشتريات والمخزون:
/// سعر الوحدة في أحدث بند فاتورة شراء خامات للخامة، بتفضيل الفواتير المستلَمة
/// أولًا ثم الأحدث تاريخًا. الفواتير الملغاة لا تُحسب (ليست شراءً فعليًا).
/// هذه الدالة لا تفحص الصلاحيات — الفحص على الخدمة المستدعية قبل الاستدعاء.
/// </summary>
public static class MaterialPriceLookup
{
    public static async Task<Dictionary<int, decimal>> GetLastPurchasePricesAsync(
        db24804Context db, IEnumerable<int> materialIds)
    {
        var result = new Dictionary<int, decimal>();
        var ids = materialIds.Distinct().ToList();
        if (ids.Count == 0) return result;

        var rows = await (from l in db.MaterialPurchaseInvoiceLines.AsNoTracking()
                          join i in db.MaterialPurchaseInvoices.AsNoTracking() on l.InvoiceId equals i.InvoiceId
                          where ids.Contains(l.MaterialId) && i.Status != "Cancelled"
                          select new
                          {
                              l.MaterialId,
                              l.UnitPrice,
                              i.IsReceived,
                              i.InvoiceDate,
                              i.InvoiceId,
                              l.LineId
                          }).ToListAsync();

        foreach (var group in rows.GroupBy(r => r.MaterialId))
        {
            var latest = group
                .OrderByDescending(r => r.IsReceived)
                .ThenByDescending(r => r.InvoiceDate)
                .ThenByDescending(r => r.InvoiceId)
                .ThenByDescending(r => r.LineId)
                .First();
            result[group.Key] = latest.UnitPrice;
        }

        return result;
    }

    public static async Task<decimal?> GetLastPurchasePriceAsync(db24804Context db, int materialId)
    {
        var prices = await GetLastPurchasePricesAsync(db, new[] { materialId });
        return prices.TryGetValue(materialId, out var price) ? price : null;
    }
}
