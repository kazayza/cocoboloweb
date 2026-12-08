-- ============================================================
-- MaterialsMinLevel.sql — الحد الأدنى (نقطة إعادة الطلب) للخامة
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل الخطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
-- MinLevel: حد أدنى اختياري لكمية الخامة في المخزن.
--   عند نزول رصيد الخامة في مخزن ما عن هذا الحد تظهر شارة
--   «رصيد منخفض» في شاشة أرصدة الخامات. القيمة الفارغة تعني
--   أنه لا حد مضبوطًا لهذه الخامة فلا تنبيه عليها.
-- يُشغَّل قبل نشر الكود الجديد.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'MaterialsMinLevel: start';

IF COL_LENGTH(N'dbo.Materials', N'MinLevel') IS NULL
BEGIN
    ALTER TABLE dbo.Materials ADD MinLevel DECIMAL(18,3) NULL;
    PRINT '  MinLevel: added';
END
ELSE
    PRINT '  MinLevel: already exists';

PRINT 'MaterialsMinLevel: done';
