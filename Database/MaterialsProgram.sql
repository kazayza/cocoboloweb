-- ============================================================
-- MaterialsProgram.sql — برنامج الخامات: المرفقات + الصرف + الترحيل المحاسبي
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل كل خطوة).
-- يُشغَّل يدويًا على قاعدة البيانات قبل نشر الكود الجديد — المشروع بلا Migrations.
--
-- ما يضيفه (إضافة فقط، بلا حذف وبلا تعديل بيانات قائمة عدا ختم الترحيل أسفله):
--  1) جدول مرفقات فواتير شراء الخامات (صورة فاتورة المورّد).
--  2) جدول طلبات صرف الخامات (صاحب المرحلة يطلب، وأمين المخزن يسلّم).
--  3) جدول مرتجعات صرف الخامات (الفائض يعود إلى مخزن الخامات).
--  4) أعمدة الترحيل المحاسبي على فاتورة شراء الخامات: فرع الترحيل
--     (فرع مخزن الخامات — فرع المصنع) ووقت الترحيل ومن رحّل.
--     الترحيل يحدث عند الاستلام، والختم يمنع الترحيل مرتين.
--  5) ربط سجل الصرف القائم بصف الخامة المتوقعة وبطلب الصرف.
--  6) تأكيد أعمدة الربط من MaterialsPhase2Columns.sql (إن لم تُشغَّل).
--
-- ختم الفواتير المستلَمة قبل هذا البرنامج: تُختم مرة واحدة بوقت استلامها
-- وفرع مخزنها، فتدخل قائمة المركز المالي مرة واحدة فقط (أصل مخزون خامات
-- + مستحقات موردي خامات على فرع المصنع) ولا تتكرر عند إعادة تشغيل السكربت.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'MaterialsProgram: start';

-- ١) مرفقات فواتير شراء الخامات
IF OBJECT_ID(N'dbo.MaterialPurchaseInvoiceAttachments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialPurchaseInvoiceAttachments
    (
        AttachmentId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialPurchaseInvoiceAttachments PRIMARY KEY,
        InvoiceId INT NOT NULL,
        FileName NVARCHAR(200) NOT NULL,
        OriginalFileName NVARCHAR(300) NOT NULL,
        FileSize BIGINT NOT NULL,
        MimeType NVARCHAR(100) NOT NULL,
        UploadedBy NVARCHAR(100) NOT NULL,
        UploadedAt DATETIME NOT NULL CONSTRAINT DF_MaterialPurchaseInvoiceAttachments_UploadedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_MaterialPurchaseInvoiceAttachments_Invoices
            FOREIGN KEY (InvoiceId) REFERENCES dbo.MaterialPurchaseInvoices (InvoiceId)
    );
    PRINT '  MaterialPurchaseInvoiceAttachments: created';
END
ELSE
    PRINT '  MaterialPurchaseInvoiceAttachments: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialPurchaseInvoiceAttachments_Invoice' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseInvoiceAttachments'))
    CREATE INDEX IX_MaterialPurchaseInvoiceAttachments_Invoice ON dbo.MaterialPurchaseInvoiceAttachments (InvoiceId);
GO

-- ٢) طلبات صرف الخامات
IF OBJECT_ID(N'dbo.MaterialIssueRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialIssueRequests
    (
        IssueRequestId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialIssueRequests PRIMARY KEY,
        StageId INT NOT NULL,
        ExpectedRequestId INT NULL,
        MaterialId INT NOT NULL,
        WarehouseId INT NOT NULL,
        MaterialName NVARCHAR(200) NOT NULL,
        Quantity DECIMAL(18,3) NOT NULL,
        Unit NVARCHAR(50) NULL,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_MaterialIssueRequests_Status DEFAULT (N'Pending'),
        Note NVARCHAR(500) NULL,
        RequestedByUserId INT NULL,
        RequestedBy NVARCHAR(100) NOT NULL,
        RequestedAt DATETIME NOT NULL CONSTRAINT DF_MaterialIssueRequests_RequestedAt DEFAULT (GETDATE()),
        DecidedBy NVARCHAR(100) NULL,
        DecidedAt DATETIME NULL,
        DecisionNote NVARCHAR(500) NULL,
        IssueId INT NULL,
        CONSTRAINT FK_MaterialIssueRequests_Materials FOREIGN KEY (MaterialId) REFERENCES dbo.Materials (MaterialId),
        CONSTRAINT FK_MaterialIssueRequests_Warehouses FOREIGN KEY (WarehouseId) REFERENCES dbo.Warehouses (WarehouseID)
    );
    PRINT '  MaterialIssueRequests: created';
END
ELSE
    PRINT '  MaterialIssueRequests: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialIssueRequests_Status' AND object_id = OBJECT_ID(N'dbo.MaterialIssueRequests'))
    CREATE INDEX IX_MaterialIssueRequests_Status ON dbo.MaterialIssueRequests (Status, RequestedAt);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialIssueRequests_Stage' AND object_id = OBJECT_ID(N'dbo.MaterialIssueRequests'))
    CREATE INDEX IX_MaterialIssueRequests_Stage ON dbo.MaterialIssueRequests (StageId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialIssueRequests_Expected' AND object_id = OBJECT_ID(N'dbo.MaterialIssueRequests'))
    CREATE INDEX IX_MaterialIssueRequests_Expected ON dbo.MaterialIssueRequests (ExpectedRequestId);
GO

-- ٣) مرتجعات صرف الخامات
IF OBJECT_ID(N'dbo.MaterialIssueReturns', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialIssueReturns
    (
        ReturnId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialIssueReturns PRIMARY KEY,
        IssueId INT NOT NULL,
        Quantity DECIMAL(18,3) NOT NULL,
        WarehouseId INT NOT NULL,
        Note NVARCHAR(500) NULL,
        ReturnedBy NVARCHAR(100) NOT NULL,
        ReturnedAt DATETIME NOT NULL CONSTRAINT DF_MaterialIssueReturns_ReturnedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_MaterialIssueReturns_Warehouses FOREIGN KEY (WarehouseId) REFERENCES dbo.Warehouses (WarehouseID)
    );
    PRINT '  MaterialIssueReturns: created';
END
ELSE
    PRINT '  MaterialIssueReturns: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialIssueReturns_Issue' AND object_id = OBJECT_ID(N'dbo.MaterialIssueReturns'))
    CREATE INDEX IX_MaterialIssueReturns_Issue ON dbo.MaterialIssueReturns (IssueId);
