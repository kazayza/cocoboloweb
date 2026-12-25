-- مهام مهندسي الجوب أوردر (2026-12-25): صور خاصة بكل فاتورة/بند/قطعة
-- (رسم، موديل ثلاثي، تصنيع، مرجع) بنسخ وحالات، وسجل أحداث لها،
-- وصلاحية شاشة frm_EngineerTasks (عرض/تعديل) تُمنح للشخص من شاشة
-- ربط الصلاحيات ولا تُمنح لأي مستخدم تلقائيًا هنا.
-- إضافة فقط وآمن التكرار: لا يعدّل أي جدول قائم ولا يمس كتالوج المنتجات.
-- يُشغَّل مرة واحدة قبل نشر نسخة الويب التي تحتوي JobOrderEngineerTaskService؛
-- بوابة إنهاء المراجعة واعتماد أمر التنفيذ تطلب اكتمال الصور المطلوبة بعده.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF OBJECT_ID(N'dbo.JobOrderImages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.JobOrderImages
    (
        JobOrderImageId INT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_JobOrderImages PRIMARY KEY,
        PartyId INT NOT NULL,
        TransactionId INT NOT NULL,
        DetailId INT NOT NULL,
        ProductId INT NOT NULL,
        -- فارغ = المنتج بالكامل (موديل/مرجع دائمًا، ورسم/تصنيع إن لا مكونات).
        ComponentId INT NULL,
        ImageKind NVARCHAR(20) NOT NULL
            CONSTRAINT CK_JobOrderImages_Kind
            CHECK (ImageKind IN (N'Drawing', N'Model3D', N'Manufacturing', N'Reference')),
        Status NVARCHAR(20) NOT NULL
            CONSTRAINT CK_JobOrderImages_Status
            CHECK (Status IN (N'Ready', N'Approved', N'NotApplicable', N'ExceptionApproved', N'Superseded')),
        VersionNo INT NOT NULL CONSTRAINT DF_JobOrderImages_VersionNo DEFAULT (1),
        -- Upload = رفع مباشر، CatalogProduct/CatalogComponent = تبنّي من الكتالوج،
        -- NotApplicable/Exception = إعفاء بسبب أو استثناء معتمد.
        Source NVARCHAR(30) NOT NULL,
        SourceRefId INT NULL,
        -- لقطة مسار صورة الكتالوج إن لم يكن لها محتوى في قاعدة البيانات.
        SourcePath NVARCHAR(500) NULL,
        FileName NVARCHAR(260) NULL,
        MimeType NVARCHAR(100) NULL,
        ImageContent VARBINARY(MAX) NULL,
        Note NVARCHAR(1000) NULL,
        UploadedBy NVARCHAR(100) NOT NULL,
        UploadedAt DATETIME2 NOT NULL CONSTRAINT DF_JobOrderImages_UploadedAt DEFAULT (GETDATE()),
        ApprovedBy NVARCHAR(100) NULL,
        ApprovedAt DATETIME2 NULL,
        SupersededAt DATETIME2 NULL,
        CONSTRAINT CK_JobOrderImages_WholeKinds
            CHECK (ImageKind NOT IN (N'Model3D', N'Reference') OR ComponentId IS NULL),
        CONSTRAINT CK_JobOrderImages_Content
            CHECK (ImageContent IS NOT NULL OR SourcePath IS NOT NULL
                   OR Status IN (N'NotApplicable', N'ExceptionApproved')),
        CONSTRAINT CK_JobOrderImages_VersionNo CHECK (VersionNo >= 1)
    );
    PRINT 'JobOrderImages: created';
END
ELSE
    PRINT 'JobOrderImages: already exists';
GO

IF OBJECT_ID(N'dbo.JobOrderImageEvents', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.JobOrderImageEvents
    (
        EventId INT IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_JobOrderImageEvents PRIMARY KEY,
        JobOrderImageId INT NULL,
        PartyId INT NOT NULL,
        TransactionId INT NOT NULL,
        DetailId INT NOT NULL,
        ComponentId INT NULL,
        ImageKind NVARCHAR(20) NOT NULL,
        -- Upload / Adopt / NotApplicable / Exception / Approve / Supersede / Freeze / Unfreeze
        Action NVARCHAR(30) NOT NULL,
        FromStatus NVARCHAR(20) NULL,
        ToStatus NVARCHAR(20) NULL,
        Note NVARCHAR(1000) NULL,
        CreatedBy NVARCHAR(100) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_JobOrderImageEvents_CreatedAt DEFAULT (GETDATE())
    );
    PRINT 'JobOrderImageEvents: created';
END
ELSE
    PRINT 'JobOrderImageEvents: already exists';
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JobOrderImages_Slot' AND object_id = OBJECT_ID(N'dbo.JobOrderImages'))
    CREATE INDEX IX_JobOrderImages_Slot
        ON dbo.JobOrderImages (TransactionId, DetailId, ComponentId, ImageKind, Status);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JobOrderImages_Party_Invoice' AND object_id = OBJECT_ID(N'dbo.JobOrderImages'))
    CREATE INDEX IX_JobOrderImages_Party_Invoice
        ON dbo.JobOrderImages (PartyId, TransactionId);
GO

-- نسخة حيّة واحدة فقط لكل خانة: المنتج بالكامل والقطعة على حدة.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_JobOrderImages_ActiveWhole' AND object_id = OBJECT_ID(N'dbo.JobOrderImages'))
    CREATE UNIQUE INDEX UX_JobOrderImages_ActiveWhole
        ON dbo.JobOrderImages (TransactionId, DetailId, ImageKind)
        WHERE ComponentId IS NULL AND Status <> N'Superseded';
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_JobOrderImages_ActiveComponent' AND object_id = OBJECT_ID(N'dbo.JobOrderImages'))
    CREATE UNIQUE INDEX UX_JobOrderImages_ActiveComponent
        ON dbo.JobOrderImages (TransactionId, DetailId, ComponentId, ImageKind)
        WHERE ComponentId IS NOT NULL AND Status <> N'Superseded';
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JobOrderImageEvents_Invoice' AND object_id = OBJECT_ID(N'dbo.JobOrderImageEvents'))
    CREATE INDEX IX_JobOrderImageEvents_Invoice
        ON dbo.JobOrderImageEvents (TransactionId, CreatedAt);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JobOrderImageEvents_Image' AND object_id = OBJECT_ID(N'dbo.JobOrderImageEvents'))
    CREATE INDEX IX_JobOrderImageEvents_Image
        ON dbo.JobOrderImageEvents (JobOrderImageId);
GO

-- صلاحية الشاشة: عرض/تعديل تُعلَّم للشخص من شاشة ربط الصلاحيات،
-- وتسري بعد إعادة الدخول. لا منح تلقائيًا لأي مستخدم أو دور.
IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE FormName = N'frm_EngineerTasks')
    INSERT INTO dbo.Permissions (PermissionName, Description, Category, FormName, CreatedBy)
    VALUES (N'مهام مهندسي الجوب أوردر',
            N'عرض مهام مهندسي التنفيذ والتصميم وصور الجوب أوردر؛ التعديل بالإسناد أو الإدارة فقط، ولا أسعار',
            N'Forms', N'frm_EngineerTasks', N'system');
GO

SELECT PermissionID, PermissionName, FormName, Category
FROM dbo.Permissions
WHERE FormName = N'frm_EngineerTasks';
GO
