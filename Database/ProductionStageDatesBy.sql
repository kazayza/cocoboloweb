-- ============================================================
-- ProductionStageDatesBy.sql — نسبة تحديد مدة المرحلة ومواعيدها إلى فاعلها
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل كل خطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
-- 1) DatesSetBy: اسم من حدّد مدة المرحلة ومواعيدها آخر مرة
--    (مسؤول المرحلة نفسه أو من حدّدها بالنيابة عنه).
-- 2) DatesSetAt: وقت آخر تحديد للمدة والمواعيد.
-- الصفوف القائمة لا تتأثر: يبقى العمودان فارغين عليها حتى
-- يُعاد تحديد مواعيدها من شاشة الخطة.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'ProductionStageDatesBy: start';

IF COL_LENGTH(N'dbo.ProductionStages', N'DatesSetBy') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionStages ADD DatesSetBy NVARCHAR(100) NULL;
    PRINT '  DatesSetBy: added';
END
ELSE
    PRINT '  DatesSetBy: already exists';

IF COL_LENGTH(N'dbo.ProductionStages', N'DatesSetAt') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionStages ADD DatesSetAt DATETIME NULL;
    PRINT '  DatesSetAt: added';
END
ELSE
    PRINT '  DatesSetAt: already exists';

PRINT 'ProductionStageDatesBy: done';
