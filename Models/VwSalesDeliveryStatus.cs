// ⚠️ كل أعمدة العرض قابلة للـ NULL في قاعدة البيانات (مجاميع بلا مدفوعات/مصاريف،
// موظف أو طرف محذوف، فاتورة بلا تاريخ): إعلانها غير قابلة كان يرمي
// SqlNullValueException «Data is Null» فيسقط تحميل شاشة التسليمات كلها.
using System;
using System.Collections.Generic;

namespace COCOBOLOERPNEW.Models;

public partial class VwSalesDeliveryStatus
{
    public int TransactionId { get; set; }

    public DateTime? TransactionDate { get; set; }

    public int? PartyId { get; set; }

    public string? PartyName { get; set; }

    public int? EmpId { get; set; }

    public string? EmployeeName { get; set; }

    public string? TransactionType { get; set; }

    public DateTime? DueDate { get; set; }

    public int? DaysRemaining { get; set; }

    public string? DeliveryStatus { get; set; }

    public decimal? TotalAmount { get; set; }

    public decimal? DiscountPercentage { get; set; }

    public decimal? DiscountAmount { get; set; }

    public decimal? NetTotalAmount { get; set; }

    public decimal? PaidAmount { get; set; }

    public decimal? TotalChargesAmount { get; set; }

    public decimal? GrandTotal { get; set; }
     public int? DeliveryEmployeeId { get; set; }
    
    public string? DeliveryEmployeeName { get; set; }
    
    public DateTime? DeliveredAt { get; set; }
    
    public string? DeliveredNotes { get; set; }

    /// <summary>
    /// عليها متبقٍّ؟ نعم/لا فقط — تُحسب خادميًا قبل تصفية المبالغ عمن لا
    /// يراها، فتبقى شارة «عليها مديونية» وفلترها عاملين دون كشف أي مبلغ.
    /// </summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool HasRemainingDebt { get; set; }
}
