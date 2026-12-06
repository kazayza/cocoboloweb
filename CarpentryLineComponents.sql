-- ============================================================
-- CarpentryLineComponents.sql — توزيع مكونات المنتج على نوعي النجارة (دليل سير الإنتاج 6.3)
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل كل خطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
-- 1) جدول صور المكونات المختارة لكل صف نجارة.
-- 2) استبدال قاعدة التفرد على ProductionCarpentryLines من (StageId, ProductId)
--    إلى (StageId, ProductId, TypeCode) حتى يظهر المنتج نفسه في النوعين كصفين.
--    البيانات الحالية لا تنتهك القاعدة الجديدة لأن القاعدة القديمة كانت أشد.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'CarpentryLineComponents: start';

-- 1) جدول صور المكونات
IF OBJECT_ID(N'dbo.ProductionCarpentryLineComponents', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductionCarpentryLineComponents
    (
        ComponentRowId INT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_ProductionCarpentryLineComponents PRIMARY KEY,
        LineId INT NOT NULL,
        ComponentId INT NOT NULL,
        ComponentName NVARCHAR(200) NOT NULL,
        Quantity INT NOT NULL
            CONSTRAINT DF_ProductionCarpentryLineComponents_Quantity DEFAULT (1)
    );
    PRINT '  ProductionCarpentryLineComponents: created';
END
ELSE
    PRINT '  ProductionCarpentryLineComponents: already exists';

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_ProductionCarpentryLineComponents_LineId'
                 AND object_id = OBJECT_ID(N'dbo.ProductionCarpentryLineComponents'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_ProductionCarpentryLineComponents_LineId
        ON dbo.ProductionCarpentryLineComponents (LineId);
    PRINT '  IX_ProductionCarpentryLineComponents_LineId: created';
END
ELSE
    PRINT '  IX_ProductionCarpentryLineComponents_LineId: already exists';

-- 2) حذف أي فهرس فريد قديم مفتاحه بالضبط (StageId, ProductId)
DECLARE @IndexName sysname;
DECLARE @DropSql NVARCHAR(MAX);

DECLARE UniqueIndexCursor CURSOR LOCAL FAST_FORWARD FOR
SELECT i.name
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.ProductionCarpentryLines')
  AND i.is_unique = 1
  AND i.is_primary_key = 0
  AND (SELECT COUNT(*) FROM sys.index_columns ic
       WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
         AND ic.is_included_column = 0) = 2
  AND EXISTS (SELECT 1 FROM sys.index_columns ic
              JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                AND ic.is_included_column = 0 AND c.name = N'StageId')
  AND EXISTS (SELECT 1 FROM sys.index_columns ic
              JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                AND ic.is_included_column = 0 AND c.name = N'ProductId');

OPEN UniqueIndexCursor;
FETCH NEXT FROM UniqueIndexCursor INTO @IndexName;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @DropSql = N'DROP INDEX ' + QUOTENAME(@IndexName) + N' ON dbo.ProductionCarpentryLines;';
    EXEC sys.sp_executesql @DropSql;
    PRINT '  Dropped old unique index: ' + @IndexName;
    FETCH NEXT FROM UniqueIndexCursor INTO @IndexName;
END
CLOSE UniqueIndexCursor;
DEALLOCATE UniqueIndexCursor;

-- 3) حذف أي قيد UNIQUE قديم على العمودين نفسيهما
DECLARE @ConstraintName sysname;

DECLARE UniqueConstraintCursor CURSOR LOCAL FAST_FORWARD FOR
SELECT kc.name
FROM sys.key_constraints kc
WHERE kc.parent_object_id = OBJECT_ID(N'dbo.ProductionCarpentryLines')
  AND kc.type = 'UQ'
  AND (SELECT COUNT(*) FROM sys.index_columns ic
       WHERE ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
         AND ic.is_included_column = 0) = 2
  AND EXISTS (SELECT 1 FROM sys.index_columns ic
              JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
                AND ic.is_included_column = 0 AND c.name = N'StageId')
  AND EXISTS (SELECT 1 FROM sys.index_columns ic
              JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
                AND ic.is_included_column = 0 AND c.name = N'ProductId');

OPEN UniqueConstraintCursor;
FETCH NEXT FROM UniqueConstraintCursor INTO @ConstraintName;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @DropSql = N'ALTER TABLE dbo.ProductionCarpentryLines DROP CONSTRAINT ' + QUOTENAME(@ConstraintName) + N';';
    EXEC sys.sp_executesql @DropSql;
    PRINT '  Dropped old unique constraint: ' + @ConstraintName;
    FETCH NEXT FROM UniqueConstraintCursor INTO @ConstraintName;
END
CLOSE UniqueConstraintCursor;
DEALLOCATE UniqueConstraintCursor;

-- 4) الفهرس الفريد الجديد على (StageId, ProductId, TypeCode)
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_ProductionCarpentryLines_Stage_Product_Type'
                 AND object_id = OBJECT_ID(N'dbo.ProductionCarpentryLines'))
BEGIN
    CREATE UNIQUE INDEX UX_ProductionCarpentryLines_Stage_Product_Type
        ON dbo.ProductionCarpentryLines (StageId, ProductId, TypeCode);
    PRINT '  UX_ProductionCarpentryLines_Stage_Product_Type: created';
END
ELSE
    PRINT '  UX_ProductionCarpentryLines_Stage_Product_Type: already exists';

PRINT 'CarpentryLineComponents: done';
