-- المسؤول الافتراضي لمراحل قائمة الأسماء (موظف المرحلة فقط).
-- إضافة آمنة التكرار: لا يغيّر أي بيانات قائمة، ويُشغَّل قبل بدء التطبيق المعدَّل.
IF COL_LENGTH('dbo.ProductionStageNames', 'DefaultResponsibleEmployeeId') IS NULL
    ALTER TABLE dbo.ProductionStageNames ADD DefaultResponsibleEmployeeId INT NULL;
