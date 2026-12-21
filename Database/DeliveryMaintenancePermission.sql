-- صلاحية شاشة «صيانة التسليمات» (2026-12-20): تُمنح للشخص من شاشة ربط
-- الصلاحيات بتعليم «عرض» على frmDeliveryMaintenance، وتسري بعد إعادة الدخول.
-- العرض فقط: التكلفة الداخلية والجزاء وتجاوز السداد تبقى لأصحابها الحاليين.
-- آمن للتكرار: لا يُدخل صلاحية موجودة، ولا يمنحها لأي مستخدم تلقائيًا.
SET NOCOUNT ON;

IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE FormName = N'frmDeliveryMaintenance')
    INSERT INTO dbo.Permissions (PermissionName, Description, Category, FormName, CreatedBy)
    VALUES (N'صيانة التسليمات', N'عرض شاشة صيانة التسليمات فقط — التكلفة والجزاء وتجاوز السداد لأصحابها', N'Forms', N'frmDeliveryMaintenance', N'system');

SELECT PermissionID, PermissionName, FormName, Category
FROM dbo.Permissions
WHERE FormName = N'frmDeliveryMaintenance';
