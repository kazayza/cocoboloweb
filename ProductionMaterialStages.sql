-- ============================================================
-- ProductionMaterialStages.sql — ربط طلبات الخامات المتوقعة بالمراحل ومصدر التوليد
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل كل خطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
-- 1) StageId: المرحلة المرتبطة بطلب الخامة (اختياري، بلا قيم افتراضية).
-- 2) SourceKey: مفتاح مصدر التوليد التلقائي من مواصفات المنتجات
--    ومكوّناتها (اختياري)، ويمنع تكرار التوليد عند إعادة التشغيل.
-- الصفوف اليدوية القائمة لا تتأثر: يبقى العمودان فارغين عليها.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'ProductionMaterialStages: start';

IF COL_LENGTH(N'dbo.ProductionPlanMaterialRequests', N'StageId') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionPlanMaterialRequests ADD StageId INT NULL;
    PRINT '  StageId: added';
END
ELSE
    PRINT '  StageId: already exists';

IF COL_LENGTH(N'dbo.ProductionPlanMaterialRequests', N'SourceKey') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionPlanMaterialRequests ADD SourceKey NVARCHAR(200) NULL;
    PRINT '  SourceKey: added';
END
ELSE
    PRINT '  SourceKey: already exists';

PRINT 'ProductionMaterialStages: done';
