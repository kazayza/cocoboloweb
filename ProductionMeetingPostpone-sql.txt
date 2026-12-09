-- المجموعة 3: طلبات تأجيل اجتماع الخطة (السبب ووقت الطلب على سجل المدعو).
-- إضافي فقط وآمن عند إعادة التشغيل. يُشغَّل قبل تطبيق باتش المجموعة 3.
IF COL_LENGTH('dbo.ProductionPlanAttendees', 'PostponeNote') IS NULL
    ALTER TABLE dbo.ProductionPlanAttendees ADD PostponeNote nvarchar(500) NULL;
GO
IF COL_LENGTH('dbo.ProductionPlanAttendees', 'PostponeAt') IS NULL
    ALTER TABLE dbo.ProductionPlanAttendees ADD PostponeAt datetime NULL;
GO
