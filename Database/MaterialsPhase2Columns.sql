-- ============================================================
-- MaterialsPhase2Columns.sql — أعمدة ربط الخامات المرمّزة (تجهيز المرحلة الثانية)
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل كل خطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
-- 1) ProductionPlanMaterialRequests.MaterialId: الخامة المرمّزة في
--    كتالوج الخامات المرتبطة بطلب الخامة المتوقعة (اختياري).
--    يُملأ تلقائيًا عند التوليد من المواصفات عند تطابق اسم الخامة
--    تطابقًا وحيدًا مع خامة نشطة في الكتالوج، ويبقى فارغًا على
--    الصفوف اليدوية وما لا تطابق له.
-- 2) ProductionMaterialIssues.MaterialId: الخامة المرمّزة المصروفة
--    (اختياري) — تجهيز لصرف المرحلة الثانية من المخزن.
-- 3) ProductionMaterialIssues.WarehouseId: مخزن الخامات الذي
--    صُرفت منه الخامة (اختياري) — تجهيز للمرحلة الثانية.
-- الأعمدة الثلاثة بلا قيود مفاتيح خارجية (أعمدة عادية مقصودة)،
-- والصفوف القائمة لا تتأثر: تبقى الأعمدة فارغة عليها.
-- يُشغَّل قبل نشر الكود الجديد.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'MaterialsPhase2Columns: start';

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

PRINT 'MaterialsPhase2Columns: done';
