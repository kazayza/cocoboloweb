-- ============================================================
-- CrmStep4ComplaintSla.sql — مهلة معالجة تصعيد الشكاوى (CRM خطوة ٤)
-- سكربت add-only idempotent: يُنفَّذ أكثر من مرة بأمان (يفحص قبل كل خطوة).
-- يُشغَّل يدويًا على قاعدة البيانات — المشروع بلا Migrations.
--
-- ⚠️ يُشغَّل قبل نشر كود الخطوة ٤: نموذج Complaint في EF يقرأ العمودين
--    الجديدين في كل استعلام على Complaints، فبدونهما تتعثر شاشات الشكاوى
--    (نفس نمط ProductionStageDatesBy.sql).
--
-- 1) EscalatedAt:     وقت آخر تصعيد للشكوى (مرآة EscalatedDate القائم).
-- 2) EscalationDueAt: آخر موعد لمعالجة التصعيد — يُضبط عند التصعيد
--                     بمهلة افتراضية يومين (EscalatedAt + 2 يوم).
-- الصفوف القائمة لا تتأثر: يبقى العمودان فارغين عليها حتى تُصعَّد من جديد.
-- ============================================================
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

PRINT 'CrmStep4ComplaintSla: start';

IF COL_LENGTH(N'dbo.Complaints', N'EscalatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.Complaints ADD EscalatedAt DATETIME NULL;
    PRINT '  EscalatedAt: added';
END
ELSE
    PRINT '  EscalatedAt: already exists';

IF COL_LENGTH(N'dbo.Complaints', N'EscalationDueAt') IS NULL
BEGIN
    ALTER TABLE dbo.Complaints ADD EscalationDueAt DATETIME NULL;
    PRINT '  EscalationDueAt: added';
END
ELSE
    PRINT '  EscalationDueAt: already exists';

PRINT 'CrmStep4ComplaintSla: done';
