-- «ما الجديد والمناسبات» 2027-01-01
-- اختياري: التطبيق ينشئ الجدولين وصلاحية الإدارة تلقائيًا بأمان عند أول
-- استخدام إن غابت، فلا حاجة لتشغيله قبل النشر. إن شغّلته فهو إضافة فقط
-- وآمن للتكرار: لا يحذف ولا يعدّل أي بيانات قائمة، ولا يمنح الصلاحية لأحد.
SET NOCOUNT ON;

IF OBJECT_ID(N'dbo.Announcements', N'U') IS NULL
CREATE TABLE dbo.Announcements (
    AnnouncementID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Announcements PRIMARY KEY,
    Kind NVARCHAR(20) NOT NULL CONSTRAINT DF_Announcements_Kind DEFAULT N'WhatsNew',
    OccasionType NVARCHAR(30) NULL,
    Title NVARCHAR(200) NOT NULL,
    Body NVARCHAR(1000) NULL,
    Benefit1 NVARCHAR(300) NULL,
    Benefit2 NVARCHAR(300) NULL,
    TargetUrl NVARCHAR(300) NULL,
    TargetFormName NVARCHAR(100) NULL,
    AudienceType NVARCHAR(20) NOT NULL CONSTRAINT DF_Announcements_Audience DEFAULT N'All',
    AudienceValue NVARCHAR(100) NULL,
    StartDate DATETIME2 NOT NULL,
    EndDate DATETIME2 NULL,
    DurationDays INT NULL,
    IsActive BIT NOT NULL CONSTRAINT DF_Announcements_Active DEFAULT 1,
    CreatedBy NVARCHAR(100) NULL,
    CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Announcements_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt DATETIME2 NULL
);

IF OBJECT_ID(N'dbo.AnnouncementViews', N'U') IS NULL
CREATE TABLE dbo.AnnouncementViews (
    AnnouncementViewID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AnnouncementViews PRIMARY KEY,
    AnnouncementID INT NULL,
    OccasionKey NVARCHAR(60) NULL,
    UserID INT NOT NULL,
    SeenAt DATETIME2 NOT NULL CONSTRAINT DF_AnnouncementViews_SeenAt DEFAULT SYSDATETIME(),
    OpenedAt DATETIME2 NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AnnouncementViews_User' AND object_id = OBJECT_ID(N'dbo.AnnouncementViews'))
CREATE INDEX IX_AnnouncementViews_User ON dbo.AnnouncementViews (UserID, AnnouncementID);

IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE FormName = N'frm_Announcements')
INSERT INTO dbo.Permissions (PermissionName, Description, Category, FormName, CreatedBy, CreatedAt)
VALUES (N'ما الجديد والمناسبات', N'إدارة إعلانات ما الجديد وتهنئات المناسبات وعيد ميلاد الموظف', N'Forms', N'frm_Announcements', N'system', SYSDATETIME());
