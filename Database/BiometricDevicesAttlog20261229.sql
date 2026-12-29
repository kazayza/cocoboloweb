-- استيراد attlog.dat بالفرع + كود البصمة داخل الفرع
-- اختياري: التطبيق يضيف الأعمدة الناقصة تلقائيًا عند أول استخدام.
-- آمن عند إعادة التشغيل إن شُغّل يدويًا.
-- لا يحذف ولا يعدل بيانات قائمة. جداول الجهاز القديمة إن وُجدت تبقى دون استخدام.
SET NOCOUNT ON;
GO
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
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Employees')
    ALTER TABLE dbo.BiometricLog ADD CONSTRAINT FK_BiometricLog_Employees
        FOREIGN KEY (EmployeeID) REFERENCES dbo.Employees(EmployeeID);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Branches')
    ALTER TABLE dbo.BiometricLog ADD CONSTRAINT FK_BiometricLog_Branches
        FOREIGN KEY (BranchID) REFERENCES dbo.Branches(BranchID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_BiometricLog_Branch_Code_DateTime'
               AND object_id = OBJECT_ID(N'dbo.BiometricLog'))
    CREATE UNIQUE INDEX UX_BiometricLog_Branch_Code_DateTime
        ON dbo.BiometricLog(BranchID, DeviceBiometricCode, LogDate, LogTime)
        WHERE BranchID IS NOT NULL AND DeviceBiometricCode IS NOT NULL;
GO
SELECT CASE WHEN COL_LENGTH('dbo.BiometricLog', 'BranchID') IS NOT NULL
             AND COL_LENGTH('dbo.BiometricLog', 'EmployeeID') IS NOT NULL
             AND COL_LENGTH('dbo.BiometricLog', 'DeviceBiometricCode') IS NOT NULL
            THEN 'Biometric branch import: OK' ELSE 'Biometric branch import: MISSING' END AS Result;
GO
-- تقرير فقط: كود مكرر داخل نفس الفرع يحتاج تصحيحًا.
-- تكرار الكود نفسه بين فروع مختلفة مسموح ولا يظهر هنا.
SELECT BranchID, BioEmployeeID, COUNT(*) AS EmployeeCount
FROM dbo.Employees
WHERE BioEmployeeID IS NOT NULL
GROUP BY BranchID, BioEmployeeID
HAVING COUNT(*) > 1;
GO
