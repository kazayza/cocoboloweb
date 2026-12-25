/*
  إسناد مهندس التصميم الحالي (مايا) إلى عملاء أوامر التشغيل المفتوحة.
  النسخة المصححة v2: المطابقة الدقيقة على حساب المستخدم نفسه كما هو مسجل:
  Username = maya، UserID = 8، employeeID = 8، Role = DesignEngineer،
  والاسم «مايا احمد محمود» بلا همزة. يتوقف السكربت إن لم يطابق صف واحد
  بالضبط أو لم يوجد الموظف رقم 8، فلا يحدّث أي بيانات.
  النطاق: عملاء لهم فاتورة بيع قائمة غير ملغية وغير مسلّمة وبها بنود.
  آمن لإعادة التشغيل: لا يكتب سجل تحويل إلا عند تغيير فعلي.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.JobOrderEngineers', N'U') IS NULL
        THROW 51001, N'جدول dbo.JobOrderEngineers غير موجود.', 1;
    IF OBJECT_ID(N'dbo.JobOrderEngineerLogs', N'U') IS NULL
        THROW 51002, N'جدول dbo.JobOrderEngineerLogs غير موجود.', 1;

    DECLARE @MayaEmployeeId int;
    DECLARE @MayaName nvarchar(150);
    DECLARE @MayaMatches int;

    SELECT
        @MayaMatches = COUNT(*),
        @MayaEmployeeId = MIN(u.employeeID),
        @MayaName = MIN(u.FullName)
    FROM dbo.Users AS u
    WHERE u.UserID = 8
      AND u.Username = N'maya'
      AND u.employeeID = 8
      AND u.Role = N'DesignEngineer'
      AND u.FullName LIKE N'%مايا%'
      AND u.FullName LIKE N'%احمد%'
      AND u.FullName LIKE N'%محمود%'
      AND EXISTS (
            SELECT 1
            FROM dbo.Employees AS e
            WHERE e.EmployeeID = 8
          );

    IF ISNULL(@MayaMatches, 0) <> 1 OR @MayaEmployeeId <> 8
        THROW 51003, N'لم يتم العثور على حساب مايا احمد محمود المطابق (maya / UserID 8 / employeeID 8 / DesignEngineer). لم يتم تحديث أي بيانات.', 1;

    DECLARE @OpenParties TABLE (PartyId int NOT NULL PRIMARY KEY);

    INSERT INTO @OpenParties (PartyId)
    SELECT DISTINCT t.PartyID
    FROM dbo.Transactions AS t
    WHERE t.TransactionType = N'Sale'
      AND ISNULL(t.InvoiceStatus, N'') <> N'Cancelled'
      AND ISNULL(t.IsDelivered, 0) = 0
      AND EXISTS (
            SELECT 1
            FROM dbo.TransactionDetails AS d
            WHERE d.TransactionID = t.TransactionID
          );

    DECLARE @OpenPartyCount int = (SELECT COUNT(*) FROM @OpenParties);
    DECLARE @AlreadyAssigned int;
    DECLARE @Conflicts int;

    SELECT @AlreadyAssigned = COUNT(*)
    FROM @OpenParties AS p
    INNER JOIN dbo.JobOrderEngineers AS j ON j.PartyId = p.PartyId
    WHERE j.DesignEmployeeId = @MayaEmployeeId;

    SELECT @Conflicts = COUNT(*)
    FROM @OpenParties AS p
    INNER JOIN dbo.JobOrderEngineers AS j ON j.PartyId = p.PartyId
    WHERE j.ExecutionEmployeeId = @MayaEmployeeId
      AND ISNULL(j.DesignEmployeeId, 0) <> @MayaEmployeeId;

    SELECT
        @MayaName AS DesignEngineer,
        @MayaEmployeeId AS DesignEmployeeId,
        @OpenPartyCount AS OpenOrderPartiesBefore,
        @AlreadyAssigned AS AlreadyAssignedBefore,
        @Conflicts AS SkippedExecutionSeatConflicts;

    INSERT INTO dbo.JobOrderEngineers (PartyId)
    SELECT p.PartyId
    FROM @OpenParties AS p
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.JobOrderEngineers AS j WHERE j.PartyId = p.PartyId
    );

    DECLARE @Changed TABLE
    (
        PartyId int NOT NULL PRIMARY KEY,
        FromEmployeeId int NULL
    );

    UPDATE j
    SET j.DesignEmployeeId = @MayaEmployeeId,
        j.DesignAssignedAt = GETDATE(),
        j.DesignAssignedBy = N'System'
    OUTPUT inserted.PartyId, deleted.DesignEmployeeId
        INTO @Changed (PartyId, FromEmployeeId)
    FROM dbo.JobOrderEngineers AS j
    INNER JOIN @OpenParties AS p ON p.PartyId = j.PartyId
    WHERE ISNULL(j.DesignEmployeeId, 0) <> @MayaEmployeeId
      AND ISNULL(j.ExecutionEmployeeId, 0) <> @MayaEmployeeId;

    INSERT INTO dbo.JobOrderEngineerLogs
        (PartyId, Seat, FromEmployeeId, ToEmployeeId, Reason, ChangedBy)
    SELECT
        PartyId,
        N'Design',
        FromEmployeeId,
        @MayaEmployeeId,
        N'تحديث مهندس التصميم الحالي للأوامر المفتوحة بطلب المالك',
        N'System'
    FROM @Changed;

    DECLARE @ChangedCount int = (SELECT COUNT(*) FROM @Changed);
    DECLARE @AssignedAfter int;

    SELECT @AssignedAfter = COUNT(*)
    FROM @OpenParties AS p
    INNER JOIN dbo.JobOrderEngineers AS j ON j.PartyId = p.PartyId
    WHERE j.DesignEmployeeId = @MayaEmployeeId;

    SELECT
        @MayaName AS DesignEngineer,
        @OpenPartyCount AS OpenOrderParties,
        @ChangedCount AS ChangedParties,
        @AssignedAfter AS AssignedAfter,
        @Conflicts AS SkippedExecutionSeatConflicts;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
