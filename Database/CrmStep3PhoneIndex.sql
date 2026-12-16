-- ============================================================
-- CrmStep3PhoneIndex.sql — فهارس أرقام الهاتف لفحص تكرار الـ Leads
-- سكربت idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل الخطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
--
-- فهارس عادية (غير فريدة) فقط: البيانات الحالية قد تحتوي مكررات
-- قديمة بصيغ مختلفة (+20 / 0...)، فالفهرس الفريد سيفشل عليها.
-- لا حذف ولا تعديل لأي بيانات — تسريع لفحص التكرار فقط.
-- الكود يعمل بدون هذا السكربت؛ تشغيله تحسين أداء اختياري.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'CrmStep3PhoneIndex: start';

IF OBJECT_ID(N'dbo.LeadsCRM', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.LeadsCRM', N'Phone') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes
                       WHERE name = N'IX_LeadsCRM_Phone'
                         AND object_id = OBJECT_ID(N'dbo.LeadsCRM'))
    BEGIN
        CREATE NONCLUSTERED INDEX IX_LeadsCRM_Phone ON dbo.LeadsCRM (Phone);
        PRINT '  IX_LeadsCRM_Phone: created';
    END
    ELSE
        PRINT '  IX_LeadsCRM_Phone: already exists or column missing';

    IF COL_LENGTH(N'dbo.LeadsCRM', N'Phone2') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes
                       WHERE name = N'IX_LeadsCRM_Phone2'
                         AND object_id = OBJECT_ID(N'dbo.LeadsCRM'))
    BEGIN
        CREATE NONCLUSTERED INDEX IX_LeadsCRM_Phone2 ON dbo.LeadsCRM (Phone2);
        PRINT '  IX_LeadsCRM_Phone2: created';
    END
    ELSE
        PRINT '  IX_LeadsCRM_Phone2: already exists or column missing';
END
ELSE
    PRINT '  LeadsCRM table not found — skipped';

IF OBJECT_ID(N'dbo.Parties', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.Parties', N'Phone') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes
                       WHERE name = N'IX_Parties_Phone'
                         AND object_id = OBJECT_ID(N'dbo.Parties'))
    BEGIN
        CREATE NONCLUSTERED INDEX IX_Parties_Phone ON dbo.Parties (Phone);
        PRINT '  IX_Parties_Phone: created';
    END
    ELSE
        PRINT '  IX_Parties_Phone: already exists or column missing';

    IF COL_LENGTH(N'dbo.Parties', N'Phone2') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.indexes
                       WHERE name = N'IX_Parties_Phone2'
                         AND object_id = OBJECT_ID(N'dbo.Parties'))
    BEGIN
        CREATE NONCLUSTERED INDEX IX_Parties_Phone2 ON dbo.Parties (Phone2);
        PRINT '  IX_Parties_Phone2: created';
    END
    ELSE
        PRINT '  IX_Parties_Phone2: already exists or column missing';
END
ELSE
    PRINT '  Parties table not found — skipped';

PRINT 'CrmStep3PhoneIndex: done';
