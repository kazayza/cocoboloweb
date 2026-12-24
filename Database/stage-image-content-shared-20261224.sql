-- محتوى صور المراحل في قاعدة البيانات المشتركة بين الويب والموبايل.
-- إضافة فقط وآمن التكرار. يُشغَّل قبل نشر باتشي الويب والواجهة.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
IF OBJECT_ID(N'dbo.ProductionStageImages', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.ProductionStageImages', N'ImageContent') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionStageImages ADD ImageContent VARBINARY(MAX) NULL;
    PRINT 'ProductionStageImages.ImageContent: added';
END
ELSE
    PRINT 'ProductionStageImages.ImageContent: already exists or table missing';
GO
