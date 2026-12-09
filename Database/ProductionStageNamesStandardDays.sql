-- المجموعة 5: الحد المعياري والترتيب في قائمة أسماء مراحل الإنتاج.
-- إضافي وآمن لإعادة التشغيل: يضيف عمودي StandardDays وSortOrder إن لم يكونا موجودين، ولا يحذف بيانات.
-- شغّله مرة واحدة قبل تطبيق التصحيح.

IF COL_LENGTH('dbo.ProductionStageNames', 'StandardDays') IS NULL
    ALTER TABLE dbo.ProductionStageNames ADD StandardDays int NULL;
GO

IF COL_LENGTH('dbo.ProductionStageNames', 'SortOrder') IS NULL
    ALTER TABLE dbo.ProductionStageNames ADD SortOrder int NULL;
GO
