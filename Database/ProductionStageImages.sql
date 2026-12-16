-- ============================================================
-- ProductionStageImages.sql — إرفاق صورة المرحلة
-- صور النجارة وصور المنتج النهائي عند التغليف، لكل مكوّن أو قطعة
-- داخل المنتج، ومسؤول المرحلة هو من يرفعها.
-- سكربت إضافة فقط وآمن التكرار (يفحص قبل كل خطوة)، يُشغَّل مرة
-- واحدة على قاعدة البيانات قبل تطبيق الباتش — المشروع بلا Migrations.
-- لا يحذف ولا يعدّل أي بيانات قائمة.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'ProductionStageImages: start';

-- ١) صور المراحل
IF OBJECT_ID(N'dbo.ProductionStageImages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductionStageImages
    (
        ImageId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductionStageImages PRIMARY KEY,
        StageId INT NOT NULL,
        ImageKind NVARCHAR(20) NOT NULL,
        ProductId INT NOT NULL,
        ProductName NVARCHAR(200) NOT NULL,
        ComponentId INT NULL,
        ComponentName NVARCHAR(200) NOT NULL,
        FileName NVARCHAR(200) NOT NULL,
        OriginalFileName NVARCHAR(300) NOT NULL,
        FileSize BIGINT NOT NULL,
        MimeType NVARCHAR(100) NOT NULL,
        UploadedBy NVARCHAR(100) NOT NULL,
        UploadedAt DATETIME NOT NULL CONSTRAINT DF_ProductionStageImages_UploadedAt DEFAULT (GETDATE()),
        CONSTRAINT FK_ProductionStageImages_Stages
            FOREIGN KEY (StageId) REFERENCES dbo.ProductionStages (StageId)
    );
    PRINT '  ProductionStageImages: created';
END
ELSE
    PRINT '  ProductionStageImages: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductionStageImages_Stage' AND object_id = OBJECT_ID(N'dbo.ProductionStageImages'))
    CREATE INDEX IX_ProductionStageImages_Stage ON dbo.ProductionStageImages (StageId, ImageKind);
GO

-- ٢) سجل إشعارات صور المرحلة (التحصيل/التسليم مرة واحدة لكل مرحلة)
IF OBJECT_ID(N'dbo.ProductionStageImageNotices', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductionStageImageNotices
    (
        NoticeId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductionStageImageNotices PRIMARY KEY,
        StageId INT NOT NULL,
        NoticeKind NVARCHAR(20) NOT NULL,
        SentAt DATETIME NOT NULL CONSTRAINT DF_ProductionStageImageNotices_SentAt DEFAULT (GETDATE()),
        SentBy NVARCHAR(100) NOT NULL,
        CONSTRAINT FK_ProductionStageImageNotices_Stages
            FOREIGN KEY (StageId) REFERENCES dbo.ProductionStages (StageId)
    );
    PRINT '  ProductionStageImageNotices: created';
END
ELSE
    PRINT '  ProductionStageImageNotices: already exists';
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ProductionStageImageNotices_StageKind' AND object_id = OBJECT_ID(N'dbo.ProductionStageImageNotices'))
    CREATE UNIQUE INDEX UX_ProductionStageImageNotices_StageKind ON dbo.ProductionStageImageNotices (StageId, NoticeKind);
GO

-- ٣) مسؤول الجودة الافتراضي لكل مرحلة في كتالوج «إدارة المراحل»:
--    تنزل المرحلة بمسؤول جودتها كما تنزل بمسؤولها الافتراضي.
IF OBJECT_ID(N'dbo.ProductionStageNames', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.ProductionStageNames', N'DefaultQualityEmployeeId') IS NULL
BEGIN
    ALTER TABLE dbo.ProductionStageNames ADD DefaultQualityEmployeeId INT NULL;
    PRINT '  ProductionStageNames.DefaultQualityEmployeeId: added';
END
ELSE
    PRINT '  ProductionStageNames.DefaultQualityEmployeeId: already exists or catalog missing';
GO

PRINT 'ProductionStageImages: done';
