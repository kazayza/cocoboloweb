-- نموذج الصيانة المتفق عليه 2027-01-02 — إضافي آمن، يسبق النشر أو يعمل التطبيق بدونه تلقائيًا
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecision') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecision NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecisionReason') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecisionReason NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecisionBy') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecisionBy NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','StagePlanDecisionAt') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD StagePlanDecisionAt DATETIME2 NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','CreditAmount') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD CreditAmount DECIMAL(18,2) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','CreditInvoiceId') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD CreditInvoiceId INT NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ReopenReason') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD ReopenReason NVARCHAR(500) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ReopenedBy') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD ReopenedBy NVARCHAR(100) NULL;
IF COL_LENGTH('dbo.DeliveryMaintenanceItems','ReopenedAt') IS NULL ALTER TABLE dbo.DeliveryMaintenanceItems ADD ReopenedAt DATETIME2 NULL;
-- مرتجعات تسليم مفتوحة بلا موعد: موعد حل بعد 7 أيام من الإنشاء
UPDATE dbo.DeliveryMaintenanceItems SET DueDate = DATEADD(day,7,CAST(CreatedAt AS date))
WHERE DueDate IS NULL AND IsVoided = 0 AND Status IN ('Pending','InProgress','ReadyForRedelivery','Unrepairable');
