-- طريقة بدء المرحلة: Manual (تاريخ يدوي) / After (بعد انتهاء مرحلة) / With (مع مرحلة).
-- إضافة آمنة التكرار: لا تغيّر أي بيانات قائمة، وتُشغَّل قبل بدء التطبيق المعدَّل.
-- قبل تشغيلها يعمل التطبيق بالطريقة اليدوية فقط.
IF COL_LENGTH('dbo.ProductionStages', 'StartMode') IS NULL
    ALTER TABLE dbo.ProductionStages ADD StartMode NVARCHAR(20) NULL;
IF COL_LENGTH('dbo.ProductionStages', 'StartRefStageId') IS NULL
    ALTER TABLE dbo.ProductionStages ADD StartRefStageId INT NULL;
