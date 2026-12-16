-- إصلاح مراجعة التنفيذ للعميل متعدد الفواتير.
-- السبب: جدول JobOrderReviewStates أُنشئ أصلًا بحالة واحدة لكل عميل
-- (قيد فريد أو مفتاح أساسي على PartyId وحده). بعد نقل المراجعة إلى مستوى
-- الفاتورة، فتح عميل له فاتورة ثانية يحاول إدخال حالة ثانية لنفس العميل
-- فيرفضها القيد وينهار فتح الجوب أوردر.
-- هذا السكربت: يزيل أي قيد فريد على PartyId وحده، ويضيف قيدًا فريدًا
-- على (PartyId, TransactionId). إضافي وآمن التكرار، بلا حذف أي بيانات.
-- شغّله مرة واحدة على قاعدة البيانات قبل أو بعد نشر الكود الجديد.

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.JobOrderReviewStates', N'U') IS NULL
BEGIN
    PRINT N'جدول JobOrderReviewStates غير موجود؛ لا شيء يُصلح.';
    RETURN;
END

IF COL_LENGTH(N'dbo.JobOrderReviewStates', N'TransactionId') IS NULL
    ALTER TABLE dbo.JobOrderReviewStates ADD TransactionId INT NULL;
GO

IF OBJECT_ID(N'dbo.JobOrderReviews', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.JobOrderReviews', N'TransactionId') IS NULL
    ALTER TABLE dbo.JobOrderReviews ADD TransactionId INT NULL;
GO

BEGIN TRANSACTION;

DECLARE @sql NVARCHAR(MAX);
DECLARE @name SYSNAME;

-- ١) إزالة القيود الفريدة (غير المفتاح الأساسي) التي مفتاحها PartyId وحده.
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT i.name
    FROM sys.indexes i
    WHERE i.object_id = OBJECT_ID(N'dbo.JobOrderReviewStates')
      AND i.is_unique = 1
      AND i.is_primary_key = 0
      AND i.is_unique_constraint = 1
      AND (SELECT COUNT(*) FROM sys.index_columns ic
           WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) = 1
      AND EXISTS (SELECT 1 FROM sys.index_columns ic
                  JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                  WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                    AND ic.key_ordinal = 1 AND c.name = N'PartyId');
OPEN cur;
FETCH NEXT FROM cur INTO @name;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'ALTER TABLE dbo.JobOrderReviewStates DROP CONSTRAINT ' + QUOTENAME(@name) + N';';
    PRINT N'إزالة قيد فريد قديم على PartyId وحده: ' + @name;
    EXEC sys.sp_executesql @sql;
    FETCH NEXT FROM cur INTO @name;
END
CLOSE cur; DEALLOCATE cur;

-- ٢) إزالة الفهارس الفريدة العادية التي مفتاحها PartyId وحده.
DECLARE cur2 CURSOR LOCAL FAST_FORWARD FOR
    SELECT i.name
    FROM sys.indexes i
    WHERE i.object_id = OBJECT_ID(N'dbo.JobOrderReviewStates')
      AND i.is_unique = 1
      AND i.is_primary_key = 0
      AND i.is_unique_constraint = 0
      AND (SELECT COUNT(*) FROM sys.index_columns ic
           WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) = 1
      AND EXISTS (SELECT 1 FROM sys.index_columns ic
                  JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                  WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                    AND ic.key_ordinal = 1 AND c.name = N'PartyId');
OPEN cur2;
FETCH NEXT FROM cur2 INTO @name;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'DROP INDEX ' + QUOTENAME(@name) + N' ON dbo.JobOrderReviewStates;';
    PRINT N'إزالة فهرس فريد قديم على PartyId وحده: ' + @name;
    EXEC sys.sp_executesql @sql;
    FETCH NEXT FROM cur2 INTO @name;
END
CLOSE cur2; DEALLOCATE cur2;

