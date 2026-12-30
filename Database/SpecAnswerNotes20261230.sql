-- ملاحظة خاصة بكل متغير (قطعة/بديل/منتج): عمود Notes على SpecAnswers.
-- اختياري: النظام يضيف العمود تلقائيًا عند أول استخدام إن غاب.
-- إضافة فقط: لا يحذف ولا يغيّر أي بيانات قائمة، وآمن عند إعادة التشغيل.
IF COL_LENGTH('dbo.SpecAnswers', 'Notes') IS NULL
    ALTER TABLE dbo.SpecAnswers ADD Notes NVARCHAR(MAX) NULL;
