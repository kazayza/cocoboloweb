-- صلاحيات شاشات المصنع (2026-12-19): ورقة الجوب أوردر، خطط الإنتاج ومتابعة
-- المراحل، مركز تقارير المصنع. تُمنح للشخص من شاشة ربط الصلاحيات (عرض فقط).
-- آمن للتكرار: لا يُدخل صلاحية موجودة، ولا يمنحها لأي مستخدم تلقائيًا.
SET NOCOUNT ON;

IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE FormName = N'frm_JobOrderSheet')
    INSERT INTO dbo.Permissions (PermissionName, Description, Category, FormName, CreatedBy)
    VALUES (N'ورقة الجوب أوردر', N'عرض وطباعة ورقة الجوب أوردر فقط — مستقلة عن قائمة أوامر التشغيل', N'Forms', N'frm_JobOrderSheet', N'system');

IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE FormName = N'frm_ProductionPlans')
    INSERT INTO dbo.Permissions (PermissionName, Description, Category, FormName, CreatedBy)
    VALUES (N'خطط الإنتاج ومتابعة المراحل', N'عرض خطط الإنتاج ومتابعة المراحل فقط دون أي إجراء', N'Forms', N'frm_ProductionPlans', N'system');

IF NOT EXISTS (SELECT 1 FROM dbo.Permissions WHERE FormName = N'frm_FactoryReports')
    INSERT INTO dbo.Permissions (PermissionName, Description, Category, FormName, CreatedBy)
    VALUES (N'مركز تقارير المصنع', N'التقارير التشغيلية فقط — الربحية والتكلفة والجزاءات وأسعار الخامات لأصحابها', N'Reports', N'frm_FactoryReports', N'system');

SELECT PermissionID, PermissionName, FormName, Category
FROM dbo.Permissions
WHERE FormName IN (N'frm_JobOrderSheet', N'frm_ProductionPlans', N'frm_FactoryReports')
ORDER BY FormName;
