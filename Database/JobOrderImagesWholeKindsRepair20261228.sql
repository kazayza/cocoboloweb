-- إصلاح قيد صور الجوب أوردر (2026-12-28):
-- القيد الحي القديم كان يسمح بصور المنتج Main/Gallery فقط، ويرفض
-- Model3D عند اعتماد صورة الكتالوج صورةً 3D للمنتج.
-- توسيع فقط وآمن التكرار: لا يغيّر أي صف قائم. WITH NOCHECK يمنع
-- الصفوف القديمة بأنواع وسيطة من منع إنشاء القيد، والقاعدة الجديدة
-- تُفرض على كل كتابة جديدة.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.JobOrderImages', N'U') IS NOT NULL
BEGIN
    BEGIN TRANSACTION;

    IF EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = N'CK_JobOrderImages_Kind'
                 AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')
                 AND (definition NOT LIKE N'%Model3D%'
                      OR definition NOT LIKE N'%Gallery%'
                      OR definition NOT LIKE N'%Reference%'
                      OR definition NOT LIKE N'%Final%'))
        ALTER TABLE dbo.JobOrderImages DROP CONSTRAINT CK_JobOrderImages_Kind;

    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
                   WHERE name = N'CK_JobOrderImages_Kind'
                     AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages'))
        ALTER TABLE dbo.JobOrderImages WITH NOCHECK
            ADD CONSTRAINT CK_JobOrderImages_Kind
            CHECK (ImageKind IN (N'Main', N'Gallery', N'Reference', N'Model3D',
                                 N'Drawing', N'Manufacturing', N'Final',
                                 N'Component', N'Detail', N'DetailComponent', N'Extra'));

    IF EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = N'CK_JobOrderImages_WholeKinds'
                 AND parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')
                 AND (definition NOT LIKE N'%Model3D%'
                      OR definition NOT LIKE N'%Reference%'
                      OR definition NOT LIKE N'%Drawing%'
                      OR definition NOT LIKE N'%Manufacturing%'
                      OR definition NOT LIKE N'%Final%'))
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

    COMMIT TRANSACTION;
    PRINT 'JobOrderImages WholeKinds: Model3D whole-product repair ready';
END
ELSE
    PRINT 'JobOrderImages: missing';
GO

SELECT name, definition, is_not_trusted
FROM sys.check_constraints
WHERE parent_object_id = OBJECT_ID(N'dbo.JobOrderImages')
  AND name IN (N'CK_JobOrderImages_Kind', N'CK_JobOrderImages_WholeKinds');
GO
