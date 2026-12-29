-- أجهزة البصمة وربط كود الجهاز بالموظف (تكرار الكود بين الفروع)
-- يُشغّل مرة واحدة قبل نشر النسخة. آمن عند إعادة التشغيل. لا يحذف ولا يعدل بيانات قائمة.
SET NOCOUNT ON;
GO
IF OBJECT_ID(N'dbo.BiometricDevices', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BiometricDevices
    (
        DeviceID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_BiometricDevices PRIMARY KEY,
        DeviceName NVARCHAR(100) NOT NULL,
        BranchID INT NULL,
        IsActive BIT NOT NULL CONSTRAINT DF_BiometricDevices_IsActive DEFAULT (1),
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_BiometricDevices_CreatedAt DEFAULT (GETDATE()),
        CreatedBy NVARCHAR(100) NULL
    );
END
GO
IF OBJECT_ID(N'dbo.EmployeeBiometricCodes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmployeeBiometricCodes
    (
        ID INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_EmployeeBiometricCodes PRIMARY KEY,
        DeviceID INT NOT NULL,
        DeviceBiometricCode INT NOT NULL,
        EmployeeID INT NOT NULL,
        IsActive BIT NOT NULL CONSTRAINT DF_EmployeeBiometricCodes_IsActive DEFAULT (1),
        CreatedAt DATETIME NOT NULL CONSTRAINT DF_EmployeeBiometricCodes_CreatedAt DEFAULT (GETDATE()),
        CreatedBy NVARCHAR(100) NULL
    );
END
GO
IF COL_LENGTH('dbo.BiometricLog', 'DeviceID') IS NULL
    ALTER TABLE dbo.BiometricLog ADD DeviceID INT NULL;
IF COL_LENGTH('dbo.BiometricLog', 'DeviceBiometricCode') IS NULL
    ALTER TABLE dbo.BiometricLog ADD DeviceBiometricCode INT NULL;
IF COL_LENGTH('dbo.BiometricLog', 'EmployeeID') IS NULL
    ALTER TABLE dbo.BiometricLog ADD EmployeeID INT NULL;
IF COL_LENGTH('dbo.BiometricLog', 'BranchID') IS NULL
    ALTER TABLE dbo.BiometricLog ADD BranchID INT NULL;
IF COL_LENGTH('dbo.BiometricLog', 'SourceFile') IS NULL
    ALTER TABLE dbo.BiometricLog ADD SourceFile NVARCHAR(260) NULL;
IF COL_LENGTH('dbo.BiometricLog', 'ImportedBy') IS NULL
    ALTER TABLE dbo.BiometricLog ADD ImportedBy NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.BiometricLog', 'ImportedAt') IS NULL
    ALTER TABLE dbo.BiometricLog ADD ImportedAt DATETIME NULL;
IF COL_LENGTH('dbo.BiometricLog', 'ImportStatus') IS NULL
    ALTER TABLE dbo.BiometricLog ADD ImportStatus NVARCHAR(30) NULL;
IF COL_LENGTH('dbo.BiometricLog', 'ImportError') IS NULL
    ALTER TABLE dbo.BiometricLog ADD ImportError NVARCHAR(500) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricDevices_Branches')
    ALTER TABLE dbo.BiometricDevices ADD CONSTRAINT FK_BiometricDevices_Branches
        FOREIGN KEY (BranchID) REFERENCES dbo.Branches(BranchID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_EmployeeBiometricCodes_Devices')
    ALTER TABLE dbo.EmployeeBiometricCodes ADD CONSTRAINT FK_EmployeeBiometricCodes_Devices
        FOREIGN KEY (DeviceID) REFERENCES dbo.BiometricDevices(DeviceID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_EmployeeBiometricCodes_Employees')
    ALTER TABLE dbo.EmployeeBiometricCodes ADD CONSTRAINT FK_EmployeeBiometricCodes_Employees
        FOREIGN KEY (EmployeeID) REFERENCES dbo.Employees(EmployeeID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Devices')
    ALTER TABLE dbo.BiometricLog ADD CONSTRAINT FK_BiometricLog_Devices
        FOREIGN KEY (DeviceID) REFERENCES dbo.BiometricDevices(DeviceID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Employees')
    ALTER TABLE dbo.BiometricLog ADD CONSTRAINT FK_BiometricLog_Employees
        FOREIGN KEY (EmployeeID) REFERENCES dbo.Employees(EmployeeID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Branches')
    ALTER TABLE dbo.BiometricLog ADD CONSTRAINT FK_BiometricLog_Branches
        FOREIGN KEY (BranchID) REFERENCES dbo.Branches(BranchID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_EmployeeBiometricCodes_Device_Code'
               AND object_id = OBJECT_ID(N'dbo.EmployeeBiometricCodes'))
    CREATE UNIQUE INDEX UX_EmployeeBiometricCodes_Device_Code
        ON dbo.EmployeeBiometricCodes(DeviceID, DeviceBiometricCode) WHERE IsActive = 1;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_BiometricLog_Device_Code_DateTime'
               AND object_id = OBJECT_ID(N'dbo.BiometricLog'))
    CREATE UNIQUE INDEX UX_BiometricLog_Device_Code_DateTime
        ON dbo.BiometricLog(DeviceID, DeviceBiometricCode, LogDate, LogTime) WHERE DeviceID IS NOT NULL;
GO
SELECT CASE WHEN OBJECT_ID(N'dbo.BiometricDevices', N'U') IS NOT NULL
             AND OBJECT_ID(N'dbo.EmployeeBiometricCodes', N'U') IS NOT NULL
             AND COL_LENGTH('dbo.BiometricLog', 'DeviceID') IS NOT NULL
            THEN 'Biometric devices: OK' ELSE 'Biometric devices: MISSING' END AS Result;
GO
-- تقرير فقط: كود بصمة داخلي مكرر بين موظفين يخلط الحضور لأن جدول
-- الحضور مفتاحه الكود وحده. أي صف يظهر هنا يجب تصحيحه قبل المعالجة.
SELECT BioEmployeeID, COUNT(*) AS EmployeeCount
FROM dbo.Employees
WHERE BioEmployeeID IS NOT NULL
GROUP BY BioEmployeeID
HAVING COUNT(*) > 1;
GO
