-- تعبئة آمنة لبصمات قديمة بلا كود موظف داخل الفرع أو بلا فرع أو بلا موظف.
-- اختياري: التطبيق ينفذ التعبئة نفسها تلقائيًا عند أول استخدام للبصمة بعد النشر.
-- آمن عند إعادة التشغيل. لا يحذف شيئًا، ولا يكتب فوق هوية موجودة،
-- ولا يمس الحضور أو الرواتب، ولا يخمن صاحب كود مكرر بين فروع.
SET NOCOUNT ON;
GO
IF COL_LENGTH('dbo.BiometricLog', 'DeviceBiometricCode') IS NULL
    ALTER TABLE dbo.BiometricLog ADD DeviceBiometricCode INT NULL;
IF COL_LENGTH('dbo.BiometricLog', 'EmployeeID') IS NULL
    ALTER TABLE dbo.BiometricLog ADD EmployeeID INT NULL;
IF COL_LENGTH('dbo.BiometricLog', 'BranchID') IS NULL
    ALTER TABLE dbo.BiometricLog ADD BranchID INT NULL;
IF COL_LENGTH('dbo.BiometricLog', 'ImportStatus') IS NULL
    ALTER TABLE dbo.BiometricLog ADD ImportStatus NVARCHAR(30) NULL;
IF COL_LENGTH('dbo.BiometricLog', 'ImportError') IS NULL
    ALTER TABLE dbo.BiometricLog ADD ImportError NVARCHAR(500) NULL;
GO
-- 1) كود الجهاز من الكود الخام نفسه للبصمات غير الداخلية.
UPDATE dbo.BiometricLog
SET DeviceBiometricCode = BiometricCode
WHERE DeviceBiometricCode IS NULL AND BiometricCode <= 10000000;
GO
-- 2) موظف معروف: فرعه وكوده الداخلي من بياناته، دون كتابة فوق موجود.
UPDATE b
SET b.BranchID = COALESCE(b.BranchID, e.BranchID),
    b.DeviceBiometricCode = COALESCE(b.DeviceBiometricCode, e.BioEmployeeID),
    b.BiometricCode = 10000000 + e.EmployeeID,
    b.ImportStatus = N'Linked',
    b.ImportError = NULL
FROM dbo.BiometricLog b
JOIN dbo.Employees e ON e.EmployeeID = b.EmployeeID
WHERE b.EmployeeID IS NOT NULL
  AND NOT EXISTS (
      SELECT 1 FROM dbo.BiometricLog x
      WHERE x.BiometricLogID <> b.BiometricLogID
        AND x.BranchID = COALESCE(b.BranchID, e.BranchID)
        AND x.DeviceBiometricCode = COALESCE(b.DeviceBiometricCode, e.BioEmployeeID)
        AND x.LogDate = b.LogDate AND x.LogTime = b.LogTime);
GO
-- 3) صاحب وحيد داخل فرع البصمة.
UPDATE b
SET b.EmployeeID = e.EmployeeID,
    b.BiometricCode = 10000000 + e.EmployeeID,
    b.ImportStatus = N'Linked',
    b.ImportError = NULL
FROM dbo.BiometricLog b
JOIN dbo.Employees e
  ON e.BioEmployeeID = b.DeviceBiometricCode AND e.BranchID = b.BranchID
WHERE b.EmployeeID IS NULL AND b.BranchID IS NOT NULL
  AND (SELECT COUNT(*) FROM dbo.Employees o
       WHERE o.BioEmployeeID = b.DeviceBiometricCode AND o.BranchID = b.BranchID) = 1;
GO
-- 4) صاحب وحيد بالكود كله وبصمة بلا فرع: فرع الموظف هو فرع البصمة.
UPDATE b
SET b.EmployeeID = e.EmployeeID,
    b.BranchID = e.BranchID,
    b.BiometricCode = 10000000 + e.EmployeeID,
    b.ImportStatus = N'Linked',
    b.ImportError = NULL
FROM dbo.BiometricLog b
JOIN dbo.Employees e ON e.BioEmployeeID = b.DeviceBiometricCode
WHERE b.EmployeeID IS NULL AND b.BranchID IS NULL
  AND (SELECT COUNT(*) FROM dbo.Employees o
       WHERE o.BioEmployeeID = b.DeviceBiometricCode) = 1
  AND NOT EXISTS (
      SELECT 1 FROM dbo.BiometricLog x
      WHERE x.BiometricLogID <> b.BiometricLogID
        AND x.BranchID = e.BranchID
        AND x.DeviceBiometricCode = b.DeviceBiometricCode
        AND x.LogDate = b.LogDate AND x.LogTime = b.LogTime);
GO
-- 5) ما بقي: حالة وسبب واضحان. الكود المكرر بلا فرع لا يُخمن صاحبه؛
-- يربطه المسؤول موظفًا موظفًا من مراجعة البصمات الخام باختيار الفرع والموظف.
UPDATE b
SET b.ImportStatus = CASE
        WHEN (b.BranchID IS NULL AND (SELECT COUNT(*) FROM dbo.Employees o
                WHERE o.BioEmployeeID = b.DeviceBiometricCode) > 1)
          OR (b.BranchID IS NOT NULL AND (SELECT COUNT(*) FROM dbo.Employees o
                WHERE o.BioEmployeeID = b.DeviceBiometricCode AND o.BranchID = b.BranchID) > 1)
        THEN N'Ambiguous' ELSE N'Unlinked' END,
    b.ImportError = CASE
        WHEN (b.BranchID IS NULL AND (SELECT COUNT(*) FROM dbo.Employees o
                WHERE o.BioEmployeeID = b.DeviceBiometricCode) > 1)
          OR (b.BranchID IS NOT NULL AND (SELECT COUNT(*) FROM dbo.Employees o
                WHERE o.BioEmployeeID = b.DeviceBiometricCode AND o.BranchID = b.BranchID) > 1)
        THEN N'كود مكرر بين أكثر من موظف أو فرع ولم يُحدد صاحب هذه البصمة؛ اختر الفرع والموظف من زر «ربط بموظف».'
        WHEN b.BranchID IS NOT NULL THEN N'كود غير مرتبط بموظف في هذا الفرع.'
        ELSE N'كود غير مرتبط بموظف، ولم يُحدد فرع هذه البصمة.' END
FROM dbo.BiometricLog b
WHERE b.EmployeeID IS NULL AND (b.ImportStatus IS NULL OR b.ImportStatus <> N'Linked');
GO
-- تقرير فقط: ما يحتاج حسمًا يدويًا، مجمعًا بالكود والفرع.
SELECT DeviceBiometricCode, BranchID, ImportStatus, COUNT(*) AS PunchCount,
       MIN(LogDate) AS FromDate, MAX(LogDate) AS ToDate
FROM dbo.BiometricLog
WHERE EmployeeID IS NULL
GROUP BY DeviceBiometricCode, BranchID, ImportStatus
ORDER BY DeviceBiometricCode, BranchID;
GO
-- تقرير فقط: أكواد مكررة بين فروع (مسموحة، وتظهر للعلم فقط).
SELECT BioEmployeeID, COUNT(*) AS EmployeeCount, COUNT(DISTINCT BranchID) AS BranchCount
FROM dbo.Employees
WHERE BioEmployeeID IS NOT NULL
GROUP BY BioEmployeeID
HAVING COUNT(*) > 1;
GO
