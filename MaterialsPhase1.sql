-- ============================================================
-- وحدة الخامات — المرحلة الأولى
-- إنشاء الجداول الستة الجديدة فقط. إضافة فقط، وبحراسات.
-- لا تعديل على أي جدول قائم. التشغيل المتكرر آمن (Idempotent).
-- يُشغَّل قبل نشر الكود الجديد.
-- ============================================================

-- ١) كتالوج الخامات
IF OBJECT_ID(N'dbo.Materials', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Materials
    (
        MaterialId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Materials PRIMARY KEY,
        Code NVARCHAR(50) NOT NULL,
        Name NVARCHAR(200) NOT NULL,
        Unit NVARCHAR(50) NOT NULL,
        IsActive BIT NOT NULL CONSTRAINT DF_Materials_IsActive DEFAULT (1),
        Notes NVARCHAR(500) NULL,
        CreatedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_Materials_CreatedAt DEFAULT (GETDATE())
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Materials_Code' AND object_id = OBJECT_ID(N'dbo.Materials'))
    CREATE UNIQUE INDEX UX_Materials_Code ON dbo.Materials (Code);
GO

-- ٢) تعيين مخازن الخامات (جدول ربط — وجود الصف يعني أن المخزن مخزن خامات)
IF OBJECT_ID(N'dbo.MaterialWarehouses', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialWarehouses
    (
        WarehouseId INT NOT NULL CONSTRAINT PK_MaterialWarehouses PRIMARY KEY,
        CreatedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_MaterialWarehouses_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_MaterialWarehouses_Warehouses FOREIGN KEY (WarehouseId) REFERENCES dbo.Warehouses (WarehouseID)
    );
END
GO

-- ٣) أرصدة الخامات (رصيد مُصان لكل خامة في كل مخزن — الكمية عشرية)
IF OBJECT_ID(N'dbo.MaterialStockLevels', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialStockLevels
    (
        MaterialStockLevelId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialStockLevels PRIMARY KEY,
        MaterialId INT NOT NULL,
        WarehouseId INT NOT NULL,
        Quantity DECIMAL(18,3) NOT NULL CONSTRAINT DF_MaterialStockLevels_Quantity DEFAULT (0),
        LastUpdatedAt DATETIME NOT NULL CONSTRAINT DF_MaterialStockLevels_LastUpdatedAt DEFAULT (GETDATE()),
        CreatedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_MaterialStockLevels_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_MaterialStockLevels_Materials FOREIGN KEY (MaterialId) REFERENCES dbo.Materials (MaterialId),
        CONSTRAINT FK_MaterialStockLevels_Warehouses FOREIGN KEY (WarehouseId) REFERENCES dbo.Warehouses (WarehouseID)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MaterialStockLevels_Material_Warehouse' AND object_id = OBJECT_ID(N'dbo.MaterialStockLevels'))
    CREATE UNIQUE INDEX UX_MaterialStockLevels_Material_Warehouse ON dbo.MaterialStockLevels (MaterialId, WarehouseId);
GO

-- ٤) حركات مخزون الخامات (In / Out — والتمييز في ReferenceType)
IF OBJECT_ID(N'dbo.MaterialStockMovements', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialStockMovements
    (
        MovementId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialStockMovements PRIMARY KEY,
        MaterialId INT NOT NULL,
        WarehouseId INT NOT NULL,
        TransactionType NVARCHAR(10) NOT NULL,
        Quantity DECIMAL(18,3) NOT NULL,
        MovementDate DATETIME NOT NULL CONSTRAINT DF_MaterialStockMovements_MovementDate DEFAULT (GETDATE()),
        ReferenceId INT NULL,
        ReferenceType NVARCHAR(50) NULL,
        UnitPrice DECIMAL(18,2) NULL,
        TotalAmount DECIMAL(18,2) NULL,
        Notes NVARCHAR(500) NULL,
        CreatedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_MaterialStockMovements_CreatedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_MaterialStockMovements_Materials FOREIGN KEY (MaterialId) REFERENCES dbo.Materials (MaterialId),
        CONSTRAINT FK_MaterialStockMovements_Warehouses FOREIGN KEY (WarehouseId) REFERENCES dbo.Warehouses (WarehouseID)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialStockMovements_Warehouse_Date' AND object_id = OBJECT_ID(N'dbo.MaterialStockMovements'))
    CREATE INDEX IX_MaterialStockMovements_Warehouse_Date ON dbo.MaterialStockMovements (WarehouseId, MovementDate);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialStockMovements_Material' AND object_id = OBJECT_ID(N'dbo.MaterialStockMovements'))
    CREATE INDEX IX_MaterialStockMovements_Material ON dbo.MaterialStockMovements (MaterialId);
GO

-- ٥) فواتير شراء الخامات (مستند مستقل — لا يدخل جدول Transactions)
IF OBJECT_ID(N'dbo.MaterialPurchaseInvoices', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialPurchaseInvoices
    (
        InvoiceId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialPurchaseInvoices PRIMARY KEY,
        InvoiceNumber NVARCHAR(20) NOT NULL,
        PartyId INT NOT NULL,
        WarehouseId INT NOT NULL,
        InvoiceDate DATETIME NOT NULL,
        SupplierInvoiceNumber NVARCHAR(100) NULL,
        DueDate DATETIME NULL,
        TotalAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_MaterialPurchaseInvoices_TotalAmount DEFAULT (0),
        DiscountAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_MaterialPurchaseInvoices_DiscountAmount DEFAULT (0),
        GrandTotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_MaterialPurchaseInvoices_GrandTotal DEFAULT (0),
        PaidAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_MaterialPurchaseInvoices_PaidAmount DEFAULT (0),
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_MaterialPurchaseInvoices_Status DEFAULT (N'Open'),
        IsReceived BIT NOT NULL CONSTRAINT DF_MaterialPurchaseInvoices_IsReceived DEFAULT (0),
        ReceivedAt DATETIME NULL,
        ReceivedBy NVARCHAR(100) NULL,
        ReceivedNotes NVARCHAR(500) NULL,
        Notes NVARCHAR(500) NULL,
        CreatedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_MaterialPurchaseInvoices_CreatedAt DEFAULT (GETDATE()),
        EditBy NVARCHAR(100) NULL,
        EditAt DATETIME NULL,
        CONSTRAINT FK_MaterialPurchaseInvoices_Parties FOREIGN KEY (PartyId) REFERENCES dbo.Parties (PartyID),
        CONSTRAINT FK_MaterialPurchaseInvoices_Warehouses FOREIGN KEY (WarehouseId) REFERENCES dbo.Warehouses (WarehouseID)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MaterialPurchaseInvoices_InvoiceNumber' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseInvoices'))
    CREATE UNIQUE INDEX UX_MaterialPurchaseInvoices_InvoiceNumber ON dbo.MaterialPurchaseInvoices (InvoiceNumber);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialPurchaseInvoices_Warehouse_Received' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseInvoices'))
    CREATE INDEX IX_MaterialPurchaseInvoices_Warehouse_Received ON dbo.MaterialPurchaseInvoices (WarehouseId, IsReceived);
GO

-- ٦) بنود فواتير شراء الخامات
IF OBJECT_ID(N'dbo.MaterialPurchaseInvoiceLines', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MaterialPurchaseInvoiceLines
    (
        LineId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MaterialPurchaseInvoiceLines PRIMARY KEY,
        InvoiceId INT NOT NULL,
        MaterialId INT NOT NULL,
        Quantity DECIMAL(18,3) NOT NULL,
        Unit NVARCHAR(50) NOT NULL,
        UnitPrice DECIMAL(18,2) NOT NULL,
        LineTotal DECIMAL(18,2) NOT NULL,
        Notes NVARCHAR(500) NULL,
        CONSTRAINT FK_MaterialPurchaseInvoiceLines_Invoices FOREIGN KEY (InvoiceId) REFERENCES dbo.MaterialPurchaseInvoices (InvoiceId),
        CONSTRAINT FK_MaterialPurchaseInvoiceLines_Materials FOREIGN KEY (MaterialId) REFERENCES dbo.Materials (MaterialId)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MaterialPurchaseInvoiceLines_Invoice' AND object_id = OBJECT_ID(N'dbo.MaterialPurchaseInvoiceLines'))
    CREATE INDEX IX_MaterialPurchaseInvoiceLines_Invoice ON dbo.MaterialPurchaseInvoiceLines (InvoiceId);
GO
