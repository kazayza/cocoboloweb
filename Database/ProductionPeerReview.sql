-- المجموعة 2: مراجعة أمر التنفيذ من مهندس تنفيذ آخر قبل دعوة اجتماع الخطة.
-- إضافي فقط وآمن عند إعادة التشغيل. يُشغَّل قبل تطبيق باتش المجموعة 2.
IF COL_LENGTH('dbo.ExecutionOrders', 'PeerReviewStatus') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD PeerReviewStatus nvarchar(20) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders', 'PeerReviewSentBy') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD PeerReviewSentBy nvarchar(100) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders', 'PeerReviewBy') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD PeerReviewBy nvarchar(100) NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders', 'PeerReviewSentAt') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD PeerReviewSentAt datetime NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders', 'PeerReviewResultAt') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD PeerReviewResultAt datetime NULL;
GO
IF COL_LENGTH('dbo.ExecutionOrders', 'PeerReviewNote') IS NULL
    ALTER TABLE dbo.ExecutionOrders ADD PeerReviewNote nvarchar(1000) NULL;
GO
