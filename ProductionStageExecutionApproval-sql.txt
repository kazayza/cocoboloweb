-- المجموعة 4: اعتماد مهندس التنفيذ ضمن اعتمادات إنهاء المرحلة الأربعة.
-- إضافي فقط وآمن عند إعادة التشغيل. يُشغَّل قبل تطبيق باتش المجموعة 4.
IF COL_LENGTH('dbo.ProductionStages', 'ExecutionApprovedBy') IS NULL
    ALTER TABLE dbo.ProductionStages ADD ExecutionApprovedBy nvarchar(100) NULL;
GO
IF COL_LENGTH('dbo.ProductionStages', 'ExecutionApprovedAt') IS NULL
    ALTER TABLE dbo.ProductionStages ADD ExecutionApprovedAt datetime NULL;
GO
