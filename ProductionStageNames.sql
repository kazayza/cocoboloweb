-- ============================================================
-- ProductionStageNames.sql — قائمة أسماء المراحل التي يديرها صاحب النظام
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل كل خطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
-- 1) جدول قائمة الأسماء (اسم واحد لا يتكرر).
-- 2) تعبئة أولية بالأسماء الموجودة فعليًا في المراحل المسجلة،
--    مع استبعاد مرحلة النجارة (تُضاف من زرها الخاص، وليست من القائمة).
-- حذف اسم أو تعديله من القائمة لا يمس المراحل المسجلة: كل مرحلة
-- تحتفظ بنص اسمها كما سُجّل عليها.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'ProductionStageNames: start';

-- 1) جدول قائمة الأسماء
IF OBJECT_ID(N'dbo.ProductionStageNames', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductionStageNames
    (
        Id INT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_ProductionStageNames PRIMARY KEY,
        Name NVARCHAR(120) NOT NULL,
        CreatedAt DATETIME2 NOT NULL
            CONSTRAINT DF_ProductionStageNames_CreatedAt DEFAULT (GETDATE())
    );
    PRINT '  ProductionStageNames: created';
END
ELSE
    PRINT '  ProductionStageNames: already exists';

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_ProductionStageNames_Name'
                 AND object_id = OBJECT_ID(N'dbo.ProductionStageNames'))
BEGIN
    CREATE UNIQUE INDEX UX_ProductionStageNames_Name
        ON dbo.ProductionStageNames (Name);
    PRINT '  UX_ProductionStageNames_Name: created';
END
ELSE
    PRINT '  UX_ProductionStageNames_Name: already exists';

-- 2) التعبئة الأولية من أسماء المراحل الحالية (دون النجارة)
IF OBJECT_ID(N'dbo.ProductionStages', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.ProductionStageNames (Name)
    SELECT DISTINCT LTRIM(RTRIM(s.StageName))
    FROM dbo.ProductionStages s
    WHERE NULLIF(LTRIM(RTRIM(s.StageName)), N'') IS NOT NULL
      AND ISNULL(s.StageKind, N'') <> N'Carpentry'
      AND LTRIM(RTRIM(s.StageName)) <> N'نجارة'
      AND NOT EXISTS (SELECT 1 FROM dbo.ProductionStageNames n
                      WHERE n.Name = LTRIM(RTRIM(s.StageName)));
    PRINT '  ProductionStageNames: seeded from existing stage names';
END
ELSE
    PRINT '  ProductionStages not found: seed skipped';

PRINT 'ProductionStageNames: done';
