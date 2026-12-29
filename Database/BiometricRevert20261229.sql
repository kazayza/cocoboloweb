/*
    رجوع البصمة والحضور إلى ما قبل جدولي الجهاز وربط الكود (2026-12-29)

    الترتيب الصحيح:
    1) انشر نسخة الويب التي ألغت استخدام الجدولين والأعمدة الجديدة أولًا.
    2) خذ نسخة احتياطية من قاعدة البيانات.
    3) شغّل هذا السكربت مرة واحدة.

    ماذا يفعل:
    - يحذف سجلات الحضور التي أنشأتها أو حوّلتها المعالجة الجديدة،
      وعلامتها كود داخلي أكبر من 10000000.
    - يعيد بصمات جدول البصمة ذات الكود الداخلي إلى كود البصمة
      الأصلي، ويحذف النسخة المكررة إن وُجدت البصمة الأصلية نفسها.
    - يحذف أعمدة الربط المضافة إلى جدول البصمة.
    - يحذف جدولي EmployeeBiometricCodes وBiometricDevices إن وُجدا.

    لا يحذف بصمات الاستيراد نفسها بعد إعادتها إلى كودها الأصلي،
    ولا يمس الرواتب أو بيانات الموظفين أو سجل التدقيق.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @InternalAttendanceRows INT =
    (SELECT COUNT(*) FROM dbo.Attendance WHERE BiometricCode > 10000000);
DECLARE @InternalBiometricRows INT =
    (SELECT COUNT(*) FROM dbo.BiometricLog WHERE BiometricCode > 10000000);

SELECT
    @InternalAttendanceRows AS InternalAttendanceRowsToDelete,
    @InternalBiometricRows AS InternalBiometricRowsToRestore;

DELETE FROM dbo.Attendance
WHERE BiometricCode > 10000000;

IF COL_LENGTH('dbo.BiometricLog', 'DeviceBiometricCode') IS NOT NULL
BEGIN
    EXEC sys.sp_executesql N'
        DELETE b
        FROM dbo.BiometricLog b
        WHERE b.BiometricCode > 10000000
          AND b.DeviceBiometricCode IS NOT NULL
          AND EXISTS (
              SELECT 1
              FROM dbo.BiometricLog o
              WHERE o.BiometricLogID <> b.BiometricLogID
                AND o.BiometricCode = b.DeviceBiometricCode
                AND o.LogDate = b.LogDate
                AND o.LogTime = b.LogTime
          );

        UPDATE dbo.BiometricLog
        SET BiometricCode = DeviceBiometricCode
        WHERE BiometricCode > 10000000
          AND DeviceBiometricCode IS NOT NULL;
    ';
END;

IF COL_LENGTH('dbo.BiometricLog', 'EmployeeID') IS NOT NULL
BEGIN
    EXEC sys.sp_executesql N'
        DELETE b
        FROM dbo.BiometricLog b
        INNER JOIN dbo.Employees e ON e.EmployeeID = b.EmployeeID
        WHERE b.BiometricCode > 10000000
          AND e.BioEmployeeID IS NOT NULL
          AND EXISTS (
              SELECT 1
              FROM dbo.BiometricLog o
              WHERE o.BiometricLogID <> b.BiometricLogID
                AND o.BiometricCode = e.BioEmployeeID
                AND o.LogDate = b.LogDate
                AND o.LogTime = b.LogTime
          );

        UPDATE b
        SET b.BiometricCode = e.BioEmployeeID
        FROM dbo.BiometricLog b
        INNER JOIN dbo.Employees e ON e.EmployeeID = b.EmployeeID
        WHERE b.BiometricCode > 10000000
          AND e.BioEmployeeID IS NOT NULL;
    ';
END;

DECLARE @RemainingInternalBiometricRows INT =
    (SELECT COUNT(*) FROM dbo.BiometricLog WHERE BiometricCode > 10000000);

IF @RemainingInternalBiometricRows > 0
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR(N'توقف الرجوع: توجد بصمات بكود داخلي لا يمكن إعادتها إلى كود أصلي. لم يتغير شيء.', 16, 1);
    RETURN;
END;

IF EXISTS (SELECT 1 FROM sys.indexes
           WHERE name = N'UX_BiometricLog_Branch_Code_DateTime'
             AND object_id = OBJECT_ID(N'dbo.BiometricLog'))
    DROP INDEX UX_BiometricLog_Branch_Code_DateTime ON dbo.BiometricLog;

IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Employees')
    ALTER TABLE dbo.BiometricLog DROP CONSTRAINT FK_BiometricLog_Employees;

IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_BiometricLog_Branches')
    ALTER TABLE dbo.BiometricLog DROP CONSTRAINT FK_BiometricLog_Branches;

DECLARE @DropColumns NVARCHAR(MAX) = N'';
SELECT @DropColumns = @DropColumns +
       CASE WHEN @DropColumns = N'' THEN N'' ELSE N', ' END + QUOTENAME(c.name)
FROM sys.columns c
WHERE c.object_id = OBJECT_ID(N'dbo.BiometricLog')
  AND c.name IN (
      N'DeviceBiometricCode', N'EmployeeID', N'BranchID', N'SourceFile',
      N'ImportedBy', N'ImportedAt', N'ImportStatus', N'ImportError'
  );

IF @DropColumns <> N''
BEGIN
    DECLARE @DropSql NVARCHAR(MAX) =
        N'ALTER TABLE dbo.BiometricLog DROP COLUMN ' + @DropColumns + N';';
    EXEC sys.sp_executesql @DropSql;
END;

IF OBJECT_ID(N'dbo.EmployeeBiometricCodes', N'U') IS NOT NULL
    DROP TABLE dbo.EmployeeBiometricCodes;

IF OBJECT_ID(N'dbo.BiometricDevices', N'U') IS NOT NULL
    DROP TABLE dbo.BiometricDevices;

COMMIT TRANSACTION;

SELECT
    @InternalAttendanceRows AS DeletedInternalAttendanceRows,
    @InternalBiometricRows AS RestoredInternalBiometricRows,
    CASE WHEN OBJECT_ID(N'dbo.EmployeeBiometricCodes', N'U') IS NULL
         THEN N'محذوف' ELSE N'موجود' END AS EmployeeBiometricCodesTable,
    CASE WHEN OBJECT_ID(N'dbo.BiometricDevices', N'U') IS NULL
         THEN N'محذوف' ELSE N'موجود' END AS BiometricDevicesTable;
