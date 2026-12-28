-- تصنيف صور الجوب أوردر بتصنيف الكتالوج نفسه (قرار المالك 2026-12-26):
-- للمنتج صورة 3D (Model3D) مطلوبة وصور معرض إضافية (Gallery) اختيارية،
-- ولكل قطعة رسم 2D (Drawing) وتصميم مصنع (Manufacturing) مطلوبان وصورة
-- نهائية (Final) اختيارية. النوعان الوسيطان Main/Reference يبقيان مقبولين
-- للقراءة: Main هي صورة 3D، وReference صورة معرض.
-- إضافة فقط وآمن التكرار: لا يعدّل أي صف قائم ولا يمس كتالوج المنتجات.
-- يُشغَّل مرة واحدة بعد Database/JobOrderEngineerTasks20261225.sql وقبل
-- نشر نسخة الويب الجديدة؛ قبل تشغيله تُعرض الصور ولا تُكتب الأنواع الجديدة.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID(N'dbo.JobOrderImages', N'U') IS NULL
BEGIN
    PRINT 'JobOrderImages: missing - run Database/JobOrderEngineerTasks20261225.sql first';
END
ELSE
BEGIN
    -- قيد الأنواع: الجديد مع إبقاء القديم للقراءة والتوافق.
    IF EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = N'CK_JobOrderImages_Kind'
                 AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')
                 AND (definition NOT LIKE N'%Main%' OR definition NOT LIKE N'%Model3D%'
                      OR definition NOT LIKE N'%Gallery%' OR definition NOT LIKE N'%Final%'))
        ALTER TABLE dbo.JobOrderImages DROP CONSTRAINT CK_JobOrderImages_Kind;

    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
                   WHERE name = N'CK_JobOrderImages_Kind'
                     AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages'))
        ALTER TABLE dbo.JobOrderImages
            ADD CONSTRAINT CK_JobOrderImages_Kind
            CHECK (ImageKind IN (N'Main', N'Gallery', N'Drawing', N'Manufacturing', N'Final',
                                 N'Model3D', N'Reference'));

    -- صور المنتج بالكامل (رئيسية/معرض) بلا قطعة؛ صور القطعة قد تكون
    -- للمنتج بالكامل إن لم تكن له مكونات.
    IF EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = N'CK_JobOrderImages_WholeKinds'
                 AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')
                 AND (definition NOT LIKE N'%Main%' OR definition NOT LIKE N'%Model3D%'
                      OR definition NOT LIKE N'%Reference%' OR definition NOT LIKE N'%Drawing%'
                      OR definition NOT LIKE N'%Manufacturing%' OR definition NOT LIKE N'%Final%'))
        ALTER TABLE dbo.JobOrderImages DROP CONSTRAINT CK_JobOrderImages_WholeKinds;

    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
                   WHERE name = N'CK_JobOrderImages_WholeKinds'
                     AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages'))
        ALTER TABLE dbo.JobOrderImages WITH NOCHECK
            ADD CONSTRAINT CK_JobOrderImages_WholeKinds
            CHECK ((ComponentId IS NULL AND ImageKind IN
                        (N'Main', N'Gallery', N'Reference', N'Model3D',
                         N'Drawing', N'Manufacturing', N'Final'))
                   OR (ComponentId IS NOT NULL AND ImageKind IN
                        (N'Drawing', N'Manufacturing', N'Final')));

    -- نسخة حيّة واحدة لكل خانة، عدا صور المعرض فهي متعددة بطبيعتها.
    IF EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_JobOrderImages_ActiveWhole'
                 AND object_id = OBJECT_ID(N'dbo.JobOrderImages')
                 AND (filter_definition IS NULL OR filter_definition NOT LIKE N'%Gallery%'))
        DROP INDEX UX_JobOrderImages_ActiveWhole ON dbo.JobOrderImages;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE name = N'UX_JobOrderImages_ActiveWhole'
                     AND object_id = OBJECT_ID(N'dbo.JobOrderImages'))
        CREATE UNIQUE INDEX UX_JobOrderImages_ActiveWhole
            ON dbo.JobOrderImages (TransactionId, DetailId, ImageKind)
            WHERE ComponentId IS NULL AND Status <> N'Superseded'
              AND ImageKind NOT IN (N'Gallery', N'Reference');

    IF EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_JobOrderImages_ActiveComponent'
                 AND object_id = OBJECT_ID(N'dbo.JobOrderImages')
                 AND (filter_definition IS NULL OR filter_definition NOT LIKE N'%Gallery%'))
        DROP INDEX UX_JobOrderImages_ActiveComponent ON dbo.JobOrderImages;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE name = N'UX_JobOrderImages_ActiveComponent'
                     AND object_id = OBJECT_ID(N'dbo.JobOrderImages'))
        CREATE UNIQUE INDEX UX_JobOrderImages_ActiveComponent
            ON dbo.JobOrderImages (TransactionId, DetailId, ComponentId, ImageKind)
            WHERE ComponentId IS NOT NULL AND Status <> N'Superseded'
              AND ImageKind NOT IN (N'Gallery', N'Reference');

    PRINT 'JobOrderImages kinds: Model3D/Gallery/Drawing/Manufacturing/Final ready';
END
GO

SELECT name, definition
FROM sys.check_constraints
WHERE parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')
  AND name IN (N'CK_JobOrderImages_Kind', N'CK_JobOrderImages_WholeKinds');
GO
