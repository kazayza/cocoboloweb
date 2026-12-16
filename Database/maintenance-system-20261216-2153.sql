-- ═══════════════════════════════════════════════════════════════════
-- نظام الصيانة (2026-12-16) — يُشغَّل أولًا قبل نشر الكود.
-- إضافي وآمن للتكرار (idempotent): لا حذف بيانات ولا تغيير قيم قائمة.
--  1) أمر صيانة من شكوى أو مباشر بلا حدث تسليم: روابط التسليم تصبح NULL.
--  2) أعمدة: المصدر/الشكوى/متحمّل التكلفة/عرض السعر/فاتورة الصيانة/
--     المتسبب/الجزاء/الموعد/تسليم العميل.
--  3) جدول بنود التكلفة MaintenanceCostLines (خامات/مصنعية/نقل).
-- ═══════════════════════════════════════════════════════════════════
SET NOCOUNT ON;

-- ── 1) روابط حدث التسليم قابلة للفراغ (أمر من شكوى بلا مرتجع تسليم) ──
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DeliveryMaintenanceItems_DeliveryItems')
    ALTER TABLE dbo.DeliveryMaintenanceItems DROP CONSTRAINT FK_DeliveryMaintenanceItems_DeliveryItems;
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DeliveryMaintenanceItems_Details')
    ALTER TABLE dbo.DeliveryMaintenanceItems DROP CONSTRAINT FK_DeliveryMaintenanceItems_Details;
GO
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.DeliveryMaintenanceItems')
           AND name = 'DeliveryItemId' AND is_nullable = 0)
    ALTER TABLE dbo.DeliveryMaintenanceItems ALTER COLUMN DeliveryItemId INT NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.DeliveryMaintenanceItems')
           AND name = 'DeliveryId' AND is_nullable = 0)
    ALTER TABLE dbo.DeliveryMaintenanceItems ALTER COLUMN DeliveryId INT NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.DeliveryMaintenanceItems')
           AND name = 'TransactionDetailId' AND is_nullable = 0)
    ALTER TABLE dbo.DeliveryMaintenanceItems ALTER COLUMN TransactionDetailId INT NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DeliveryMaintenanceItems_DeliveryItems')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DeliveryMaintenanceItems_DeliveryItems
        FOREIGN KEY (DeliveryItemId) REFERENCES dbo.InvoiceDeliveryItems(DeliveryItemId);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DeliveryMaintenanceItems_Details')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DeliveryMaintenanceItems_Details
        FOREIGN KEY (TransactionDetailId) REFERENCES dbo.TransactionDetails(DetailID);
GO

-- ── 2) أعمدة نظام الصيانة ──
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','Source') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems
        ADD Source NVARCHAR(20) NOT NULL CONSTRAINT DF_DMI_Source DEFAULT 'DeliveryReturn';
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ComplaintId') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD ComplaintId INT NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','PartyId') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD PartyId INT NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ProductId') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD ProductId INT NULL;
-- CostBearer: Company = على الشركة (مستند داخلي) / Client = على العميل (فاتورة بيع صيانة)
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','CostBearer') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD CostBearer NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','QuoteAmount') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD QuoteAmount DECIMAL(18,2) NULL;
-- QuoteStatus: PendingApproval / Approved / Rejected
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','QuoteStatus') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD QuoteStatus NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','QuoteDecidedAt') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD QuoteDecidedAt DATETIME2 NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','QuoteDecidedBy') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD QuoteDecidedBy NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','MaintenanceInvoiceId') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD MaintenanceInvoiceId INT NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ResponsibleEmployeeId') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD ResponsibleEmployeeId INT NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','PenaltyId') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD PenaltyId INT NULL;
-- PenaltyDecision: Penalty / Waived — لا إغلاق لأمر على الشركة قبل الحسم
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','PenaltyDecision') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD PenaltyDecision NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','PenaltyDecidedBy') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD PenaltyDecidedBy NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','PenaltyDecidedAt') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD PenaltyDecidedAt DATETIME2 NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','PenaltyWaiveReason') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD PenaltyWaiveReason NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','DueDate') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD DueDate DATETIME2 NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ClientDeliveredAt') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD ClientDeliveredAt DATETIME2 NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','DeliveryOverrideBy') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD DeliveryOverrideBy NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','CreatedBy') IS NULL
    ALTER TABLE dbo.DeliveryMaintenanceItems ADD CreatedBy NVARCHAR(100) NULL;
GO

-- مفاتيح خارجية للأعمدة الجديدة (إن وُجدت الجداول المرجعية)
IF OBJECT_ID('dbo.Complaints','U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DMI_Complaints')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DMI_Complaints FOREIGN KEY (ComplaintId) REFERENCES dbo.Complaints(ComplaintID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DMI_Parties')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DMI_Parties FOREIGN KEY (PartyId) REFERENCES dbo.Parties(PartyID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DMI_Products')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DMI_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products(ProductID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DMI_MaintenanceInvoice')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DMI_MaintenanceInvoice FOREIGN KEY (MaintenanceInvoiceId) REFERENCES dbo.Transactions(TransactionID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DMI_ResponsibleEmployee')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DMI_ResponsibleEmployee FOREIGN KEY (ResponsibleEmployeeId) REFERENCES dbo.Employees(EmployeeID);
IF OBJECT_ID('dbo.EmployeePenalties','U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_DMI_Penalty')
    ALTER TABLE dbo.DeliveryMaintenanceItems WITH CHECK
        ADD CONSTRAINT FK_DMI_Penalty FOREIGN KEY (PenaltyId) REFERENCES dbo.EmployeePenalties(Id);
GO

-- ── 3) بنود التكلفة ──
IF OBJECT_ID('dbo.MaintenanceCostLines','U') IS NULL
BEGIN
    CREATE TABLE dbo.MaintenanceCostLines
    (
        Id            INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaintenanceCostLines PRIMARY KEY,
        MaintenanceId INT NOT NULL,
        LineType      NVARCHAR(20)  NOT NULL,   -- Materials / Labor / Transport / Other
        Description   NVARCHAR(300) NULL,
        Amount        DECIMAL(18,2) NOT NULL,
        CreatedBy     NVARCHAR(100) NULL,
        CreatedAt     DATETIME2 NOT NULL CONSTRAINT DF_MCL_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_MaintenanceCostLines_Maintenance
            FOREIGN KEY (MaintenanceId) REFERENCES dbo.DeliveryMaintenanceItems(MaintenanceId)
    );
    CREATE INDEX IX_MaintenanceCostLines_Maintenance
        ON dbo.MaintenanceCostLines(MaintenanceId);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DMI_Source_Bearer'
               AND object_id = OBJECT_ID('dbo.DeliveryMaintenanceItems'))
    CREATE INDEX IX_DMI_Source_Bearer
        ON dbo.DeliveryMaintenanceItems(Source, CostBearer, Status);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_DMI_Complaint'
               AND object_id = OBJECT_ID('dbo.DeliveryMaintenanceItems'))
    CREATE INDEX IX_DMI_Complaint
        ON dbo.DeliveryMaintenanceItems(ComplaintId);
GO