GO

-- ٤) أعمدة الترحيل المحاسبي على فاتورة شراء الخامات
IF COL_LENGTH(N'dbo.MaterialPurchaseInvoices', N'AccountingBranchId') IS NULL
BEGIN
    ALTER TABLE dbo.MaterialPurchaseInvoices ADD AccountingBranchId INT NULL;
    PRINT '  MaterialPurchaseInvoices.AccountingBranchId: added';
END
ELSE
    PRINT '  MaterialPurchaseInvoices.AccountingBranchId: already exists';

IF COL_LENGTH(N'dbo.MaterialPurchaseInvoices', N'AccountingPostedAt') IS NULL
BEGIN
    ALTER TABLE dbo.MaterialPurchaseInvoices ADD AccountingPostedAt DATETIME NULL;
    PRINT '  MaterialPurchaseInvoices.AccountingPostedAt: added';
END
ELSE
    PRINT '  MaterialPurchaseInvoices.AccountingPostedAt: already exists';

IF COL_LENGTH(N'dbo.MaterialPurchaseInvoices', N'AccountingPostedBy') IS NULL
BEGIN
    ALTER TABLE dbo.MaterialPurchaseInvoices ADD AccountingPostedBy NVARCHAR(100) NULL;
    PRINT '  MaterialPurchaseInvoices.AccountingPostedBy: added';
END
ELSE
    PRINT '  MaterialPurchaseInvoices.AccountingPostedBy: already exists';

-- ٥) ربط سجل الصرف القائم بالخامة المتوقعة وبطلب الصرف
IF COL_LENGTH(N'dbo.ProductionMaterialIssues', N'ExpectedRequestId') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionMaterialIssues ADD ExpectedRequestId INT NULL;
    PRINT '  ProductionMaterialIssues.ExpectedRequestId: added';
END
ELSE
    PRINT '  ProductionMaterialIssues.ExpectedRequestId: already exists';

IF COL_LENGTH(N'dbo.ProductionMaterialIssues', N'IssueRequestId') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionMaterialIssues ADD IssueRequestId INT NULL;
    PRINT '  ProductionMaterialIssues.IssueRequestId: added';
END
ELSE
    PRINT '  ProductionMaterialIssues.IssueRequestId: already exists';

-- ٦) تأكيد أعمدة الربط بالكتالوج (MaterialsPhase2Columns.sql) إن لم تُشغَّل
IF COL_LENGTH(N'dbo.ProductionPlanMaterialRequests', N'MaterialId') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionPlanMaterialRequests ADD MaterialId INT NULL;
    PRINT '  ProductionPlanMaterialRequests.MaterialId: added';
END
ELSE
    PRINT '  ProductionPlanMaterialRequests.MaterialId: already exists';

IF COL_LENGTH(N'dbo.ProductionMaterialIssues', N'MaterialId') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionMaterialIssues ADD MaterialId INT NULL;
    PRINT '  ProductionMaterialIssues.MaterialId: added';
END
ELSE
    PRINT '  ProductionMaterialIssues.MaterialId: already exists';

IF COL_LENGTH(N'dbo.ProductionMaterialIssues', N'WarehouseId') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionMaterialIssues ADD WarehouseId INT NULL;
    PRINT '  ProductionMaterialIssues.WarehouseId: added';
END
ELSE
    PRINT '  ProductionMaterialIssues.WarehouseId: already exists';

-- ٧) ختم ترحيل الفواتير المستلَمة قبل هذا البرنامج — مرة واحدة فقط:
--    الشرط AccountingPostedAt IS NULL يجعل إعادة التشغيل بلا أي أثر.
UPDATE i
SET i.AccountingBranchId = w.BranchId,
    i.AccountingPostedAt = ISNULL(i.ReceivedAt, GETDATE()),
    i.AccountingPostedBy = N'ترحيل عند تفعيل البرنامج'
FROM dbo.MaterialPurchaseInvoices i
JOIN dbo.Warehouses w ON w.WarehouseID = i.WarehouseId
WHERE i.IsReceived = 1
  AND i.Status <> N'Cancelled'
  AND i.AccountingPostedAt IS NULL;
PRINT '  MaterialPurchaseInvoices: already-received invoices stamped once (rows: ' + CAST(@@ROWCOUNT AS NVARCHAR(20)) + ')';

PRINT 'MaterialsProgram: done';
