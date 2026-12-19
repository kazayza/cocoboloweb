-- ============================================================
-- materials-module-redesign-20261218-1726.sql
-- إعادة تصميم وحدة خامات المصنع:
--   ١) علامة مورّد الخامات على الأطراف (Parties.IsMaterialsSupplier)
--      مع ترحيل من فواتير شراء الخامات القائمة.
--   ٢) ربط بند فاتورة الخامات بتوزيع طلب الشراء المعتمد
--      (MaterialPurchaseInvoiceLines.PurchaseRequestAllocationId)
--      لفرض سقف كل جوب أوردر/مخزون عام في الخادم.
-- سكربت إضافي آمن للتكرار (يفحص قبل كل خطوة)، بلا حذف بيانات.
-- يُشغَّل على db24804 قبل نشر الكود — المشروع بلا Migrations.
-- أسماء الأعمدة الفعلية: Parties(PartyID) بحروف كبيرة،
-- وMaterialPurchaseInvoices(PartyId)،
-- وMaterialPurchaseRequestAllocations(AllocationId).
-- Party 11 (المصنع نفسه، مورّد المرايا) لا يُعلَّم أبدًا.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'MaterialsModuleRedesign: start';

-- ١) علامة مورّد الخامات
IF COL_LENGTH(N'dbo.Parties', N'IsMaterialsSupplier') IS NULL
BEGIN
    ALTER TABLE dbo.Parties
        ADD IsMaterialsSupplier BIT NOT NULL
            CONSTRAINT DF_Parties_IsMaterialsSupplier DEFAULT (0);
    PRINT '  Parties.IsMaterialsSupplier: added';
END
ELSE
    PRINT '  Parties.IsMaterialsSupplier: already exists';
GO

-- ترحيل: كل من اشترينا منه خامات بفاتورة قائمة يصير مورّد خامات مميّزًا
-- (ومنه المورّدون المنشأون سريعًا من شاشة الفاتورة إن اشتُري منهم).
-- آمن للتكرار: لا يمسّ إلا غير المعلَّمين، ولا يعلّم Party 11 أبدًا.
IF OBJECT_ID(N'dbo.MaterialPurchaseInvoices', N'U') IS NOT NULL
BEGIN
    UPDATE p
    SET p.IsMaterialsSupplier = 1
    FROM dbo.Parties p
    WHERE p.PartyID <> 11
      AND p.IsMaterialsSupplier = 0
      AND EXISTS (SELECT 1 FROM dbo.MaterialPurchaseInvoices i
                  WHERE i.PartyId = p.PartyID);
    PRINT '  Parties.IsMaterialsSupplier: backfilled from materials invoices';
END
GO

-- ٢) ربط بند الفاتورة بتوزيع طلب الشراء المعتمد
IF COL_LENGTH(N'dbo.MaterialPurchaseInvoiceLines', N'PurchaseRequestAllocationId') IS NULL
BEGIN
    ALTER TABLE dbo.MaterialPurchaseInvoiceLines
        ADD PurchaseRequestAllocationId INT NULL;
    PRINT '  MaterialPurchaseInvoiceLines.PurchaseRequestAllocationId: added';
END
ELSE
    PRINT '  MaterialPurchaseInvoiceLines.PurchaseRequestAllocationId: already exists';
GO
IF OBJECT_ID(N'dbo.MaterialPurchaseRequestAllocations', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys
                   WHERE name = N'FK_MaterialPurchaseInvoiceLines_RequestAllocations')
    ALTER TABLE dbo.MaterialPurchaseInvoiceLines
        ADD CONSTRAINT FK_MaterialPurchaseInvoiceLines_RequestAllocations
        FOREIGN KEY (PurchaseRequestAllocationId)
        REFERENCES dbo.MaterialPurchaseRequestAllocations (AllocationId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_MaterialPurchaseInvoiceLines_RequestAllocation'
                 AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseInvoiceLines'))
    CREATE INDEX IX_MaterialPurchaseInvoiceLines_RequestAllocation
        ON dbo.MaterialPurchaseInvoiceLines (PurchaseRequestAllocationId);
GO

PRINT 'MaterialsModuleRedesign: done';
