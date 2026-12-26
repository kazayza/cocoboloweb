-- التسعير التجاري: نسبة محفوظة على عرض السعر فقط (Quotations)
-- لا يمس جدول المنتجات ولا نسب ربح المنتج إطلاقًا.
-- يُشغّل مرة واحدة قبل نشر النسخة التي تحفظ النسبة. آمن عند إعادة التشغيل.
SET NOCOUNT ON;

IF COL_LENGTH('dbo.Quotations', 'CommercialPricingPercent') IS NULL
BEGIN
    ALTER TABLE dbo.Quotations
        ADD CommercialPricingPercent DECIMAL(9,2) NULL;
END
GO

SELECT CASE WHEN COL_LENGTH('dbo.Quotations', 'CommercialPricingPercent') IS NULL
            THEN 'CommercialPricingPercent: MISSING'
            ELSE 'CommercialPricingPercent: OK' END AS Result;
GO