-- ٣) إن كان المفتاح الأساسي نفسه على PartyId وحده: استبداله بعمود هوية.
DECLARE @pkName SYSNAME = NULL;
SELECT @pkName = i.name
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.JobOrderReviewStates')
  AND i.is_primary_key = 1
  AND (SELECT COUNT(*) FROM sys.index_columns ic
       WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) = 1
  AND EXISTS (SELECT 1 FROM sys.index_columns ic
              JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                AND ic.key_ordinal = 1 AND c.name = N'PartyId');

IF @pkName IS NOT NULL
BEGIN
    -- إزالة أي مفاتيح خارجية تشير إلى هذا الجدول قبل إسقاط المفتاح.
    DECLARE cur3 CURSOR LOCAL FAST_FORWARD FOR
        SELECT fk.name, OBJECT_SCHEMA_NAME(fk.parent_object_id) + N'.' + OBJECT_NAME(fk.parent_object_id)
        FROM sys.foreign_keys fk
        WHERE fk.referenced_object_id = OBJECT_ID(N'dbo.JobOrderReviewStates');
    DECLARE @fkTable SYSNAME;
    OPEN cur3;
    FETCH NEXT FROM cur3 INTO @name, @fkTable;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'ALTER TABLE ' + @fkTable + N' DROP CONSTRAINT ' + QUOTENAME(@name) + N';';
        PRINT N'إزالة مفتاح خارجي مشير لجدول الحالات: ' + @name;
        EXEC sys.sp_executesql @sql;
        FETCH NEXT FROM cur3 INTO @name, @fkTable;
    END
    CLOSE cur3; DEALLOCATE cur3;

    SET @sql = N'ALTER TABLE dbo.JobOrderReviewStates DROP CONSTRAINT ' + QUOTENAME(@pkName) + N';';
    PRINT N'إزالة المفتاح الأساسي القديم على PartyId وحده: ' + @pkName;
    EXEC sys.sp_executesql @sql;

    IF COL_LENGTH(N'dbo.JobOrderReviewStates', N'ReviewStateId') IS NULL
        ALTER TABLE dbo.JobOrderReviewStates ADD ReviewStateId INT IDENTITY(1,1) NOT NULL;

    ALTER TABLE dbo.JobOrderReviewStates
        ADD CONSTRAINT PK_JobOrderReviewStates PRIMARY KEY (ReviewStateId);
    PRINT N'أُضيف مفتاح أساسي جديد ReviewStateId.';
END

-- ٤) قيد فريد صحيح: حالة واحدة لكل (عميل، فاتورة)، وحالة قديمة واحدة بلا فاتورة.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_JobOrderReviewStates_Party_Invoice'
                 AND object_id = OBJECT_ID(N'dbo.JobOrderReviewStates'))
    CREATE UNIQUE INDEX UX_JobOrderReviewStates_Party_Invoice
        ON dbo.JobOrderReviewStates (PartyId, TransactionId)
        WHERE TransactionId IS NOT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_JobOrderReviewStates_Party_Legacy'
                 AND object_id = OBJECT_ID(N'dbo.JobOrderReviewStates'))
    CREATE UNIQUE INDEX UX_JobOrderReviewStates_Party_Legacy
        ON dbo.JobOrderReviewStates (PartyId)
        WHERE TransactionId IS NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'IX_JobOrderReviewStates_Party_Invoice'
                 AND object_id = OBJECT_ID(N'dbo.JobOrderReviewStates'))
    CREATE INDEX IX_JobOrderReviewStates_Party_Invoice
        ON dbo.JobOrderReviewStates (PartyId, TransactionId);

IF OBJECT_ID(N'dbo.JobOrderReviews', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE name = N'IX_JobOrderReviews_Party_Invoice'
                     AND object_id = OBJECT_ID(N'dbo.JobOrderReviews'))
    CREATE INDEX IX_JobOrderReviews_Party_Invoice
        ON dbo.JobOrderReviews (PartyId, TransactionId);

COMMIT TRANSACTION;

PRINT N'تم: مراجعة كل فاتورة تعمل الآن على حدة للعميل متعدد الفواتير.';
