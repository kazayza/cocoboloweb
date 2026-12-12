-- مراجعة التنفيذ على مستوى الفاتورة: عمود TransactionId في جدولي المراجعة.
-- إضافي فقط وقابل لإعادة التشغيل. شغّله مرة واحدة قبل تشغيل النسخة المرقّعة.
-- الصفوف القديمة على مستوى العميل تبقى TransactionId = NULL؛
-- يتبنّاها الكود تلقائيًا فقط إن كان للعميل فاتورة بيع واحدة، فلا التباس.

IF COL_LENGTH('dbo.JobOrderReviewStates', 'TransactionId') IS NULL
    ALTER TABLE dbo.JobOrderReviewStates ADD TransactionId INT NULL;
GO

IF COL_LENGTH('dbo.JobOrderReviews', 'TransactionId') IS NULL
    ALTER TABLE dbo.JobOrderReviews ADD TransactionId INT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_JobOrderReviewStates_Party_Invoice' AND object_id = OBJECT_ID('dbo.JobOrderReviewStates'))
    CREATE INDEX IX_JobOrderReviewStates_Party_Invoice ON dbo.JobOrderReviewStates (PartyId, TransactionId);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_JobOrderReviews_Party_Invoice' AND object_id = OBJECT_ID('dbo.JobOrderReviews'))
    CREATE INDEX IX_JobOrderReviews_Party_Invoice ON dbo.JobOrderReviews (PartyId, TransactionId);
GO
