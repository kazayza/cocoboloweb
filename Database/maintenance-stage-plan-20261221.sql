-- خطة مراحل الصيانة 2026-12-21 — إضافة فقط، آمن لإعادة التشغيل.
-- يُشغَّل مرة واحدة على db24804 قبل نشر الباتش.
-- يضيف نوع الخطة وربطها بأمر الصيانة إلى جدول الخطط نفسه، فتدخل مراحل
-- الصيانة متابعة المراحل وخطة القسم وتقارير المصنع دون أمر تنفيذ وهمي.
SET NOCOUNT ON;

IF COL_LENGTH('dbo.ProductionPlans', 'PlanKind') IS NULL
    ALTER TABLE dbo.ProductionPlans
        ADD PlanKind NVARCHAR(20) NOT NULL
            CONSTRAINT DF_ProductionPlans_PlanKind DEFAULT (N'Production');

IF COL_LENGTH('dbo.ProductionPlans', 'MaintenanceId') IS NULL
    ALTER TABLE dbo.ProductionPlans ADD MaintenanceId INT NULL;

-- خطة واحدة لكل أمر صيانة.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = N'UX_ProductionPlans_MaintenanceId'
                 AND object_id = OBJECT_ID('dbo.ProductionPlans'))
    CREATE UNIQUE INDEX UX_ProductionPlans_MaintenanceId
        ON dbo.ProductionPlans (MaintenanceId)
        WHERE MaintenanceId IS NOT NULL;

-- ربط مرجعي بأمر الصيانة إن وُجد الجدول.
IF OBJECT_ID('dbo.DeliveryMaintenanceItems', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys
                   WHERE name = N'FK_ProductionPlans_DeliveryMaintenanceItems')
    ALTER TABLE dbo.ProductionPlans
        ADD CONSTRAINT FK_ProductionPlans_DeliveryMaintenanceItems
            FOREIGN KEY (MaintenanceId)
            REFERENCES dbo.DeliveryMaintenanceItems (MaintenanceId);

SELECT N'خطة مراحل الصيانة جاهزة: PlanKind + MaintenanceId على ProductionPlans.' AS Result;
