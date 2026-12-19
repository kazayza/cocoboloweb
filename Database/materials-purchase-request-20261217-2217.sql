-- ============================================================
-- materials-purchase-request-20261217-2217.sql
-- طلب شراء الخامات: جهة طالبة ← مراجعة صلاحية المصنع فقط ←
-- اعتماد كميات مدير الحسابات/الأدمن تفصيليًا (قد تقل عن المطلوب)
-- ← فاتورة شراء خامات مرتبطة بسقف المعتمد.
-- سكربت إضافي آمن للتكرار (يفحص قبل كل خطوة)، بلا حذف بيانات.
-- يُشغَّل على db24804 قبل نشر الكود — المشروع بلا Migrations.
-- أسماء الأعمدة الفعلية متحقق منها: Warehouses(WarehouseID) بحروف
-- كبيرة، وMaterials(MaterialId)، وExecutionOrders(ExecutionOrderId)،
-- وMaterialPurchaseInvoices(InvoiceId).
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'MaterialsPurchaseRequest: start';

-- ١) طلب شراء الخامات
IF OBJECT_ID(N'dbo.MaterialPurchaseRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialPurchaseRequests
    (
        RequestId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialPurchaseRequests PRIMARY KEY,
        RequestNumber NVARCHAR(20) NOT NULL,
        RequestingDepartment NVARCHAR(150) NOT NULL,
        Reason NVARCHAR(1000) NULL,
        WarehouseId INT NULL,
        Status NVARCHAR(30) NOT NULL CONSTRAINT DF_MaterialPurchaseRequests_Status DEFAULT (N'Draft'),
        RequestedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_MaterialPurchaseRequests_CreatedAt DEFAULT (GETDATE()),
        SubmittedAt DATETIME NULL,
        FactoryReviewedBy NVARCHAR(100) NULL,
        FactoryReviewedAt DATETIME NULL,
        FactoryReviewNote NVARCHAR(1000) NULL,
        ApprovedBy NVARCHAR(100) NULL,
        ApprovedAt DATETIME NULL,
        RejectionReason NVARCHAR(1000) NULL,
        EditBy NVARCHAR(100) NULL,
        EditAt DATETIME NULL,
        CONSTRAINT FK_MaterialPurchaseRequests_Warehouses
            FOREIGN KEY (WarehouseId) REFERENCES dbo.Warehouses (WarehouseID)
    );
    PRINT '  MaterialPurchaseRequests: created';
END
ELSE
    PRINT '  MaterialPurchaseRequests: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialPurchaseRequests_Status' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseRequests'))
    CREATE INDEX IX_MaterialPurchaseRequests_Status ON dbo.MaterialPurchaseRequests (Status);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MaterialPurchaseRequests_Number' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseRequests'))
    CREATE UNIQUE INDEX UX_MaterialPurchaseRequests_Number ON dbo.MaterialPurchaseRequests (RequestNumber);
GO

-- ٢) بنود الطلب — المطلوب والمعتمد تفصيليًا
IF OBJECT_ID(N'dbo.MaterialPurchaseRequestLines', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialPurchaseRequestLines
    (
        RequestLineId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialPurchaseRequestLines PRIMARY KEY,
        RequestId INT NOT NULL,
        MaterialId INT NOT NULL,
        RequestedQuantity DECIMAL(18,3) NOT NULL,
        ApprovedQuantity DECIMAL(18,3) NULL,
        Unit NVARCHAR(50) NOT NULL,
        Notes NVARCHAR(500) NULL,
        RejectionReason NVARCHAR(500) NULL,
        CONSTRAINT FK_MaterialPurchaseRequestLines_Requests
            FOREIGN KEY (RequestId) REFERENCES dbo.MaterialPurchaseRequests (RequestId),
        CONSTRAINT FK_MaterialPurchaseRequestLines_Materials
            FOREIGN KEY (MaterialId) REFERENCES dbo.Materials (MaterialId)
    );
    PRINT '  MaterialPurchaseRequestLines: created';
END
ELSE
    PRINT '  MaterialPurchaseRequestLines: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialPurchaseRequestLines_Request' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseRequestLines'))
    CREATE INDEX IX_MaterialPurchaseRequestLines_Request ON dbo.MaterialPurchaseRequestLines (RequestId);
GO

-- ٣) توزيع البند على جوب أوردرات/مخزون عام (ExecutionOrderId فارغ = مخزون عام)
IF OBJECT_ID(N'dbo.MaterialPurchaseRequestAllocations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialPurchaseRequestAllocations
    (
        AllocationId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialPurchaseRequestAllocations PRIMARY KEY,
        RequestLineId INT NOT NULL,
        ExecutionOrderId INT NULL,
        RequestedQuantity DECIMAL(18,3) NOT NULL,
        ApprovedQuantity DECIMAL(18,3) NULL,
        CONSTRAINT FK_MaterialPurchaseRequestAllocations_Lines
            FOREIGN KEY (RequestLineId) REFERENCES dbo.MaterialPurchaseRequestLines (RequestLineId),
        CONSTRAINT FK_MaterialPurchaseRequestAllocations_ExecutionOrders
            FOREIGN KEY (ExecutionOrderId) REFERENCES dbo.ExecutionOrders (ExecutionOrderId)
    );
    PRINT '  MaterialPurchaseRequestAllocations: created';
END
ELSE
    PRINT '  MaterialPurchaseRequestAllocations: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialPurchaseRequestAllocations_Line' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseRequestAllocations'))
    CREATE INDEX IX_MaterialPurchaseRequestAllocations_Line ON dbo.MaterialPurchaseRequestAllocations (RequestLineId);
GO

-- ٤) ربط فاتورة شراء الخامات بطلبها المعتمد
IF COL_LENGTH(N'dbo.MaterialPurchaseInvoices', N'PurchaseRequestId') IS NULL
BEGIN
    ALTER TABLE dbo.MaterialPurchaseInvoices ADD PurchaseRequestId INT NULL;
    PRINT '  MaterialPurchaseInvoices.PurchaseRequestId: added';
END
ELSE
    PRINT '  MaterialPurchaseInvoices.PurchaseRequestId: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MaterialPurchaseInvoices_PurchaseRequests')
    ALTER TABLE dbo.MaterialPurchaseInvoices
        ADD CONSTRAINT FK_MaterialPurchaseInvoices_PurchaseRequests
        FOREIGN KEY (PurchaseRequestId) REFERENCES dbo.MaterialPurchaseRequests (RequestId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialPurchaseInvoices_PurchaseRequest' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseInvoices'))
    CREATE INDEX IX_MaterialPurchaseInvoices_PurchaseRequest ON dbo.MaterialPurchaseInvoices (PurchaseRequestId);
GO

PRINT 'MaterialsPurchaseRequest: done';
