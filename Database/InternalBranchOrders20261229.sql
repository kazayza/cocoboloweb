-- طلب الفرع الداخلي من المصنع (2026-12-29)
-- فاتورة شراء المعرض القائمة تولّد أمر تنفيذ داخليًا باسم الفرع الطالب
-- مرتبطًا بها، بلا عميل وهمي وبلا فاتورة ثانية. الأعمدة والجدول يُضافون
-- تلقائيًا عند أول استخدام أيضًا؛ هذا السكربت مكافئ وآمن للتكرار،
-- وتشغيله مرة واحدة قبل النشر يغني عن الإضافة التلقائية.
-- كل إضافة في دفعة مستقلة (GO) حتى لا يفشل الفهرس المفلتر على عمود
-- أُضيف في الدفعة نفسها. لا يمس هذا السكربت أي بيانات قائمة.

IF COL_LENGTH('dbo.ExecutionOrders','OrderKind') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD OrderKind NVARCHAR(20) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','BranchId') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD BranchId INT NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','DesignEmployeeId') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD DesignEmployeeId INT NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','ExecutionEmployeeId') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD ExecutionEmployeeId INT NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','ReviewPhase') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD ReviewPhase NVARCHAR(20) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','ReviewRoundNo') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD ReviewRoundNo INT NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','FactoryCloseKind') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD FactoryCloseKind NVARCHAR(30) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','ProductionCloseKind') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD ProductionCloseKind NVARCHAR(30) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','BranchApprovedBy') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD BranchApprovedBy NVARCHAR(100) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders','BranchApprovedAt') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD BranchApprovedAt DATETIME2 NULL;
GO

-- حالة الانتظار PendingBranchApproval طولها 21 حرفًا: فحص طول عمود
-- Status وتوسيعه إلى 30 إن كان أضيق، مع حفظ قابليته للفراغ كما هي.
IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.ExecutionOrders') AND name = 'Status'
             AND max_length > 0 AND max_length < 60 AND is_nullable = 0)
    ALTER TABLE dbo.ExecutionOrders ALTER COLUMN Status NVARCHAR(30) NOT NULL;
GO
IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.ExecutionOrders') AND name = 'Status'
             AND max_length > 0 AND max_length < 60 AND is_nullable = 1)
    ALTER TABLE dbo.ExecutionOrders ALTER COLUMN Status NVARCHAR(30) NULL;
GO

IF OBJECT_ID('dbo.InternalOrderReviews','U') IS NULL
    CREATE TABLE dbo.InternalOrderReviews (
        ReviewId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_InternalOrderReviews PRIMARY KEY,
        ExecutionOrderId INT NOT NULL,
        RoundNo INT NOT NULL CONSTRAINT DF_InternalOrderReviews_Round DEFAULT (1),
        Kind NVARCHAR(30) NOT NULL,
        Body NVARCHAR(1000) NOT NULL,
        CreatedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_InternalOrderReviews_At DEFAULT (GETDATE())
    );
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_InternalOrderReviews_Order'
               AND object_id=OBJECT_ID('dbo.InternalOrderReviews'))
    CREATE INDEX IX_InternalOrderReviews_Order ON dbo.InternalOrderReviews (ExecutionOrderId, ReviewId);
GO

-- أمر داخلي واحد فقط لكل فاتورة شراء، حتى عند التزامن.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='UX_ExecutionOrders_Internal_Tx'
               AND object_id=OBJECT_ID('dbo.ExecutionOrders'))
    CREATE UNIQUE INDEX UX_ExecutionOrders_Internal_Tx
        ON dbo.ExecutionOrders (TransactionId) WHERE OrderKind = 'InternalBranch';
GO

-- تحقق أخير: طول Status وقيد فحص عليه إن وُجد (يظهر في النتائج للمراجعة).
SELECT c.name AS ColumnName, c.max_length AS MaxLengthBytes, c.is_nullable AS IsNullable
FROM sys.columns c
WHERE c.object_id = OBJECT_ID('dbo.ExecutionOrders') AND c.name = 'Status';
SELECT cc.name AS CheckConstraintName, cc.definition AS Definition
FROM sys.check_constraints cc
WHERE cc.parent_object_id = OBJECT_ID('dbo.ExecutionOrders');
GO
