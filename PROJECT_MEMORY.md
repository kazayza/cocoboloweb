# 🧠 بنك ذاكرة المشروع — COCOBOLO ERP

> **اقرأني أولاً في أي محادثة جديدة.** هذا الملف هو المرجع الوحيد لحالة العمل.
> آخر تحديث: **2026-09-03 — اقرأ `/home/user/المنتهي.md`.** تغييرات محلية على اختصارات الرئيسية، تسعير الجوب أوردر، ونطاق المهندسين. أبلغ المستخدم عن `CS0136` في `JobSpec.razor` وأُصلح بتغيير اسم متغير؛ لم يصلنا ناتج build بعد الإصلاح. ننتظر نتيجة المستخدم. لا SQL ولا commit ولا push.

---

## نقطة التوقف الحالية (2026-09-03)

التعديلات المحلية المطلوبة لهذا المسار مكتملة مبدئيًا: تسعير الجوب أوردر مقيد، نطاق إسناد المهندسين مفروض في الجوب أوردر وأمر التنفيذ، وروابط وصول سريع حسب الدور. أبلغ المستخدم عن `CS0136` في `JobSpec.razor` وأُصلح بتغيير `customerId` إلى `authorizedCustomerId`؛ لم يصل ناتج إعادة build بعد الإصلاح، فننتظر رد المستخدم. لا يتوفر .NET SDK في بيئة الوكيل. راجع `12-H283` و`/home/user/المنتهي.md`. احفظ التغييرات المحلية السابقة ولا تُجرِ merge/commit/push أو تشغّل SQL.

- المستخدم شغّل `Database/FactoryCostItem.sql` و`Database/ExecutionSampleImage.sql`. متعِعد تشغيلهم.
- المستخدم نفّذ عنده: حفظ الفرع `12-H266`، وبحث تعديل الفاتورة `12-H263`، وتنبيه فرصة البيع `12-H259` و`12-H260`، وسجل القطع `12-H275`. متعِحطهم في الباقي.
- المستخدم نفّذ مباشرة لحد عينة أمر التنفيذ على شاشة الاعتماد: الشيت، وتكلفة المواد والمكوّنات، وإدارة البنود، والتصدير، ودرج الجوب أوردر، و«التكلفة كما هي»، والصورة، وعرض العينة قراءة فقط. متعِرجّع كارت العينة لصف المهندسين.
- المستخدم نفّذ آخر التعديلات: اقتراح البديل بالشيت، وصور عينتي القشرة والدهان، وسكربت `Database/PlanSampleImages.sql`. متعِعد تشغيله. متعِخلط عينتي القشرة والدهان بعينة أمر التنفيذ.
- GitHub: المستخدم أعطى `https://github.com/kazayza/cocoboloweb`. اتجلب `main` مباشرة إلى `FETCH_HEAD` فقط؛ مفيش `origin` مضبوط. المستخدم أكد أن الملفات متطابقة؛ ما دمجناش وما غيّرناش ملفات. ما زال سجل الـcommits مختلفًا، فمتعملش merge أو commit أو push من غير طلب صريح.
- المستخدم أكد سابقًا نجاح `dotnet build` و`dotnet run` من PowerShell على SDK `8.0.420` ومشروع `net8.0`، ثم ثبّت SDK `10.0.404` بجانبه. في جولة التنفيذ الحالية تعذّر تشغيل build داخل بيئة الوكيل لأن `dotnet` غير مثبت (`command not found`)، لذا يجب أن يبني المستخدم التغييرات على Windows. لا تغيّر `TargetFramework`؛ المشروع يظل `net8.0`.
- الوقفة الحالية: دليل سير الجوب أوردر وأمر التنفيذ والإنتاج في `cocoboloweb/PRODUCTION_WORKFLOW_GUIDE.md`. المستخدم وافق تصميم توزيع مكونات المنتج داخل مرحلة النجارة فقط: مساران ثابتان (نوم وسفرة / صالونات وأنتريهات)، المنتج كله افتراضيًا في نوع واحد، أو اختيار مكونات وتوزيعها على المسارين مع حفظ لقطة في أمر الإنتاج، ومنع تكرار المكون بينهما افتراضيًا. الفكرة متفق عليها لكنها لم تُكتب بالكود. كمية المكوّن في الأمر ما زالت بلا قاعدة. الكود الحالي يفرض صفًا واحدًا للمنتج في مرحلة النجارة بقيد `(StageId, ProductId)` ولا يدعم توزيعه عبر النوعين. لا تبدأ تنفيذًا قبل مراجعة الدليل وطلب المستخدم.
- الخطوة التشغيلية التالية نتيجة تجربة `/factory/stage-follow`. المستخدم أكد وجود `ProductionStageSchedule.sql` و`ProductionStageReturn.sql` في `db24804`؛ لا تعِد تشغيلهما. `PlanSampleImages.sql` أكد تشغيله. دعوة الاجتماع بالتاريخ والساعة موجودة في `ProductionPlanPage.razor` و`MeetingAt`، فلا تعتبرها ناقصة.
- على `db24804` تأكد وجود جدولي مراجعة الجوب أوردر، ومطابقة الأعمدة والأنواع والأطوال والـnullability والـidentity ومفاتيح الـPK والـdefault constraints، والفهرس `IX_JobOrderReviews_Party` على `(PartyId, ReviewId)`. لا تُعد تشغيل `Database/JobOrderReview.sql`; الخطوة التالية اختبار المسار على جوب أوردر تجريبي آمن.
- نُفذ محليًا في 2026-09-03: أضيفت إلى Quick Links في `Home.razor` روابط الجوب أوردر وأمر التنفيذ للمدير والمهندسين، وخطة الإنتاج ومتابعة التصنيع حسب صلاحيات الصفحات. أضيف رابط `/execution` لمجموعة المهندسين في `SidebarNav.razor`. صفحة التنفيذ تمنح المهندسين مشاهدة أوامر العملاء المسندة لهم فقط، وتتحقق من الإسناد في القائمة وروابط `PartyId` و`InvoiceId`؛ لا اعتماد ولا طلب تعديل ولا تسليم عينة؛ أمر التنفيذ قراءة فقط للمهندسين. لم يُختبر هذا التغيير بعد.
- نُفذ محليًا في `JobSpec.razor`: صلاحية مستقلة `_canPrice` لـAdmin وAccountManager ودور `factory` فقط. استخدمت لإظهار/فتح/حفظ تسعير المنتج، البديل، «لا يمكن التسعير»، و«التكلفة كما هي»؛ أضيفت حراسة معالجات الحفظ، وأزيلت أزرار السعر من صلاحيات `_canReply`. FactoryManager وProductionManager والمهندسون ممنوعون من هذه العمليات السعرية. يلزم اختبار أدوار حي؛ لا build بعد.
- لا تبدأ مخازن المصنع أو طابور النجارة الإجباري، ولا تخلط عينتي القشرة والدهان بعينة أمر التنفيذ.
- في تنفيذ 2026-09-03 لم يتغير SQL ولم يُعمل commit أو push. محاولة `dotnet build` داخل الوكيل فشلت قبل البناء لأن SDK غير موجود في البيئة؛ يجب الاختبار من PowerShell/VS Code على جهاز المستخدم.
- سكربتات المراحل ومهندسي الجوب أوردر والعينة اتشغّلت قبل كده. متعِعد تشغيلهم.

- المقبول ولن يتنشر لسه: `12-H244` شكل مهام الليد في `LeadDetailsV2.razor`. و`12-H243` تحويل الليد لفرصة على `ContactSources` مش `ReferralSources`. و`12-H241` فصل كروت `/execution` واسم المبيعات من الموظف المربوط.
- الاتفاق بتاع مراحل التصنيع مكتوب في `12-H239`، والمتابعة اتنفذت في `12-H246`. مدة النوع للأدمن ومدير المصنع. مدة الأمر بعد الحفظ لمدير المصنع ومدير الإنتاج وبسبب مكتوب. الأدمن اتشال من `_canEditDuration`.
- المستخدم شغّل `ProductionStageSchedule.sql` و`ProductionStageReturn.sql` مرة واحدة، ونشر. متعِعد تشغيلهم. ومتعِعد تشغيل `ExecutionSample.sql` و`JobOrderEngineers.sql`.
- مفيش `dotnet build`، ومفيش commit، ومفيش `push`. `CS0165` في `ApplyDirectDates` اتصلح بفصل فحص التاريخ الفاضي عن `DatesFit`. متعِرجّع الفحصين في شرط واحد.
- الرفض ورجوع الشغل بسبب مكتوب في `/factory/stage-follow`. السكربت بتاعه اتشغّل. متعِعد تشغيله.
- `HasCarpentry` و`CarpentryQueueText` موجودان في `ProductionPlanPage.razor`. متعِعتبرهم ناقصين.
- طابور النجارة الإجباري اتلغى. التنبيه والاختيار الصريح هما القاعدة. متعِرجّع الحجز.
- جزاء المراحل اتكتب: يوم، ثم يومان، ثم أربعة، ثم يوقف. ده مش جزاء عينة أمر التنفيذ. عينة القشرة والدهان ما اتلمستش.
- مرجع زر الإجراء الرئيسي لسه `12-H228`. متعِثبّته على شاشة تانية إلا لما يقول «ثبّته».

## 🧩 نمط حقل البحث والتصفية المعتمد — يُنسخ كما هو لباقي الشاشات

> **طلب صريح (2026-09-03):** المستخدم قال «ممتاز جدا» على صف الحقول في `/admin/users` وطلب تثبيته للمشروع كله وباقي الشاشات. **المرجع:** `Components/Pages/Admin/Users.razor` قسم `filter-panel`. انسخ الهيكل والألوان، ومتعيدس Mud outlined عاري ولا زر مجموعة Mud للحالة.

1. اللوحة بيضاء، حد `#E2E8F0`، زوايا `16px`، ظل خفيف `rgba(10, 22, 40, 0.05)`.
2. كل حقل: عنوان صغير فوقه `#64748B` وزن 800، ثم صندوق `48px` خلفية `#F8FAFC` وحد `#E2E8F0` وزوايا `12px`. التركيز: خلفية أبيض، حد `#D4AF37`، ظل `0 0 0 3px rgba(212, 175, 55, 0.18)`.
3. الأيقونة داخل الصندوق ذهبية `#D4AF37`. حقل Mud يكون `Variant.Text` و`Class="bare-field"` من غير خط تحتي.
4. الحالة شيبس داخل صندوق بنفس ارتفاع الحقل. المختار كحلي `#0A1628`. نشط `#047857`. غير نشط `#B91C1C`.
5. عداد النتائج مربع كحلي والنص ذهبي.
6. التصفية الشغالة شيبس ذهبية فاتحة تحت الصف، كل واحدة تتقفل لوحدها، و«مسح الكل» أحمر.
7. الهوية العامة: كحلي `#0A1628`، ذهبي `#D4AF37`، أردوازي `#1E293B`، خلفية `#F4F6F9`. متعيدس `#667eea` و`#0f172a` كلون واجهة.
8. من 12-H217: الهيكل هو الشكل 1، والألوان في الشاشات الجديدة من متغيرات الثيم مش من `#D4AF37` الثابت. التفاصيل في `/home/user/DESIGN_RULES.md`. شكل 4 مرفوض. متعيدس تطبيق النمط على شاشة قبل ما المستخدم يطلبها.

---

## 🧩 نمط اللوحة الجانبية المعتمد (Side Drawer Pattern) — يُنسخ كما هو لأي شاشة مستقبلاً

> **طلب صريح من المستخدم (2026-09-16)**: «احفظ طريقة الشاشة الجانبية دي بنفس الطريقة لأن هنحتاجها بعدين في شاشات أخرى».
> **المرجع الكامل الشغال عند المستخدم**: `Components/Shared/InvoiceEditHistoryDrawer.razor` — انسخه وعدّل الأسماء/البيانات فقط. المرآة البصرية: `LostRecoveryReport.razor`.

1. **🚫 ممنوع MudDrawer للوحات مستوى الصفحة** — محسوم بالتجربة (لا يظهر إطلاقاً مهما كانت الإعدادات، والرسائل تظهر واللوحة لا). النمط المعتمد = **HTML/CSS مخصص داخل المكون**.
2. **البنية**: `@if (_open)` → overlay `position:fixed; inset:0; background:rgba(15,23,42,.45)` عليه `@onclick="Close"`، وداخله اللوحة `@onclick:stopPropagation` — عرض `min(500px,94vw)`، `height:100%`، flex-column: رأس (عنوان + سطر فرعي + زر ✕) ثم body بـ`overflow:auto`.
3. **🔑 z-index حاكم = 1320**: فوق التوب بار (`.mud-appbar` = `--mud-zindex-appbar` = **1300** في MudBlazor 9.4.0 — تأكد منها من MudBlazor.min.css) وتحت دايلوجات MudBlazor (**1400**) فدايلوج التأكيد يظهر فوق اللوحة، وsnackbar (2000) فوق الكل. **الخطأ اللي حصل قبل الإصلاح: 1290 → الهيدر غطّى رأس اللوحة. المجال الآمن لأي عنصر fixed مستوى صفحة: 1301–1399.**
4. **الاستدعاء من أي صفحة**: `<XxxDrawer @ref="_drawer" />` + `private XxxDrawer? _drawer;` + `await _drawer.OpenAsync(id);` — المكون **بلا Parameters**؛ `OpenAsync(id)` عامة: تفتح + تجيب بياناتها بنفسها + `StateHasChanged`. `Close()` تخفي فقط. الـusing جاهز عبر `_Imports.razor` (`COCOBOLOERPNEW.Components.Shared`).
5. **التصميم الداخلي المعتمد** (مطابق شاشة /crm/lost-recovery/report بعناصر المستخدم المحبوبة): شريط «📜 التسلسل الزمني — من الأحدث للأقدم» + **خط زمني رأسي RTL** (`.list::before` عند `right:20px` بتدرج لوني) + **أيقونة دائرية 42px** لكل كارت على الخط (الكروت `margin-right:58px` والأيقونة `position:absolute; right:-58px`) + كارت لكل حركة: شارة pill ملونة + تاريخ (direction:ltr) + «بواسطة: فلان» + صندوق تغييرات أبيض (`.old` أحمر مشطوب ← سهم ← `.new` أخضر عريض) + سبب بإطار متقطع + زر إجراء (استرجاع/غيره).
6. **محرك التفاصيل (JSON-diff) ComputeChanges**: فك Old/New بـ`JsonDocument.Parse` + `try/finally Dispose` (ممنوع `using var?`) + دوال متسامحة (JStr/GetDec/GetDate/GetInt/GetBool/GetItems/GetName fallback `#id` + AddIfMoney/AddStr/AddDate/AddBool — تعرض **الفرق فقط**). لقطات anonymous في LogAsync لازم Old وNew بنفس الخصائص (وإلا CS0411). **أي ActionType جديد بدون خريطة يظهر خام بالإنجليزي → أضف فوراً: Chip class + Label عربي + Icon + case تفاصيل** (الخريطة الكاملة الحالية: 9 أنواع).
7. **دايلوج فوق اللوحة**: MudDialog عادي `@bind-Visible` — يظهر فوق اللوحة تلقائياً (1400 > 1320) — يُستخدم للتأكيدات (مثال: استرجاع نسخة بسبب إلزامي).
8. **درس واجهات**: عناصر أعجبت المستخدم قبل إعادة كتابة أي شاشة (أيقونات/تسلسل زمني/ألوان) **تُدمج ولا تُحذف** — المستخدم انبهر بالدمج وانتقد الحذف.

---

## نقطة توقف مؤرشفة (2026-09-15 — ربح الفواتير). الحالية فوق، والتفصيل في 12-H230.

### ✅ ما نُفّذ اليوم 6 (إصلاح جذري: مصدر تكلفة الربح = منطق المرآة بالحرف — مبني 0/0):
- **السبب الذي كشفه المستخدم ببيانات حقيقية** (INV-2026-00038 بيع 408,700 + مرآة PRC-2026-00038 شراء 325,700 والربح كان «-»):
  `GetPurchasePriceByTier` (سعر مرآة الشراء) يقرأ **أسعار البديل المصنعي أولاً** لو الصنف عليه `SelectedAlternativeId` (من ProductFactoryAlternatives: PurchasePriceCClass/Premium/Elite) وإلا أسعار المنتج. حساب الربح القديم كان يقرأ أسعار المنتج فقط → أصناف عليها بدائل → تكلفة 0 → «-».
- **الإصلاح في `ComputeSalesCostByTransactionAsync`**: نفس ترتيب ونفس fallbacks المرآة حرفياً: بديل؟ CClass→AltCClass، Elite→AltElite??AltPremium، غيره→AltPremium / عادي: CClass→PurchasePriceCClass، Elite→PurchasePriceElite??PurchasePrice، غيره→PurchasePrice. الشرطية subquery على ProductFactoryAlternatives داخل الاستعلام.
- **القاعدة الذهبية**: «تكلفة الفاتورة = قيمة مرآتها الشرائية تقريباً (قبل الخصومات اليدوية)» — مصدر الحقيقة الوحيد هو منطق GetPurchasePriceByTier.
- مثال المستخدم: الربح سيظهر 408,700−325,700 = 83,000 (≈25.51% على التكلفة).
- **البناء**: ✅ 0/0. **الملف المعدل (1)**: `Services/InvoiceService.cs` (الدالة فقط).

### ✅ ما نُفّذ اليوم 5 (الكروت الإحصائية تتبع كل الفلاتر — مبني 0/0):
- **الملاحظة**: `LoadStats` كان يبعت للتاريخ والنوع فقط → فلتر الموظف/الحالة/السداد/البحث ما كانش بيأثر على الكروت.
- **الحل الاحترافي (مصدر فلترة وحيد)**: `ApplyInvoiceFiltersAsync(query, filter)` — فيها كل فلاتر القائمة (بحث عربي/عميل/مخزن/موظف/تواريخ/حالة/طريقة دفع/تسليم/سداد/متأخرة)؛ تستدعياها `GetInvoicesAsync` و `GetStatsAsync(InvoiceFilterDto)` الجديدة → **تطابق كامل جدول↔كروت**.
- Overload قديم `GetStatsAsync(from,to,type)` بقى يندمج (delegate) في الجديدة → شاشة FactoryPurchases شغالة زي ما هي.
- الكروت بتفضل تستثني الملغي دايماً (السلوك القائم). لو فلتر الحالة=ملغييّة → الكروت أصفار (طبيعي).
- `SalesList.LoadStats` → `GetStatsAsync(_filter)`.
- **البناء**: ✅ 0/0.
- **الملفات المعدلة في الجولة (3)**: `Services/IInvoiceService.cs` / `Services/InvoiceService.cs` / `Components/Pages/Sales/SalesList.razor`.

### ✅ ما نُفّذ اليوم 4 — مُصحَّح نهائياً (فلتر الموظف: نشط + قسم «المبيعات» — مبني 0/0):
- ⚠️ **تصحيح مهم من المستخدم**: المقصود **القسم في HR** (`Employees.Department`) وليس دور المستخدم (`Users.Role`). أول تنفيذ كان بدور Sales — اتصلح.
- المعيار النهائي في `GetInvoiceEmployeesAsync`:
  1. `Employee.Department == EmployeeDepartments.Sales` («المبيعات» — **مطابقة تامة** بتأكيد المستخدم؛ الثابت موجود أصلاً في DTOS/EmployeeDto.cs)
  2. `Employee.Status == EmployeeStatuses.Active` («نشط») مع قبول «Active» احتياطاً (نمط AttendanceService الثنائي اللغة)
  3. وبينهم من لهم فواتير بالنوع المطلوب (تقاطع).
- الموظف الموقوف/المستقيل/المنقول من قسم المبيعات يختفي من قايمة الفلتر — وفواتيره تفضل ظاهرة عادي.
- **البناء**: ✅ 0/0.
- **الملفات المعدلة في جولة فلتر الموظف كاملة (4)**: `DTOS/InvoiceDto.cs` (EmployeeId في FilterDto + نوع InvoiceEmployeeDto) / `Services/IInvoiceService.cs` (GetInvoiceEmployeesAsync) / `Services/InvoiceService.cs` (الشرط في GetInvoicesAsync: Sale فقط + تنفيذ القايمة بالقسم/الحالة) / `Components/Pages/Sales/SalesList.razor` (الدروب داون + تحميل + مسح عند التبديل).

### ✅ ما نُفّذ اليوم 3 (فلتر الموظف في قائمة الفواتير — مبني 0/0):
- **الطلب**: فلتر بالموظف اللي عمل الفاتورة في `SalesList`.
- **التنفيذ**: `InvoiceFilterDto.EmployeeId` (int?) + DTO جديد `InvoiceEmployeeDto` (EmployeeId/FullName) + `IInvoiceService.GetInvoiceEmployeesAsync(transactionType)` — يرجّع **الموظفين الذين لهم فواتير فعلاً** (Distinct من Transactions×Employees بالاسم). الشرط في `GetInvoicesAsync`: **لفواتير Sale فقط** (لأن EmpId في الشراء = المورد) — حماية خدمية + الدروب داون مخفي في تبويب الشراء + يُمسح عند تبديل التبويب.
- الواجهة: MudSelect «الموظف» (Placeholder) بعد «السداد» — ValueChanged → OnFilterChanged (تحديث ناعم) — يُحفظ مع حالة الفلاتر في localStorage تلقائياً (Serialize كامل للـ filter).
- **البناء**: ✅ 0/0. ملفات الجولة: InvoiceDto.cs / IInvoiceService.cs / InvoiceService.cs / SalesList.razor.
- ملاحظة أدوات: edit_file فشل مؤقتاً (validation) — استُخدم python عبر bash بنجاح.

### ✅ ما نُفّذ اليوم 2 (زر «إضافة دفعة» → شاشة المدفوعات مباشرة — مبني 0/0):
- **الطلب**: في قائمة الفواتير وتفاصيل الفاتورة — زر «إضافة دفعة» الأخضر لا يفتح الدايلوج؛ ينتقل مباشرة إلى شاشة المدفوعات.
- **الاكتشاف**: شاشة المدفوعات المستقلة `Components/Pages/Payments/PaymentForm.razor` (route `/payments/new`) **تدعم مسبقاً** باراميترات URL: `type` (نوع الفاتورة) + `invoice` (تُختار الفاتورة تلقائياً عبر SearchInvoicesAsync → OnInvoiceSelected بتحميل الرصيد/التحليل/التاريخ) + `edit` (تعديل دفعة).
- **SalesList.razor**: زر الدفعة → `GoToAddPayment(invoice)` → `NavigateTo($"/payments/new?type={_activeTab}&invoice={id}")` (type = Sale/Purchase حسب التبويب). **حُذف نهائياً**: دايلوج الدفعة + حقوله + `_cashBoxes` وتحميلها + OpenAddPaymentDialog/ExecuteAddPayment. (بقيت دايلوجات الإلغاء/الحذف/طلب التعديل).
- **InvoiceDetails.razor**: زر «إضافة دفعة» → `GoToAddPayment()` → `/payments/new?type={TransactionType}&invoice={TransactionId}`. **حُذف**: الدايلوج + الحقول + `_cashBoxes`/تحميلها + OpenAddPaymentDialog/SetPaymentByPct/ExecuteAddPayment.
- **لماذا أفضل** (رأي أُرسل للمستخدم): الشاشة المستقلة أغنى (رصيد العميل، تحليل الدفعة، كشف التكرار، دايلوج تأكيد، سجل مدفوعات) = مصدر حقيقة واحد بدل منطق مكرر مصغر في شاشتين.
- **البناء**: ✅ 0/0 (2026-09-15 مساءً). الملفات المعدلة اليوم (2 جديدة + 4 السابقة = 6): InvoiceDto.cs / InvoiceService.cs / SalesList.razor / InvoiceDetails.razor.

### ✅ ما نُفّذ اليوم (ربح فواتير البيع — جاهز للنسخ والتجربة):
- **القرارات المعتمدة**: الربح بدون أي رسوم (صافي الأصناف − التكلفة)؛ نسبة + مبلغ على مستوى الفاتورة (ليس بجوار المنتجات)؛ **Admin + AccountManager فقط**؛ **الممنوع: تغيير العميل نهائياً**؛ **فاتورة مسددة بالكامل (Paid) = ممنوع تعديلها** (قاعدة للتعديل الكامل القادم).
- **DTOS/InvoiceDto.cs**: `TotalCost/GrossProfit/ProfitMarginPercentage` (nullable) على `InvoiceListDto` و`InvoiceDetailsDto`.
- **Services/InvoiceService.cs**: `CanViewInvoiceProfit()` (Admin/SystemRoles.Admin/AccountManager/SystemRoles.AccountManager) + `ExtractTierFromNotes()` (منهج العروض) + `ComputeSalesCostByTransactionAsync()` (Tier→PurchasePriceCClass / Elite??Premium / PurchasePrice)؛ الحساب في `GetInvoicesAsync` (فواتير Sale فقط) وفي `GetInvoiceDetailsAsync`. الربح = (NetTotalAmount ?? TotalAmount) − TotalCost، الهامش = Gross/Cost×100 (نفس مرجعية العروض).
- **SalesList.razor**: `_canSeeProfit` + عمود «الربح» (مبلغ + شارة MudChip ≥30 أخضر / ≥15 برتقالي / أقل أحمر) بعد عمود «الإجمالي» — لتبويب البيع فقط.
- **InvoiceDetails.razor**: `_canViewProfit` + صفّا «تكلفة الأصناف» و«ربح الفاتورة (مبلغ+شارة%)» بعد «نسبة السداد» (ليست للشراء). تنبيه: الشاشة تستخدم `_details.X` (الـ wrapper) وليس `inv.X` لأن inv = InvoiceFormDto.
- **البناء**: ✅ 0/0 (2026-09-15). الطباعة **بدون** الربح عمداً (حصانة معلومات التكلفة).
- الملفات المعدلة (4): InvoiceDto.cs / InvoiceService.cs / SalesList.razor / InvoiceDetails.razor — كلها M في git.

### ✅ ما نُفّذ اليوم 7 (التعديل الكامل للفاتورة + إصلاح عرض الرسوم — مبني 0/0):
**قرارات المستخدم النهائية (2026-09-15 مساءً):**
1. **العمولة مغلقة نهائياً** (تحقق: النظام غير مفعل — جدول فارغ، الرابط معطل، لا شاشة).
2. **استقلال تام**: تعديل فاتورة البيع **لا يعدل** المرآة الشرائية والعكس — كل فاتورة كيان مستقل.
3. **الأصناف**: تعديل كمية/سعر + **استبدال الصنف لصنف آخر** مع تحديث ما يلزم — **بدون إضافة/حذف صفوف**.
4. **الرسوم في العرض**: معاينة/مقدم **لا تظهر كبند رسوم إطلاقاً** (ضمن السداد) — الباقي يظهر مضافاً على القيمة (تفاصيل + طباعة).
5. **الترتيب**: التعديل الكامل فوراً مع إصلاح الرسوم في نفس الدفعة.

**المنفذ:**
- **`UpdateInvoiceFullyAsync`** (خدمة + واجهة): صلاحية خدمية Admin/AccountManager؛ سبب إلزامي (FullEditReason)؛ منع Cancelled/Paid؛ العميل/المورد ثابت؛ نفس الصفوف فقط (id match — لا إضافة/حذف)؛ إعادة حساب المجاميع (الرسوم تبقى من transaction.TotalChargesAmount لمنع الازدواج)؛ منع الإجمالي الجديد < المدفوع؛ **تصحيح المخزون تلقائياً**: بيع = عكس قديم + فحص توفر + تطبيق جديد (refs «SaleInvoiceEdit»، تخطي الصفوف غير المتغيرة)؛ شراء مستلم = عكس/تطبيق («PurchaseInvoiceEdit») وغير مستلم بلا حركات؛ تفاصيل in-place (استبدال صنف + tier normalized + Notes retag)؛ الهيدر كامل (مخزن/تاريخ الفاتورة/استحقاق/دفع/تسليم/ملاحظات/فرصة)؛ InvoiceStatus يعاد حسابه؛ Audit FullEdit قبل→بعد + إشعار. المرآة **لا تُلمس**.
- **InvoiceForm**: `_canFullEdit`؛ للصلاحيين: تفعيل كمية/سعر/خصم/مخزن/تاريخ + زر **استبدال الصنف** (دايلوج بحث: بيع=SearchAvailableSaleProducts للعميل/المخزن، شراء=SearchShowroomProducts؛ السعر المقترح يتحدث حسب tier للصف) + دايلوج تأكيد (قبل→بعد + مدفوع + متبق + سبب إلزامي) → UpdateInvoiceFullyAsync. لغيرهم: القراءة فقط + تنبيه «استخدم طلب تعديل» (السلوك القديم محفوظ). حارس تحميل: Paid/Cancelled → رجوع برسالة.
- **الحمايات في القوائم**: SalesList زر طلب التعديل + Details زر «تعديل الفاتورة»: منع على Paid (والتفاصيل بقت تسمح بزر التعديل للمشتريات أيضاً).
- **الرسوم (عرض)**: Details + Print يعرضان فقط غير (Inspection/Advance) عبر `ChargeTypes.AddsToPaid` — صف الملخص «رسوم إضافية +» من TotalChargesAmount صحيح أصلاً. `InvoiceChargeDto.ChargeType` أُضيف ويُعبأ من الخدمة.
- **ملاحظات**: InvoiceItemDto.TotalAmount محسوبة (قراءة فقط)؛ MudAutocomplete SearchFunc توقيعه (string, CancellationToken)؛ المرتجعات غير منفذة في الكود → لا حماية مرتجعات حالياً (تُضاف عند تفعيلها).
- **البناء**: ✅ 0/0. **الملفات (7)**: InvoiceDto.cs / IInvoiceService.cs / InvoiceService.cs / InvoiceForm.razor / InvoiceDetails.razor / InvoicePrint.razor / SalesList.razor.

### ✅ ما نُفّذ اليوم 8 (تحسينات UX المعتمدة + سجل التعديلات + الاسترجاع — مبني 0/0):
**قرار المستخدم**: موافقة على كل الاقتراحات — «اعملهم كلهم وطبعاً لصلاحية الأدمن ومدير الحسابات».

**المنفذ:**
1. **سجل تعديلات الفاتورة (Drawer)**: مكوّن مشترك جديد `Components/Shared/InvoiceEditHistoryDrawer.razor` (MudDrawer Anchor.End + Timeline ملون حسب نوع الحركة: إنشاء/تعديل عام/تعديل كامل/اعتماد طلب/رفض طلب/إلغاء). مصادر البيانات: حقول Edit* على Transactions + سجل `AuditLogs` (TableName=Transactions). زر «سجل التعديلات» في **SalesList** (أيقونة History لكل صف) و**InvoiceDetails** (زرOutlined). للتعديل الكامل: ملخص «الإجمالي: قديم ← جديد + عدد الأصناف» (من JSON الـ Old/New).
2. **الاسترجاع (Undo)**: زر «استرجاع هذه النسخة» على بنود FullEdit — **Admin/AccountManager فقط** (فحص خدمي في `RestoreInvoiceSnapshotAsync` + إخفاء الزر) — سبب إلزامي — يبني InvoiceFormDto من JSON النسخة القديمة (fallback للحقول الناقصة من النسخ القديمة) ويستدعي UpdateInvoiceFullyAsync (كل الحمايات/المخزون/Audit يشتغلون تلقائياً) — الاسترجاع نفسه يتسجل FullEdit في السجل.
3. **بحث الاستبدال بالكود**: «كود المنتج» في النظام = ProductId (لا يوجد حقل كود مستقل). دالتا البحث (SearchProductsForPartyAsync/SearchShowroomProductsAsync) بقت تطابق أيضاً رقم المنتج (numeric input == ProductId) + نتايج الاستبدال تعرض (#code) جنب الاسم.
4. **تقريب الخصم لأقرب 100 ج**: في `CalculateTotals` (مصدر وحيد — يسري على الإنشاء والتعديل): مبلغ أو نسبة → تقريب AwayFromZero لأقرب 100 + إعادة اشتقاق النسبة/المبلغ + clamp [0, Total]. **تم تنبيه المستخدم أنه عام على الإنشاء أيضاً**.
5. **رسوم إضافية من داخل التعديل الكامل**: `_newFullEditCharges` (شحن/تركيب/أخرى فقط — منع خدمي لمعاينة/مقدم) → تُدرج في AdditionalCharges (Status=Applied + TransactionId) + تضاف على TotalChargesAmount/GrandTotal → تظهر تلقائياً في التفاصيل/الطباعة. تعديل/حذف رسوم قديمة غير مسموح.
6. **دايلوج التأكيد المطوّر**: جدول تفاصيل التغييرات (استبدال صنف A←B / كمية / سعر من اللقطة `_initialEditItems`) + ملخص الرسوم الجديدة + ملاحظة تقريب الخصم + (قبل→بعد موجود سابقاً).
7. **تحذير لوني**: فتح تعديل فاتورة عليها مدفوعات → تنبيه ⚠️ بقيمة المدفوع.
8. **شارة «معدّلة» 📝** في SalesList (EditStatus==Edited أو EditBy موجود) + Tooltip (مين/إمتى/السبب).

**ملفات الجولة (8 معدل + 1 جديد):**
- جديد: `Components/Shared/InvoiceEditHistoryDrawer.razor`
- `DTOS/InvoiceDto.cs` (NewCharges + InvoiceEditHistoryDto/InvoiceAuditEntryDto/InvoiceSnapshotDto/InvoiceSnapshotItemDto)
- `Services/IInvoiceService.cs` (GetInvoiceEditHistoryAsync + RestoreInvoiceSnapshotAsync مع reason)
- `Services/InvoiceService.cs` (تقريب الخصم + بحث بالكود ×2 + NewCharges + snapshot موسع + History + Restore)
- `Components/Pages/Sales/InvoiceForm.razor` (لقطة + رسوم جديدة + تحذير + فروق في التأكيد + كود في نتايج الاستبدال)
- `Components/Pages/Sales/SalesList.razor` (زر السجل + شارة 📝 + Drawer)
- `Components/Pages/Sales/InvoiceDetails.razor` (زر السجل + Drawer)
- `Components/Pages/Sales/InvoicePrint.razor` (من جولة الرسوم — فلتر الرسوم ضمن السداد)
- ⚠️ `InvoiceJobOrder.razor` + `InvoiceJobOrderPrint.razor` معلّمين M في git **من جلسات قديمة سابقة** — لم يُلمسا في الجولات الأخيرة.

**البناء**: ✅ 0/0 (بعد إصلاح: Size.Tiny غير موجود، deconstruct 3-عناصر، bind-Visible لا يعمل مع EventCallback مخصص → Visible + VisibleChanged=method).

### 📌 ملاحظات المستخدم على التعديل الكامل (2026-09-15 ليلًا — بانتظار التنفيذ بعد المناقشة):
1. **رسوم إضافية من داخل الفاتورة** (احتمال ضعيف لكن نعمل حسابنا): إمكانية إضافة رسوم إضافية (فوق قيمة الفاتورة) من داخل التعديل الكامل — تُضاف على GrandTotal.
2. **بحث الاستبدال بالكود**: دايلوج استبدال الصنف يبحث أيضًا بكود المنتج مع الاسم.
3. **الخصم مقرّب**: نسبة أو مبلغ، مقرّب لأقرب 100 جنيه.
4. **سجل تعديلات الفاتورة**: زر جديد في SalesList يفتح دايلوج احترافي/شريحة جانبية (drawer) بكل تعديلات الفاتورة بتصميم احترافي.
5. + اقتراحات UX إضافية مني للمناقشة قبل التنفيذ.

### ✅ إصلاح اليوم 9 (Drawer سجل التعديلات ماكانش بيفتح — مبني 0/0):
- **الشكوى**: زر «سجل التعديلات» في SalesList وInvoiceDetails ما بيعملش أي حاجة.
- **السبب**: منطق المكون كان معتمد على `OnParametersSetAsync` لتحريك الفتح — لكن لما `Visible=true` متكرر (نفس القيمة) مش بيشتغل، و`@bind-Open` الداخلي كان بيتعارض مع `_open` الداخلي.
- **الإصلاح في InvoiceEditHistoryDrawer**:
  1. `OnParametersSet`: `_open = Visible` (Visible مصدر الحقيقة الوحيد).
  2. `OnAfterRenderAsync`: تحميل التاريخ + صلاحية الاسترجاع عند الفتح الفعلي (مرة لكل TransactionId — `_renderedForId`).
  3. `MudDrawer Open="_open" OpenChanged="OnDrawerOpenChanged"` (بدون bind مزدوج — @bind-Open بيولد OpenChanged تلقائياً فأعطى RZ10010) — OnDrawerOpenChanged يزامن الـ parent عبر VisibleChanged.
  4. زر الفتح في SalesList يعمل toggle مع StateHasChanged، وفي Details كذلك.
- **البناء**: ✅ 0/0. **الملفات**: InvoiceEditHistoryDrawer.razor / SalesList.razor / InvoiceDetails.razor.

### ✅ إصلاح الجذر الحقيقي (Drawer كان وهمياً — مبني 0/0):
- **الاكتشاف الجذري**: `@ref` كان بيتعامل مع `InvoiceEditHistoryDrawer` كـ `ElementReference` مش component — لأن **`@using COCOBOLOERPNEW.Components.Shared` كانت ناقصة** في الصفحتين وغير موجودة في `_Imports.razor` ← المكون كان بيتترجم كعنصر HTML مجهول (لذلك «مش بيحصل أي حاجة» من أول مرة). البناء كان بينجح لأن Razor بيسمح بالتاج المجهول.
- **الحل**: إضافة `@using COCOBOLOERPNEW.Components.Shared` في SalesList وInvoiceDetails + **إضافة الدايم في `_Imports.razor`** (أي مكون Shared هيعرف تلقائياً مستقبلاً).
- **تحسين إضافي**: المكون بقى يفتح بنفسه عبر `OpenAsync(transactionId)` (بدل تمرير Visible/VisibleChanged) — `@ref` + OpenAsync = نمط موثوق. حذفت حقول الحالة من الصفحتين.
- **مصادر بيانات السجل** (توضيح للمستخدم): حقول Edit* على الفاتورة + جدول `AuditLogs` (السجل بيتكتب عند: إنشاء/تعديل هيدر/تعديل كامل FullEdit/اعتماد ورفض طلب/إلغاء). فاتورة جديدة بدون حركات = حالة «لا توجد حركات».
- **البناء**: ✅ 0/0. **الملفات**: InvoiceEditHistoryDrawer.razor / SalesList.razor / InvoiceDetails.razor / Components/_Imports.razor.
- **درس مسجل**: أي مكون جديد في Components/Shared لازم يكون معروف بالـ namespace (إما @using صريح أو في _Imports) — والتحقق بـ build يكشفه فوراً عبر خطأ @ref/ElementReference.

### ✅ إصلاح RZ10012 (MudDrawerContent مختلق — مبني 0/0):
- المستخدم أبلغ عن تحذير `RZ10012: Found markup element with unexpected name 'MudDrawerContent'` + زر السجل «ولا أي حاجة نهائياً» على جهازه.
- **السبب**: `MudDrawerContent` **غير موجود في MudBlazor** (9.4.0 ولا أي نسخة) — كان مكوّناً مختلقاً في المكون؛ الرندر بيحطه كتاج HTML مجهول فيكسر العرض، والتحذير يظهر في VS.
- **الإصلاح**: استبداله بـ `<div style="padding:8px 16px 24px; overflow-y:auto; height:calc(100% - 64px)">` — تم التحقق أن كل تاجات Mud المتبقية (12) موجودة فعلاً في المكتبة.
- **البناء**: ✅ 0/0. **الملف الوحيد المعدل**: `Components/Shared/InvoiceEditHistoryDrawer.razor`.
- ⚠️ **ملاحظة متابعة**: لو «ولا أي حاجة» استمرت على جهازه بعد نسخ الملف ده → الأرجح ملفات قديمة ناقصة النسخ (لازم نسخ الأربعة: Drawer + SalesList + InvoiceDetails + _Imports.razor) وإعادة بناء كاملة + مسح ذاكرة المتصفح (Ctrl+F5).

### ✅ تحويل السجل: Drawer → Dialog + تشخيص (مبني 0/0):
- بعد إصلاحين منطقيين بقي «ولا أي حاجة» على جهاز المستخدم رغم سلامة الكود هنا → تغيير استراتيجي:
  1. **تحويل المكون من MudDrawer إلى MudDialog** (الدايلوجات مثبتة أنها شغالة في بيئته — 4 في SalesList) — نفس المحتوى والـ Timeline، MaxWidth.Small + حد أقصى ارتفاع 65vh + زر إغلاق.
  2. **رسالة تشخيصية Snackbar** لحظة الضغط في الشاشتين + رسالة خطأ «المكون غير محمّل!» لو _historyDrawer=null.
- **مصفوفة التشخيص عند المستخدم**: (أ) رسالة + دايلوج = تم. (ب) رسالة بدون دايلوج = مشكلة MudBlazor (غير متوقع). (ج) لا رسالة إطلاقاً = الملفات الجديدة غير منسوخة/مشغّلة فعلاً (نسخة قديمة من الكود شغالة — يراجع مسار المشروع اللي بيشتغل E:\COCO BOLO... + إعادة Build + Ctrl+F5).
- **البناء**: ✅ 0/0. **الملفات (3)**: InvoiceEditHistoryDrawer.razor (Drawer→Dialog) / SalesList.razor / InvoiceDetails.razor (التشخيص).

### ✅ الدايلوج اشتغل + رجّعنا Drawer بإعدادات الـ Sidebar (مبني 0/0):
- **المستخدم أكّد**: الدايلوج اشتغل تمام → الكود سليم 100% والمشكلة كانت في MudDrawer نفسه.
- **السبب الجذري المكتشف بالدليل**: الوحيد الشغال في المشروع كله هو Sidebar في MainLayout بـ `Anchor="Anchor.Right"` صريح. مكوننا كان `Anchor.End` — وفي RTL بيفتح خارج الشاشة (غير مرئي).
- **الإصلاح**: الرجوع لـ Drawer بنفس إعدادات الـ Sidebar: `Anchor="Anchor.Right" Elevation="20" Temporary Width="480px" Overlay=true OverlayOpacity=0.45` + إرجاع MudDrawerHeader بزر ×. دايلوج تأكيد الاسترجاع بقي MudDialog (صحيح). رسائل التشخيص ما زالت في الزرين (تُزال بعد التأكيد النهائي).
- **البناء**: ✅ 0/0. **الملف الوحيد المعدل**: `Components/Shared/InvoiceEditHistoryDrawer.razor`.
- **التسليم المتبقي للمستخدم**: نسخ الملف الواحد → Build → تجربة. لو اشتغل: نزيل رسائل التشخيص (ملفين SalesList/InvoiceDetails).

### ✅ الحل النهائي المؤكد: لوحة HTML/CSS خالص منسوخة من شاشة المستخدم نفسها (مبني 0/0):
- **المستخدم أشار لشاشته الشغالة** `/crm/lost-recovery/report` → فحصها كشف الحقيقة: اللوحة الجانبية فيها **مش MudDrawer** — إنما HTML/CSS خالص: `.rp-overlay` (position:fixed inset:0 z-index:1300 flex) + `.rp-drawer` div أبيض بعرض min(460px,94vw) بأنيميشن slide + فتح بشرط @if — من غير أي مكوّن MudBlazor. MudDrawer غير مستخدم في أي شاشة غير الـ Sidebar (MainLayout بـ Anchor.Right + Responsive).
- **الإصلاح النهائي**: إعادة كتابة `InvoiceEditHistoryDrawer.razor` كلياً بالطريقة نفسها: `.ieh-overlay/.ieh-drawer` بنفس قيم CSS (z-index:1290 — تحت طبقة دايلوج MudBlazor ليعمل تأكيد الاسترجاع فوقها) + فتح بـ @if(_open) + OpenAsync نفسها. دايلوج تأكيد الاسترجاع بقي MudDialog. الشكل نفسه: Timeline ملون + ملخص الإجمالي قبل←بعد + استرجاع + سجل فارغ واضح.
- **درس جوهري مسجل**: في هذا المشروع — اللوحات الجانبية المنبثقة تُبنى HTML/CSS خالصاً (نمط rp-drawer) ولا يُستخدم MudDrawer إلا للـ Sidebar الرئيسي.
- **البناء**: ✅ 0/0. **الملف الوحيد**: `Components/Shared/InvoiceEditHistoryDrawer.razor` (نسخة كاملة — استبدال كامل للملف عند المستخدم).
- ملاحظة: رسائل التشخيص لا تزال في SalesList/InvoiceDetails — تُزال بعد تأكيد المستخدم.

### ✅ اليوم 10: تفاصيل كل حركة في السجل + تصميم مطابق لشاشته (مبني 0/0):
- **شكوى المستخدم**: (1) السجل بيعرض «إنشاء/تعديل» بس من غير أي تفاصيل إيه اللي حصل (2) شكل اللوحة مش زي شاشة استرداد الخاسر.
- **السبب**: التفاصيل كانت لحركات FullEdit فقط + كانت تعتمد ملخصاً مقتضباً؛ والتصميم كان Timeline نقاط مختلف عن شكل كروت شاشته.
- **المنفذ**:
  1. **تفاصيل لكل نوع حركة** (ComputeChanges بـ JsonDocument متسامح): FullEdit = كل المبالغ المتغيرة (أصناف/خصم/صافي/رسوم/إجمالي) + المخزن + التواريخ + الدفع + التسليم + **فروق الأصناف سطراً بسطر** (استبدال صنف A←B بالأسماء / كمية / سعر)؛ Update = هيدر (ملاحظات/استحقاق/تسليم/دفع)؛ Insert = قيمة الإنشاء وعدد الأصناف؛ Cancel = سبب الإلغاء؛ EditRequest/Approve/Reject = السبب/الملاحظات.
  2. **عرض التغيير**: قديم (أحمر مشطوب) ← جديد (أخضر عريض) — واضح فوراً.
  3. **تصميم مطابق لشاشة استرداد الخاسر**: كروت بسيطة بشارة حركة ملونة (pill) + تاريخ بنفس ستايل + خط تغييرات داخلي أبيض — بلا نقاط Timeline.
  4. **الخدمة**: النسخ المحفوظة بقت تتضمن **أسماء المنتجات + سبب التعديل (Reason)** — للتعديلات الجديدة؛ القديمة تظهر #ProductID fallback.
- **البناء**: ✅ 0/0 (بعد إصلاحات: Reason في DTOs، using var? غير صالح، LogAsync<object> لكسر تعارض الأنواع anonymous + using System.Text.Json في الخدمة).
- **الملفات (3)**: DTOS/InvoiceDto.cs / Services/InvoiceService.cs / Components/Shared/InvoiceEditHistoryDrawer.razor (استبدال كامل).
- ⚠️ ملاحظة: تفاصيل كاملة متاحة للحركات الجديدة بعد النسخ؛ الحركات القديمة القابلة للتحليل ستظهر المتاح منها.

### ✅ اليوم 10-ب: إصلاح تغطية الهيدر للوحة السجل (مبني 0/0):
- **شكوى المستخدم**: اللوحة الجانبية بتتفتح لكن رأسها متغطي تحت الهيدر العلوي (مش ظاهرة بالكامل).
- **السبب المؤكد**: فحص MudBlazor.min.css الرسمي لنسخة 9.4.0 → `.mud-appbar` = `z-index: var(--mud-zindex-appbar)` والافتراضي **1300**، واللوحة كانت 1290 (أقل) → الهيدر يرسم فوق رأس اللوحة.
- **الإصلاح (سطر واحد)**: `.ieh-overlay` في InvoiceEditHistoryDrawer.razor → `z-index: 1320` (فوق appbar 1300، تحت dialog/popover 1400 → دايلوج تأكيد الاسترجاع فوقها شغال، snackbar 2000 فوق الكل).
- **📜 درس دائم**: أي لوحة/عنصر fixed على مستوى الصفحة في المشروع → z-index **1320** (المجال الآمن 1301–1399). لا يُستخدم أقل من 1300 أبداً.
- **الملف (1)**: Components/Shared/InvoiceEditHistoryDrawer.razor.
- ⚠️ ملاحظة بناء: /swapfile1 القديم root-owned بيفضل موجود — swapon شغال عليه مباشرة (mkswap يرفض لأنه مركّب أصلاً؛ تجاهَل بأمان).
### ✅ اليوم 10-ج: إرجاع الأيقونات + التسلسل الزمني للوحة السجل (دمج مع نسخة التفاصيل) — مبني 0/0:
- **ملاحظة المستخدم**: «انت كنت عامل أيقونات وتسلسل زمني ليه شيلتهم؟» — كانت في النسخة الأولى (Timeline) وسقطت عند إعادة الكتابة لكروت CRM. اعترفت بالغلط ودمجتهم.
- **المنفذ (نفس الملف InvoiceEditHistoryDrawer.razor)**:
  1. شريط تمهيدي «📜 التسلسل الزمني — من الأحدث للأقدم» فوق القائمة.
  2. خط زمني رأسي RTL (`.ieh-list::before` عند right:20px بتدرج بنفسجي→رمادي) يمر خلف كل الكروت.
  3. أيقونة دائرية 42px لكل حركة (`.ieh-ico` بنفس ألوان الشرائح a-ins/a-edit/a-upd/a-appr/a-rej/a-req/a-canc) عليها MudIcon: Insert=ReceiptLong / Update=Tune / FullEdit=EditNote / EditRequest=Send / EditApprove=CheckCircle / EditReject=Cancel / Cancel=Block / fallback=History — الكروت مزاحة بـmargin-right:58px والأيقونة في الهامش على الخط.
  4. كل التفاصيل (ComputeChanges/السبب/الاسترجاع/الألوان) كما هي بدون أي فقد.
- **الملف (1)**: Components/Shared/InvoiceEditHistoryDrawer.razor فقط.
- درس: عند إعادة كتابة واجهة بطلب المستخدم، العناصر اللي أعجبته قبل كده تُدمج ولا تُحذف — اسأل أو احفظها.
### ✅ اليوم 10-د: دعم حركة UpdateDeliveryStatus في لوحة السجل (مبني 0/0):
- **ملاحظة المستخدم**: فيه نوع حركة نسيته — UpdateDeliveryStatus (بتتسجل من SalesDeliveryStatusService.UpdateDeliveryStatusAsync عند تحديث حالة التسليم من شاشات التوصيل).
- **بياناتها المسجلة (كانت كاملة أصلاً)**: Old/New = DeliveryEmployeeId/DeliveryEmployeeName/IsDelivered/DeliveredAt/DeliveredNotes + New فقط: RequestedStatus.
- **المنفذ (InvoiceEditHistoryDrawer.razor فقط)**: case في ComputeChanges (الحالة المطلوبة/موظف التوصيل/حالة التسليم/تاريخ التسليم/ملاحظات التسليم) + شارة a-del تركوازي (#ccfbf1/#0f766e) + Label «تحديث حالة التسليم» + أيقونة LocalShipping.
- **الملف (1)**: Components/Shared/InvoiceEditHistoryDrawer.razor.
- درس: أي LogAsync جديد بـTableName="Transactions" يظهر تلقائياً في اللوحة — لازم يضاف لخريطة (Label/Icon/Chip/ComputeChanges) أو ه يعرض خام.
### ✅ اليوم 10-هـ: دعم حركة ReceivePurchaseInvoice في لوحة السجل (مبني 0/0):
- **سؤال المستخدم**: «هي دي كمان نسيناها ولا عملت حسابي؟» — كانت **غير مدعومة** (تظهر خام)؛ أُضيفت.
- **بياناتها المسجلة (InvoiceService.ReceivePurchaseInvoiceAsync ~1758)**: OldData=null؛ NewData={TransactionId, ReferenceNumber, WarehouseId, DeliveredAt, DeliveredNotes}. بتتسجل عند استلام فاتورة شراء وإدخال الأصناف للمخزن (UpdateStockAsync لكل صنف + IsDelivered=true).
- **المنفذ (InvoiceEditHistoryDrawer.razor فقط)**: case «المخزن المستلَم إليه/تاريخ الاستلام/ملاحظات الاستلام» + شارة a-recv ليموني (#ecfccb/#3f6212) + Label «استلام فاتورة شراء» + أيقونة MoveToInbox.
- **الملف (1)**: Components/Shared/InvoiceEditHistoryDrawer.razor.
- **📜 خريطة الحركات المدعومة باللوحة الآن (9)**: Insert / Update / FullEdit / UpdateDeliveryStatus / ReceivePurchaseInvoice / EditRequest / EditApprove / EditReject / Cancel — أي ActionType جديد غريب يعرض خام → أضف فوراً (Chip/Label/Icon/ComputeChanges).
### ✅ اليوم 10-و (ختام جلسة 2026-09-16 — مبني 0/0):
- **تأكيد المستخدم النهائي**: «ممتاز جدا جدا جدا» — اللوحة مكتملة ومعتمدة: فتح + تفاصيل كل حركة + شكل مطابق لشاشته + إصلاح تغطية الهيدر (1320) + أيقونات وتسلسل زمني + حركتا UpdateDeliveryStatus وReceivePurchaseInvoice.
- **حُذفت رسائل التشخيص المؤقتة** من `SalesList.razor` و`InvoiceDetails.razor` (Snackbar Info/Error داخل OpenEditHistory فقط — لا شيء آخر لُمس).
- **سُجّل نمط اللوحة الجانبية** في قسم «🧩 نمط اللوحة الجانبية المعتمد» أعلى هذا الملف — بأمر المستخدم — لإعادة استخدامه في شاشات قادمة.
- **الملفات (2، تنظيف فقط)**: Components/Pages/Sales/SalesList.razor / Components/Pages/Sales/InvoiceDetails.razor.

### ✅ اليوم 10-ز: قفل سجل التعديلات على Admin + مدير الحسابات فقط (مبني 0/0):
- **تصحيح صريح من المستخدم**: «سجل التعديلات م يظهرش إلا للادمن وكذلك مدير الحسابات فقط — انا بتكلم على الفواتير» — كان الزر ظاهر لكل من يفتح شاشة الفواتير (غلط).
- **المنفذ (3 ملفات)**:
  1. `SalesList.razor`: أيقونة السجل في جدول الفواتير داخل `@if (_canViewHistory)` — الحقل بنفس صلاحية الربح (Admin/SystemRoles.Admin/AccountManager/SystemRoles.AccountManager).
  2. `InvoiceDetails.razor`: زر «سجل التعديلات» داخل `@if (_canViewHistory)` بنفس المنطق.
  3. `InvoiceEditHistoryDrawer.razor`: حماية داخلية في `OpenAsync` — من غير الصلاحية تُقفل اللوحة فوراً (دفاع ثاني لو اتفتح من أي مكان آخر مستقبلاً).
- **القاعدة الدائمة**: أي استخدام مستقبلي للوحة السجل = Admin + مدير الحسابات فقط (زر مخفي + اللوحة ترفض بنفسها). زر الاسترجاع كان مقفولاً عليهم أصلاً (_canRestore).
### ✅ اليوم 10-ح: قفل تعديل فواتير البيع على Admin + مدير الحسابات فقط (مبني 0/0):
- **إنذار صريح من المستخدم**: «تعديل الفاتورة الكامل أيضاً صلاحية الأدمن ومدير الحسابات — أنا معدّك وقايلك الموضوع ده».
- **الوضع قبل الإصلاح**: المحرك كان مقفولاً (الخدمة ترفض غير Admin/AM + الأصناف ReadOnly في الفورم لغيرهم) — لكن **زر «تعديل الفاتورة» في InvoiceDetails كان ظاهراً لأي موظف عنده claim التعديل** (بيفتح له شاشة التعديل بوضع تعديل الهيدر فقط)، **ورابط /sales/invoices/{id}/edit كان بيتفتح لأي حد** بلا فحص.
- **الإصلاح (2 ملف)**:
  1. `InvoiceDetails.razor`: زر «تعديل الفاتورة» لفواتير البيع = `_canApproveEdit` (Admin/AM) فقط + شروط الحالة كما هي؛ **فواتير الشراء لم تُمس** (`_canEdit` للفاكتوري كما هي).
  2. `InvoiceForm.razor`: بعد تحميل الفاتورة في وضع التعديل — لو بيع وليست Admin/AM → رسالة تحذير + redirect لشاشة التفاصيل (حماية الرابط المباشر).
- **طبقات قفل التعديل النهائية (فواتير البيع)**: زر مخفي → الرابط يرفض → الفورم يمنع → الخدمة ترفض (HttpContext roles) → السجل يسجل كل محاولة ناجحة. الاسترجاع يمر عبر نفس الدالة = مقفول تلقائياً.
- **لا يزال كما هو**: «طلب تعديل» متاح للموظفين (ده هدفه أصلاً)، وتعديل المشتريات للفاكتوري، والصلاحيات الأخرى.
- **القاعدة الدائمة المحدثة**: كل عمليات تعديل فواتير البيع (كامل/هيدر) = Admin + مدير الحسابات فقط؛ الموظف يطلب ومدير الحسابات يوافق وينفذ.
### ✅ اليوم 11 (2026-09-16 مساءً): إصلاحات شاشة «متابعة التسليمات» الشاملة — مبني 0/0:
- **قرارات المستخدم المعتمدة**: (1) المبالغ تظهر فقط للبائع/الادمن/مدير الحسابات/المحاسب — في كل الشاشات بلا استثناء (2) الفاتورة عليها متبقٍ → لا تسليم إلا بموافقة الأدارة (3) المندوب هو من يسلم لكن بإذن — اختار **سيناريو (أ): طلب إذن جوه النظام** (4) الطباعة = إذن تسليم **بدون أسعار** للجميع (5) عرض المنتجات = مبدّل كروت↔جدول (6) **ممنوع أي شارة مالية للمتبقي** في القائمة لغير المصرح.
- **المنفذ (7 ملفات)**:
  1. `Services/DeliveryPermissions.cs`: +`CanOverrideRemaining` = Admin/AccountManager فقط.
  2. `Services/SalesDeliveryStatusService.cs`: قفل في `UpdateDeliveryStatusAsync` (متبقٍ>0 + غير مصرح + لا إذن ممنوح → رفض برسالة المستخدم الحرفية) + منع تسليم الملغي + توثيق «تم التسليم بموافقة X» تلقائياً في DeliveredNotes + `RequestDeliveryPermissionAsync` (AuditLog Action=DeliveryPermissionRequest + NotifyRoleAsync لـAdmin وAccountManager + منع تكرار المعلق) + `GrantDeliveryPermissionAsync` (فحص HttpContext Admin/AM + AuditLog Action=DeliveryPermissionGranted + AddAsync إشعار لطالب الإذن) + `GetDeliveryPermissionStatesAsync` (دفعة من AuditLogs) + IHttpContextAccessor مُضاف للكونستركتور.
  3. `Services/ISalesDeliveryStatusService.cs`: التوقيعات الثلاثة.
  4. `DTOS/DeliveryDto.cs`: +`DeliveryPermissionStateDto`.
  5. `DeliveryDetailDialog.razor`: **إصلاح تسريب الأسعار** (كان بلا أي فحص): السعر/الإجمالي/الملخص المالي بـ_canSeeAmounts + شريط المتبقي (تحذير/طلب/ممنوح/منح) + حراس الحفظ + موافقة صريحة للمصرح.
  6. `SalesDeliveryStatus.razor`: التأكيد السريع بقاعدة المتبقي (غير المصرح → رسالة + زر طلب إذن) + شارتا «طلب إذن معلق» و«إذن ممنوح: فلان» في عمود الحالة (غير مالية — مسموحة للجميع) + تحميل الحالات بالجملة.
  7. `Sales/DeliveryDetail.razor`: مبدّل كروت↔جدول (الأسعار بـ_canSeeAmounts) + شريط المتبقي + الحراس + **ورقة طباعة «إذن تسليم» بدون أسعار** (A4، بيانات عميل/أصناف/كميات/توقيعات، visibility trick + @@media print) + جدول بتمرير أفقي للموبايل.
  - +`InvoiceEditHistoryDrawer.razor`: خريطة حركتي DeliveryPermissionRequest/Granted (4 مواضع) — البناء النهائي 0/0.
- **حالة الطلب في AuditLogs**: آخر صف بين Request/Granted يحدد الحالة (Request أحدث = معلق؛ Granted أحدث = ممنوح). بلا جداول جديدة.
- **القواعد الدائمة**: التسليم عند وجود متبقٍ = Admin/AM مباشرة (بدون إذن) أو أي مندوب بإذن ممنوح؛ رسالة الرفض بنص المستخدم الحرفي؛ الأذون تنبه عبر الإشعارات الموجودة.
- **بانتظار اختبار المستخدم للشاشة كاملة**.
### ✅ اليوم 11-ب: تصحيح رابط إشعارات إذن التسليم + توثيق آلية الإذن (مبني 0/0):
- **تصحيح من المستخدم**: إشعارات طلب/منح إذن التسليم كانت formName="متابعة التسليم" (مش رابط) → أصبحت **formName="sales-delivery-status"** — وآلية الجرس (`NotificationBell.GetNotificationUrl`) مع RelatedId تفتح `/sales-delivery-status/{id}` = صفحة تفاصيل تسليم الفاتورة نفسها مباشرة. (3 مواضع في SalesDeliveryStatusService.cs: NotifyRoleAsync×2 + AddAsync×1).
- **📜 آلية إذن التسليم (الموثقة للمستخدم)**: بلا جدول جديد — تُسجل في **AuditLogs** (TableName="Transactions", ActionType="DeliveryPermissionRequest"/"DeliveryPermissionGranted", PrimaryKeyValue=معرّف الفاتورة, LoginName=الطالب/الموافق). حالة الإذن = آخر صف بين النوعين بترتيب AuditId (Request أحدث=معلق؛ Granted أحدث=ممنوح). تسليم فاتورة عليها متبقٍ لغير Admin/AM يتطلب صف Granted موجود؛ والخدمة تختتم DeliveredNotes بـ«تم التسليم بموافقة فلان رغم وجود مبالغ متبقية». الأذون تظهر تلقائياً في سجل تعديلات الفاتورة (مخطوطة في اللوحة) ولوحة التدقيق.
- **الملف المعدل (1)**: Services/SalesDeliveryStatusService.cs.
### ✅ اليوم 11-ج (2026-09-16 ليلًا): تطوير تصميم شاشات التسليمات (دفعة معتمدة) — مبني 0/0:
- **المعتمد من المستخدم**: (1)+(2) هوية النظام + أمان الدارك مود (3) زرار تأكيد ثابت للموبايل (6) كشف تسليم يومي مطبوع (7) زر اتصال بالعميل. **قيد صارم: مفيش أي حاجة تتكسر في الورك فلو — صفر تغيير منطق**.
- **المنفذ (6 ملفات)**:
  1. `SalesDeliveryStatus.razor`: الهيدر بالهوية الكحلية/الدهبية (زي التوب بار — يعمل في الوضعين) + كروت الحالات أعيد تصميمها (سطح الثيم + شريط لون جانبي + أرقام بألوان palette بدل الألوان الصارخة) + النشط بإطار دهبي + زر «كشف التسليمات غير المسلَّمة» (طباعة) + اسم العميل رابط يفتح التفاصيل + ورقة طباعة الكشف (A4 عرضي، رقم/عميل/تليفون/عنوان/استحقاق/حالة/مندوب — بدون مبالغ + توقيع).
  2. `Sales/DeliveryDetail.razor`: الهيرو بهوية النظام (الدهبي var(--gold)) + بلاطات المالية بتنتات شفافة rgba (آمنة للدارك) + زر اتصال tel: في كارت العميل + **شريط «تأكيد التسليم» ثابت أسفل الموبايل** (≤960px فقط، z-index:60 تحت الدايلوجات، padding سفلي للكونتينر).
  3. `DeliveryDetailDialog.razor`: هيدر بالهوية + زر اتصال tel:.
  4. `SalesDeliveryStatusService.cs`: +`GetDailyDeliverySheetAsync(from,to)` — غير المسلَّم بحسب نافذة الفلتر (استحقاق)، join على Parties للتليفون/العنوان، سقف 200 صف.
  5. `ISalesDeliveryStatusService.cs` + `DeliveryDto.cs`: توقيع + `DailyDeliverySheetRowDto`.
- **ملاحظة**: زر الاتصال في التفاصيل/الدايلوج فقط (الفيو VwSalesDeliveryStatus مفيهوش تليفون — جلبه للقائمة يتطلب join في كل تحميل؛ مؤجل).
- **قواعد**: أي لون جديد في هذه الشاشات = palette vars أو تنتات rgba (ممنوع hex ثابت للخلفيات)؛ الهوية = كحلي #060C18→#132A47 + دهبي var(--gold).
- **بانتظار اختبار المستخدم للشكل الجديد**.
### ✅ اليوم 11-د (2026-09-16 ليلًا): شاشة «قائمة الأسعار» الاحترافية /products/price-list — مبني 0/0:
- **قرارات المستخدم المعتمدة**: صفحة جديدة بتصميم احترافي جداً + صلاحيات مطابقة لشاشة المنتجات حرفياً + الطباعة بـ3 إصدارات + تعديل مباشر للمصرح لهم + طلب تعديل لنفس الورك فلو + الكتالوج العام فقط (Product.Customer==null — منتجات JobOrder مستبعدة) + المتاح حسب الفرع (مفيش أسعار لكل فرع — التوفر فقط) + **الخصم على المنتج مؤجل بقرارنا الاتنين** (يحتاج migration — يناقش كمرحلة منفصلة لو قامت الحاجة).
- **الصلاحيات (مطابقة Products.razor)**: الرؤية = صلاحية frm_ProductList:View أو Admin؛ **الأسعار يخفاوا عن دور factory فقط** (_showPrices = role != "factory")؛ **الطباعة/التصدير/التعديل المباشر/السجل = Admin+AccountManager فقط**؛ الموظف العادي = زر طلب تعديل.
- **الملفات**: جديدة: DTOS/PriceListDto.cs + Services/IPriceListService.cs + Services/PriceListService.cs + Components/Pages/ProductsPriceList.razor. تعديلان سطريان: Program.cs (تسجيل IPriceListService بعد IBranchService ~149) + SidebarNav.razor (مدخل «قائمة الأسعار» تحت المنتجات بنفس صلاحية frm_ProductList).
- **الخدمة (بلا جداول جديدة)**: GetRowsAsync (الكتالوج العام) + GetStockMapAsync(branchId) (StockLevel+Warehouse.BranchId) + GetBranchesAsync + GetPendingRequestProductIdsAsync + **UpdatePriceAsync** (قفل HttpContext Admin/AM + tx + PriceHistory + AuditLog "Products/PriceUpdate") + **RequestPriceChangeAsync** (صف واحد PriceChangeRequests Status="Pending" بنفس جدول الورك فلو + NotifyRoleAsync لـAdmin/AccountManager بـformName="sales/price-requests" + منع تكرار المعلق المطابق + AuditLog) + GetHistoryAsync.
- **الواجهة**: هيرو بهوية النظام (كحلي/دهبي) + 3 إحصائيات (إجمالي/بأسعار/بدون سعر) + شريط أدوات (بحث فوري عميل + مجموعة + **فرع للمتاح** + شريحة «بدون سعر فقط» + مبدّل الفئات all/CClass/Premium/Elite بتسليط العمود) + جدول احترافي (صورة مصغرة fallback/كود/اسم+مجموعة/3 أسعار/Mتاح أخضر أو «نفذ») + **كروت موبايل (CSS فقط ≤960px)** + مودالات مخصصة z-index:1320 (قانون اللوحة الجانبية) + سجل أسعار (قديم مشطوب ← جديد أخضر + السبب) + شارة «⏳ بطلب تعديل معلق» + طباعة 3 إصدارات (كامل/فئة/بدون أسعار — ورقة بهوية COCOBOLO) + تصدير Excel بنمط Products (html→xls).
- **ملاحظات تنفيذ**: MudSelectItem Value نصية لازم '@("...")' (CClass كسرت البناء)؛ Icons: AutoStories بدل Catalogs غير موجود؛ d-none/d-md-block شغالة لأن Bootstrap محمل في App.razor.
- **بانتظار اختبار المستخدم للشاشة**.
### ✅ اليوم 11-هـ (2026-09-16 ليلًا): إعادة تصميم قائمة الأسعار الشاملة — مبني 0/0:
- **ملاحظة المستخدم**: التصميم بسيط جداً — طلب: طرق عرض متعددة + شيبس تسعير أفضل بكتير + السجل لوحة جانبية زي الفواتير + دايلوج تعديل أحسن + ملف طباعة أفخم.
- **المنفذ (ملف واحد: ProductsPriceList.razor — إعادة كتابة كاملة للعرض)**:
  1. **3 طرق عرض بمبدّل أيقوني**: شبكة (كروت كبيرة بصورة 68% + شارات عائمة «متاح/نفذ» و«⏳ طلب معلق» + شيبس الفئات) / قائمة مدمجة (صفوف رفيعة بدون أسعار مخفية على الموبايل) / جدول (رؤوس بألوان الفئات) — الافتراضي شبكة، ومتجاوب كله.
  2. **شيبس تسعير موحدة**: نقطة ملونة لكل فئة (رمادي/بنفسجي/دهبي متوهج) + نعمة إيليت WorkspacePremium دهبي + translucency tints (آمنة للدارك مود) + اختيار الفئة يرفع الشيبس بإطار دهبي وظل ويخفي الباقي.
  3. **سجل الأسعار = لوحة جانبية** بنفس قانون لوحة تغييرات الفواتير بالحرف: z-index:1320 + خط زمني RTL + أيقونات دائرية + قديم مشطوب←جديد + سبب متقطع + «من الأحدث للأقدم» (كلاسات plh-*).
  4. **دايلوج التعديل من الصفر**: رأس متدرج كحلي بخط دهبي + صورة الصنف + اختيار الفئة **3 كروت ملونة** (بدل دروب داون — كليك يختار + CheckCircle دهبي للمختار + سعر كل فئة ظاهر) + NumericField كبير بلاحقة ج.م + تنبيه حسب الوضع.
  5. **طباعة فخمة**: باند كحلي بحد دهبي (brand + **شارة الإصدار** pill دهبي + العنوان + عدّاد الأصناف/المجموعات) + **تجميع بالمجموعات** برؤوس ذهبية (اسم+عدد) + zebra rows + thead يتكرر في كل صفحة + break-inside:avoid + ألوان فئات في الأعمدة + فوتر «اعتماد» + print-color-adjust.
- **إصلاحات بناء**: وسوم MudTooltip/MudButton متداخلة خطأ (self-close + close معاً)؛ Size.Tiny غير موجود→Small (درس قديم اتكرر!)؛ Icons: ViewList وWorkspacePremium اشتغلوا.
- **المنطق لم يُمس**: نفس الخدمة والصلاحيات والطباعة/التصدير من الجلسة السابقة — عرض فقط.
- **بانتظار اختبار المستخدم للتصميم الجديد**.
### ✅ اليوم 11-و (2026-09-16 ليلًا): بحث مطبّع + جاليري صور في قائمة الأسعار — مبني 0/0:
- **ملاحظات المستخدم**: الفلاتر المجموعة مش بتشتغل صح مع بعض + البحث لازم يتجاهل الفروق العربية (همزة/تاء مربوطة/ياء) + الإنجليزي capital/small + زر لعرض كل صور المنتج بجاليري احترافي متجاوب (حتى لو صورة واحدة).
- **المنفذ (3 ملفات)**:
  1. `PriceListService`/`IPriceListService`: +`GetImageIdsAsync(productId)` — معرفات كل صور المنتج (IsPrimary أولاً ثم الأحدث) — تُعرض عبر الإندبوينت الموجود /api/product-image-by-id/{id} (بدون إندبوينتات جديدة).
  2. `ProductsPriceList.razor`:
     - **NormTxt()**: تطبيع بحث عربي/إنجليزي — أ إ آ→ا، ة→ه، ى/ئ→ي، ؤ→و + إسقاط التشكيل والتطويل والألف الخنجرية + ToLowerInvariant + تجاهل الترقيم؛ **MatchesFilters()** تجمع: بحث (اسم/مجموعة مطبّعين أو **كود رقمي**) + مجموعة بمطابقة مطبّعة + بدون-سعر — AND سليم لكل التركيبات.
     - **جاليري صور**: كل صور المنتج (في العروض الثلاثة) قابلة للضغط (cursor zoom-in + أيقونة ZoomIn تظهر hover في الشبكة) → مودال داكن blur بهوية دهبية: رأس (اسم+مجموعة+عداد N/M) + صورة كبيرة object-fit:contain على خلفية شطرنجية + سهمين دائريين (RTL: السابق يمين/التالي يسار مع wrap-around) + شريط مصغرات بالنشط بإطار دهبي + حالة «صورة واحدة» وحالة «لا توجد صور» — متجاوب (أصغر سهم/مصغرات/ارتفاع على الموبايل).
- **المنطق التاني لم يُمس**. بانتظار اختبار المستخدم.
- **✅ سحب GitHub تم (بناء بعده 0/0)**: origin رجع +3 كوميتات (33abd94/1826323/18d5e3d — 80 ملف، +13004): شغلنا المُسلَّم سابقاً كله + تعديلات المستخدم اليدوية (منها: **حل قفل البرايس ليست بصلاحية مخصوصة frm_PriceList في السايدبار** + تعليق مجموعة B2B + إعادة تصميمه للبرايس ليست). HEAD الآن = 18d5e3d. المتبقي untracked: 7 سكربتات Database/*.sql محلية فقط. نسخة احتياطية قبل المزامنة: /home/user/backup_pre_pull_20260917.tar.gz. **قاعدة مؤكدة: origin/main أصبح المرجع الأعلى — أي مقارنة تبدأ به.**
### ✅ اليوم 12-ج (2026-09-17 ليلًا): برايس ليست — حزمة السرعة + تكلفة الباقات — مبني 0/0:
- **طلب المستخدم**: (1) الشاشة بتاخد وقت في التحميل — السبب والحل (2) عرض سعر التكلفة للباقات الثلاث لصلاحية Admin+AccountManager+Account فقط (3) اقتراح للتعديل. **اشتراط صارم: ممنوع العبث في تصميم الشاشة الجديد بتاعه** — اللي نُفِّذ إضافات داخل العناصر الموجودة فقط + كلاسات CSS جديدة منفصلة (.pl-cost-inline/.plt-cost/.plm-cost-grid/.pl-more).
- **التشخيص**: نسخته أصلًا فيها loading=lazy؛ العنق = (أ) كل صنف بيطلب صورته بطلب HTTP منفصل بلا كاش (ب) الرندر لكل الأصناف دفعة واحدة (ج) GroupBy مخزون.
- **الحل المُنفَّذ (5 ملفات)**:
  1. DTOS/PriceListDto.cs: +StdCost/PremiumCost/EliteCost.
  2. Services/PriceListService.cs: GetRowsAsync يجيب التكاليف (CClass→PurchasePriceCClass, Premium→PurchasePrice, Elite→PurchasePriceElite) + **UpdateCostAsync** جديد (حارس أدوار Admin/AM/**Account** + معاملة ذرية + PriceHistory بنوع Tier_Cost + Audit "CostUpdate").
  3. IPriceListService.cs: +التوقيع.
  4. Program.cs: Cache-Control على إندبوينتي الصور (private 86400 / public 604800).
  5. ProductsPriceList.razor: **ترقيم تدريجي** (أول 60 + زر «تحميل المزيد» ×3 عروض + TableGroups بـTake + الفلاتر على الكل)؛ **عرض التكلفة** بجانب السعر في الشبكة/القائمة وتحتها في الجدول لـ_canSeeCosts فقط؛ **المودال**: قسم «السعر الجديد» يظهر لـRequest/Admin فقط + قسم «تكلفة الباقات» (3 حقول decimal? بـPlaceholder للقيمة الحالية — الفارغ = بدون تغيير) + عنوان المودال «تعديل التكاليف» للمحاسب؛ **SavePriceAsync الجديد**: السعر والتكاليف يتحفظوا معًا (المحاسب = تكلفة فقط، غيره ممكن الاتنين، السبب واحد) وتحديث الصف محليًا؛ **الطباعة**: عنصر «كتالوج كامل + التكاليف (داخلي)» بأعمدة ت./ت./ت. + **إكسل** بأعمدة التكلفة + **سجل الأسعار** بادج «تكلفة فئة» لأنواع *_Cost.
- **⚠️ حادثة أثناء التنفيذ (مهمة للأمانة)**: سكريبت تبديل بوابات الصلاحية استخدم مواضع regex متتالية من غير إعادة حساب الإزاحة → قطع نص سطرين (بقية `min)` و`isAdmin)` متلاصقة) → 192 خطأ بناء متسلسل وظهرت كأنها من رأس الملف. **الدرس المكرر**: أي سلسلة استبدالات بمواضع → إما exact-string replace أو أعِد البحث بعد كل تعديل؛ ولا تثق بتشخيص «أول خطأ مطبعي» في razor — إشاراته كاذبة (الحل كان فحص grep للبقايا الشاذة).
- **ملاحظة**: ProductsPriceList.razor **غير متتبَّع في git** (المستخدم ما رفعهوش) — نسخته الوحيدة عندنا + backup_pre_pull tarball قديم. يُنصح يرفعه.
- **بانتظار اختبار المستخدم**: سرعة الفتح + ظهور التكلفة بحساب صاحب صلاحية + زر تحميل المزيد + طباعة التكاليف.
### ✅ اليوم 12-د (2026-09-17 ليلًا): 🌐 منتجات الموقع — علم + فلتر + استيراد Excel — مبني 0/0:
- **فكرة المستخدم**: عنده موقع رسمي فيه منتجات كتير — عايز يضيفها ويفلتر عليها في البرايس ليست كـ«منتجات الموقع». ناقشنا 4 خيارات (مجموعة/علم/‏API/‏Excel) — قراراته المعتمدة: **علم IsWebsite** (لأن المنتج مجموعته واحدة فالمجموعة كانت هتكسر تصنيفه التجاري) + **استيراد Excel** (منتجات كثيرة) + **الفلتر في البرايس ليست فقط** هذه المرحلة.
- **⚠️ شرط التشغيل: تنفيذ Database/Add_ProductWebsite.sql أولاً** (عمودان IsWebsite BIT + WebsiteProductId INT — الثاني احتياطي لربط مستقبلي بالموقع).
- **المنفَّذ (9 ملفات)**:
  1. Database/Add_ProductWebsite.sql (جديد) 2. Models/Product.Website.cs (جديد — partial بالنمط) 3. DTOS/PriceListDto.cs +IsWebsite 4. PriceListService.GetRowsAsync +IsWebsite 5. DTOS/ProductImportDtos.cs (جديد: صف + نتيجة) 6. Services/ProductImportService.cs + IProductImportService.cs (جديد): ParseAsync (ترويسات عربية مرنة) / ImportAsync (حارس Admin/AM + معاملة واحدة + تخطي المكرر بالاسم المنمَّط + إنشاء المجموعات الناقصة + الافتراضية «منتجات الموقع» + PricingStatusId=Draft + Customer=null + Audit «WebsiteImport») / GetTemplateBytes (قالب xlsx بأعمدة عربية + مثال) 7. Program.cs +تسجيل 8. ProductsPriceList.razor: **كارت هيرو رابع سماوي «🌐 منتجات الموقع»** (عدّه من _coreFiltered + ضغطة toggle _onlyWebsite) + شيب فلتر + MatchesFilters يشترط IsWebsite + ResetAllFilters يشمله + شارة 🌐 صغيرة في العروض الثلاثة (بعد المجموعة/الكود) + CSS (.act-cyan/.pl-stat-cyan/.pl-web-badge بنفس لغة التصميم) 9. ProductForm.razor: MudSwitch «🌐 منتج الموقع» في قسم «قناة البيع» جنب المجموعة (يربط على _model.IsWebsite مباشرة) + Products.razor: زر «🌐 استيراد منتجات الموقع» (Admin/AM — _canImport) + MudDialog (تحميل قالب / رفع .xlsx ≤8MB / معاينة أول 60 صف بعدد الصالح والخطأ / تنفيذ + نتيجة Added/Skipped/Groups + LoadData للتحديث) + حقول وهاندلز.
- **ملاحظات تنفيذ**: Products.razor ماكانش فيه ISnackbar → أضفنا inject؛ MudSimpleTable استُخدم بجدول عادي منسّق inline؛ الصفوف المكررة بالاسم المنمَّط (trim+lower) تتخطى وتُعرض أمثلتها.
- **المؤجل بعد قرار**: ربط API بالموقع (WebsiteProductId جاهز له)؛ الفلتر في شاشات أخرى.
- **بانتظار اختبار المستخدم**: تنفيذ السكربت → استيراد تجريبي → الكارت السماوي والفلتر والشارات.
### ✅ اليوم 12-هـ (2026-09-17 ليلًا): إصلاحات استيراد منتجات الموقع + خصم المنتج (التالي) — إصلاحات مبني 0/0:
- **ملاحظات المستخدم بعد التجربة (اتصلحت كلها)**: (1) المجموعة في ملفه Excel **رقم** مش اسم → الحل: العمود بيقبل الاثنين — رقم → يتحقق من الداتابيز ويربط مباشر (غير موجود = خطأ صف واضح «رقم مجموعة غير موجود: N»)؛ نص → بالاسم وإنشاء إن ناقص (زي ما هو). ParseAsync بتبني خريطة groupById من الداتابيز. (2) **الوصف إلزامي** (ProductDescription NOT NULL maxLength150) → عمود جديد في القالب «وصف المنتج (إلزامي - حتى 150 حرفاً)» + قراءة + تحقق (فارغ/طويل = خطأ صف) + حفظ + ظهوره في المعاينة تحت الاسم بخط رمادي صغير + مثال بالقالب اتحدث (الأعمدة انزاحت: تكاليف 4-6، أسعار 7-9، رقم موقع 10). (3) المستخدم سأل عن خصم على منتج معين زي الموقع — **الطلب التاريخي المؤجل بقى له سياق** (خصومات الموقع).
- **دليل اتأكدناه مع المستخدم**: أعمدة جديدة على جداول موجودة لا تتطلب تعديل db24804Context.cs (Convention-based؛ سابقة IsB2B على Party حية وشغالة؛ Entity<Product> config إضافي مش حصري؛ مفيش Ignore()) — تحذير Scaffold المستقبلي فقط.
- **بانتظار إجابات المستخدم عن الخصم** (نسبة أم مبلغ/تطبيق/مرحلة) قبل التنفيذ.
### ✅ اليوم 12-و (2026-09-17 ليلًا): فورم المنتج — سطر التسعير + حفظ مباشر + إدارة المجموعات — مبني 0/0:
- **قرارات المستخدم**: (1) العميل + نوع التسعير + قناة البيع في **سطر واحد** (تنسيق) (2) زر **«حفظ مباشر — تم التسعير»** (حالة 3) بدون إرسال للمصنع — للصلاحيات الثلاثة فقط (3) زر إضافة/تعديل مجموعات بجوار مجموعة المنتج — للصلاحيات الثلاثة (4) **رفض حماية الشرط بسعر** (الزر يعمل دائماً — مسؤوليته) (5) من اقتراحاتنا نُفِّذ 2-3 فقط: **بدون حذف** للمجموعات + **عدّاد منتجات** بالدايلوج — و**بدون Audit** للمجموعات (اختياره الصريح).
- **المنفَّذ (ملف واحد ProductForm.razor — بني 0/0)**:
  1. التخطيط: العميل md4 + نوع التسعير md4 + قناة البيع md4 (نُقلت من بعد المجموعة، ليبل مختصر «🌐 منتج الموقع») — الوصف md12 كما هو.
  2. زر المجموعات: MudIconButton بجوار الـSelect (flex wrapper) بشرط CanPriceAndCost → دايلوج MudDialog: إضافة (فحص تكرار case-insensitive + **تحديد تلقائي** للمنتج) + إعادة تسمية inline (Check/Cancel) + عدّاد منتجات لكل مجموعة (GroupBy) + رسائل Severity — بدون حذف عمداً.
  3. الحفظ المباشر: SaveProductDirectlyAsync (علم _saveDirect في try/finally حول SaveProduct(false)) → PrepareNewProduct: _saveDirect→Priced(3) بدل Waiting؛ PrepareExistingProduct: مسار المسودة يقفز Priced بدون SentForPricing + override نهائي قبل Update (يتجاوز حتى CostChangeRequested — سلطة المعتمِد). الإشعارات الحالية (تم تسعير منتج/تعديل سعر) تشتغل طبيعي.
  4. إصلاح تحذير CS8625 في ProductImportService (LogAsync primaryKey null→"Batch") — 0W نهائي.
- **البنية**: زر الحفظ المباشر داخل @if (!IsNewProductByFactory) زي أخيه (المصنع مش شايفه، وبلوسفل خارج الفلاج أصلاً).
- **بانتظار اختبار المستخدم**: السطر الجديد + الزرين بحساب صلاحية.
- **📜 قانون جديد ملزم (طلب المستخدم الصريح)**: بعد **كل** خطوة تنفيذ يُعلن فوراً «📁 الملفات المعدَّلة في هذه الخطوة» بالمسارات بالضبط (جديدة أم معدَّلة) — المستخدم يزامن ملفاته خطوة بخطوة؛ لا تُجمع خطوات متعددة دون ذكر ملفات كل واحدة.
### ✅ اليوم 12-ز (2026-09-17 ليلًا): إصلاح «تعذّر قراءة الملف» عند الاستيراد — مبني 0/0:
- **العرض**: المستخدم رفع ملف القالب المعبأ → «تعذّر قراءة الملف: تأكد أنه بصيغة .xlsx وسليم» رغم أن الملف قالبنا سليم.
- **السبب الجذري**: Stream الرفع من المتصفح (BrowserFileStream) **غير قابل للـSeek**، وClosedXML (فك zip داخلي) يتطلب seekable → exception عام.
- **الإصلاح (ملف واحد Services/ProductImportService.cs)**: ParseAsync ينسخ الـstream في MemoryStream قبل XLWorkbook (CopyToAsync + Position=0) + رسالة الخطأ أصبحت تتضمن ex.Message الحقيقي للتشخيص الفوري مستقبلاً.
- **قاعدة دائمة لأي رفع ملفات + مكتبات Office**: انسخ BrowserFileStream في MemoryStream أولًا (نفس الدرس يطبق على أي مكتبة تطلب seekable).
### ✅ اليوم 12-ح (2026-09-17 ليلًا): «لم يتم العثور على أي صف صالح» — شفافية الأخطاء — مبني 0/0:
- **العرض**: بعد إصلاح الـstream القراءة نجحت لكن كل الصفوف مرفوض والرسالة عامة بلا سبب، والمعاينة ماكانتش بتظهر (فشل الـParse يمنعها) → المستخدم مكفوف عن السبب.
- **الإصلاح**: ParseAsync لم تعد تفشل عند «كل الصفوف بأخطاء» — ترجع ok=true مع ملخص «أشهر سبب: X» في الرسالة، والمعاينة تظهر بكل الصفوف وأسبابها الحمراء (فقط «لا صفوف بيانات نهائياً» يظل فشلاً برسالة موجِّهة). الصفحة: لو كل الصفوف خاطئة → التنبيه أحمر مع بقاء الجدول ظاهراً؛ زر التنفيذ محمي أصلًا (Disabled عند لا صفوف صالحة).
- **السبب المرجح لحالة المستخدم**: ملفه من القالب القديم (قبل عمود الوصف الإلزامي) → كل صف «وصف المنتج مطلوب». ستبدو الآن في المعاينة صراحة.
- **قاعدة UX دائمة**: لا ترفض دفعة كاملة برسالة عامة — اعرض دائمًا الخطأ لكل صف.
### ✅ اليوم 12-ط (2026-09-17 ليلًا): تحصين بلوك نتيجة الاستيراد — مبني 0/0:
- **عرض VS Code عند المستخدم**: CS1061 على _importResult.SampleDuplicateNames (nullable? مع عضوية مباشرة — المترجم المحلي ماكملش الـflow analysis داخل بلوك razor المتداخل). dotnet build الحقيقي 0/0 أصلاً (ضوضاء LSP المحتملة).
- **التحصين الاحتياطي**: البلوك تحول لنمط matching `@if (_importResult is ProductWebsiteImportResultDto _done)` + متغير غير قابل للـnull (_done) في كل العضويات — يمر على أي مترجم بأي حالة.
- **درس**: داخل بلوكات razor المتداخلة يفضل متغير محلي pattern-matched بدل تكرار العضوية على nullable.
### ✅ اليوم 12-ي (2026-09-17 ليلًا): إصلاح «وصف المنتج مطلوب» رغم تعبئته — مبني 0/0:
- **السبب الجذري**: مطابقة رؤوس أعمدة Excel كانت **تطابق حرفي كامل** بينما القالب المحدث عنوانه «وصف المنتج (إلزامي - حتى 150 حرفاً)» و«المجموعة (اسم أو رقم)» → عمودا الوصف والمجموعة ماكانوش بيتلقطوا → كل صف «الوصف مطلوب» + المجموعة سقطت صامتة للافتراضي.
- **الإصلاح (ملف واحد Services/ProductImportService.cs)**: Col() صارت بمطابقة «يحتوي على» (Contains ignore-case) بدل القاموس الحرفي — عنوان «وصف المنتج (إلزامي...)» يطابق «وصف المنتج» إلخ.
- **درس دائم**: عند مطابقة رؤوس أعمدة من ملفات مستخدمين استخدم دائماً contains وليس equals.
- **⚠️ صف المثال في القالب**: السطر الثاني بالقالب («بلوفة صيفي كلاسيك» مثال) يُستورد كمنتج لو ما اتمسحش من الملف — حذّر المستخدم.
### ✅ اليوم 12-ك (2026-09-17 ليلًا): تلميع شاشة المنتج بلغة الهوية — مبني 0/0:
- **الاتفاق**: التصميم فقط — **الصلاحيات والورك فلو زي ما هي بالحرف**. الملف الوحيد: ProductForm.razor (CSS + لمسات markup).
- **المنفَّذ (6 تحسينات)**:
  1. **هيدر هيرو كحلي**: تدرج navy-dark→navy-mid→#16305c + شريط شيمر دهبي متحرك (pfShimmer 3.2s) + **أيقونة زجاجية** بأول حرف من اسم المنتج + الكود رابط (#N يفتح تاب جديد) + شارات سريعة: المجموعة الحالية + 🌐 لو منتج موقع + الحالة (بادجاتها القديمة زي ما هي).
  2. **تابات Pills**: حبوب بحدود، النشط كحلي متدرج بخط دهبي سفلي + ظل، hover يرفع — **عدادات دهبية**: المكونات (_model.ProductComponents.Count) والإجراءات (_factoryAlternatives.Count) تظهر فقط غير الصفر.
  3. **كروت التسعير**: شريط علوي متدرج بلون الباقة (::before) + hover يرفع بتوهج بلون الباقة + **إطار دهبي وشارة «⭐ باقة هذا المنتج»** على الباقة المطابقة لـPricingType (selected-tier) — كلاس يتربط شريطيًا في markup.
  4. **شريط الحفظ الزجاجي**: موجود أصلاً (form-actions-sticky بbackdrop blur 12px) — تركناه كما هو (كان ممتاز).
  5. **تركيز دهبي**: الحقول المركزة إطارها دهبي 2px وليبلها gold-dark (عبر .mud-focused selectors) + انتقال تابات ناعم pfFadeIn.
  6. **Skeleton التحميل**: pf-skeleton-wrap (هيرو+أفاتار+5 تابات+6 حقول) بشيمر pfSk بدل دايرة الدوران.
- **⚠️ درس مكرر للتثبيت**: كل @keyframes جديدة داخل <style> في razor لازم @@keyframes (اتنكسر 3 مرات واتصلحت regex).
- **فشل عابر**: swapfile1 «Text file busy» بعد البناء الأول — الحل: swapoff -a ثم rm.
- **بانتظار معاينة المستخدم للتصميم الجديد**.
### ✅ اليوم 12-ل (2026-09-18 فجرًا): ملاحظات المستخدم على تلميع الفورم — مبني 0/0:
1. **الهيدر «أبيض» عند المستخدم**: الكود الكحلي سليم في ملفنا — الأرجح كاش المتصفح (أو مزامنة قديمة) → التحصين: خلفية hex مضمنة (#0F172A→#1E293B→#16305C) بـ!important + background-color احتياطي. **الوصفة للمستخدم: نسخ الملف + Ctrl+F5**.
2. **قناة البيع**: العنوان احترافي «التواجد الإلكتروني» + نص السويتش «منشور على الموقع الإلكتروني» (مكانها فعلاً جنب نوع التسعير في نفس السطر — العميل/التسعير/التواجد ×md4).
3. **الأزرار → FAB عائم بروح الرئيسية**: form-actions-sticky أُزيل تماماً → pf-fab-wrap (bottom-left 2rem، دائرة 60px كحلي بحد دهبي، أيقونة SaveAs تقلب Close عند الفتح + دوران 180) + قائمة pf-fab-menu بالعناصر: إلغاء (أحمر) / حفظ مسودة (رمادي — IsNewOrDraft) / حفظ وإرسال للتسعير (كحلي-دهبي) / حفظ مباشر (أخضر — CanPriceAndCost) — **نفس الشروط والهاندلرات بالحرف** + overlay + تدرج ظهور متدرج + تعطيل أثناء _isSaving مع سبينر. درس: كرر نفس أنماط هوم (.fab-*) بصيغ pf-fab-*.
4. **المكونات**: كارت أخف (حد 1.5px، radius 14، padding أنعم) + hover رفع بتوهج دهبي + رقم دائرة كحلية بحرف دهبي (بدل الدهبي الممتلئ) + زر حذف شفاف يظهر كامل عند hover + دخول متدرج pfFadeIn backwards.
- ملف واحد: ProductForm.razor — 0/0.
### ✅ اليوم 12-م (2026-09-18): تصحيح سطر التسعير + hover التابات — مبني 0/0:
- **اكتشاف مهم**: نوع التسعير كان **md=6** (من السقالة الأصلية) مش md=4 — عشان كده كان بينزل سطر لوحده والتواجد/العميل في سطر تاني (شكوى المستخدم «مش جنب بعض»). الإصلاح: التسعير→md=4 + إعادة ترتيب بحيث الترتيب النهائي: العميل · نوع التسعير · التواجد الإلكتروني (ثلاث md=4 في سطر واحد).
- **hover التابات كان النص فيه بيختفي**: قاعدتان متضاربتان (الأولى text-primary والأخيرة gold عبر border transparent) → الدمج بقاعدة واحدة: خلفية ذهبية خفيفة + نص **gold-dark !important** + حد ذهبي + ظل، والنص يبقى واضح حتى على النشط (tab-label inherit).
- ملف واحد ProductForm.razor — 0/0.
### ✅ اليوم 12-س (2026-09-18): فحص موديول المخزون — توضيح فقط بلا أي تعديل كود:
- المستخدم سأل: «لو غلطت في إضافة الأرصدة أعدل إزاي؟» → شرح كامل + اعتماد: التصميم سليم (حركات موثقة بلا تعديل/حذف؛ التصحيح بحركة عكسية): غلط الكمية→جرد (StockCount يعتمد ActualQty ويسجل In/Out بالفرق)؛ غلط المخزن→تحويل؛ سجل الحركات عرض فقط. اقتراحات مؤجلة: صرف يدوي Out أو إلغاء حركة بعكسها بصلاحية Admin+audit. الملفات الخمسة اتراجعت واتأكد 0 تعديل. المستخدم اعتمد: «كده صح مضبوط».
### ✅ اليوم 12-ع (2026-09-18): فحص محاسبي — موقع قيمة المخزون من القوائم المالية (توضيح بلا تعديل):
- المستخدم سأل: قيمة المخزون تظهر فين في القوائم؟ قائمة دخل ولا رأس مال؟ → **الجواب المحاسبي الصحيح**: لا قائمة دخل ولا رأس مال؛ المخزون = أصل متداول في **قائمة المركز المالي** — ودي غير موجودة أصلاً في المشروع (فحصت: Reports فيها IncomeStatement/CashFlow/FinancialDashboard فقط).
- الواقع في المشروع: COGS محسوب صح في قائمة الدخل بطريقة «فاتورة الشراء المرآة» المرتبطة بكل فاتورة بيع (GetCogsFromMirrorPurchasesAsync — specific identification، متوافقة محاسبياً)؛ مفيش أي GL/قيود مزدوجة/دليل حسابات؛ StockValue شاشة تشغيلية (StockLevels×تكلفة) مش قائمة مالية؛ قيمة المخزون لا تظهر في أي قائمة حالياً.
- اقترحت (بانتظار موافقة، لم يُنفذ): بناء «قائمة المركز المالي» من البيانات الموجودة (نقدية CashBox + ذمم مدينة + مخزون StockLevels×التكلفة + رواتب مستحقة موجودة في IncomeStatementDto + رأس مال رقم افتتاحي + أرباح محتجزة من تاريخ قائمة الدخل). رأس المال رقم إدخال يدوي — لا يُحتسب من المخزون. ربط سردية: دقة المخزون بالميزانية تعتمد على الجرد (السؤال السابق).
### 📋 مهمة تنفيذية معتمدة — «قائمة المركز المالي» (Backlog — اعتمدها المستخدم 2026-09-18):
**الموافقة الحرفية**: «تمام اعمل قائمة المركز المالى كمهمه تنفيذية قادمة وحدث بنك الذاكره عندك» → مسجلة كالتالي، تُنفذ عند أول طلب في جلسة قادمة (تبدأ بسحب GitHub قبل عمل جديد):
- **جديد**: `Components/Pages/Reports/BalanceSheet.razor` (تصميم بنفس هوية قائمة الدخل: هيرو كحلي/دهبي + كروت أقسام + طباعة)؛ `DTOS/BalanceSheetDto.cs`؛ `Models/FinancialSetting.cs` (رأس مال افتتاحي) + SQL سكربت جدول جديد بنمط 🌐 (جدول جديد فقط — ممنوع أعمدة على جداول موجودة) + partial للسياق.
- **معدل**: `Services/IFinancialReportsService.cs` + `FinancialReportsService.cs` (GetBalanceSheetAsync(FromDate))؛ `SidebarNav.razor` لبند القائمة (ملف حساس تاريخياً — تعديل جراحي واحد مع assert).
- **مصادر الأرقام (كلها موجودة واتحققت منها)**: النقدية = نفس مصدر CashFlowStatement؛ المدينون = متبقي فواتير البيع غير المحصلة (يُطابق شاشة التحصيلات عند التنفيذ)؛ المخزون = StockLevels × التكلفة **بنفس منطق GetStockValueAsync** (الرقم يطابق الشاشة حرفياً)؛ الالتزامات = رواتب مستحقة (PayrollOutstandingAmount المنطق الموجود) + التزامات موردين إن وُجدت بأجل (يُفحص)؛ حقوق الملكية = رأس مال افتتاحي (إدخال يدوي Admin-only في دايلوج داخل التقرير + Audit) + أرباح محتجزة = تراكم NetProfit من أول حركة (نفس منطق قائمة الدخل).
- **معايير القبول**: (1) الأرباح المحتجزة تطابق صافي ربح قائمة الدخل التراكمي (2) النقدية تطابق كاش فلو (3) المخزون يطابق شاشة تقييم المخزون (4) لوحة توازن: الأصول − (الالتزامات + حقوق الملكية) = فرق معروض كـ«بنود غير مصنفة» بتفسير (5) صلاحيات = صلاحيات قائمة الدخل بالحرف (6) طباعة نظيفة (7) بناء 0/0.
- **محتاج من المستخدم وقت التنفيذ**: رقم رأس المال الافتتاحي (من المحاسب/عقد التأسيس) + هل توجد التزامات موردين بالأجل أصلاً في عملياته؟
### ✅ اليوم 12-ف (2026-09-18): اعتماد قائمة المركز المالي كمهمة قادمة — لا كود:
المستخدم اعتمد المهمة تنفيذية قادمة وطلب تحديث الذاكرة → المواصفة الكاملة مسجلة في قسم Backlog بالأعلى (ملفات/مصادر/معايير قبول/ما ينقص من المستخدم). لا تعديل كود في هذه الخطوة.
### ✅ اليوم 12-ق (2026-09-18): تنفيذ «قائمة المركز المالي» كاملة — مبني 0/0:
- **مزامنة GitHub أولاً**: origin فقد → أُعيد من FETCH_HEAD (kazayza/cocoboloweb)؛ 3 كوميتات upstream كلها **محتواها موجود بالفعل في الشجرة** (من سحب سابق بدون commit) — 19 ملف مطابق + 4 ملفات برايس ليست عندنا أوفر (أساسي+حزمة التكاليف) + Program.cs/_Imports عندنا أوفر (🌐 + كاش). **قرار: صفر دمج مطلوب — شجرتنا superset**.
- **الجديد (4)**: `SQL/FinancialSettings.sql` (جدول جديد FinancialSettings: SettingKey/SettingValue/Notes/UpdatedBy/UpdatedAt + سطر OpeningCapital=0)؛ `Models/FinancialSetting.cs`؛ `Models/db24804Context.FinancialSettings.cs` (partial رابع — DbSet فقط بدون OnModelCreatingPartial)؛ `DTOS/BalanceSheetDto.cs`؛ `Components/Pages/Reports/BalanceSheet.razor` (طرق: /reports/balance-sheet + /financial/balance-sheet؛ هوية قائمة الدخل: هيرو #0F1D36→#2D4A7A + orbs دهبي/أزرق + no-print + طباعة window.print؛ لوحة توازن خضراء/كهرمانية مع تفسير الفرق؛ كروت أصول/التزامات/حقوق ملكية؛ جداول تفصيلية؛ رقائق تحقق المخزون Premium/Standard/Elite؛ معادلة ختامية؛ دايلوج رأس المال Admin بنمط MudDialog @bind-Visible + DialogOptions).
- **المعدل (3)**: `IFinancialReportsService.cs` (+3 توقيعات)؛ `FinancialReportsService.cs` (+IAuditService في الconstructor + GetBalanceSheetAsync: كاش=افتتاحي+قبض(قبض)-صرف(صرف) لكل الخزائن، مدينون=Σ(GrandTotal-Paid) بيع غير ملغى >Paid، مخزون=StockLevels>0×تكلفة باقة المنتج نفسه(PricingType switch مع fallback)، سلف=Active RemainingAmount، رواتب=غير مدفوع وغير مرفوض NetSalary??Basic، موردون=مشتريات غير ملغاة GrandTotal-Paid مع null-safe، أرباح محتجزة=استدعاء GetIncomeStatementAsync من 2000-01-01، فرق=أصول-(التزامات+حقوق))؛ `SidebarNav.razor` (بند «قائمة المركز المالي» بعد قائمة الدخل بنفس صلاحية rpt_IncomeStatement + كلمات بحث المركز/ميزانية).
- **إصلاحات أثناء البناء**: قوس مزدوج constructor (edit_file)؛ ثقافة مكررة CultureInfo (سطر AsOfLabel) — الخطأ CS1501 في بناء كان stale وحُسم بإعادة بناء 0/0.
- **تنبيه للمستخدم**: تنفيذ SQL/FinancialSettings.sql أولاً + صلاحية الشاشة = نفس مفتاح rpt_IncomeStatement (لا صلاحيات جديدة) + رأس المال Admin يدخله من الزر.
- نقطة الدايلوج: نمطنا المعتمد MudDialog @bind-Visible وليس MudDialogWrapper.
### ✅ اليوم 12-ز (2026-09-18): أسئلة المستخدم على رأس المال/الفروع/قفل السنة — توضيح بلا تعديل:
- سأل: هل رأس المال = قيمة البضاعة اللي هحطها في المعرض؟ وأكتر من فرع؟ وقفل السنة وتغيير الفرع محسوبين؟ وعايز حاجة بسيطة.
- الجواب المعتمد (تصميم قائم): (1) نعم — سيناريو «رأس المال بضاعة» هو الأسهل: إدخال البضاعة بإضافة رصيد (OpeningBalance) بتكلفة حقيقية → المخزون يظهر أصلاً → إدخال رأس المال = نفس القيمة → توازن فوري (أصل = حقوق ملكية). الرقم جاهز معروض في الشاشة نفسها (بند المخزون). (2) التقرير **على مستوى الشركة بالتعمد** (IsCompanyWide) — تحويل بضاعة/كاش بين فروع = حركتين تلغي بعضها فلا يغيّر أي رقم؛ إغلاق فرع أو نقله لا يؤثر. (3) قفل السنة: لا قيود إقفال — أرباح محتجزة تراكمية (2000→اليوم) وقائمة الدخل بفلتر سنين. (4) تحذير سُلِّم: رأس المال لا يُحدَّث يومياً بتتبع المخزون — مرة عند البداية (وعند زيادة رأس مال رسمية فقط).
- لا كود في هذه الخطوة (0 تعديل).
### ✅ اليوم 12-ح2 (2026-09-18): دليل تشغيلي «إدخال المخزون كرأس مال» لفرعين — توضيح بلا تعديل:
- سؤال المستخدم: عندي فرعين — أضيف قيمة المخزون إزاي كرأس مال؟ اشرح بمثال. → سُلّم دليل خطوات: (1) إضافة رصيد لكل صنف في مخزن فرعه الصحيح بتكلفة حقيقية وسبب رصيد افتتاحي (2) فتح المركز المالي وقراءة بند المخزون الإجمالي (+النقدية الافتتاحية إن وجدت) (3) رأس المال الافتتاحي رقم **واحد للشركة كلها مش لكل فرع** = المخزون + النقدية الافتتاحية − الالتزامات الافتتاحية (4) حفظ → توازن. مثال رقمي: دمياط 12,000 + منصورة 15,000 + خزنة 3,000 = رأس مال 30,000. أخطاء شائعة: تكلفة فاضية/فرع غلط/تكرار صنف/نسيان النقدية الافتتاحية. لا كود (0 تعديل).
### ✅ اليوم 12-ط2 (2026-09-18): جولة تصحيحات المركز المالي بعد ملاحظات المستخدم — مبني 0/0:
ملاحظاته الخمس → الإصلاحات:
1. «المخزون بكل قيم الباقات غلط» → حُذفت رقائق Premium/CClass/Elite نهائياً من DTO+UI؛ قيمة واحدة بتكلفة باقة المنتج نفسه (PricingType + fallback).
2. «محتاج فلتر فرع» → MudSelect نطاق العرض (كل الفروع/فرع) بـIBranchService.GetBranchesForFilterAsync؛ GetBalanceSheetAsync(int? branchId=null) بإعادة استخدام GetBranchScopeAsync + ApplySaleBranchScope بالحرف (نفس قائمة الدخل): كاش=فرع الخزينة، مدينون/موردون=إسناد موظف→مخزن، مخزون=فرع المخزن، سلف/رواتب=فرع الموظف، أرباح محتجزة=تراكمي مفرَّغ للفرع؛ رأس المال لا يُقسم (في عرض الفرع رسالة توضيحية بدل حكم التوازن).
3. «الأرباح المحتجزة جبتها منين» → تفصيل ظاهر داخل البند: إيرادات − تكلفة مبيعات − مصروفات = الصافي (CumulativeRevenue/Cogs/OperatingExpenses في DTO) من GetIncomeStatementAsync(2000→اليوم، بنفس فلتر الفرع).
4. «الطباعة سيئة» → إعادة بناء @media print بالكامل: ترويسة طباعة مخصصة (print-only) + إخفاء الهيرو/الكروت/لوحة التوازن/الأزرار + @@page A4 12mm + حدود جداول سوداء + معادلة بحدود + page-break-inside avoid.
5. «وضح كل بند منين ومعادلته» → كل بند في الشاشة صار «المصدر: … المعادلة: …» + ملف مراجعة كامل `/home/user/مراجعة_قائمة_المركز_المالي.md` (كل بند: مصدر/معادلة/نطاق فرع/اختبار مطابقة/استعلام SQL جاهز للمقارنة + قواعد الفرع + تنبيهات).
- إصلاح بناء: CS0535 → توقيع الواجهة GetBalanceSheetAsync(int? branchId = null).
- **بانتظار المستخدم**: تنفيذ SQL + اختبار + تصيّد أي أخطاء عرض إضافية بالأرقام (طلب منه يبعت الفرق لو ظهر).
- ملفات هذه الخطوة: BalanceSheetDto.cs، FinancialReportsService.cs، IFinancialReportsService.cs، BalanceSheet.razor (الملفات الأربعة معدلة — لا جديد).
### ✅ اليوم 12-ي2 (2026-09-18): تصميم المركز المالي الجولة الثانية (فلتر/تولتيب/تحليل) — مبني 0/0:
ملاحظاته الثلاث → التنفيذ (ملف واحد BalanceSheet.razor):
1. «الفلتر سيء» → شُيل MudSelect كلياً → شريط toolbar أبيض: شيبس «🏢 الشركة» + «📍 كل فرع» (scope-chip، النشط كحلي متدرج) يمين + أزرار رأس المال (Text/Warning) وطباعة يسار.
2. «شيل الكلام الزيادة واعمل Tooltip احترافي» → كل وصف طويل اختصر لمعادلة سطر واحد + أيقونة ℹ️ (Icons.Material.Filled.Info — ⚠️ Filled.InfoOutline غير موجود في MudBlazor 9.4 = CS0117، Info الصح) بـMudTooltip: المصدر + التحقق. حذف تنبيهات tفسير الفرق الطويلة (داخل تولتيب لوحة التوازن) وسطر الفرع بقى scope-note رفيع.
3. «فين التوصيات والتحليل؟» → قسم «تحليل وتوصيات» (no-print) بـInsightVm(Icon/Severity/Title/Text) و6 محركات: سيولة (<10% risk / >60% راكدة / طبيعية)، تركّز مخزون (>70% تحذير)، مدينون (متوسط فاتورة + >35% تحذير)، تغطية النقدية للالتزامات (x مرة)، رافعة (التزامات/حقوق >100% تحذير)، اقتراح رأس المال للتوازن = الأصول−الالتزامات−الأرباح المحتجزة (الشركة فقط). Build أثبت كل الأيقونات الجديدة سليمة.
- أفكار مقترحة معلقة على اختيار المستخدم: دونات توزيع الأصول (ApexCharts موجود) / مقارنة على تاريخين / تصدير Excel / بند أصول ثابتة يدوي / إشعار شهري بمؤشرات الميزانية للGM.
### ✅ اليوم 12-ك2 (2026-09-18): باج تعديل الفاتورة + خصم كقيمة — مبني 0/0:
- **باج مؤكد (بلاغ المستخدم)**: عند تعديل فاتورة وإضافة خصم → «رصيد الصنف غير كافٍ المتاح 0 والمطلوب 1». الجذر: في UpdateAsync (InvoiceService ~1367) التحقق من التوفر كان يشمل **كل البنود** بينما رصيدها خصم أصلاً بواسطة نفس الفاتورة — أي تعديل لا يغير الكميات (خصم/سعر) كان يفشل. الإصلاح: `needed` يُبنى من **البنود المتغيرة فقط** (unchanged مستثنى — أول من يحكم هو مطابقة ProductId+Warehouse+الكمية المقربة)، + تحصين First→FirstOrDefault في حلقتي خصم البيع/المشتريات (احتياط بنود جديدة).
- **خصم كقيمة (طلب متكرر)**: InvoiceForm ملخص الفاتورة — «قيمة الخصم» كانت عرضاً فقط؛ الآن MudNumericField قابل للإدخال (Step=100 + تولتيب) متزامن ثنائياً مع %: OnDiscountPercentChanged (%→قيمة) وOnDiscountAmountChanged (قيمة→%، محصورة [0، إجمالي الأصناف]) + RecalcNetOnly (بدون إعادة اشتقاق القيمة من %). RecalculateTotals (مسار تغيير الأصناف) كما هو — % هو المرجع عند تغير الأصناف.
- ملفات الخطوة: `Services/InvoiceService.cs` + `Components/Pages/Sales/InvoiceForm.razor` — 0/0. اختبار المستخدم: تعديل فاتورة فيها صنف رصيده 0 مع تغيير خصم فقط → يجب أن ينجح + إدخال قيمة خصم مباشرة.
### ✅ اليوم 12-ل2 (2026-09-18): تحديث بنك الذاكرة بطلب المستخدم — لا كود:
المستخدم اعتمد إصلاح الباج + خصم القيمة («تمام») وطلب تحديث الذاكرة → هذا السجل. حالة التسليم الحالية: كل ما سبق مبني 0/0، وفيه 4 ملفات المركز المالي المعدلة + 2 ملفات الفاتورة بانتظار النسخ والاختبار عند المستخدم (تنبيه دائم: تنفيذ SQL/FinancialSettings.sql لم ينفذ بعد من جهته).
### ✅ اليوم 12-م2 (2026-09-18): المستخدم نفّذ المركز المالي فعلاً — بداية جولة ملاحظاته:
أكد المستخدم «نفذت كل حاجة خاصة بقائمة المركز المالي» وأول ملاحظة: رأس المال يخص فرع ولا الشركة؟ → الجواب (تصميم قائم ومرسوم في الشاشة والتولتيب والدايلوج): **رأس المال رقم واحد للشركة كلها** (FinancialSettings على مستوى الكيان) — يظهر دائماً كاملاً في عرض الشركة، وفي عرض الفرع يظهر كاملاً أيضاً كحقوق ملكية لكن حكم التوازن محجوز للشركة (رسالة توضيحية في الفرع). لو عايز تفريعة مستقبلاً → جدول توزيع بالفروع (Admin يوزع الرقم) + حقوق ملكية فردية، لكن لا يُنصح قبل ثبات النظام. بانتظار بقية ملاحظاته.
### ✅ اليوم 12-س2 (2026-09-18): رأس المال = قيمة المخزون؟ + طباعة «بتطبع الشاشة»:
- سؤاله: أفترض رأس المال = قيمة المخزون الموجود فعلاً في كل فرع؟ → **نعم صح ليوم الصفر** (نفس سيناريو 12-ز): إدخال كل الأصناف بإضافة رصيد بتكلفة حقيقية في مخازن فرعيها → قراءة بند المخزون (عرض الشركة) → رأس المال = المخزون + النقدية الافتتاحية − الالتزامات الافتتاحية → حفظ → الفرق ≈ صفر. **الانضباط**: رأس المال لقطة تُدخل مرة واحدة ولا يُطارد بعدها بقيمة المخزون المتغيرة (الفرق يذهب للأرباح المحتجزة)؛ يُعدل فقط بضخ رسمي. إن كان له نقدية/أصول افتتاحية أخرى فتضاف للرقم وإلا ستبقى بقايا فرق صغيرة.
- «الطباعة بتطبع الشاشة»: **الملف عنده قديم** — تحققنا إن آخر نسخة عندنا فيها print-header/no-print/@@page A4 كاملة (كتبناها بجولة التولتيب/الشيبس). الحل: يعيد نسخ BalanceSheet.razor آخر نسخة + Ctrl+F5. احتمال آخر نستبعد لاحقاً لو تكرر: كاش سياق/نسخة مختلفة للمجلد.
### ✅ اليوم 12-ص2 (2026-09-18): طباعة المركز المالي بعزل محكم — مبني 0/0:
- المستخدم مازال يرى الطباعة تطبع الشاشة → اكتشفنا سبباً هيكلياً إضافياً: chrome الـLayout (erp-topbar/MudDrawer/main-body بmargin-top لل AppBar) من خارج التقرير — إخفاءاتنا كانت داخل التقرير فقط (وerp-layout.css فيه @media print عالمي يخفي appbar/drawer لكن main-body margin يظل يزيح). الإصلاح النهائي (تقنية visibility العزل الكلاسيكية): `body * {visibility:hidden}` + `.bs-page, .bs-page *{visibility:visible}` + `.bs-page{position:absolute;top:0;right/left:0;width:100%}` + تصفير main-body/mud-main-content/mud-layout + إخفاء display لكل no-print/row-info/mud-popover + @page A4 10mm. تعمل بنفس النتيجة من زر الطباعة أو Ctrl+P.
- **بصمة التحقق للمستخدم**: الملف الصحيح = 706 سطر وفيه السطر `body * { visibility: hidden !important; }` — لو مش موجود فهو نسخة قديمة.
- سؤاله المكرر (رأس المال = قيمة بضاعة كل المعارض؟) → أكدنا للمرة الثالثة: نعم يوم الصفر، تدخله مرة واحدة، بعدها لا يُطارد بالمخزون المتغير.
### ✅ اليوم 12-ع2 (2026-09-18): بلا ريفريش كامل + طباعة كلاسيكية — مبني 0/0 (ملف واحد BalanceSheet.razor):
1. «الفلتر بيعمل ريفريش للشاشة» → كان سببه بوابة _isLoading الكاملة (spin تكسر الشاشة والscroll). الحل: _isRefreshing جديد — الشاشة تبقى واقفة وتعتم (.bs-content.refreshing opacity .5 + pointer-events none) مع شريط دهبي رفيع متحرك (refresh-bar + @@keyframes bsSlide) — البيانات تتحدث في مكانها بلا قفز scroll. PickScopeAsync فيها حماية نقر مزدوج (نفس القيمة أو جارية → return) + SaveCapitalAsync استبدلت بوفتها بـ_isRefreshing. _isLoading بقت للتحميل الأول فقط.
2. «الطباعة محتاجة تحسين أكتر» → جسم مطبوع جديد print-body بصيغة **الميزانية الكلاسيكية بعمودين متقابلين**: يمين جدول الأصول (4 بنود + إجمالي) يسار جدول الالتزامات وحقوق الملكية (subheads رمادية + subtotals + إجمالي) + شريط توازن أسفلها بالفرق والحالة؛ ترويسة ph-top: شعار logo.png + COCOBOLO ERP + العنوان والنطاق + صادر بتاريخ/ساعة؛ التذييل position:fixed bottom فيتكرر في كل صفحة مطبوعة؛ أقسام الشاشة (bs-section/closing-equation) صارت display:none في الطباعة (استبدلها print-body).
- بصمة الملف الحالي: فيه pb-grid + refresh-bar (إصدار ج2). المستخدم خد نسخ قديمة أكثر من مرة — اطلب التحقق بالبصمة عند كل تسليم طباعة.
### ✅ اليوم 12-ف2 (2026-09-18): تحديث الذاكرة عند طلب المستخدم («حدث ملف بنك الذاكرة لو سمحت وانتظر») — لا كود:
- حالة التسليم الحالية: آخر مبني 0/0 = BalanceSheet.razor إصدار «بلا ريفريش + طباعة كلاسيكية pb-grid» (بصمة الملف: يحتوي pb-grid + refresh-bar، ~700+ سطر) بانتظار نسخه واختباره عند المستخدم (رفريش الفلتر + شكل الورقة المطبوعة).
- وضع المستخدم: نفّذ SQL المركز المالي وأدخل بيانات فعلاً (شغالة عنده) — ملاحظاته المتعاقبة: (1) رأس المال فرع/شركة → أُجيب: للشركة كلها (ثابت) (2) رأس المال = قيمة بضاعة المعارض → أُكد مرتين: نعم يوم الصفر مرة واحدة (3) الطباعة بتطبع الشاشة → جولتا إصلاح (عزل visibility ثم print-body كلاسيكي) — السبب المحتمل المتبقي: نسخ قديمة، لذا **بصمة الملف شرط تسليم**.
- الملفات المعلقة عند المستخدم حالياً: BalanceSheet.razor (آخر إصدار) + المعتمدة سابقاً (DTO/Service/Iface/SQL مُنفذ عنده) + InvoiceService.cs + InvoiceForm.razor (باج الفاتورة+خصم القيمة) — تنبيه دائم: الباج قد يكون شغال عنده بالفعل لو نسخ سابقاً.
- **المستخدم طلب الانتظار** → لا تنفيذ أي شيء جديد حتى رسالته التالية. مهمة «توقيع أمر الشغل» مجمّدة بمواصفة 12-ن2 حتى أمره.
### ✅ اليوم 12-ق2 (2026-09-18 عاجل): مراجعة استرداد الفرص — زر التفعيل — مبني 0/0:
- بلاغ عاجل: زر «تفعيل الفرصة» مش فعال عند الاسترداد. التشخيص بالمصدر + نتيجة SQL المستخدم (مراحله سليمة: Lead/Potential/HighPotential/Waiting/ClosedDeal كلها IsActive=1، خسارة=4 وغير مهتم=5 = نفس ثوابت الكود):
  (1) الزر disabled عند `_revStageId == 0` ← يحدث لو قايمة المراحل فاضية. (2) **الفتحة الحقيقية**: _stages تُحمَّل مرة واحدة في OnInit فقط — لو الشاشة فُتحت والمراحل غير نشطة أو حدث خطأ لحظي تبقى فاضية حتى مع RefreshAsync (لم تكن تعيد تحميلها) → زر معطل صامت للأبد. (3) سبب محتمل ثانٍ: نسخة قديمة عند المستخدم.
- **الإصلاحات (2 ملفات)**: `Components/Pages/CRM/LostRecovery.razor`: RefreshAsync تعيد تحميل _stages + إصلاح _revStageId؛ رسالة صريحة داخل المودال لو المراحل فاضية (مع خطوات العلاج)؛ الزر بقى فرعين (معطل بtitle سبب / فعّال بtitle وظيفة) — شتهي التعطيل الصامت؛ رسالة نجاح بعد التفعيل (_successMsg زي حفظ التواصل). `Services/RecoveryService.cs`: مراحل الخروج تُقرأ من الداتابيز **بالأسماء** (Lost/Not Interested) مع كاش EnsureStageIdsAsync يُستدعى أول 9 دوال تستخدمها — حماية من اختلاف الترقيم مستقبلاً (احتياط: ثوابت الكود عند فشل القراءة). درس: ممنوع sync-over-async (GetAwaiter().GetResult()) في Blazor Server = خطر deadlock — النمط الصحيح async Ensure مع cache flag.
- ملاحظة تدقيق: أعمدة SalesStages عنده مطابقة للسياق بالكامل (فحص بناء موسع داخل أمر الاسترداد نفسه).
- **بانتظار المستخدم**: إعادة النسخ والاختبار — لو الزر لسه معطل يبعت: هل الزر رمادي؟ هل ظهرت رسالة «لا توجد مراحل بيع نشطة»؟ هل اشتغل واضل الفرصة في القايمة؟
### ✅ اليوم 12-ر2 (2026-09-18): إسناد الفرصة المستردة لموظف + إشعار موجّه — مبني 0/0:
- اقتراح المستخدم اعتُمد بقراراته: القائمة = موظفو **المبيعات + خدمة العملاء** النشطون؛ قاعدة الإشعار كلفها لي («الصح ايه قول») وقررت: **الإشعار للمختار دائماً إلا لو هو نفسه المنفذ** (لا إشعار ذات).
- **الملفات (3)**: `DTOS/RecoveryDtos.cs` (LostRecoveryItemDto +OwnerEmployeeId/Name؛ RecoveryReviveDto +AssignedEmployeeId اختياري)؛ `Services/RecoveryService.cs` (مسقط GetQueue +EmployeeId +ownerNames dict → المالك في الصف؛ GetAssignableEmployeesAsync بقسمي «المبيعات»/«خدمة العملاء» نشط؛ ReviveAsync: assignedId = dto??مالك الفرصة، نفس الفرصة→EmployeeId تتحدث، جديدة→EmployeeId=المختار، السمتريات +«أُسندت إلى فلان»، Audit AssignedTo/Name، إشعار AddAsync للمختار بعد استبعاد الذات بـformName crm/leads وRelatedId=الفرصة)؛ `Components/Pages/CRM/LostRecovery.razor` (قائمة _assignables تُحمَّل في الموضعين كالمراحل؛ OpenRevive الافتراضي = المالك إن كان ضمن القائمة وإلا الأول؛ الكولآوت يعرض «المسؤول الحالي»؛ حقل select «المسؤول الجديد بعد الاسترداد» بعلامة «مالك الفرصة (البقاء معه)»؛ لو القائمة فاضية → select معطل برسالة وتبقى الفرصة مع مالكها؛ الإرسال يرسل null لو 0).
- إصلاح بناء: مسقط rows لم يكن يشمل EmployeeId → أُضيف للمسقط (CS1061) → 0/0.
- منطق مضمون: تعيين اختياري (بدون اختيار = السلوك القديم)، الإشعار عبر نفس نظام NotificationService، والإسناد موثق Audit+تفاعل.
- **بانتظار المستخدم**: النسخ (3 ملفات) والاختبار: استرداد باختيار موظف جديد → إشعار له + الفرصة باسمه؛ واسترداد بترك المالك → لا إشعار (لو هو المنفذ) مع بقاء الاسم.
### ✅ اليوم 12-ش2 (2026-09-18): إشعار أمر الإنتاج بتفصيل المنتجات — مبني 0/0:
- استشارة المستخدم: هل فاتورة المشتريات بيبعتها إشعار للتصنيع بالبدء في إنتاج منتج معين؟ → الفحص: **الإشعار موجود أصلاً** (SendPurchaseSupplyNotificationAsync بعد CreateShowroomPurchaseInvoiceAsync — كل فاتورة مشتريات PartyName بتكتب «المصنع» من الكود نفسه = أمر مصنع رسمياً) يوصل لـ3 أدوار (ProductionManager + «factory» + FactoryManager) بformName purchase-receipt-status — لكن الرسالة كانت تقول «عدد الأصناف: N» فقط **بلا أسماء ولا كميات** = الإنتاج ميعرفش ينتج إيه.
- الإصلاح (ملف واحد `Services/InvoiceService.cs`): الاستعلام Join TransactionDetails×Products → الرسالة بقت تتضمن «🧾 المنتجات المطلوب إنتاجها: • اسم — كمية X» (أول 8 + «وN أخرى») + العنوان بقى «🏭 أمر إنتاج جديد — ابدأ التصنيع» + تاريخ الاستلام المتوقع + تعليمات البدء. المستلمون والتوجيه (formName) زي ما هما — صفر تغيير وورك فلو. SendInvoiceNotificationsAsync (Admin+AM بالإجمالي) كما هي.
- اكتشاف جانبي مهم: مرآة الشراء (MirrorOf) بتتولد آلياً من فواتير البيع عبر نفس المسار → إشعارات المصنع هتصل تلقائياً أيضاً لأوامر إنتاج مبيعات موجودة مسبقاً (سلوك متناسق مش جديد — نفس الإشعار كان هيوصل برضه قبل التعديل).
- **بانتظار المستخدم**: إنشاء فاتورة مشتريات → التحقق من وصول الإشعار بالمنتجات للإنتاج/المصنع.
### ✅ اليوم 12-ص3 (2026-09-18): توثيق دورة /factory/purchases كاملة — لا كود:
- المستخدم سأل عن /factory/purchases/new بالتحديد → توضيح: هي نفسها InvoiceForm.razor في وضع المصنع (Navigation.Uri check) — الإشعار المحدث فيها أصلاً. السلسلة الموثقة له: حفظ → المورد=«المصنع» آلياً + رقم PUR + **مخزون لا يدخل** (يدخل عند الاستلام فقط) + سند صرف لو مدفوع + 3 إشعارات (Admin/AM إجمالي + ProductionManager/factory/FactoryManager أمر إنتاج بالمنتجات) + رجوع لقايمة /factory/purchases بحالة «بانتظار الاستلام» → زر تأكيد الاستلام (ReceivePurchaseInvoiceAsync) يدخل المخزون ويحول الحالة — **فجوة ملحوظة لم تُنفذ (مقترح فقط)**: لا إشعار عند لحظة تأكيد الاستلام (المخزن دخل بصمت). لو المستخدم طلبها: حقن NotifyRoleAsync بعد IsDelivered=true في ReceivePurchaseInvoiceAsync (Admin+ProductionManager: «تم استلام... ودخل المخزن»).
- المستخدم اعتمد: «مش محتاج أعدل حاجة كله موجود».
### ✅ اليوم 12-ع3 (2026-09-18): توضيح قبل-وبعد لنسخة InvoiceService — لا كود:
- المستخدم وضّح إنه لسه مننسخش الملف — كان بيسأل عن الوضع الحالي والفرق اللي هيحصل بعد النسخ. أُوضح: الحالي = إشعارات توصل للـ3 أدوار بدون أسماء المنتجات («عدد الأصناف: 5» فقط + مفيش أمر واضح بالبدء)؛ بعد النسخ = نفس الإشعارات لكن بعنوان أمر إنتاج + قائمة المنتجات×الكميات (8 + باقي) + تاريخ الاستلام + دعوة صريحة لبدء التصنيع. التغيير نصي فقط داخل SendPurchaseSupplyNotificationAsync — لا أعمدة ولا سلوك حفظ.
### ✅ اليوم 12-ق3 (2026-09-18): توثيق سلوك الضغط على إشعار أمر الإنتاج — لا كود:
- سلوك جرس الإشعارات (NotificationBell.BuildUrl): أي ضغط على إشعار → تعليمه مقروء تلقائياً + إغلاق القائمة + توجيه حسب FormName/RelatedTable. لإشعار أمر الإنتاج (formName=«purchase-receipt-status» مرمّز في SendPurchaseSupplyNotificationAsync) → قاعدة صريحة موجودة → يفتح **/purchase-receipt-status** (شاشة حالة استلامات الشراء) حيث الفاتورة بحالتها (بانتظار الاستلام/تم) + زر تأكيد الاستلام لذوي الصلاحية. نفس السلوك إن صحح من زر الإشعار أو صفحة /notifications.
- نُسجّل كفجوة مقترحة أيضاً: لا إشعار لحظة تأكيد الاستلام (مكرر من 12-ص3).
### ✅ اليوم 12-ر3 (2026-09-18): استشارة توجيه إشعار أمر الإنتاج للجوب أوردر — لا كود بعد:
- سأل: لو عايز إشعار أمر الإنتاج يفتح الجوب أوردر بتاع الفاتورة اعمل إيه وايه الصح؟ → الفحص: صفحة الجوب أوردر `/sales/invoices/{id}/job-order` (InvoiceJobOrder.razor) تشتغل مع أي فاتورة وصلاحياتها مطابقة لجمهور الإشعار (ProductionManager/FactoryManager/factory كلهم داخل)؛ الجرس فيه قاعدة جاهزة للمسار المدمج sales/invoices/{id}/job-order (نفس نمط إشعار أمر التصنيع لفواتير البيع SendProductionStartNotificationAsync).
- **الرد**: التحويل = سطر واحد في SendPurchaseSupplyNotificationAsync (formName: "purchase-receipt-status" → $"sales/invoices/{id}/job-order") والجرس يوجّه بلا أي تعديل. رأينا المعروض: الوجهة الأنسب لإشعار «ابدأ التصنيع» = الجوب أوردر (مستند التنفيذ) بينما شاشة الاستلامات دورها التشغيلي (زر تأكيد الاستلام) وتوصلها من قايمة /factory/purchases. بانتظار قرار المستخدم للتنفيذ.
### ✅ اليوم 12-س3 (2026-09-18): توجيه إشعار أمر الإنتاج للجوب أوردر — مبني 0/0:
- المستخدم اعتمد الرأي («انت شايف ان ده الصح») → التنفيذ في SendPurchaseSupplyNotificationAsync بملف واحد `Services/InvoiceService.cs`: formName للثلاثة (ProductionManager/factory/FactoryManager) بقى `sales/invoices/{TransactionId}/job-order` (نمط مدمج موجود في الجرس لإشعارات أمر التصنيع) → الضغط يفتح صفحة الجوب أوردر مستند التنفيذ؛ الرسالة عدلت «برجاء البدء فوراً — وعند التجهيز تتم المتابعة والاستلام من شاشة استلامات الشراء» (شاشة الاستلامات متاحة من قايمة /factory/purchases). الجرس والصفحة وصلاحياتها جاهزة — صفر تعديل إضافي.
- **بانتظار المستخدم**: نسخ الملف + إنشاء فاتورة مصنع + الضغط على الإشعار يفتح الجوب أوردر.
### ✅ اليوم 12-ط3 (2026-09-18): باج تزامن البحث في فاتورة الشراء + عرض المخزن — مبني 0/0:
- بلاغ المستخدم (لوج كامل): "A second operation was started on this context instance" ثم "connection is closed" من SearchShowroomProductsAsync (InvoiceService سطر 2256) عبر OnPurchaseProductSearchChanged→LoadAvailableProductsAsync. **الجذر**: البحث بيتنادى على كل ضغطة حرف بلا debounce ولا حارس، ويستخدم `_db` المشترك (scoped circuit) → استعلامان متزامنان على نفس الـcontext.
- **الإصلاحات (3 ملفات)**: `Services/InvoiceService.cs`: حقن IDbContextFactory<db24804Context> (مسجل بالفعل Program.cs:60) + SearchShowroomProductsAsync بسياق مستقل منها + تصفية SQL مبدئية (Contains/رقمي) قبل التنقيح العربي InMemory + باراميتر warehouseId يفلتر AvailableStock + استعلام توزيع StockLevels×Warehouses نشطة → StockDetails «اسم المخزن: كمية · ...». `Services/IInvoiceService.cs`: التوقيع +warehouseId اختياري. `Components/Pages/Sales/InvoiceForm.razor`: Debounce 350ms بنمط token+Interlocked guard (دورة واحدة فقط، الأحدث تكمل بعد الأقدم بلا فقد ضغطة) + تمرير _form.WarehouseId للبحث + try/catch برسالة Snackbar + شارة «الرصيد» خضراء/حمراء في وضع الشراء (كانت مخفية!) + سطر 📍 StockDetails تحت البطاقة + CSS .stock-where.
- ملاحظة: منتقي المخزن موجود أصلاً في رأس الفورم (المخزن *) وOnWarehouseChanged يعيد التحميل — الآن البحث في وضع الشراء يحترمه فعلاً.
- إصلاح بناء: CS0535 → تحديث الواجهة. 0/0.
- **بانتظار المستخدم**: نسخ 3 ملفات + تجربة الكتابة السريعة (لا مزيد انهيار) + ظهور الرصيد وتوزيعه والفلترة بالمخزن.
### ✅ اليوم 12-ع4 (2026-09-18): تصحيح مفهوم المخزن في بحث الشراء — مبني 0/0:
- تصحيح من المستخدم: منتقي «المخزن *» فوق = مخزن الفاتورة نفسها (وجهة التسليم) وليس فلتر بحث؛ المنتجات ممكن تُختار من أي مخزن. الحل الاحترافي المنفذ: AvailableStock رجع **إجمالي كل المخازن دائماً** + حقل جديد `StockInInvoiceWarehouse` (int? — الموجود تحديداً في مخزن الفاتورة، null لو مفيش مخزن محدد) + StockDetails التوزيع كما هو. الواجهة في وضع الشراء: شارة «الرصيد الكلي» (أخضر/أحمر) + شارة زرقاء «🏠 في مخزن الفاتورة: X» تظهر فقط لو >0 + سطر 📍 التوزيع.
- **الملفات المعدلة في الخطوة (3 — نفس ثالوث الفاتورة)**: DTOS/InvoiceDto.cs (+StockInInvoiceWarehouse)؛ Services/InvoiceService.cs (AvailableStock بلا فلتر + subquery مشروط بwarehouseId)؛ Components/Pages/Sales/InvoiceForm.razor (الشارتين + Titles توضيحية). الواجهة 0/0.
- **آخر حالة الملفات المعلقة عند المستخدم**: InvoiceService.cs + IInvoiceService.cs + InvoiceForm.razor + InvoiceDto.cs (إصلاح التزامن + العرض الجديد) — لم تُنسخ بعد.
### ✅ اليوم 12-ق4 (2026-09-18): تثبيت IInvoiceService.cs — مبني 0/0:
- المستخدم طلب تعديل IInvoiceService.cs أيضاً → **الملف متعدل بالفعل منذ 12-ط3** (التوقيع بالباراميتر الثالث) وغمس احتمال أن نسخته المحلية قديمة تسبب CS0535 مع الملفات الجديدة. أضفت سطر توثيق فوق التوقيع (warehouseId = مخزن الفاتورة لحساب StockInInvoiceWarehouse فقط وليس فلترة) وأعدت البناء 0/0 للتثبيت.
- **تذكير قائمة النسخ الكاملة الحالية للمستخدم (4 ملفات)**: Services/IInvoiceService.cs · Services/InvoiceService.cs · DTOS/InvoiceDto.cs · Components/Pages/Sales/InvoiceForm.razor.
### ✅ اليوم 12-ص4 (2026-09-18): فلاتر بحث الشراء + حذف الأصناف في التعديل — مبني 0/0:
- طلب المستخدم: فلتر «بحث في مخزن محدد» + فلتر 🌐 منتجات الموقع + حذف صنف واستبداله في التعديل بنفس الصلاحيات. قراراته (ask_user): **الكل مرتب برصيد المخزن** (ليس المتوفر فقط) · شيبس الثلاثة · **الحذف ممنوع في المرآة**.
- **تنفيذ (4 ملفات)**:
  - DTOS/InvoiceDto.cs: ProductLookupDto +StockInSearchWarehouse +IsWebsite؛ InvoiceFormDto +ReferenceType.
  - Services/IInvoiceService.cs: التوقيع +searchWarehouseId.
  - Services/InvoiceService.cs: SearchShowroomProductsAsync — ترتيب نهائي برصيد مخزن البحث (qtyByProduct decimal — الدرس: Quantity int فاحتاج cast) + StockInSearchWarehouse + ترتيب StockDetails يضع المخزن المختار أولاً؛ UpdateInvoiceFullyAsync — removedDetails قبل المعاملة + حظر MirrorOf: برسالة + RemoveRange فعلياً (كانت الصفوف تعلق قبلها!) + Audit TransactionDetails/Delete + ReferenceType في مسقط GetInvoiceForEdit.
  - Components/Pages/Sales/InvoiceForm.razor: صف .purchase-filters (بحث + MudSelect «بحث في مخزن» كل المخازن/محدد) + MudChipSet الكل/🌐 الموقع/🏷️ المعرض (_displayedProducts) + شارات 🔎 رصيد مخزن البحث + 🌐 الموقع + زر حذف 🗑 بتأكيد دايلوج (نمط المشروع — ShowMessageBox غير موجود في MudBlazor 9: خطأ CS1061 أصلح) + IsMirrorPurchase → قفل 🔒 بتولتيب + الفروق تظهر 🗑️ المحذوفات + حماية فاتورة بلا أصناف.
- إصلاحا بناء: CS1061 ShowMessageBox → دايلوج؛ CS0029 Dictionary<int,int>→decimal. ثم 0/0.
- **بانتظار المستخدم**: نسخ 4 ملفات + اختبار (فلاتر المخزن/الموقع · حذف بتأكيد · مرآة مقفولة · فاتورة مستلمة يرجع رصيدها).
### ✅ اليوم 12-ج5 (2026-09-18): مراجعة المستخدم على فلاتر الشراء + باج الجوب أوردر — مبني 0/0:
- **باج الجوب أوردر (جذره)**: InvoiceJobOrder.LoadAsync كان مفلتراً `TransactionType == Sale` فقط → فواتير المصنع «غير موجودة». أُصلح ليشمل Purchase.
- ملاحظات المستخدم المنفذة (ملفان: InvoiceForm.razor + InvoiceService.cs):
  1. إضافة أصناف في التعديل الكامل: LoadAvailableProductsAsync يعمل في Edit (canFullEdit وغير مرآة) + الجريد يظهر + detailMap.TryGetValue → صفوف جديدة تُدرج TransactionDetail جديد + Audit Insert + الفروق تعرض ➕ صنف جديد. المرآة: الحظر يشمل الإضافة أيضاً.
  2. الشيبس: MudChipSet لم يعمل — استُبدل بـ3 MudChip بـOnClick مباشر (SetSourceFilter + StateHasChanged) — مضمون.
  3. شارة «🏠 في مخزن الفاتورة» أُزيلت من بطاقات المنتجات (بطلبه).
  4. صف فلاتر واحد nowrap (بحث + مخزن + شيبس) مع wrap تحت 900px.
  5. AddProductToInvoice: IsPurchaseCreateMode → IsPurchaseMode (الأسعار/الرصيد صح في تعديل الشراء).
- **قاعدة مهمة (سؤال المستخدم)**: فلتر «بحث في مخزن» للعرض/الترتيب فقط — الكمية تدخل دائماً **مخزن الفاتورة** (المنتقي فوق) عند تأكيد الاستلام. لو فاتورته مخزنها المعرض واختار منتجاً رصيده بمخزن المصنع → الكمية تدخل المعرض.
- إصلاحا بناء: @media ← @@media (درس قديم تكرر!) + استدعاء LoadAvailableProductsAsync أُدرج بموضع خاطئ أولاً (});  أول تطابق) ثم نُقل لنهاية بلوك _initialEditItems بمرساة `}).ToList();`.
- **بانتظار المستخدم**: نسخ ملفين + اختبار (إشعار→جوب أوردر فاتورة مصنع · شيبس · إضافة/حذف صنف في التعديل).
### ✅✅ اليوم 12-ح6 (2026-09-24): ختام جلسة دورة فاتورة المصنع — رضاء المستخدم مؤكد:
- المستخدم اختبر وأكد «تمام جدا ممتاز» — **كل ما سبق في هذه الجلسة مقبول**: (1) ترقية إشعار أمر الإنتاج بالمنتجات×الكميات + توجيهه للجوب أوردر؛ (2) إصلاح باج تزامن DbContext في البحث (Debounce 350ms + Interlocked + IDbContextFactory سياق مستقل)؛ (3) فلاتر بحث الشراء: صف واحد (بحث + مخزن + شيبس OnClick مباشرة — MudChipSet كان لا يستجيب) + الرصيد الكلي/توزيع 📍/رصيد مخزن البحث + فلتر 🌐 الموقع؛ (4) إضافة وحذف واستبدال أصناف في التعديل الكامل (صفوف جديدة تُدرج + RemoveRange فعلياً + Audit + فروق ➕/🗑️ + حظر المرآة مزدوج UI+Service)؛ (5) إصلاح جذري لباج الجوب أوردر: LoadAsync كان يفلتر Sale فقط → قبل Purchase أيضاً.
- **قاعدة دائمة**: فلتر «بحث في مخزن» عرض/تر؅ية تدخل دائماً مخزن الفاتورة (المنتقي فوق) عند الاستلام. شارة «مخزن الفاتورة» محذوفة من البطاقات بطلبه.
- **ملفات الجلسة النهائية عند المستخدم (5)**: Services/InvoiceService.cs · Services/IInvoiceService.cs · DTOS/InvoiceDto.cs · Components/Pages/Sales/InvoiceForm.razor · Components/Pages/Sales/InvoiceJobOrder.razor — كلها مبنية 0/0 ومنسوخة عنده (أكد النجاح).
- **الدروس الجديدة**: MudChipSet SelectedValuesChanged غير موثوق → MudChip بـOnClick مباشر؛ @@media تتكرر كخطأ — فحصها في كل CSS جديد؛ المراسي بأول `});` خطرة — استخدم `}).ToList();` أو نصاً كاملاً؛ Dictionary<int,int>←decimal يحتاج cast صريح.
- **بانتظار اختبارات أقدم**: فاتورة 12-ك2 · مركز مالي 12-ع2 · أمر الشغل 12-ن2 مجمد بأمره · 5 أفكار معلقة على اختياره.
### ✅ اليوم 12-ص5 (2026-09-24): إصلاح 3 أخطاء بتعديل فاتورة البيع — مبني 0/0:
- بلاغ المستخدم بعد اختبار التعديل: (1) استبدال صنف في فاتورة منتجاتها باسم العميل → «رصيد الصنف صفر ولازم 1»؛ (2) الخصم كقيمة يتحول لنسبة عند الحفظ؛ (3) مفيش بحث بمنتجات العميل في تعديل البيع.
- **الجذور والإصلاحات (3 ملفات: DTOS/InvoiceDto.cs + Services/InvoiceService.cs + Components/Pages/Sales/InvoiceForm.razor)**:
  1. فحص التوفر في UpdateInvoiceFullyAsync كان يشمل منتجات العميل (Customer.HasValue) — وهي تُصنع خصيصاً بلا رصيد (الإنشاء نفسه يستثنيها). أُضيف customerProductIds واستُثنيت من needed.
  2. **مزامنة المرآة (جديد)**: تعديل فاتورة بيع بأصناف عميل متغيرة (استبدال/كمية/حذف/إضافة) → المرآة MirrorOf: تُزامن (حذف صفوف قديمة −مخزون، إضافة جديدة بسعر شراء الشريحة +مخزون، تحديث مجاميع) + IsSelected يتحرر/يُحجز. قبل كده المرآة كانت بتفضل بالأصناف القديمة (COGS غلط).
  3. الخصم: DiscountEntryMode ("percent"|"amount") في DTO؛ CalculateTotals والفورم يحترمان الصيغة المُدخلة — قيمة تُحفظ قيمة (Percentage=null)، نسبة تُحفظ نسبة. **قاعدة جديدة من المستخدم: الصيغة المدخلة تثبت — لا تحويل ولا تقريب 100 في الخصم**.
  4. البحث: صف الفلاتر بقى يظهر في تعديل البيع الكامل (كان مشروطاً بوضع الشراء) + SearchAvailableSaleProductsAsync بياخد كلمة البحث (كان null) — منتجات العميل موجودة فيها أصلاً (SearchProductsForPartyAsync).
- إصلاح بناء: Transaction.TotalAmount غير nullable → Math.Max(0m, mirror.TotalAmount + delta).
- **بانتظار المستخدم**: نسخ 3 ملفات + اختبار (استبدال صنف عميل · خصم قيمة يفضل قيمة · بحث في تعديل البيع).
### ✅ اليوم 12-ع6 (2026-09-24): تنسيق حقل نسبة الخصم في ملخص الفاتورة — مبني 0/0:
- ملاحظة المستخدم: حقل النسبة لازق في التسمية. الإصلاح في InvoiceForm.razor: `.summary-row` بقت gap: 0.75rem + التسمية flex-shrink:0/nowrap + الحقل margin-inline-start + flex-shrink (موحّد لكل صفوف الملخص)؛ التسمية «خصم %» → «نسبة الخصم» + تولتيب توضيحي مثل حقل القيمة + max-width 110px.
- **بانتظار المستخدم**: نسخ الملف + اختبار إصلاحات 12-ص5 (استبدال صنف عميل · خصم قيمة · بحث تعديل البيع) + التنسيق الجديد.
### ✅ اليوم 12-ر7 (2026-09-24): سد ثغرة استبدال أصناف المرآة في السيرفس — مبني 0/0:
- سؤال المستخدم: هل التعديل (إضافة/حذف/استبدال) متاح في فاتورة الشراء المرآة؟ المراجعة أظهرت: الحذف/الإضافة محظوران UI+Service، لكن **الاستبدال كان محظوراً في الواجهة فقط** (زر مخفي) — السيرفس كان هيقبله لو وصله. أُضيف swappedInMirror للحارس: أي تغيير ProductId بنفس DetailId في مرآة → رفض برسالة «عدّل فاتورة البيع الأصل والمرآة تتزامن تلقائياً».
- **قاعدة نهائية**: المرآة للقراءة الأصناف — الكميات/الأسعار والهيدر يتعدلوا، الأصناف نفسها (إضافة/حذف/استبدال) ممنوعة؛ المصدر الوحيد للحقيقة = فاتورة البيع الأصل (والمرآة بتتزامن منها تلقائياً منذ 12-ص5).
- **بانتظار المستخدم**: نسخ InvoiceService.cs (النسخة الأحدث تشمل كل إصلاحات اليوم).
#### 📝 خطوة 12-س8 — عكس قرار المرآة: التعديل الحر المستقل (طلب المستخدم الصريح):
- **المستخدم عكس قراره**: «ليه احنا متنفقين تعديل المراه برده... لو بدلت صنف فى فاتورة البيع لازم ابدله برده فى فاتورة المشتريات بس كل تعديل مستقل زى ما كنا سابقا» — **مهم جدا جدا عنده**.
- `InvoiceService.cs`: حُذف حارس المرآة (swappedInMirror + منع الإضافة/الحذف) وحُذفت كتلة المزامنة التلقائية؛ بقي فقط toggle‏ IsSelected (مُزال→false / مضاف→true) واستثناء customerProductIds من فحص needed.
- `InvoiceForm.razor`: حُذفت كل شروط `!IsMirrorPurchase` (الفلاتر/الجريد/الأزرار) وبلوك القفل 🔒؛ خاصية IsMirrorPurchase حُذفت وأُضيفت `IsMirrorEdit` لإثراء البحث فقط: في تعديل المرآة البحث (الاستبدال+الجريد) يدمج `SearchProductsForPartyAsync(_form.EmpId.Value, ...)` — لأن EmpId في المرآة = عميل الفاتورة الأصل (الإنشاء يضع EmpId=dto.PartyId).
- **القاعدة النهائية**: المرآة فاتورة شراء عادية قابلة للتعديل الكامل؛ توازن المخزون يأتي من التعديلين المستقلين (بيع −old/+new ثم مرآة +old/−new).
- البناء: 0 أخطاء 0 تحذيرات (mkswap/swapon تحت sudo لأنهما خارج PATH؛ DOTNET_gcServer=0 وحده لم يكفِ).

#### 📝 خطوة 12-ش9 — تنبيه المرآة بعد حفظ تعديل البيع (دايلوج 3 خيارات):
- **طلب المستخدم**: رسالة تنبه أن المرآة محتاجة تعديل + أوبشن أوتوماتيك أو يدوي **مع الإبقاء على الوضع الحالي المستقل** (اختار «التنبيه + الأوتوماتيك + فتح المرآة» عبر ask_user).
- `IInvoiceService` + `InvoiceService`: ‏`CheckMirrorSyncNeededAsync(saleId, dto)` — يُستدعى **قبل** الحفظ (لأن بعد الحذف التفاصيل القديمة بتضيع): يقارن كميات منتجات العميل القديمة (من DB) بالجديدة (dto) ولو فيه فرق وفيه مرآة غير ملغاة يرجع TransactionId بتاعها. و`SyncMirrorWithSaleAsync(mirrorId, user)` — مزامنة كاملة: حذف/كمية/إضافة بأسعار ComputeMirrorUnitPrice (نفس منطق GetPurchasePriceByTier: بديل مصنعي ثم منتج، CClass/Elite/Premium) + UpdateStockAsync ±qty "PurchaseInvoice" + تحديث Total/Net/Grand + ملاحظة Audit في Notes — كله داخل Transaction مع Rollback.
- `Components/Shared/MirrorSyncDialog.razor` (جديد): 3 أزرار — 🔄 زامن أوتوماتيك (بينفذ SyncMirrorWithSaleAsync + Snackbar) / ✏️ افتح المرآة (Close بـ "open" والفورم يعمل NavigateTo لصفحة تعديل المرآة) / لاحقاً (Cancel). تحذير داخل الدايلوج: لو المرآة اتعدلت يدوي قبل حفظ البيع متدوسش أوتوماتيك (تغيير مزدوج).
- `InvoiceForm.ConfirmFullEdit`: فحص قبل UpdateInvoiceFullyAsync + دايلوج بعد النجاح (BackdropClick=false) — لو "open" يتنقل للمرآة بدل صفحة التفاصيل.
- **مهم**: مفيش Transaction.UpdatedAt/UpdatedBy في الموديل — الـAudit بيتكتب في Notes. المرآة WarehouseId نوعه int (مش nullable).
- البناء: 0 أخطاء 0 تحذيرات (سواب 2G تحت sudo -n /sbin/swapon).

#### 📝 خطوة 12-ط10 — إصلاح باج اختفاء صف البحث من تعديل المبيعات (غلطة من 12-س8):
- **المستخدم caught باج**: صف البحث (منتجات العميل + الصالة) اختفى من تعديل المبيعات — السبب: في 12-س8 لما شيلت `!IsMirrorPurchase` من شرط صف البحث كتبت بدلها `IsPurchaseMode` بالغلط فبقال条件 شراء بس. الخدمة كانت سليمة (SearchAvailableSaleProductsAsync = عميل + صالة).
- الإصلاح سطر 268: `(IsEdit && _canFullEdit && IsPurchaseMode)` → `(IsEdit && _canFullEdit)` + عنوان البحث بقى ديناميكي: شراء = «ابحث عن منتج المعرض» / بيع = «ابحث عن منتج (منتجات العميل أولاً)».
- **تأكيد المستخدم**: لازم التفريق بين 3 أنواع عند التعديل — (1) مبيعات: بحث عميل+صالة بمخزن الفاتورة (2) مرآة: صالة+منتجات العميل (EmpId=العميل) عبر IsMirrorEdit (3) شراء مصنع: صالة فقط. كلهم صف البحث ظاهر فيهم.
- البناء: 0/0.

#### 📝 خطوة 12-ظ11 — بحث المبيعات في التعديل بقى زي بحث المشتريات بالظبط (طلب المستخدم):
- **الطلب**: «ليه البحث فى فاتورة المبيعات مش زى فاتورة المشتريات... فين اختيار المخازن او منتجات الموقع او المعرض — نفس البحث».
- `SearchAvailableSaleProductsAsync` (+بارام `searchWarehouseId`): شيلت فلتر `AvailableStock > 0` — كل منتجات الصالة تظهر؛ `AvailableStock` = إجمالي كل المخازن + `StockInInvoiceWarehouse` = مخزن الفاتورة (نفس حقول بحث الشراء) + `IsWebsite = p.IsWebsite` عشان شيبس الموقع/المعرض تشتغل؛ لو مخزن مختار → ترتيب برصيده (الأوفر أولاً) ومنتجات العميل تفضل الأول.
- الرازور: غلاف `@if (IsPurchaseCreateMode || IsPurchaseMode)` حول منتقي المخزن+الشيبس اتشال → يظهروا في تعديل البيع كمان؛ `_searchWarehouseId` بيتمرر في LoadAvailableProductsAsync وSearchSwapProducts لفرع البيع.
- **مهم — حماية الإنشاء**: `SyncAvailableStockIntoDraft` بقى `item.AvailableStock = prod.StockInInvoiceWarehouse ?? prod.AvailableStock` — لأن AvailableStock في اللوك أب بقى إجمالي كل المخازن، وفحص النقص في إنشاء البيع (`showroomShortage`) لازم يفضل على مخزن الفاتورة.
- الشيبس (الكل/🌐الموقع/🏷️المعرض) فلترة client-side عبر `_displayedProducts` (IsWebsite) — اشتغلت تلقائياً في البيع بعد ضبط IsWebsite.
- البناء: 0/0.

#### 📝 خطوة 12-غ12 — شاشة متابعة التسليمات: مديونية بلا مبالغ + فترات سريعة + سطر فلاتر واحد:
- **طلبات المستخدم** (الشاشة «شغالة زي الفل» — إضافات فقط): (1) مؤشر مديونية للّي ملوش صلاحية مبالغ — نعم/لا بدون أرقام (2) فلتر «هذا الشهر»/فترة (3) الفلاتر في صف واحد متناسق (4) اقتراحات إضافية — وافق على **الكل** + افتتاح الشاشة على «هذا الشهر» (ask_user).
- `SalesDeliveryStatus.razor`: شارة «💰 عليها مديونية» (Error+Payments) في عمود الحالة لـ`!_canSeeAmounts && GrandTotal-PaidAmount>0` + عدّاد «عليها مديونية: N» في الهيدر (عدد فواتير فقط) + `_debtFilter` (all/yes/no) client-side عبر `_displayItems` (الجدول بقى Items="_displayItems") + شيبس فترات (اليوم/هذا الأسبوع من السبت/هذا الشهر/كل الفترات) عبر SetPeriodAsync/IsPeriodActive/PeriodRange + بلوك الفلاتر MudGrid→`.df-row` (flex-wrap: من/إلى/نوع/العميل/أزرار) + ترتيب `_items`: غير المسلَّم أولاً ثم أقرب DueDate ثم TransactionId desc + Restore: مفيش saved state → هذا الشهر + FilterStorageKey → **v2** (بداية نظيفة) + DebtFilter في DeliveryFilterState/Save/Restore + ClearAsync يصفّر المديونية.
- **مهم**: الصلاحيات مرجعها `Services/DeliveryPermissions.cs` (Single Source of Truth) — CanSeeAmounts = Admin/AccountManager/Account/Sales؛ المندوب (User) يشوف الإشارة فقط.
- البناء: 0/0.

#### 📝 خطوة 12-ف13 — إصلاح باج مسح كود الموظف في التسليم السريع:
- **الباج**: QuickConfirmDeliveryAsync كان يبعت DeliveryEmployeeId=null → السيرفس يكتبه على Transaction فيمسح كود المندوب الموجود (الاسم يفضل).
- **الإصلاح طبقتين**: (1) الزرار السريع: لو item.DeliveryEmployeeId موجود يتبعت كما هو؛ ولو مفيش مندوب أصلاً → `GetEmployeeByUserNameAsync(_currentUserName)` (Users.Username→EmployeeId→Employees.FullName) يبعت كود+اسم موظف الحساب الضاغط، fallback اسم الـlogin. (2) حارس في UpdateDeliveryStatusAsync: `keepEmployeeId` — لو dto.DeliveryEmployeeId null والاسم مطابق للاسم المسجل → يحتفظ بالكود القديم (يحسب قبل تجاوز Name).
- **مرجع**: VwSalesDeliveryStatus فيه DeliveryEmployeeId (سطر 41)؛ دايلوج التفاصيل من الآخر لسه الطريق الرسمي (مندوب إلزامي عند التسليم من جوه).
- البناء: 0/0.

#### 📝 خطوة 12-ص14 — سؤال فيديو شرح شاشة التسليمات (موقوف بأمر المستخدم — للانتظار):
- المستخدم سأل: ممكن فيديو كمثال لطريقة عمل شاشة متابعة التسليمات؟ — وُضّح له: **تسجيل حقيقي مستحيل** (محتاج سيرفرهم + DB + login الحقيقي)؛ المتاح: (1) فيديو محاكاة mp4 مرسوم بالشاشة (PIL + OpenCV متاحين — **مفيش ffmpeg**؛ arabic_reshaper/bidi محتاجين pip install؛ 30 خط عربي/noto موجودين) أو (2) نسخة HTML تفاعلية بتشتغل بالضغط.
- **رد المستخدم**: «شكرا كده تمام — حدّث ملف الذاكرة وانتظر» → **مفيش تنفيذ، فكرة معلقة** لو رجع لها.
- **حالة التسليمات النهائية**: آخر تسليم مبني 0/0 = إصلاح باج كود الموظف في التسليم السريع (12-ف13) + إضافات الشاشة (12-غ12: مديونية بلا مبالغ/شيبس فترات/سطر فلاتر واحد/افتراضي هذا الشهر v2) — كلها مُسلَّمة والمستخدم ماشي بيها.

#### 📝 خطوة 12-ك15 — تنفيذ لوحة القيادة التنفيذية (Executive Cockpit) — المرحلة 1 كاملة:
- **الموافقة**: المستخدم شاف النموذجين HTML (v1 + v2 في /home/user/executive-cockpit-v2.html) واختار «v2 بكل التحسينات» ثم «نفذ بهوية البرنامج + ApexCharts».
- **ملفات جديدة**: `DTOS/ExecutiveCockpitDto.cs` · `Services/IExecutiveCockpitService.cs` · `Services/ExecutiveCockpitService.cs` (IDbContextFactory) · `Components/Pages/Reports/ExecutiveCockpit.razor` (`/executive-cockpit`). تعديل: Program.cs (تسجيل) + SidebarNav (لينك 👑 أول مجموعة التقارير — Admin أو Permission claim `frm_ExecutiveCockpit:View`).
- **المصادر الحقيقية**: Transactions (مبيعات/محصَّل=PaidAmount من فواتير الفترة/مشتريات + توقع إقفال الشهر + إنتاج EmpId) · Expenses (Amount) · AuditLogs (نشاط 35 يوم → حرارة 7 أيام/إجراءات اليوم/آخر نشاط/HumanizeWhen + قرارات GM + الخط الزمني) · Attendances (حضور اليوم via BioEmployeeId↔BiometricCode، متأخر >15د) · CrmTasks (Pending + متأخر) · LeadsCRMs (واقف = جديد/تم الإسناد +10 أيام) · Complaints (IsClosed 4/5، مصعدة=6) · PriceChangeRequests (Pending) · StockLevels (سالب) · المصنع via PartyName="المصنع".
- **المدير العام**: التعرف عبر Employee.JobTitle يحتوي «مدير عام» — fallback رسالة تحديد.
- **الحالة status**: ساكن ≥3 أيام بلا نشاط = red؛ صفر إجراءات اليوم = yellow؛ وإلا green. القرارات المعلقة = أسعار Pending + شكاوى مصعدة + ساكنون.
- **ApexCharts**: ApexChartOptions pattern من MarketingDashboard (Cairo font/transparent/no toolbar) + Area+Line للاتجاهات + Bar أفقي Distributed لنشاط الفريق. **أخطاء بناء اتحلت**: CS0104 (Color/Size/Align بين ApexCharts وMudBlazor → aliases `@using Color = MudBlazor.Color` إلخ — ضروري لأي صفحة تجمعهم) + Tooltip.Theme نوعه Mode? مش string (`Theme = Mode.Dark`).
- **CSS**: var(--muted) مش global (B2B فقط) — استخدم #93a4bd؛ var(--gold) global وشغال.
- **مفيش جداول جديدة ولا SQL** — الأهداف (Targets) مؤجلة لمرحلة تانية (محتاجة جدول/شاشة إعداد بقرار المستخدم).
- البناء: 0 أخطاء 0 تحذيرات.

### 🔄 الجلسة مستمرة الآن (2026-09-17 مساءً — امتداد ~ساعتين إضافيتين):
- **المستخدم أكد «كده تمام… هكمل معاك كمان ساعتين»** — متاح لملاحظات متتالية.
- **مُسلَّم ومعتمد اليوم 12 (بترتيبه)**: (1) صلاحيات المحاسب Account في ProductForm فقط (تكاليف+أسعار بيع+بدائل — CanPriceAndCost) (2) شاشة قائمة الأسعار: شرح الصلاحيات + المستخدم حاول يقفل ظهورها لنفسه بنفسه (لم يتأكد الحل) — **القضية مفتوحة**: مدخل السايدبار وبوابة الصفحة لسه بـfrm_ProductList:View الواسعة؛ العرض المطروح: قفل بالأدوار (Admin/AM/Account/Sales/SalesManager) بانتظار قراره (3) طابور رابع لخدمة العملاء «🧾 فاتورة مبيعات لم تُسلَّم» — معتمد «زي الفل» (بعد ضوضاء VS Code LSP الكاذبة؛ dotnet build هو الحَكَم).
- **طابور الخطوة القادمة (ترشيحاتنا، يحسم المستخدم)**: ① تقرير منتجات ناقصة التكلفة (ترشيح أول — يحمي دقة الربح) ② أسعار خاصة لعميل (قرار تصميم مطلوب) ③ خصم على المنتج (migration) ④ إضافات التسليمات (تبويبات تفاصيل/Excel/تسليماتي) ⑤ server-side pagination.
- **تعليمات تنفيذ ثابتة (متجددة)**: سحب GitHub قبل أي عمل جديد تالٍ (عنده تعديلات محلية: السايدبار مثلاً)؛ قراءة أي ملف سيعُدَّل **قبل** التنفيذ لأن المستخدم عدّل بنفسه (ProductsPriceList.razor مثال)؛ قائمة الملفات بالاسم قبل التنفيذ؛ بناء 0/0 (SDK+swap) قبل التسليم ثم تنظيف .sdk/swapfile1/obj/bin؛ صفر كسر للوظايف؛ @@media/@@keyframes داخل style بالrazor؛ MudBlazor: لا Size.Tiny، MudSelectItem النصي بـ@("...")؛ أخطاء VS Code المتسلسلة = ضوضاء LSP حتى تثبت dotnet build خلاف ذلك.
- **التالي**: استماع فوري لأول ملاحظة بعد عودته.

### ✅ اليوم 11-ز (2026-09-16 ليلًا — داخل الجلسة الممتدة): فلاتر AND كاملة + كروت هيرو تفاعلية + طباعة بالصور + كود يفتح المنتج — مبني 0/0:
- **ملاحظات المستخدم**: الفلاتر لازم تشتغل كلها مع بعض حتى لو كلهم؛ التصميم لسه دون المستوى؛ صورة المنتج لازم تظهر في ملف الطباعة؛ كروت الهيرو تتحدث بالفلتر وتكون قابلة للضغط؛ (اقتراحه المعتمد) كود المنتج يفتح صفحة المنتج في تاب جديد.
- **المنفذ (ملف واحد ProductsPriceList.razor)**:
  1. **فلاتر AND حقيقية**: MatchesCore = بحث مطبّع + مجموعة + **الفئة تفلتر** (المختار → بس اللي عنده سعرها) + **الفرع يفلتر** (المختار → المتاح فقط، ليبل «الفرع (يُعرض المتاح فقط)»)؛ MatchesFilters = Core + فلتر التوفر المالي من الكروت. مقبول لدينا: «بدون سعر»+فئة معينة = تقاطع فارغ منطقي.
  2. **كروت الهيرو تفاعلية**: تتحدث على نتايج الفلاتر التانية (_coreFiltered) + ضغطة «إجمالي» = تصفير كل الفلاتر (ResetAllFiltersAsync)، «بأسعار»/_priceFilter=2 و«بدون سعر»/=1 toggle — بحالات act إطار دهبي + hover + أيقونات؛ شريحة «بدون سعر فقط» مربوطة بنفس الحالة.
  3. **الطباعة بالصور**: عمود صورة 38px في جداول المجموعات + **انتظار تحميل صور الورقة قبل window.print** (JS interop: window.__plWaitImgs عبر eval + InvokeAsync<bool> على promise — Blazor بيفك الـPromise).
  4. **كود المنتج رابط** (جدول/قائمة/شبكة) → /products/form/{id} target=_blank بنمط تنقيط دهبي hover.
  5. **رفعة تصميم**: هالة دهبية راديال في الهيرو + الكروت hover-ترفيع + حد شفاف للشبكة يمنع الاهتزاز عند hover + أسعار الشبكة بـ«ج».
- **التنفيذ لم يلمس الخدمة/الصلاحيات/الجاليري/السجل**.
- **بانتظار الملاحظة التالية** (الجلسة مستمرة).
### ✅ اليوم 11-ح (2026-09-16 ليلًا — داخل الجلسة الممتدة): رفعة «لغة الرئيسية» لقائمة الأسعار — مبني 0/0:
- **المستخدم**: الوظايف شغالة تمام، لكن التصميم لسه بسيط — طلب تحسين شامل. **راجعت المشروع كله**: أفضل تصميم = Home.razor (1386 سطر CSS: أوربس/زجاجية/شيمر/8 حركات/وزن900) — وقررنا نقل لغتها. **وتطوير أعلى بطلب منه**.
- **المنفذ (ملف واحد ProductsPriceList.razor)**:
  1. **أوربس خلفية الصفحة**: 3 كرات ضبابية (دهبي/إندجو/سماوي blur 80px) بتطفو بحركات بطيئة + z-index ترتيب صحيح.
  2. **الهيرو**: شريط شيمر دهبي متحرك فوقه + عمق (ظل 18/44 + radius 18) + أيقونة **زجاجية** (backdrop-blur + لمعة حدية + هالة pulse) + عنوان وزن900 بتباعد سالب.
  3. **كروت الإحصائيات**: كوريجرافيا Home كاملة — glow ملون لكل كارت يظهر hover + شريط accent دهبي يمدد من اليمين + تكبير الأيقونة + رفع + حالة act بخط دهبي مزدوج.
  4. **الشيبس**: متدرجات لكل فئة (ستاندرد رمادي/بريميوم إندجو/إيليت دهبي بلمعة داخلية وظل) + نقاط بتدرجات وتوهج + السعر وزن900 أكبر + ch-sel يرفع بمقياس وظل دهبي.
  5. **كروت الشبكة**: ظل مزدوج الطبقات + hover أعمق + **دخول ستاجر** (plIn بتراخيص 3n+2/3n+3) + بديل اللاصورة الأنيق (noimg class → خلفية كحلي متدرجة + أيقونة دهبية «لا صورة» — في الشبكة/القائمة/الجدول عبر onerror يضيف الكلاس ويحذف الصورة).
  6. شارات عائمة أفخم (حدود بيضاء خفيفة + ظلال + تدرج للـpending) + رؤوس جداول وزن900 + صفوف أوسع + تايبوجرافي أقوى.
- **درس بناء**: @keyframes داخل <style> في razor لازم @@keyframes (اتكسر مرة واتصلح بـregex لكل غير المهروب).
- **الوظايف لم تُمس نهائياً**. بانتظار رأي المستخدم في المستوى الجديد.
### ✅ اليوم 11-ط (ختام جولة القائمة — معتمد نهائياً):
- **المستخدم**: «كده تمام جدا جدا» — المستوى البصري الجديد (لغة الرئيسية) **معتمد**.
- **⚠️ مهم جداً**: المستخدم **عدّل تصميم ProductsPriceList.razor بنفسه** لوضع أفضل (1557 سطراً) — الملف **معدَّل يدوياً من المستخدم**: قبل أي تعديل مستقبلي **يُقرأ من جديد دائماً** — لا يُعتمد على الذاكرة القديمة لبنية الملف (نظام الكلاسات pl-* محفوظ كما هو). تصميمه يُحترم ولا يُعاد كتابته.
- **مرشحات الخطوة القادمة (عرضناها على المستخدم)**: (1) تقرير منتجات ناقصة التكلفة — الباك-لوج القديم بلا رد (2) أسعار خاصة لعميل محدد — تحتاج قرار جداول (3) خصم على المنتج — تحتاج migration (4) إضافات التسليمات المؤجلة: تبويبات التفاصيل + تصدير Excel + فلتر «تسليماتي» (5) server-side pagination للقوائم الكبيرة.
- **بانتظار اختيار المستخدم للتالي**.

### ✅ اليوم 12 (2026-09-17): صلاحيات المحاسب (Account) في شاشة المنتجات — مبني 0/0:
- **طلب المستخدم**: المحاسب يقدر يضيف/يعدل سعر البيع وسعر الشراء (التكاليف الثلاثة) ويضيف بديل للمنتج — **في شاشة إضافة/تعديل المنتجات فقط** (حدد النطاق صراحة).
- **المنفذ (ملف واحد: Components/Pages/ProductForm.razor)**:
  1. كلاس Roles المحلي: +`Account = "Account"`.
  2. +`IsAccountant` +`CanPriceAndCost` (Admin/AM/Account).
  3. ShowCost/CanEditCost → CanPriceAndCost||IsFactory (المحاسب يشوف ويعدل التكاليف الثلاثة).
  4. ShowSale → CanPriceAndCost||Sales||SalesManager؛ CanEditSale → CanPriceAndCost (يشوف ويعدل أسعار البيع الثلاثة).
  5. كتل أسعار البيع الثلاثة (نسبة الربح+السعر) شرطها IsAdminOrAccountManager→CanPriceAndCost (3 مواضع).
  6. CanManageFactoryAlternatives → IsFactory||IsAdmin||IsAccountant (يضيف/يعدل البدائل — موافقة البدائل كما هي لـAdmin/AM/SalesManager).
  7. إشعار «تعديل سعر بيع» للمبيعات يشتغل كمان لما المحاسب يعدّل (SalePriceChanged && CanPriceAndCost).
- **مؤكد**: الخدمات (حفظ المنتج مباشرة Db.SaveChangesAsync + SaveFactoryAlternativeAsync) بلا فلتر أدوار — فتح الفلاجات يكفي؛ بوابة دخول الفورم مفتوحة أصلاً؛ كل حفظ يتبوثق في AuditLogs تلقائياً.
- **لم يُعدَّل**: قائمة الأسعار/منطقها (المحاسب لسه ميقدرش يعدل منها — لو طُلب نوسعها لاحقاً: PriceListService.UpdatePriceAsync + _isAdmin في الصفحة)؛ الصلاحيات الأخرى كما هي.
- **بانتظار اختبار المستخدم بحساب Account**.
### ✅ اليوم 12-ب (2026-09-17): طابور رابع لخدمة العملاء «🧾 فاتورة مبيعات لم تُسلَّم» — مبني 0/0:
- **طلب المستخدم**: زيادة عملاء فواتير المبيعات على شاشة /crm/customer-care (الموجود يغطي بعد التسليم فقط) — «المبيعات فقط». اعتمد اقتراحي: **غير المسلَّمة فقط** (حل التكرار: فاتورة جديدة→طابور جديد، تُسلَّم→طابور ما بعد التسليم الموجود — كل عميل محطتا حياة بلا اتصال مكرر).
- **صفر migrations**: FeedbackType نص حر + TransactionId موجود مسبقاً في CustomerFeedback.
- **المنفذ (3 ملفات)**:
  1. DTOS/CustomerCareDtos.cs: +Kind.SalesInvoice +نصه «فاتورة مبيعات بانتظار التسليم» +KPI.OpenSalesInvoices +DashboardDto.SalesInvoices.
  2. Services/CustomerCareService.cs GetDashboardAsync: استعلام رابع من VwSalesDeliveryStatuses (TransactionType==Sale && DeliveryStatus∉{تم التسليم,مرتجع} && نافذة التاريخ && استبعاد B2B && Take400) + PartyPhonesAsync + ExistingByKeyAsync(kind=SalesInvoice,"Transaction") + Title «فاتورة #N — لم تُسلَّم (الحالة)» + KPI count.
  3. CustomerCareDashboard.razor: KPI كارت (لون teal جديد .cc-kpi.t #0d8fa0) + تبويب «🧾 فاتورة جديدة» + _rows case "salesInvoices" + هيلبرز Tab/Kpi/SalesInvoicesCls + OnSalesInvoicesTab + تحديث نص الهيرو.
- تسجيل النتيجة/المتابعة المجدولة/السجل يعمل كما هو (مفتاح TransactionId).
- **بانتظار اختبار المستخدم على الشاشة**.
- **✅ المستخدم اعتمدها نهائياً: «تمام زى الفل»** — موديول خدمة العملاء بالطوابير الأربعة مكتمل.
- **⚠️ درس (2026-09-17)**: أخطاء CS0234/CS0246/CS0103 المتسلسلة في VS Code على شاشة CustomerCare كانت **ضوضاء Razor Language Server** (namespace مولّد من مسار الدسك ASP.D_.COCO_BOLO...) — الحَكَم دائماً `dotnet build` الحقيقي (طلع 0/0). قاعدة: أي شكوى أخطاء من VS Code → اطلب dotnet build قبل أي إصلاح أعمى.
### ⏳ بانتظار المستخدم:
1. ✅ **سؤال العمولة اتقفل** (2026-09-15): تحقق فعلي — **مفيش نظام عمولات فعّال في نسخته**: جدول `CommissionAssignments` مفيش أي كود يكتب فيه (بيتقرا/يتمسح بس في الحذف النهائي للفاتورة)، رابط «العمولات» `/crm/commissions` **معطّل بتعليق** في SidebarNav (سطر ~356)، مفيش أي صفحة عمولات، والوحيد القريب «عمولة منفصلة» كدفعة خارج الراتب في Payroll (يدوية). ← **نقطة العمولة تتخطى من خطة التعديل الكامل نهائياً**؛ ولو تفعيل عمولات مستقبلاً نرجع نضيف الحماية وقتها.
2. **ملاحظاته على الرسوم** (AdditionalCharge) — لم ترسل بعد؛ تناقش قبل أي تنفيذ.
3. بعدها: تنفيذ **التعديل الكامل** وفق الخطة أدناه (بدون أي بند عمولات).

### خطة «التعديل الكامل» شبه المعتمدة (ينقصها قرار العمولة فقط):
- من يعدّل مباشرة: Admin + AccountManager فقط (سبب إجباري + Audit + دايلوج ملخص قبل←بعد). الباقي: مسار الطلب الحالي كما هو.
- يُعدَّل: الأصناف (إضافة/حذف/كمية/سعر/Tier/بديل)، الخصم، المخزن، تاريخا الفاتورة/الاستحقاق، طريقة الدفع، التسليم، الملاحظات، الفرصة. **العميل ممنوع تغييره**.
- حمايات: منع تعديل **Paid** أو **Cancelled**؛ مرتجع → الكمية الجديدة ≥ المرتجع؛ الإجمالي الجديد < المدفوع → منع الحفظ؛ المرآة MirrorOf تُصحَّح تلقائياً؛ عكس/تطبيق المخزون (مع مناولة تغيير المخزن)؛ CalculateTotals كمصدر وحيد؛ معاملة ذرية واحدة؛ سجل تعديلات مرئي في التفاصيل.

---

**[مؤرشف — الطلبات الأصلية كما كتبها المستخدم]**

**المستخدم أكّد نجاح كل شيء السابق** («جربت وكله تمام ومفيش أي مشاكل» — 2026-09-15) ثم فتح مهمة جديدة على شاشات الفواتير:

### الطلبات الأربعة (بكلماته):
1. **قائمة الفواتير** (`Sales/SalesList.razor`): إضافة معلومة **الربح** لفواتير المبيعات **بنفس فكرة عروض الأسعار**.
2. **تفاصيل الفاتورة** (`Sales/InvoiceDetails.razor`): الربح كذلك.
3. الصلاحية: **Admin + AccountManager فقط** + «بالإضافة للسكوب الموجود حالياً».
4. **تعديل الفاتورة بالكامل** باحترافية عالية مع مراعاة كل ما هو مرتبط بالفاتورة — **Admin + AccountManager فقط**.
5. بند **الرسوم المرتبطة بالفاتورة**: المستخدم عايز **يناقشها أولاً** — عنده «ملاحظات مهمة جداً» لم يرسلها بعد ← **مطلوب منه إرسال ملاحظاتك على الرسوم**.
6. اشترط أن نبدأ بسحب آخر تحديث من GitHub.

### نتائج السحب والاستكشاف (2026-09-15):
- **GitHub**: `https://github.com/kazayza/cocoboloweb` (public؛ رُجّعت إعدادات remote من FETCH_HEAD). `git fetch` تم — **مفيش أي كوميت أحدث من المحلي** (origin/main = HEAD = `98a5746`). شغلنا كله (74 ملف معدّل/untracked) موجود حي في الساندبوكس. ⚠️ لو عنده تعديلات محلية غير مرفوعة → لازم push أو zip.
- **فكرة الربح في العروض** (المرجع المطلوب تقليده):
  - `QuotationService.cs`: `TotalCost` = Σ(كمية × تكلفة الوحدة حسب `PricingTier`: CClass→`PurchasePriceCClass`، Elite→`PurchasePriceElite`؟fallback Premium، غيره→`PurchasePrice`) من `TransactionDetails×Products`.
  - `QuotationDto.cs`: `GrossProfit = GrandTotal − TotalCost`؛ `ProfitMarginPercentage = (Grand−Cost)/Cost×100` (هامش على التكلفة).
  - `QuotationsList.razor`: عمود «هامش الربح» = MudChip ملون (≥30 Success / ≥15 Warning / وإلا Error)، مخفي عن `_isCostOnlyViewer`؛ `CanViewQuotationCost()` = IsRestrictedCostViewer OR Admin OR AccountManager.
- **قائمة الفواتير SalesList.razor** (~1281 سطر): تبويبا Sale/Purchase؛ صلاحيات `frm_PartiesInvoices:*` + `_canSeeAmounts` = Admin/AccountManager/Account؛ بياناتها من `IInvoiceService.GetInvoicesAsync` → `InvoiceListDto` (فيه GrandTotal/NetTotal/Paid/TotalChargesAmount… لا يوجد Cost/Profit).
- **تفاصيل الفاتورة**: فيها قسم «الرسوم الإضافية» (inv.Charges) + سطر «رسوم إضافية +» في الإجماليات (GrandTotal يشمل الرسوم) + سجل مدفوعات.
- **نموذج الرسوم** `Models/AdditionalCharge.cs`: ChargeId/TransactionId/QuotationId/PartyId/ChargeType/ChargeDescription/ChargeAmount/Status/AppliedToTransactionId/Notes/CreatedBy/CreatedAt — (يُتوقع أن الرسوم لها نقاش مستقل).
- **التعديل الحالي للفاتورة** `InvoiceService.UpdateInvoiceAsync`: يعدّل **الهيدر فقط** (Notes/DueDate/IsDelivered/PaymentMethod/OpportunityId) — الأصناف والكميات والأسعار لا تُعدَّل. يوجد نظام **طلبات تعديل** (`RequestInvoiceEditAsync` → إشعار للإنتاج → `ProcessInvoiceEditRequestAsync`) وحقول EditBy/EditAt/EditStatus/EditDone/EditReason على `Transactions`.
- `InvoiceForm.razor` (~1418 سطر): إنشاء/تعديل بالحدود الحالية؛ صلاحيات `frm_SalesInvoiveNew:*` + factory.

### قرارات المستخدم (2026-09-15 — بعد المناقشة الأولى):
1. **Git**: مفيش تعديلات محلية غير مرفوعة — نبدأ على نسخة الساندبوكس.
2. **الربح**: **يُحسب بدون أي رسوم** (صافي الأصناف بعد الخصم − تكلفة الأصناف) لأن الرسوم «فيها ملاحظات مهمة هنتناقش فيها بعدين».
3. **شكل العرض**: الربح على مستوى **إجمالي الفاتورة**: **نسبة + مبلغ** — **وليس بجوار المنتجات**.
4. الترتيب: يريد اقتراحي ومناقشة خطة «التعديل الكامل» أولاً قبل أي تنفيذ.

### اكتشافات تقنية حرجة للتعديل الكامل (فحص 2026-09-15):
- `InvoiceStatuses`: Open/PartiallyPaid/Paid/Cancelled. `TransactionTypes`: Sale/Purchase/**SaleReturn/PurchaseReturn** (المرتجعات معاملات منفصلة).
- `CreateInvoiceAsync`: يتحقق → `CalculateTotals` → رقم فريد → ينشئ **فاتورة شراء مرآتية** `ReferenceType="MirrorOf:{saleId}"` (سطر ~654) → قد يضيف `Payments` + `CashboxTransactions` (دفعة/عربون عند الإنشاء). يوجد مسار منفصل `CreateShowroomPurchaseInvoiceAsync`.
- **مرتبط بـ TransactionId**: `Payments`, `CashboxTransaction`, `StockTransaction`, `AdditionalCharge`, `SalesOpportunity.TransactionId`, **`CommissionAssignment` (TransactionAmount/CommissionRate/CommissionAmount)**, `Complaint`, `CustomerFeedback`.
- `UpdateInvoiceAsync` الحالي = هيدر فقط (Notes/DueDate/IsDelivered/PaymentMethod/OpportunityId) + حقول التعديل EditBy/EditAt/EditStatus/EditDone/EditReason/EditRequestDate على Transactions + نظام طلب تعديل بإشعار للإنتاج.
- مخزون: `StockTransaction`؛ الإلغاء الحالي يعكس المخزون (منهجية العكس موجودة في CancelInvoiceAsync — تُستأنَس).

### خطة التعديل الكامل المقدَّمة للنقاش (مقترحي):
- من يعدّل مباشرة: Admin + AccountManager فقط (سبب إجباري + Audit). الباقي: مسار الطلب الحالي كما هو.
- يُعدَّل: الأصناف (إضافة/حذف/كمية/سعر/Tier/بديل)، الخصم، العميل (بتأكيد مزدوج)، المخزن، تاريخ الفاتورة/الاستحقاق، طريقة الدفع، التسليم، الملاحظات، الفرصة.
- حمايات: منع تعديل الملغي؛ لو فيها مرتجع → الكمية الجديدة ≥ المرتجع (والمرتجع كلياً = منع)؛ الإجمالي الجديد < المدفوع → منع الحفظ؛ عمولات مرتبطة → تحذير/تحديث (قرار معلق للمستخدم)؛ **المرآة MirrorOf تُصحَّح تلقائياً**؛ عكس المخزون القديم وتطبيق الجديد (لو المخزن اتغير: عكس قديم/تطبيق جديد)؛ التحقق من توفر الكميات؛ كل ذلك في Transaction ذري واحد + CalculateTotals كمصدر وحيد.
- واجهة: نفس InvoiceForm بوضع «تعديل كامل» + دايلوج تأكيد (سبب + ملخص قبل→بعد) + سجل تعديلات يظهر في التفاصيل.
- تسلسل التنفيذ: 1) الربح 2) التعديل الكامل 3) الرسوم (بعد ملاحظاته).

---

## 🛑 نقطة سابقة (مؤرشفة — 2026-09-15 صباحاً)

**✅ المستخدم أكّد بنجاح كل شيء**: جرّب آخر إصدار على مشروعه الحقيقي وقال «جربت وكله تمام ومفيش أي مشاكل» — يعني لوحة تحليلات المبيعات v4 + تعديلات الماركتنج + إصلاح QuotationForm كلها **شغالة ومعتمدة**.
**الحالة الآن**: المستخدم عنده ملاحظات من الاستخدام الفعلي وعايز خطة استكمال — **ملاحظاته أولوية قصوى** (هي أصدق من أي خطة نظرية)، بعدها خطة التطوير المقترحة (قسم 5).

---

## 1) من هو المستخدم وأسلوب العمل

- مالك/مطوّر نظام **COCOBOLO ERP** — يتكلم **مصري** (الرد بالعربية المصرية؛ الحقائق التقنية بالإنجليزي).
- أسلوبه: يكره الأسئلة الكثيرة، يحب شرحاً واضحاً بتوصية ثم يحسم بجملة قصيرة.
- **⚠️ قاعدة ثابتة (طلب صريح 2026-09-15)**: قبل أي تنفيذ **يُوضَّح قائمة الملفات التي ستُعدَّل بالاسم**، وبعد التنفيذ تُذكر نفس القائمة مع الملخص — في كل مهمة من غير استثناء.
- يفضّل **الشارات/الـ Tooltips/الحلول المدمجة** على الأعمدة/العناصر الزائدة في الجداول.
- **البند الثابت**: لا يُحذف أي ملف نهائياً قبل بناء بديله — الترتيب يتحفظ.

## 2) المشروع

| البند | القيمة |
|---|---|
| الاسم | COCOBOLO ERP — Blazor Server (`cocoboloweb`) |
| Framework | .NET 8 SDK-style، UI: MudBlazor، `Nullable`/`ImplicitUsings` مفعّلان |
| قاعدة البيانات | SQL Server عبر EF Core — DbContext = `db24804Context` |
| مسار المستخدم | `E:\COCO BOLO\COCOBOLOWeb\COCOBOLOERPNEW\COCOBOLOERPNEW` |
| الموقع | https://cocobolo.runasp.net |
| Git | المشروع فيه `.git` — **لا نعمل commit أبداً**؛ نذكّر المستخدم فقط |

### ساندبوكس العمل — بنية نظيفة نهائية:
```
/home/user/
├── cocoboloweb/          ← المشروع الكامل = مصدر الحقيقة (كل التعديلات مدمجة)
└── PROJECT_MEMORY.md     ← هذا الملف
```
- البناء يجرى **عند المستخدم فقط**. الساندبوكس بلا dotnet SDK دائماً؛ عند الحاجة للتحقق نثبّت SDK مؤقتاً في `/tmp` أو `~/.sdk` ونحذفه بعد البناء (ذاكرة الجهاز ~2GB — نفعّل swap مؤقتاً عند البناء).
- آخر `dotnet build` تم في الساندبوكس: ✅ **0 خطأ / 0 تحذير** (قبل التنظيف النهائي).

---

## 3) 📈 لوحة «تحليلات المبيعات» Sales Analytics (آخر إنجاز — v4 نهائي)

المسار: `/reports/sales-analytics` — في مجموعة «التقارير» بالـ Sidebar، محمية بصلاحية **`rpt_SalesAnalytics:View`** + أدوار Admin/GeneralManager/SalesManager/AccountManager.

**الملفات (كلها حية في cocoboloweb):**
- `Services/ISalesAnalyticsService.cs` + `Services/SalesAnalyticsService.cs` — كل المنطق.
- `DTOS/SalesAnalyticsDto.cs`
- `Components/Pages/Reports/SalesAnalytics.razor`
- `wwwroot/js/sales-analytics.js` — رسوم ApexCharts + نظام Tooltip عائم (نسخة من `.sa-tip-pop` → عنصر `.sa-float-tip` مثبت).
- `Database/Add_SalesAnalytics_Permission.sql` — idempotent، يُشغَّل يدوياً.
- معدّلة: `Program.cs` (تسجيل الخدمة)، `Components/App.razor` (إضافة `<script src="js/sales-analytics.js">`)، `Components/Shared/SidebarNav.razor` (الرابط).

**مكونات اللوحة (v4):**
1. فلاتر: فترة (أزرار 1/7/30/90/180/365 يوم + تاريخان يدويان)، فرع، موظف (Sales فقط)، حالة فاتورة (الكل عدا الملغي). كل تغيير فلتر = **تحديث ناعم بدون ريفريش** (مؤشر «جارٍ التحديث» عائم فقط) عبر `LoadData(silent: true)`.
2. **قراءات ذكية**: شريط داكن أعلى اللوحة يلخص: نمو/انخفاض vs السابقة + أعلى فرع + أعلى موظف + أكبر عميل + جدد/عائدون + خسائر.
3. كروت: إجمالي المبيعات، عدد الفواتير، متوسط الفاتورة، العملاء، **عملاء جدد (أول شراء داخل الفترة)**، **نسبة التحصيل %** (PaidAmount÷NetTotal). كل كارت مقارن بالفترة السابقة (نفس الطول) ▲▼.
4. شريط «حالة فرص الفريق»: شغّالة (لم تُغلق) / مغلقة (StageId 3 + TransactionId) / خاسرة (StageId 4 أو 5) + **أسباب الخسارة** (من LostReasons عبر LostReasonId).
5. رسوم ApexCharts: تطور المبيعات (خطّان حالي/سابق)، المبيعات حسب الفرع، **مساهمة الموظفين** (Donut)، **طرق الدفع** (Donut: نقدي/بنك/فيزا/انستاباي/اعتماد/عربون…).
6. **جدول «أهم العملاء»**: أعلى 10 + شريط % من الإجمالي + الضغطة على العميل → دايلوج فواتيره.
7. جدول أداء الموظفين (نشاط فقط): فرص/مغلقة/نسبة تحويل/عدد فواتير/قيمة/متوسط فاتورة/**متوسط دورة البيع (أيام)**. ضغطة صف الموظف → تصفية اللوحة عليه. Tooltip على اسم الموظف أو ⓘ يعرض فواتيره (عميل+رقم+مبلغ)، والضغطة على «عدد الفواتير»/ⓘ → دايلوج تفاصيل (عميل+رقم+تاريخ فاتورة+تاريخ فرصة+مبلغ). Tooltip على «مغلقة في الفترة السابقة» يوضح فترتها وأرقامها.
8. زر «تصدير Excel»: 3 أوراق (ملخص/فواتير/موظفون مع دورة البيع) — بنفس الفلاتر والسكوب.

**منطق السكوب (إجباري من الخدمة على كل الأرقام):**
- `CrmAccessFrom` (Claim) يقيّد التاريخ — Admin معفى.
- `SalesInvoiceAccess.ExcludeProtectedSales` يستبعد فواتير مديري الحسابات لغير Admin/AccountManager/Account.
- **الشارة النصية أُزيلت من الواجهة بطلب المستخدم** — المنطق شغال في الخلفية بصمت.

**منطق الأرقام المهم:**
- الفاتورة = `TransactionType==Sale` وغير `Cancelled`، بعد السكوب والفلاتر. الفرع عبر مخزن الفاتورة (Warehouse→Branch).
- **مالك الفاتورة** = موظف فرصة «تم البيع» (StageId 3 + TransactionId) المرتبطة بها (`Opportunity.EmployeeId`) وإلا `Transaction.EmpId`؛ لا تُنسب الفواتير المحمية لغير المخوّل.
- متوسط الدورة = أيام من `Opportunity.CreatedAt` ← `Transaction.TransactionDate` للفرص المغلقة.
- المرحلة 3 = تم البيع، 4 = خسارة، 5 = غير مهتم (ثوابت من الكود).

---

## 4) 📋 تعديلات سابقة ضمن المشروع (نفس المصدر — لا تُكرر)

| الموضوع | ما تم |
|---|---|
| **لوحة التسويق** MarketingDashboard | Tooltip كارت «الصفقات المغلقة» (سطر/فاتورة: عميل + مبلغ)؛ تارجيت الفترة = (تارجيت شهري × عدد الشهور) للفريق/الموظف/الصفوف/المؤشر؛ سطر «عملاء مؤهلين» = 60% من اللييدز الفعليين؛ إزالة Tooltip كارت «العملاء». الملفات: `Services/MarketingDashboardService.cs`, `DTOS/MarketingDashboardDto.cs`, `Components/Pages/Reports/MarketingDashboard.razor` — مطابقة لآخر حالة. |
| **QuotationForm.razor** ⚠️ | إصلاحان ميكانيكيان فقط (كانا يكسران البناء من قبل): `Size.XSmall` → `Size.Small` (MudBlazor 9 لا يعرّفه)، و`@media` → `@@media` داخل `<style>`. بلا أي تغيير منطقي. |
| مهام أقدم (B2B/CustomerCare/LostRecovery…) | مدمجة في المشروع من جلسات سابقة؛ لا نعمل commit. |

---

## 5) 📌 الخطة المقترحة للاستكمال (مؤرشفة — 2026-09-15)

السارية دلوقتي في `/home/user/NEXT_PLAN.md`، وآخر شغل في `12-H230`. القسم ده سجل قديم وما يتاخدش كخطوة جاية.

**أولاً: ملاحظات المستخدم من الاستخدام الفعلي** ← نسمعها قبل أي شيء وتسبق الترتيب ده كله.

**مرحلة أ — ترتيب البيت (فورية):**
1. ✅ ~~تجربة آخر إصدار~~ — **تم والتأكيد وصل 2026-09-15**.
2. **Commit للمشروع** — أحسن وقت دلوقتي (كل شيء مجرّب وناجح وغير committed).
3. نسخة احتياطية للداتابيس قبل أي تطوير قادم.
4. تأكيد تنفيذ `Database/Add_SalesAnalytics_Permission.sql` ومنح `rpt_SalesAnalytics:View` للمستخدمين المعنيين (لو بيفتحها Admin فقط فمؤجل).

**مرحلة ب — تطويرات مقترحة على لوحة المبيعات (نختار منها):**
5. **تحليل المنتجات**: أفضل 10 منتجات (إيراد/كمية/متوسط سعر) + توزيع مجموعات المنتجات (ProductGroupId) + هامش تقديري (يتطلب تأكيد المستخدم أن PurchasePrice حسب PricingTier = التكلفة الفعلية).
6. **تارجيت شهري لكل موظف**: شريط إنجاز % في صف الموظف + خط تارجيت متقطع على رسم الاتجاه.
7. **أعمار المستحقات (Aging)**: فواتير غير مسددة (DueDate/PaidAmount) في شرائح 0-30/31-60/61-90/+90 + أولويات تحصيل.
8. **لمسات UX**: زر طباعة/PDF، حفظ آخر فلاتر لكل مستخدم، فترة مقارنة من اختيار المستخدم بدل «السابقة» الثابتة، أفضل أيام الأسبوع.

**مرحلة ج — بنود قديمة معلّقة (اختيارية):**
9. اختبارات سلوكية لمصفوفة أدوار عزل B2B (بائع عادي/موظف B2B/مدير) — الدمج خلص والبناء ناجح لكن الاختبارات لم تُنفَّذ.
10. التنظيف الاختياري: DTOs ميتة في `DTOS/B2bDtos.cs`.
11. افتراضان معلّقان قديماً: (أ) «له صلاحية B2B» = CanView؟ (ب) اختيار مصدر B2B لا يعلّم العميل تلقائياً؟

---

## 6) 🔑 تفاصيل تقنية مهمة للتعديل المستقبلي

- **البناء يجرى عند المستخدم فقط** (الساندبوكس بلا SDK)؛ إن لزم تحقق هنا: ثبّت SDK مؤقتاً بـ `~/.sdk`، وفعّل swap مؤقتاً (الذاكرة ~2GB)، و`rm -rf obj bin .sdk .sdk.tar.gz` بعد النجاح.
- أي ملف C# جديد يستخدم جداول الـ Context يحتاج `using COCOBOLOERPNEW.Models;` وإلا CS0246/CS1061.
- داخل `<style>` في `.razor` اكتب `@@media` و`@@keyframes` (تهريب @).
- `_Imports.razor` يجلب MudBlazor + أنواع عامة، لكن `Models`/`Services` تحتاج `@using` صريح لكل صفحة.
- أسماء الصلاحيات نمط `frm_*` أو `rpt_*` تُخزَّن في جدول `Permission`، والفحص في الواجهة عبر claims `Permission`، وفي الصفحة عبر `user.HasClaim("Permission", $"{name}:View")` أو أدوار.
- أنماط التسليم السابقة: حزم zip + مرآة مفكوكة + `0_ملف_تسليم.md` — إن عادت الحاجة للتسليم من جديد نتبع النمط نفسه من ملفات `cocoboloweb/`.


## 12-ل16 — اللوحة التنفيذية — المرحلة 2 (ترقية شاملة) — Build succeeded 0/0
- **السبب**: تقييم المستخدم «بشكل مبدئي كويس» + 3 مطالب: (1) تصميم أفضل (مستوى V2)، (2) مراعاة الموظفين غير النشطين/الموقوفين، (3) مراجعة أعمق للمشروع — مصادر منسية.
- **🔑 حالات الموظف الخمس (أهم إصلاح)**: `EmployeeStatuses` (DTOS/EmployeeDto.cs:179): نشط/موقوف/مستقيل/بالإجازة — م1 كان يتجاهلها (EndDate==null فقط) فيُحسب الموقوف «ساكن» 🔴. م2: `off` (موقوف/إجازة/مستقيل — شارة رمادية ⏸️، خارج عدّادات «نشط اليوم» والسواكن) · `gray` (نشط بلا حساب نظام — لا يُحسب ساكناً أبداً) · ثم red/yellow/green. عمود الحضور يعرض «موقوف ⏸️ / إجازة 🌴 / مستقيل». فلاتر الجدول زادت: ⏸️ موقوف/إجازة + 👤 بلا حساب.
- **مصادر جديدة (المراجعة الأعمق)**: 🏛️ رصيد الخزائن = Σ OpeningBalance + قبض − صرف (CashBoxes/CashboxTransactions — أنواع عربية "قبض"/"صرف") · 💼 بايبلاين الفرص: مفتوحة = ClosedAt==null، قيمتها = Σ ExpectedValue، متعثرة = NextFollowUpDate < today · 🛒 B2B معلقة = Status New|UnderReview (B2BRequestStatuses في DTOS/B2Dtos.cs:19) · 🏢 مبيعات الفرع = Transactions(Sale) ⋈ Warehouses(WarehouseId) ⋈ Branches(BranchId) → BranchNameAr.
- **التصميم الجديد**: «جزيرة تنفيذية داكنة» `.ec-root` مستقلة عن ثيم التطبيق (خلفية #04080f + ذهب) — تنجح في الثيمين: بانر 🚨 ساكنين أحمر بالأسماء (تحت القصة، يفتح الخط الزمني) · 6 كروت KPI (أيقونات + مقارنة + الخزائن) · شريط بايبلاين 4 كروت تنقل للشاشات · رسم الفروع (ApexChart بار رأسي أزرق) · ميداليات 🥇🥈🥉 + أشرطة تقدم · جدول بشارات ملونة · تظبيط MudTable داكن داخل الجزيرة (.ec-root .mud-table...) · دايلوج القرارات أضاف «متابعات فرص متأخرة» · لوحة المدير العام أضافت صف «متابعات فرص متأخرة».
- **مسارات مؤكدة للتنقل**: `/crm/opportunities` (CrmOpportunities.razor) · `/admin/b2b/requests` (RequestsList.razor) · **`/sales/price-requests`** (مش /price-change-requests!) · `/sales-delivery-status` · `/crm/leads/dashboard`.
- **بناء**: SDK 8.0.425 + swap 2G في `/home/user/swapfile` (مش /swapfile — permission denied لغير root؛ sudo swapoff يُقتل تحت الضغط — sync+sleep وإعادة محاولة) → Build succeeded 0 تحذيرات من أول محاولة → تنظيف كامل (SDK+swap+obj/bin محذوفون).
- **الترقية التالية المقترحة**: أهداف Targets (قرار مؤجل) · ملخص الصباح إشعار GM · Excel export.


## 12-م17 — 🚫 قاعدة عامة جديدة: صفر إيموجي في الصفحات
- **القاعدة (بأمر المستخدم — دائمة)**: «عدم استخدام أي إيموجي نهائي في الصفحات — مكانها أيقونات احترافية معبرة». تنطبق على كل عمل قادم، وطُبّقت رجعيًا على كل ما بنيته.
- **التنفيذ (Build succeeded 0/0)**:
  - `ExecutiveCockpit.razor` (34 استبدال): التاج→WorkspacePremium · القصة→Bolt · الساكنون→ReportProblem · البايبلاين→BusinessCenter/Paid/Schedule/ShoppingCart · التوقع→Insights · الفروع→Storefront · النشاط→BarChart · الشرف→EmojiEvents · الميداليات 🥇🥈🥉→شارات أرقام CSS (rk1 ذهب/rk2 فضة/rk3 برونز/rkx أحمر) · المدير العام→Gavel/Inbox/Groups/Factory · فلاتر الجدول والشارات→نقاط CSS ملونة (.ec-dot/.bd-dot) بدل الدوائر الملونة · كروت KPI→أيقونة MudIcon لكل كارت (Paid/AccountBalance/LocalShipping/ReceiptLong/CurrencyExchange/Savings — الحقل Icon في record KpiCard) · أسهم ← → ArrowBack.
  - `ExecutiveCockpitService.cs` (8): الحضور «موقوف/بالإجازة/متأخر/حاضر/بلا تسجيل» بلا رموز · «لا يوجد نشاط» · القصة «{n} موظف ساكن يحتاج قرارًا».
  - `SidebarNav.razor`: 👑 حُذفت (أيقونة WorkspacePremium موجودة أصلاً في اللينك).
  - `SalesDeliveryStatus.razor` (4): ملخص المديونية بلا 💰 · «فترة:» Bolt · «المديونية:» Paid · رسالة التأكيد بلا ⚠️.
  - `DeliveryDetail.razor` + `DeliveryDetailDialog.razor` (3+3): تنبيهات المبلغ المتبقي/الإذن/المنع — MudAlert فيه أيقونة الخطورة أصلاً، النصوص نظيفة.
  - `MirrorSyncDialog.razor`: تحذير التعديل اليدوي بلا ⚠️.
- **القاعدة العملية**: MudAlert/Snackbar/ConfirmDialog فيها أيقونة خطورة مدمجة — النص يظل نظيفًا. للعناوين: `<MudIcon Icon="@Icons.Material.Filled.X" Size="Size.Small" Style="vertical-align:-2px;" />` داخل النص. للحالات الملونة: نقاط CSS (border-radius:50%) أو شارات ملونة — مش دوائر إيموجي.
- **ملاحظة**: صفحات قديمة في المشروع (قبل عملي) لسه فيها إيموجي — ما لمسناهاش (قاعدة «متلعبش في التصميم»)؛ المسح الشامل يتعمل فقط لو المستخدم طلب.


## 12-ن18 — نقطة توقف: اللوحة التنفيذية مسلَّمة وبانتظار تعديلات المستخدم
- **الحالة**: `/executive-cockpit` كاملة (م2: حالات HR الخمس + خزينة/فرص/B2B/فروع + تصميم الجزيرة الداكنة) + قاعدة **صفر إيموجي** مطبقة عليها وعلى التسليمات والمرآة والسايدبار — **Build succeeded 0/0** (آخر بناء بعد تنظيف الإيموجي).
- **قرار المستخدم الأخير**: «هنعدل تاني في الشاشة بتاعة التقرير الجديد» → **انتظار تعليماته**؛ لا تعمل أي تعديل على الشاشة قبل ما يحدد المطلوب.
- **جاهزية البناء القادم**: SDK محذوف + swap محذوف + obj/bin نظيفة — عند أول بناء: swapfile 2G في `/home/user/swapfile` (chmod 600 → mkswap → swapon؛ تحذير الـowner غير مانع) + SDK 8.0.425 في `/home/user/.sdk` + بناء + تنظيف (sudo swapoff ممكن يُقتل تحت الضغط — sync/sleep وإعادة محاولة).
- **ملفات الشاشة (مرجع سريع)**: `Components/Pages/Reports/ExecutiveCockpit.razor` (aliases إجبارية Color/Size/Align = MudBlazor) · `Services/ExecutiveCockpitService.cs` · `DTOS/ExecutiveCockpitDto.cs` · مسجَّل في Program.cs · لينك السايدبار (WorkspacePremium) في مجموعة التقارير.


## 12-س19 — مراجعة كاملة لقائمة الدخل (بلا تعديل كود — بانتظار ملاحظات المستخدم)
- **الملفات**: `Components/Pages/Reports/IncomeStatement.razor` (1297 سطر — `/reports/income-statement` + `/financial/income-statement`) · `Services/FinancialReportsService.cs` (1232 سطر — GetIncomeStatementAsync سطر 29) · `DTOS/IncomeStatementDto.cs` · نفس السيرفس فيه الميزانية والتدفق النقدي.
- **خط الحساب**: الإيراد = فواتير Sale غير ملغاة في الفترة (GrandTotal للإجمالي · NetTotalAmount??GrandTotal للصافي) − ExcludeProtectedSales (فواتير AccountManager مخفية عن غير المصرَّح) + رسوم مستقلة AdditionalCharges (TransactionId==null && AppliedToTransactionId==null && Paid|NonRefundable) · COGS = Σ GrandTotal فواتير المرآة (ReferenceType=="MirrorOf:{id}" — المرآة عند الإنشاء = Σ كمية×سعر شراء صافي بلا رسوم) · مجمل = صافي إيراد − COGS · أجور = Payrolls بالشهر (yyyy-MM string.Compare) حالات: قيد المراجعة/معتمد/غير مدفوع/مدفوع (مرفوض+ملغي مستبعدان) · المبلغ = Basic + (Allowances ?? BonusInPayroll ?? 0) · مصروفات = ExpenseDate في الفترة + (غير مقدمة || شهر فرعي) — لا يوجد Status للمصروف · المجموع التشغيلي = مجموعات + الأجور (GroupId=-1) · صافي = مجمل − تشغيلي · سلف الموظفين خارج القائمة (عرض فقط) · تعادل = مصروفات/(هامش مجمل) · هدف ديناميكي 10/20/30 · مقارنة: سابقة=نفس الطول قبلها · سنوية=نفس التواريخ −1 سنة (تظهر فقط لو إيراد>0) · ترند=آخر 12 شهر من اليوم دائمًا (12 استعلام GetSummaryAsync) · فرع: فاتورة→فرع الموظف المنشئ ثم المخزن · Payroll/Loans→فرع الموظف · Expense.BranchId مباشر · الرسوم المستقلة تختفي مع فرع.
- **ملاحظات/مخاطر مسجلة (بانتظار ملاحظات المستخدم — لم يُعدَّل شيء)**:
  1. **الأجور بالشهر مش بالفترة** — عرض «اليوم» أو أسبوع mid-month يحسب رواتب شهور كاملة (monthFrom..monthTo) → تشويه صافي ربح الفترات القصيرة/المخصصة.
  2. **COGS رجعي** — تعديل المرآة لاحقًا (مسموح: كل تعديل مستقل) يغيّر تكلفة فترات سابقة · إلغاء المرآة → COGS يختفي · فاتورة بلا مرآة → تكلفة صفر.
  3. **عدم تطابق صلاحية**: السايدبار `rpt_IncomeStatement:View` (سطر 427) vs الصفحة `frmIncomeStatement:View || frmCashBoxDashboard:View || Admin` (سطر 1116) → لينك ظاهر لكن الصفحة تطرد لـ«/».
  4. القائمة تختلف حسب المشاهد (فواتير AccountManager المحمية).
  5. SaleReturn غير مطروح من الإيراد (نظري — لا نموذج ينشئه حاليًا؛ SaleReturn موجود في TransactionTypes ويظهر في GlobalSearch فقط).
  6. الأسبوع يبدأ **الأحد** (AddDays(-(int)DayOfWeek)) — باقي الشاشات السبت.
  7. Trند 12 شهر ثابت مهما الفترة المختارة (مسمّى صحيح «آخر 12 شهر»).
  8. **إيموجي في كل مكان** (الخدمة: StatusIcon/Icon/توصيات · الصفحة: 📅🏬⭐📥📦💸🌟🔴📈📉➡️🎯...) — يخالف قاعدة 12-م17 (صفحات قديمة — المسح بطلب المستخدم).
  9. التعادل يعتبر كل المصروفات (بما فيها الأجور) ثابتة · لا إهلاك أصول ثابتة (الموديول مؤجل).
  10. تفاصيل صغيرة: AverageInvoiceValue محسوب قبل إضافة الرسوم ✓ · DiscountAmount متغير مقروء غير مستخدم · GetProtectedCreatorsAsync يتنادى multiple مرات (أداء) · PreviousPeriod يظهر دائمًا حتى لو أصفار.

- **🐛 اكتشاف جديد (مراجعة فواتير المصنع)**: التزامات المركز المالي (SupplierPayables — FinancialReportsService.cs:1147) تجمع كل فواتير Purchase حيث GrandTotal>PaidAmount **بدون استبعاد فواتير المرآة** — والمرآة تُنشأ PaymentMethod=Credit وPaidAmount=0 (InvoiceService.cs:841) ولا تُدفع أبدًا (سجل تكلفة داخلي، PartyId=DefaultSupplierId مش المصنع) → رقم «الموردون» متضخم بتراكم كل المرايا. الإصلاح المقترح (لم يُنفَّذ): استبعاد ReferenceType.StartsWith("MirrorOf:") من استعلام الالتزامات.
- **سؤال مفتوح للمستخدم**: هل توجد مبيعات أصناف عادية (غير مرتبطة بعميل → بلا مرآة)؟ لو آه — تكلفتها لا تدخل COGS إطلاقًا (COGS = مرايا فقط) والربح يتضخم.


## 12-ت20 — إصلاحات قائمة الدخل + المركز المالي — Build succeeded 0/0 (بموافقة المستخدم «قم بالإصلاح اللازم لكله»)
- **1. الموردون × المرآة (باج المركز المالي)**: استعلام الالتزامات (FinancialReportsService) كان يجمع كل فواتير Purchase بمتبقي — والمرآة (آجل/مدفوع=0/PartyId=DefaultSupplierId) لا تُدفع أبدًا → التزامات وهمية متراكمة. **الإصلاح**: `t.PartyId != SystemConstants.DefaultSupplierId` — **نفس شرط الداشبورد المجرب حرفيًا** (FinancialDashboardService:799 فيه التعليق «باستثناء الـ Mirror» — الدليل إن النمط مقصود والمركز المالي كان ناسيه). تحققت إن باقي أنماط GrandTotal>PaidAmount كلها Sale (مدينون/داشبورد/كوكبيت) — مش متأثرة.
- **2. توزيع الأجور (SumPayrollProRated)**: كانت رواتب شهور كاملة تُحمَّل على أي فترة تلمس الشهر (عرض «اليوم» = راتب شهر كامل!). الآن كل شهر × (أيام التداخل/أيام الشهر) — **تحقق رقمي**: شهر كامل=بدون تغيير · يوم واحد=1/30 · 10يناير–20فبراير=420,000 بالمطابقة اليدوية · MTD=27/30. مطبقة في CalculatePayrollAndLoansAsync + GetPayrollExpenseForRangeAsync (اتساق المقارنات والترند — شهور الترند كاملة فسلوكه ما اتغيرش). PayrollPaid/Outstanding زي ما هي (غير مستخدمة في أي صفحة — grep مؤكد) لأنها حالة دفع مش استحقاق.
- **3. توحيد الصلاحية**: الصفحة كانت تقبل frmIncomeStatement/frmCashBoxDashboard/Admin والسايدبار يطلب rpt_IncomeStatement → لينك ظاهر + طرد للصفحة الرئيسية. **الإصلاح union**: أضفت rpt_IncomeStatement:View للصفحة (محدش يفقد وصول).
- **4. الأسبوع يبدأ السبت**: `today.AddDays(-(((int)today.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7))` — تحقق: سبت/أحد/اثنين/جمعة كلها → السبت الصح.
- **5. صفر إيموجي (12-م17) على قائمة الدخل**: 20 سطر إيموجي اتشالت من السيرفس (StatusIcon/Icon/توصيات) + DTO افتراضيات "" + 19 تعديل في الصفحة: فلاتر→CalendarToday/Store · كروت الهدف/التعادل→card-dot (success/warning/danger من GetTargetStatusClass/GetBreakEvenStatusClass الموجودين) · التوصيات→GetRecIcon(type): ReportProblem/WarningAmber/CheckCircle/Lightbulb · الجدول→sec-dot ملونة · الترند/المقارنات→TrendingUp/Down/Flat · 🌟🔴 صافي→نص فقط (الصف ملون أصلًا). المتبقي ⭐ في تعليقات HTML/C# فقط (لا يُعرض).
- **تحذيران CS8620 ظهروا ثم اتصلحوا**: PayrollMonth في الموديل string مش string? — توقيع SumPayrollProRated اتظبط → 0 تحذيرات.
- **لسه مفتوح (بانتظار إجابة المستخدم)**: هل تُباع أصناف عادية بلا مرآة؟ — تكلفتها لا تدخل COGS (مصدرها المرايا فقط). لو آه → يحتاج مصدر تكلفة جديد.
- **ملفات**: Services/FinancialReportsService.cs · DTOS/IncomeStatementDto.cs · Components/Pages/Reports/IncomeStatement.razor.


## 12-ث21 — تصحيح حرج بعد مراجعة الورك فلو الكامل (المستخدم كان محقًا — راجع قبل الاعتماد)
- **🚨 الخطأ اللي اتصلح**: تعديلي الأول في «الموردون» كان `PartyId != DefaultSupplierId(11)` منسوخ من الداشبورد — لكن **Party 11 = «المصنع» نفسه** ومستخدمة في **فواتير الشراء الحقيقية** كمان (InvoiceForm.razor:1437 ApplyDefaultPurchaseSupplier)! الشرط كان هيخفي ديون المصنع الحقيقية مع المرايا. **التصحيح**: `ReferenceType == null || !ReferenceType.StartsWith("MirrorOf:")` — المرآة هي الوحيدة بـ MirrorOf: والفاتورة الحقيقية PurchaseInvoice (InvoiceService:1076/1161). **الداشبورد كان فيه نفس العيب الكامن** (التعليق «باستثناء الـ Mirror» بس الشرط PartyId) — اتصلح هو كمان للاتساق. الدرس: ما تنسخش شرط من كود تاني من غير ما تتحقق من دلالته.
- **📖 الورك فلو الكامل (موثق من المصدر)**:
  - **المنتج**: `Product.Customer int?` — له قيمة = صنف عميل (تصنيع عند الطلب) · NULL = صنف معرض/عادي (مخزني). المستخدم أكد: يقدر يختار النوعين في الفاتورة وعرض السعر.
  - **فاتورة البيع** (CreateInvoiceAsync): الأصناف تنقسم showroomItemGroups (Customer==null — **تشترط رصيد كافي في المخزن المختار** وإلا الفاتورة ترفض) وcustomerLinkedItems (لها مرآة). **كل** الأصناف تخصم المخزون (UpdateStock −qty). المرآة (لو فيه أصناف عميل): PartyId=11, آجل/مدفوع=0, ReferenceType=MirrorOf:{id}, أسعار GetPurchasePriceByTier (بدائل/باقات) + تضيف مخزون (+qty) — صافي الحركة صفر (تصنيع عند الطلب). رسالة النجاح نفسها تقول: «وخصم منتجات المعرض من المخزون **بدون إنشاء فاتورة شراء مرآة**».
  - **فاتورة المصنع**: PartyId=11 «المصنع», ReferenceType=PurchaseInvoice, +qty لمخزن الفاتورة — دي مصدر دخول أصناف المعرض للمخزون.
  - **عروض الأسعار**: Quotation/QuotationDetail مستقلة — **صفر أثر مالي/مخزني** لحد ConvertToInvoiceAsync → بيمر بنفس مسار إنشاء الفاتورة (مرآة + فحص مخزون). محمية من التعديل/الحذف بعد التحويل.
  - **المخازن**: Warehouse (BranchId, IsActive) · StockLevel = (ProductId, WarehouseId, Quantity) — **كمية فقط بلا تكلفة مخزنة** · تحويلات WarehouseTransferOut/In.
- **⚠️ الفجوة المؤكدة (بانتظار قرار المستخدم — لم تُنفَّذ)**: COGS = المرايا فقط → **أصناف المعرض المباعة تكلفتها ما بتدخلش قائمة الدخل** → الربح متضخم بمقدارها. الحل المقترح (لما يوافق): تكلفة أصناف المعرض = Σ كمية × GetPurchasePriceByTier (نفس مصدر المرآة والمركز المالي «تكلفة الباقة» — StockLevel مفيهوش تكلفة أصلًا). هيتطبق في GetCogsFromMirrorPurchasesAsync (توسيعها) + GetSummaryAsync.
- **باقي تعديلات 12-ت20 سليمة**: التوزيع/الصلاحية/السبت/الإيموجي مش متأثرين بنوع المنتج. **Build بعد التصحيح: 0/0**.


## 12-ح22 — 🚨 تصحيح من المستخدم: المرآة ديون حقيقية — تم إرجاع «إصلاح» الموردون (12-ث21 باطل جزئيًا)
- **تصحيح المستخدم بالحرف**: «المرآة فعلًا من نفس المورد ولأن عندي مورد وحيد وبدفع له قيمة فاتورة المرآة طبعًا» — **المرآة = فاتورة شراء حقيقية من المصنع (المورد الوحيد) والباقي عليها = دين حقيقي يُدفع**. تفسيري السابق («مذكرة داخلية/ديون وهمية») كان **غلط** — بنيته على بنية الكود مش على واقع الشغل.
- **تأكيد من الكود إن كلامه منطقي**: شاشة `/factory/purchases` بتجيب **كل** Purchase بلا استبعاد (المرايا ظاهرة فيها) · PaymentService بيحدث PaidAmount لأي فاتورة شراء (paidBefore سطر 386) · يعني بيدفع على المرايا من نفس الشاشة والمتبقي بينزل تلقائيًا.
- **اللي اتعمل**: (1) `FinancialReportsService` — **إرجاع استعلام الموردون لأصله** (كل Purchase غير ملغاة بمتبقي — المرايا محسوبة) + تعليق يوثق قرار المستخدم (2) `FinancialDashboardService` — **إرجاع لأصله بالظبط** (شرط PartyId القديم كما هو). **Build 0/0 بعد الإرجاع**.
- **⚠️ خصوصية معروفة في الداشبورد (بقرار المستخدم — لم تُلمس)**: شرطه `PartyId != 11` بيستبعد **كل** فواتير المصنع (مرايا + حقيقية) → «مستحقات موردين» في الداشبورد ≈ صفر دايمًا رغم إن المورد الوحيد هو المصنع. لو المستخدم طلب إظهارها: إزالة الشرط.
- **القاعدة المستفادة (حاكمة)**: المرايا عند هذا المستخدم **التزامات حقيقية** — أي حساب «ديون موردين» في أي تقرير مستقبلي **لازم يشمل المرايا**. وممنوع استنتاج طبيعة مستند من بنيته — اسأل المستخدم عن واقع الشغل.
- **باقي 12-ت20 سليم وفعال**: توزيع الأجور/الصلاحية/السبت/الإيموجي — لم يُمس. **لسه مفتوح**: قرار (أ/ب) لتكلفة أصناف المعرض في COGS.


## 12-خ23 — تقييم كامل لقائمة المركز المالي (مراجعة فقط — بلا تعديل — بانتظار اعتماد المستخدم)
- **الملفات**: Components/Pages/Reports/BalanceSheet.razor (827 سطر — /reports/balance-sheet) · Services/FinancialReportsService.cs GetBalanceSheetAsync (1049-1204) · DTOS/BalanceSheetDto.cs.
- **البناء (متحقق)**: أصول = خزائن (افتتاحي+قبض−صرف، بلا فلتر IsActive) + مدينون (Sale بمتبقي، بلا ExcludeProtectedSales) + مخزون (Quantity>0 × تكلفة باقة المنتج نفسه PricingType) + سلف Active · التزامات = رواتب (≠مدفوع و≠مرفوض — **الملغي داخل!**) + موردون (كل Purchase بمتبقي **بالمرايا** ✓ صح بعد 12-ح22) · حقوق = رأس مال (FinancialSettings key=OpeningCapital، Admin فقط + Audit) + أرباح محتجزة = **NetProfit التراكمي من 2000-01-01** · BalanceDifference = أصول − (التزامات+حقوق) · IsBalanced = |الفرق|<0.5 · توصيات client-side بنسب (سيولة/مخزون/مدينون/تغطية/ملاءة) بأيقونات MudIcon نظيفة · طباعة.
- **المشاكل المكتشفة (بانتظار قرار)**: (1) **الرواتب «ملغي» محسوبة التزامًا** — باج واضح (2) **نفس عدم تطابق الصلاحية**: السايدبار rpt_IncomeStatement:View (سطر 431) والصفحة frmIncomeStatement/frmCashBoxDashboard/Admin — اللينك ظاهر وصفحة ترفض (3) **المصروفات المقدمة أصل ناقص**: الأصل مستبعد من الدخل صح لكن الجزء غير المستهلك مش ظاهر كأصل (4) **دفعات العملاء المقدمة مش التزامًا**: AdditionalCharges المستلمة غير المطبقة = التزام غير ظاهر (5) **أرباح محتجزة متضخمة** بفجوة COGS المعرض + لو بضاعة يوم الصفر داخل رأس المال → ازدواج في الحقوق (إصلاح أ هيظبطها) (6) **الميزانية تختلف حسب المشاهد**: الأرباح التراكمية تستثني المحمي بينما المدينون يشملونه (7) **Mirror.EmpId = PartyId (رقم العميل!)** (InvoiceService:833) → في نطاق الفرع الموردون تُنسب لفرع موظف رقمه=رقم العميل — عرض كل الفروع سليم (8) 10 إيموجي في عناوين الجدول (مخالفة 12-م17) (9) الأرباح التراكمية = قائمة دخل كاملة من 2000 مع كل تحميل — أداء.
- **التقييم**: البنية ممتازة (معادلة+فرق+رأس مال مُدقَّق+نطاق فرع+توصيات) — التوازن الحقيقي مش هيتحقق قبل إصلاح 1-5.


## 12-د24 — تنفيذ كل إصلاحات المركز المالي + قائمة الدخل + رأس المال لكل فرع — Build succeeded 0/0
- **قرار المستخدم**: «مطلبتش رأس مال للشركة كلها — كل فرع يبقى له رأس مال، وقيمته تتمثل في منتجات المعرض ذات الرصيد الافتتاحي» + «عدّل كل الباجات المكتشفة بدون ما أي حاجة تبوظ».
- **رأس المال لكل فرع**: FinancialSettings مفاتيح `OpeningCapital:{branchId}` · العام = Σ الفروع + أي رقم قديم عام · `GetOpeningCapitalAsync(int?)`/`SaveOpeningCapitalAsync(int?,...)` + `GetOpeningStockValueAsync(int?)` (اقتراح من StockTransactions In/OpeningBalance × UnitPrice أو تكلفة الباقة) · دايلوج رأس المال فيه اختيار فرع + زر «احسب من بضاعة المعرض الافتتاحية» (استرشادي — الحفظ اليدوي هو القرار) · الفرع المعروض = الافتراضي في الدايلوج.
- **إصلاح (أ) COGS نُفِّذ**: `GetCogsFromMirrorPurchasesAsync` = مرايا + `ComputeShowroomItemsCostAsync` (أصناف Customer==null × سعر الشراء — نسخ حرفي من ComputeSalesCostByTransactionAsync: بديل→منتج، CClass/Elite fallbacks، ExtractTierFromNotes منسوخة) · يغطي القائمة+المقارنات+الترند+الأرباح المحتجزة تلقائيًا.
- **باقي الإصلاحات**: المدينون +ExcludeProtectedSales (اتساق الدخل) · رواتب الالتزامات تستثني «ملغي» · أصل «مصروفات مدفوعة مقدمًا» = الأشهر الفرعية المستقبلية (الأصل Amount=0!) · التزام «دفعات عملاء مقدمة» = AdditionalCharge نوع Advance مدفوعة غير مطبقة (+استبعادها من الإيرادات الأخرى — الكود كان مخالفًا لتعليقه!) · توحيد صلاحية صفحة المركز المالي (+rpt_IncomeStatement) · 10 إيموجي → MudIcons · صفوف جديدة في الشاشة والطباعة.
- **أخطاء بناء اتصلحت**: FinancialSetting.UpdatedAt غير nullable (OrderBy بدون ??) · SettingValue decimal? (Sum بـ ?? 0m).
- **لم يُمس**: ملفات الفواتير/المنتجات/المخازن (الورك فلو سليم) · Mirror.EmpId=PartyId (غريبة مؤجلة بقرار) · فلتر IsActive للخزائن (اتساقًا مع CashFlow) · استبعاد الأرصدة السالبة من التقييم (مقصود).
- **ملفات**: FinancialReportsService.cs · IFinancialReportsService.cs · BalanceSheetDto.cs · BalanceSheet.razor.


## 12-د24/م2 — نقاش صحة قرار رأس المال للفرع (بلا تنفيذ — أسئلة مفتوحة في انتظار رد المستخدم)
- **سؤال المستخدم**: «هل اللي طلبته صح؟ ناقشني» → **الحكم المسلَّم**: الفكرة ~80% صح (محاسبة الفروع/مراكز الربحية ممارسة حقيقية + البضاعة أكبر مكوّن) مع تحفّظين:
  1) رأس المال ≠ بضاعة فقط — كاش الفاترينة وأي عدة افتتاحية جزء منه، وإلا الفرق يفضل ظاهر للأبد (الزر استرشادي والحفظ اليدوي يعالجها).
  2) **فخ الرقم القديم**: الإجمالي الحالي = Σ الفروع + الرقم العام القديم — لو القديم يخص فرعًا وسُجل للفرع أيضًا يتحسب مرتين؛ لازم قرار (يُسجل تحت فرعه ويُمسح من العام، أو يبقى استثمارًا عامًا).
  3) نقطة فلسفية: البضاعة الافتتاحية من المصنع = نقل أصول داخل جيوب المالك، فـ«رأس مال الفرع» قرار تخصيص إداري وليس أموالًا جديدة للشركة.
- **٣ أسئلة مفتوحة (بانتظار الرد)**: (1) هل الفروع تبدأ بكاش خزينة → نضيف حقل «كاش افتتاحي» يتجمع مع البضاعة في الدايلوج؟ (2) الرقم القديم: استثمار عام أم رأس مال فرع معين (أيهم)؟ (3) هل فيه فروع جديدة ستُفتح؟
- **حالة النظام**: كل إصلاحات 12-د24 منفذة ومبنية (Build succeeded 0/0) · البيئة منظفة (SDK/swap محذوفين) · الملفات المعدلة غير مثبّتة (لا commit بقرار المستخدم) · خطة الجلسة القادمة في NEXT_SESSION_PLAN.md.


## 12-ذ25 — صلاحيات استلامات الشراء: عرض موسع + تأكيد ضيق + مبالغ محمية — Build succeeded 0/0
- **قرار المستخدم**: العرض لـ(المدير العام + المبيعات + مندوب التسليمات + الموجودين) · «مش أي حد يقدر يضيف التسليم» · «مش أي حد يشوف مبلغ فواتير الشراء نهائي — الموجود فعلا فقط» · **الفرع مش مطلوب** (عمود المخزن بيحدد الفرع — المستخدم اكتشفها بنفسه).
- **PurchaseReceiptStatus.razor**:
  - `_canView` += GeneralManager + Sales + "User"(مندوب) + إذن `frm_PurchaseReceiptStatus:View` (مع الإبقاء على frm_SupplierInvoices:View).
  - `_canSeeAmounts` (جديد) = الموجودين فعليًا فقط: Admin/AccountManager/factory/ProductionManager/FactoryManager + frm_SupplierInvoices:View → عمودا الإجمالي/المتبقي بيتلفوا بـ @if في الهيدر والصفوف.
  - `_canConfirmReceipt` (كان = _canView!) = Admin + GeneralManager + factory + Production/FactoryManager + إذن `frm_PurchaseReceiptStatus:Edit`.
- **SalesDeliveryStatus.razor**: زر «استلامات الشراء» اتزامن مع قائمة العرض الجديدة.
- **حقائق نظام مكتشفة**: Program.cs 363-367 بيصدر Claims بأربع أفعال فقط View/Add/Edit/Delete — **إذن `frmInvoiceDeliveryStatus:Deliver` في DeliveryPermissions كود ميت** (مستحيل يتصدر) · SystemRoles مفيهوش Delivery/User — دور المندوب = "User" hardcoded · الصلاحيات الفردية = صفوف جدول Permissions (FormName) + UserPermission (CanView/CanAdd/CanEdit/CanDelete) وتدار من ManagePermissions.razor.
- **تشغيل الإذن الفردي**: المستخدم يضيف Permission row بـ FormName="frm_PurchaseReceiptStatus" من شاشة إدارة الصلاحيات ويسنده View/Edit لمن يريد.
- **ملاحظات مقصودة**: GM لا يرى المبالغ (حرفية «الموجود فعلا فقط» — قابل للتغيير بسطر) · "factory" lowercase موروث في تأكيد الاستلام (نفس طاقم الإنتاج) · صفحة الفاتورة المقصودة محمية بصلاحيتها الخاصة (لا ثغرة التفاف).


## 12-ذ25/ب — إضافة دور «مدير عام» لشاشة المستخدمين — Build succeeded 0/0
- **اكتشاف**: دور GeneralManager مستخدم في 8+ شاشات (CRM/Home/StockEntry/استلامات الشراء...) لكنه **غير قابل للإسناد من الواجهة** — UserForm كان فيه 5 أدوار فقط: Admin (مدير النظام) / Manager (مدير — مهجور، صفر استخدام في الكود) / Sales (مندوب مبيعات) / Accountant (محاسب) / User (مستخدم).
- **التعديل**: UserForm.razor — خيار سادس `GeneralManager` بليبل «مدير عام» وأيقونة BusinessCenter بين «مدير» و«مندوب مبيعات».
- **إجابات مسلَّمة للمستخدم**: الصلاحية الجديدة Form Name = `frm_PurchaseReceiptStatus` (الاسم للعرض حر، الفئة Forms) · View=دخول، Edit=تأكيد استلام · مندوب التسليم = دور «مندوب مبيعات» (Sales) أو «مستخدم» (User) — دخول تلقائي بلا صلاحية.


## 12-ح26 — نتيجة «محايد» في فيدباك خدمة العملاء — Build succeeded 0/0
- **طلب المستخدم**: إضافة «محايد» جنب «إيجابي» في دايلوج تسجيل تواصل/متابعة بشاشة الفيدباك (CustomerCareDashboard) — والسبب المهني: عميل رد بلا رضا ولا استياء كان بيضطر يُسجل إيجابي/سلبي فيشوّه نسبة الرضا.
- **التنفيذ**: CustomerCareOutcome.Neutral = "Neutral" (const string — بلا ترحيل DB) + ToText «محايد» · خيار في دايلوج نتيجة المكالمة بعد إيجابي (بلا إيموجي في الجديد) · كارت إحصائية «محايد» في CustomerCareHistory بلون #5f6b7f.
- **أمان التغيير**: OutcomeStats ديناميكي (GroupBy) فالمحايد بيظهر تلقائيًا · PickOutcome بيتعامل معه زي إيجابي/سلبي (مش CallbackLater) · KPI «فيدباك إيجابي» بيعد Positive فقط فالمحايد مش بيلوثه · مفيش فلتر نتيجة في History يتكسر.
- **ملاحظة مؤجلة**: صفحة CustomerCareDashboard فيها 20+ إيموجي قديم (تصميم مخصص) — ماتنظفتش التزامًا بـ«متلعبش في التصميم»؛ التنظيف الشامل مقترح قائم بموافقة المستخدم.


## 12-ح26/ب — دايلوج الفيدباك يفتح بلا نتيجة مختارة + تنبيه غير مانع — Build succeeded 0/0
- **قرار المستخدم**: «المفروض يبقى فاضي وأنبه المستخدم إنه يسجل التقييم والرد — بس مش إجباري» (رأيي المؤيد: الافتراضي إيجابي كان فخ بيانات — حفظ مستعجل يضخم نسبة الرضا).
- **التنفيذ**: CustomerCareLogDto.Outcome افتراضي "" · OpenLog بلا Positive · خدمة الحفظ تحول الفاضي لـ null (العمود nullable أصلًا) · ToText(null/"") = «لم يُحدد» · سطر تنبيه كهرماني تحت الشيبس يظهر فقط والنتيجة فاضية: «يُفضّل تسجيل النتيجة والرد... (يمكنك الحفظ بدونها)».
- **تحقق**: مفيش validation يمنع الحفظ الفاضي · الصفوف والتصدير بتعرض «لم يُحدد» · DoneSum بيعدّه ضمن «تم التواصل» · KPI الإيجابي سليم · chips بلا تحديد لما فاضي.


## 12-ن27 — فتح إضافة/حذف/استبدال الأصناف في تعديل فواتير الشراء من المصنع — Build succeeded 0/0
- **قرار المستخدم**: «نفذ الحذف من فاتورة الشراء من المصنع فقط — وكمان نضيف أو نستبدل» (رأيي المؤيد: مستند داخلي + الضوابط قائمة) · **فواتير البيع تفضل مقفولة** (نفس الصفوف — كمية/سعر/استبدال فقط).
- **الواقع قبل التعديل**: UpdateInvoiceFullyAsync كان بيمنع إضافة/حذف الأصناف للكل (عد الصفوف + تطابق DetailIds) — كود الحذف (RemoveRange:1541 + تدقيق) كان موجود بس **ميت** · وزر الحذف في فورم التعديل كان **مضلل** (بيوعد تنفيذ والسيرفر بيرفض).
- **التنفيذ**: القفل اتقسم حسب النوع — Purchase: حرية كاملة بشرط (DetailId معروف أو 0 للجديد + منع تكرار الصف) · Sale: القفل القديم حرفيًا · زر حذف الصف في التعديل الكامل بقى يظهر للشراء بس (البيع استبدال فقط).
- **الميكانيزم كان جاهز**: إدراج صفوف جديدة (DetailId=0) · RemoveRange للمحذوف + Audit · مخزون الشراء لو مستلم (يرجع المحذوف/المبدل ويطبق الجديد — PurchaseInvoiceEdit) · حماية الإجمالي ≥ المدفوع · سجل التعديلات snapshots.
- **الصلاحيات بلا تغيير**: التعديل الكامل Admin/AccountManager + سبب إلزامي + الفاتورة مش ملغية/مسددة · الفورم بيحمّل منتجات المعرض (ومنتجات العميل في المرآة) للإضافة في التعديل.


## 12-ن27/ب — تصحيح: حذف/إضافة الأصناف مفتوح للبيع والشراء معًا (بما فيها المرايا) — Build succeeded 0/0
- **تصحيح المستخدم**: «المفروض الوضع الحالي إن فيه حذف صنف لفاتورة البيع والمرآة بتاعتها» — وكان **محق تاريخيًا**: آلية الحذف اتبنت أصلًا للبيع (تعليق InvoiceService:1372 القديم «حذف الأصناف: محظور على فواتير الشراء المرآة» + كود RemoveRange + زر الحذف + «بند جديد (احتياطاً)» في فحص التوفر) — لكن قفل «نفس الصفوف» (الموجود قبل تعديلي) كان بيعطلها للكل. تعديلي الأول كان حرر الشراء بس — فاتوسع دلوقتي.
- **التنفيذ النهائي**: القفل الموحد — إضافة/حذف/استبدال مسموحة للكل بشرط (صفر أصناف مرفوض · DetailId معروف أو 0 · منع تكرار الصف) · التعليق القديم المتقادم اتحدث · زر الحذف في التعديل الكامل رجع يظهر للبيع والشراء.
- **أمان البيع متحقق من الكود**: حلقة عكس المخزون بترجع المحذوف (+Quantity بـ SaleInvoiceEdit) · فحص التوفر بيستثني البنود غير المتغيرة وبيتعامل مع الجديد · منتجات العميل (IsSelected): المحذوفة/المبدلة بتتحرر · تنبيه مزامنة المرآة (CheckMirrorSyncNeededAsync) شغال عند تغير الأصناف · حماية الإجمالي ≥ المدفوع.
- **تذكير ساري**: تعديلات البيع والمرآة مستقلة (قرار المستخدم) — الحذف في البيع بيتنبه عنه في دايلوج المزامنة والتنفيذ يدوي في المرآة.


## 12-ص28 — استيراد منتجات الموقع: وضع «تحديث أسعار الموجود» جنب «تخطي الموجود» — Build succeeded 0/0
- **طلب المستخدم**: وهو بيستورد من نفس الملف/القالب — يا إما الموجود يتخطى (القديم) يا إما يختار «تحديث بيانات» (على الأقل الأسعار).
- **الوضع الحالي قبل التعديل**: الاستيراد (2026-09-17) كان بيتخطى المكرر بالاسم فقط (SkippedDuplicates) — مفيش تحديث.
- **التنفيذ**: راديو في دايلوج الاستيراد (يظهر بعد المعاينة): تخطي الموجود (افتراضي) / تحديث أسعاره + إضافة الجديد · `ImportAsync(rows, user, updateExisting)`.
- **قواعد التحديث**: منتجات **IsWebsite=true فقط** (اليدوي مايتلمسش) · مطابقة بـ **WebsiteProductId أولًا ثم الاسم** (norm) · **الأسعار الـ6 فقط** (3 تكلفة + 3 بيع) — الاسم/المجموعة/الوصف/الحالة ماتتغيرش · لو الأسعار مطابقة أصلاً → يُحسب تخطي مش تحديث · كله داخل معاملة واحدة + Audit فيه Updated.
- **النتيجة**: «أُضيف X · حُدّث Y · تُخطي Z · مجموعات جديدة» + أمثلة المحدَّث (10) · رسالة الخدمة اتصلحت (إيموجي ✅ اتشال).
- **خطأ بناء اتصلح**: CS0206 — الخصائص ما تتبعتش بـ ref → دالة Diff محلية + إسناد مباشر.


## 12-ص28/ب — شارة «خصم X%» على منتجات الموقع بعد تخفيض السعر — Build succeeded 0/0
- **طلب المستخدم**: بعد تحديث الأسعار من الاستيراد — لو السعر الجديد أقل من السابق يظهر إن عليها خصم وبنسبة كام.
- **التصميم المنفذ (بلا أعمدة DB جديدة)**: الاستيراد بقى يسجل كل تغيير في أسعار البيع الثلاثة في **PriceHistory** (PriceType = CClass/Premium/Elite · ChangedBy · ChangeReason=«استيراد منتجات الموقع») · `GetProductsAsync` بيجيب **آخر حركة لسعر بريميوم** (GroupBy+First — ROW_NUMBER في SQL) · لو آخر حركة تخفيض (OldPrice > NewPrice > 0) → `SaleDiscountPercent` = نسبة التقريب · **لو السعر زاد بعد كده الشارة تختفي تلقائيًا**.
- **العرض**: شارة حمراء «خصم X%» جنب اسم المنتج في القائمة (discount-badge بتدرج أحمر) + title توضيحي.
- **ملاحظات**: التكلفة مش بتتسجل في التاريخ من الاستيراد (نطاق مقصود) · السعر الرئيسي (بريميوم) هو أساس الشارة · الشارة لكل المنتجات مش الموقع بس (أي تخفيض مسجل في التاريخ).


## 12-ص28/ج — شارة الخصم في شاشة قائمة الأسعار كمان — Build succeeded 0/0
- **سؤال المستخدم**: الخصم هيظهر في قائمة الأسعار (جزء منتجات الموقع)؟ → **كانت الإجابة لا** (الشاشة بتسحب من PriceListService.GetRowsAsync مش GetProductsAsync) → **اتنفذت**.
- **التنفيذ**: PriceListRowDto.SaleDiscountPercent · GetRowsAsync بتحسبها بنفس منطق قائمة المنتجات (آخر حركة Premium في PriceHistory · تخفيض → نسبة) · شارة حمراء pl-discount-badge جنب كود المنتج في الصف.
- **اتساق**: نفس المصدر (PriceHistory) فالشارتين في الشاشتين دايمًا متطابقتين · شارة 🌐 منتجات الموقع زي ما هي.


## 12-ص28/د — تصحيح: شارة الخصم في قائمة الأسعار فقط (اتشالت من شاشة المنتجات) — Build succeeded 0/0
- **قرار المستخدم**: «كنت عايزه يظهر فقط فى شاشة قائمة الأسعار» (رأيي المؤيد: قائمة الأسعار هي مكان مراجعة التسعير — وشاشة المنتجات تفضل نضيفة + توفير استعلام).
- **التراجع**: Products.razor (الشارة + CSS discount-badge) · ProductService.GetProductsAsync (استعلام آخر حركة + الحساب) · ProductListDto.SaleDiscountPercent — كله اتشال.
- **اللي فاضل شغال**: تسجيل تاريخ الأسعار في الاستيراد (المصدر) · PriceListService/PriceListRowDto/ProductsPriceList (الشارة pl-discount-badge في قائمة الأسعار) — 12-ص28/ج زي ما هي.


## 12-ص29 — شاشة المنتجات: فلتر «منتجات الموقع» + الافتتاح على كل الفروع — Build succeeded 0/0
- **طلب المستخدم**: في فلتر الملكية (كل المنتجات/منتجات المعرض/مرتبطة بعميل) يُضاف «منتجات الموقع» · والشاشة تفتح على كل الفروع.
- **التنفيذ**: ProductListDto.IsWebsite + GetProductsAsync بيجيبه · خيار «منتجات الموقع (@_websiteCount)» في الـ MudSelect · ApplyFilter فرع website (p.IsWebsite) · **حذف الافتراض التلقائي للفرع المفضل** (كان _selectedBranchId = _preferredBranchId عند الفتح) — دلوقتي الفتح على كل الفروع، والفلتر المحفوظ في sessionStorage لسه بيُحترم.
- **ملاحظة**: الفرع المفضل (_preferredBranchId) لسه بيُجلب وبيستخدم في اللوك أبس — بس مابقاش بيتفرض كاختيار.


## 12-ص29/ب — البرايس ليست: السعر القديم مشطوب + عمود «بعد الخصم» في قالب الإكسيل — Build succeeded 0/0
- **طلب المستخدم**: (1) السعر القديم والجديد في شاشة قائمة الأسعار زي المتاجر (2) عمود في قالب الإكسيل بالسعر الجديد بعد الخصم «علشان يبقى سهل التعديل».
- **التنفيذ (1)**: PriceListRowDto.PreviousPremiumPrice (من نفس آخر حركة Premium) · في صف بريميوم: ~~السعر القديم~~ (pl-old-price مشطوب رمادي) قبل السعر الجديد + شارة الخصم الموجودة.
- **التنفيذ (2)**: عمود **«سعر بريميوم بعد الخصم (اختياري)»** في القالب بين سعر إيليت ورقم الموقع (المثال 260→234) · ParseAsync: `Col("بعد الخصم")` + **استبعاد العمود من مطابقة «سعر بريميوم»** (منع تعارض الاحتواء) · القيمة > 0 فقط تُعتمد · **السعر الفعّال = DiscountedPremium ?? PricePremium** في الإنشاء والتحديث والتاريخ · المعاينة تعرض «(بعد الخصم)».
- **التوافق**: ملفات الإكسيل القديمة (بدون العمود) تشتغل عادي — التعرف بالاسم مرن والعمود اختياري.
- **قاعدة**: الخصم بيتحسب دايمًا مقابل سعر النظام الحالي (مش سعر الملف) — history بيسجل القديم الحقيقي.


## 12-ص29/ج — شاشة المنتجات: شارة نوع المنتج في دايلوج العرض + Tooltip على الاسم — Build succeeded 0/0
- **طلب المستخدم**: دايلوج احترافي + واضح فيه نوع المنتج (مخزن/عميل/موقع) + Tooltip على اسم المنتج في القائمة يوضح النوع.
- **رأيي المنفذ**: دايلوج العرض (vd-) تصميمه المخصص already محترم — الهدم لإعادة البناء مخاطرة («متلعبش في التصميم»)؛ الناقص الحقيقي كان شارة النوع → اتضافت.
- **التنفيذ**: ProductTypeShort/Full (أولوية: عميل ← موقع ← معرض) · شارة ملونة في هيدر دايلوج العرض (برتقاني=عميل · سماوي=موقع · أخضر=معرض) · MudTooltip على اسم المنتج في القائمة بنص كامل (منتج عميل — الاسم / منتج موقع — مُستورد من الموقع / منتج معرض (كتالوج عام)) · تنظيف رمزين ✦ (قاعدة صفر إيموجي).
- **البيانات**: ProductListDto.IsWebsite (من 12-ص29) + Customer/CustomerName — مفيش استعلامات جديدة.


## 12-ذ30 — استلامات الشراء: أيقونة أمر التشغيل + فتح الفاتورة للمصرَّح فقط — Build succeeded 0/0
- **طلب المستخدم**: أيقونة جنب استلامات الشراء تفتح أمر التشغيل «علشان يشوفوا المنتجات» لأن فيه ناس مش من حقها تشوف فواتير الشراء.
- **مراجعة سابقة للتنفيذ**: صفحة InvoiceJobOrder (/sales/invoices/{id}/job-order) بتحمّل بـ TransactionId **بلا فلتر نوع** (تشتري/تبيع سواء) · **مفيش أي أسعار معروضة في واجهتها** (UnitPrice في الـ VM بس مش مترندر) · صلاحياتها كانت ناقصة GeneralManager و"User".
- **التنفيذ**: أيقونة Assignment بنفسجي «أمر التشغيل — عرض المنتجات (بدون مبالغ)» لكل الصفوف · **زر «فتح الفاتورة» بقى يظهر فقط** لـ(Admin/factory/PM/FM + frm_PartiesInvoices:View) — نفس بوابة InvoiceDetails بالظبط (كان بيظهر للكل ويقابلوا حائط رفض) · InvoiceJobOrder._canView += GeneralManager + "User" (مندوب).
- **خطأ أنكور اتصلح**: OpenInvoice في الصفحة دي بتستخدم `Nav` مش `Navigation`.


## 12-ذ30/ب — إصلاح فلتر «مرتبطة بعميل» + دايلوج العرض بستايل الفيدباك — Build succeeded 0/0
- **باج المستخدم**: فلتر «مرتبطة بعميل» في شاشة المنتجات «مش بيظهر حاجة خالص — المعرض بس شغال».
- **السبب الحقيقي (من المصدر)**: في آخر `ProductService.GetProductsAsync`: `if (branchId.HasValue || warehouseId.HasValue) products = products.Where(p => p.StockQuantity > 0);` — منتجات العميل تُصنع بأمر تشغيل (غالبًا مخزونها صفر) فتُقصى كلها عند اختيار فرع · وزاد الطين بلة: `RestoreFilterState` كان بيرجّع الفرع المحفوظ من sessionStorage فيفتح الشاشة على فرع (رغم قرار «كل الفروع»).
- **الإصلاح (1)**: `Where(p => p.StockQuantity > 0 || p.Customer.HasValue)` — منتجات العميل مستثناة من فلتر مخزون الفرع/المخزن (ProductService.cs:154).
- **الإصلاح (2)**: RestoreFilterState مابقاش بيسترجع BranchFilter/WarehouseFilter (Products.razor:~2776) — الشاشة تفتح دائمًا على كل الفروع (قرار المستخدم) · باقي الفلاتر (بحث/حالة/ملكية/إحصائية/عرض) لسه بتُسترجع.
- **إعادة تصميم دايلوج العرض (طلب المستخدم: مثل دايلوج الفيدباك cc-dlg)**: هيدر **تيل ثابت** `linear-gradient(135deg,#0f766e,#155e75)` بدل تدرجات الباقات · أيقونة ذهبية Inventory2 في مربع vd-hico (42px مثل cc-dlg-ico) · عنوان «تفاصيل المنتج» + سطر شارات (الباقة + النوع + #ID) بلون #a7f3d0 · زر ✕ دائري vd-dlg-x (نفس cc-dlg-x بلفّة hover) · vd-paper ظل `0 24px 70px` وradius 18 · الصورة بقت كارت داخل الجسم (margin 20px + border + radius 14) بدل full-bleed · **حُذف**: GetViewDialogHeaderClass + vd-header-cclass/premium/elite + vd-code (dead code).
- **ملاحظة**: الباقة لسه واضحة من الشارة البيضاء في الهيدر (اللون بقى موحّد تيل زي الفيدباك).


## 12-ح1 — شاشة المنتجات: تعريف المعرض/الموقع + z-index الدايلوجات + الفلاتر — Build succeeded 0/0
- **تصحيح مستخدم (مهم)**: كنت غلطان في تعريف فلتر المعرض — `!Customer.HasValue` لوحده بيبلع منتجات الموقع (لأن Customer=null عندهم). **التعريف الصحيح**: موقع = `IsWebsite` · معرض = `!Customer.HasValue && !IsWebsite` · مرتبط بعميل = `Customer.HasValue`. اتظبط في ApplyFilter (Products.razor:2401) + `_showroomCount` (2357) بنفس الشرط.
- **دايلوجات فوق الأببار**: `.custom-dialog` z-index 1001→**1400** (الأببار MudBlazor=1300، MudDialog=1400) + الـ 3 MudOverlay (عرض/حذف/سجل الأسعار) ZIndex 1000→**1399** — هيدر الدايلوج مابقاش مخفي تحت هيدر النظام.
- **زر «مسح» اتصلح**: كان `_selectedBranchId = _preferredBranchId` (بيرجّع الفرع المفضل فيعيد باج اختفاء منتجات العملاء) → بقى `null` = كل الفروع (2681).
- **قرار مستخدم جديد (بينقض جزء من 12-ص29)**: «الشاشة تحتفظ بآخر فلتر علشان لما أرجعلها» → **استرجاع الفرع/المخزن من sessionStorage رجع يشتغل** (2785) — آمن دلوقتي لأن الباج الأصلي اتصلح من جذوره في ProductService (منتجات العميل مستثناة من فلتر المخزون). الافتراضي الأول لسه كل الفروع (مفيش حالة محفوظة).
- **رسالة الفراغ**: بقت تحسب كل الفلاتر (ملكية/فرع/مخزن كمان) + زر «مسح كل الفلاتر» مباشر في حالة الفراغ (245).
- **ملاحظة تشغيلية**: الفلاتر بتتحدث أوتوماتيك (ValueChanged→ApplyFilter) بس **بتتراكب** — النتيجة الفاضية غالبًا تقاطع فلاتر منسية، مش باج.
- **⚠️ درس**: تعديلات جولة اتقطعت (stop) ضاعت من الملف — بعد أي انقطاع، تحقق بالـ grep إن التعديلات لسه موجودة قبل البناء.


## 12-ح1/ب — الصلاحيات تتبع نوع الفاتورة (شراء ← صلاحية شراء) — Build succeeded 0/0
- **ملاحظة مستخدم**: «خد بالك من الصلاحيات لأنها تعتبر فاتورة شراء» — كان فيه تناقض مثبت: بوابة فتح الفاتورة (الزر + صفحة InvoiceDetails) كانت بتطلب `frm_PartiesInvoices:View` وهي **صلاحية فواتير البيع** (Home.razor:2530 ViewSales · SalesList) · بينما صلاحية فواتير **الشراء** الحقيقية = `frm_SupplierInvoices:View` (Home:2531 ViewPurchases · منيو «فواتير الشراء» SidebarNav:86 · FactoryPurchases:507).
- **النتيجة الغريبة كانت**: اللي معاه صلاحية شراء بيشوف المبالغ في جدول الاستلامات بس مش بيقدر يفتح الفاتورة · واللي معاه صلاحية بيع بس كان بيفتح فاتورة شراء!
- **التنفيذ (بعد موافقة المستخدم)**:
  - `PurchaseReceiptStatus._canOpenInvoice` (315-320): `frm_PartiesInvoices:View` → **`frm_SupplierInvoices:View`** (+ Admin/factory/PM/FM زي ما هما).
  - `InvoiceDetails`: حقول `_hasSalesInvoicePerm`/`_hasPurchaseInvoicePerm`/`_isAdminUser` · البوابة الأولية = اتحاد الصلاحيتين · **بعد التحميل (LoadInvoice:1265)**: شراء → شراء-perm أو طاقم مصنع · بيع → بيع-perm · Admin يعدي الكل · غير المصرح → /access-denied.
- **مبدأ مستقر**: البوابة في أي شاشة = نفس بوابة الصفحة المقصودة لنوع الفاتورة — اللي بيشوف الزر بيقدر يفتح فعلًا.
- **ملفات للتوزيع**: PurchaseReceiptStatus.razor + Sales/InvoiceDetails.razor.


## 12-ح2 — حدود الخصم على فاتورة المبيعات = نظام عروض السعر + المدير العام — Build succeeded 0/0
- **طلب المستخدم**: نفس شروط خصم عرض السعر في فاتورة المبيعات بالضبط + **المدير العام = مدير المبيعات** في الصلاحية.
- **المستويات (بيع فقط — الشراء مستثنى)**: البائع = الزيادة الحالية فقط (الإجمالي − الأساسي حسب باقة الصنف) · **مدير المبيعات OR المدير العام** = الزيادة + 10% من الأساسي · مدير الحسابات/Admin = بلا حدود · الأساسي = SalePriceCClass/Premium/Elite حسب PricingTier (نفس GetBaseSalePrice بتاعة الكوتيشن).
- **السيرفر (مصدر الحقيقة)**: `InvoiceService` — منطقة كاملة قبل CalculateTotals: GetInvoiceItemBasePrice/GetInvoiceBaseTotal/ResolveRequestedInvoiceDiscount/ValidateInvoiceDiscountPermission (ثابت InvoiceManagerDiscountLimitPercent=10) · **الاستدعاء في CreateInvoiceAsync بعد فرع الشراء مباشرة (سطر 718)** — رفض برسالة عربية واضحة · `using System.Security.Claims` اتضاف.
- **التعديل**: مش محتاج تشيك — الجزئي مش بيمس الخصم · والكامل مقفول سيرفر على Admin/AM (isPrivileged) = بلا حدود أصلًا.
- **الشاشة (InvoiceForm)**: أعلام _isSalesManager/_isGeneralManager · ClampDiscountToRole في OnDiscountPercentChanged/OnDiscountAmountChanged — بيقصّ للحد + Snackbar تحذير (في وضع النسبة بيظبط النسبة نفسها مش بيمسحها) · **لوحة شفافية** في كارت الملخص قبل «الصافي» (الأساسي/الزيادة/حد المدير/«صلاحيتك: ...») — بتظهر في إنشاء البيع فقط (مش شراء/تعديل).
- **فرق مقصود عن الكوتيشن**: التحقق بالقيمة الفعلية مش المقربة لـ 100 (قاعدة الفاتورة «الصيغة المدخلة هي اللي تثبت») · clamp بيثبت entryMode=amount لو قصّ قيمة.
- **ملفات للتوزيع**: Services/InvoiceService.cs + Components/Pages/Sales/InvoiceForm.razor.


## 12-ح2/ب — إصلاح كراش استيراد المنتجات: مجموعات مكررة في قاعدة البيانات — Build succeeded 0/0
- **باج المستخدم**: استيراد قالب الموقع (وضع التحديث) يفشل بـ «فشل الاستيراد وتم التراجع بالكامل: An item with the same key has already been added. Key: » (المفتاح فاضي).
- **السبب الجذري**: `ProductImportService` سطر 150 كان `ToDictionaryAsync(g => norm(g.GroupName), ...)` و`norm = Trim().ToLowerInvariant()` — **مجموعتين في DB أسماءهم بتتطابق بعد التطبيع** (أسماء فاضية/مسافات/حالة أحرف) → ArgumentException → تراجع كامل. الكود المستورد برئ — التكرار موجود في جدول ProductGroups نفسه (اتعمل يدوي أو قديم).
- **الإصلاح**: تحميل المجموعات كقائمة مرتبة بالرقم + `groups.TryAdd(norm(g.GroupName ?? ""), id)` — عند التكرار **الأقدم بياخد الأسبقية** والاستيراد يكمل عادي · حماية كمان من GroupName=null.
- **يُذكر للمستخدم**: يفضل تنظيف المجموعات المكررة من شاشة المجموعات (دمج/إعادة تسمية) — الإصلاح بيمنع الكراش بس المكرر لسه موجود.
- **ملف للتوزيع**: Services/ProductImportService.cs.


## 12-ح2/ج — صور المنتجات مش بتظهر في القائمة: كاش 24 ساعة على endpoint الصور — Build succeeded 0/0
- **باج المستخدم**: صورة المنتج مضافة فعلًا (بتظهر في الفورم) بس مش بتظهر في شاشة قائمة المنتجات.
- **السبب (من المصدر)**: `/api/product-images/{id}` (Program.cs:496) كان بيرد بـ `CacheControl: private, max-age=86400` — المتصفح بيخزن الرد **24 ساعة** على نفس العنوان الثابت · لو المستخدم فتح القائمة قبل إضافة الصورة، الرد القديم (الافتراضي/404) بيفضل يترجع من غير سؤال السيرفر · الفورم بيشتغل لأن عنوانه مختلف (`/api/product-image-by-id/{id}`).
- **الإصلاح**: `no-cache` على endpoint صور المنتجات (مورد متغير) · endpoint صور الكوتيشن العام (public 7 أيام) سيبناه زي ما هو — حالة مختلفة مقصودة.
- **مسار الصورة (للمرجع)**: الإضافة: SaveFile → `wwwroot/uploads/images/{guid}` + سجل ProductImage (ImagePath) · العرض: primary/أحدث → ملف disk (WebRootPath) → ImageProduct bytes (قديم) → `wwwroot/images/no-product.svg` → 404 (onerror يخفي img ويظهر أيقونة).
- **لو المشكلة فضلت بعد الإصلاح**: السيناريو التاني = الصورة اترفعت على جهاز والملف مش موجود على السيرفر التاني (محلي 5142 vs cocobolo.runasp.net — DB مشتركة بس wwwroot مش مشترك) · التشخيص: افتح `/api/product-images/{id}` مباشر — صورة=كاش · افتراضي=الملف مش موجود على الجهاز ده.
- **ملف للتوزيع**: Program.cs.


## 12-ح3 — مراجعات عروض السعر + تصميم إحصائيات التحويل (بلا كود — بانتظار قرارات) 
- **مراجعة 1 (طلب مستخدم)**: ميزة «إرسال للمصنع لتعديل التكلفة» — **موجودة وملغتش حاجة** (اتأكد من المصدر + سجل الجلسات): (1) زرار Engineering في QuotationsList:436 = طلب تسعير **للعرض كامل** (إشعار للمصنع) — مش محصور في AM/Admin (أي حد غير cost-only viewer) · (2) جهة المصنع في QuotationForm: أسعار مقنعة + تعديل تكلفة per-item + «حفظ التكلفة» (SaveFactoryCosts → SaveQuotationItemCostsAsync) · (3) «طلب تعديل تكلفة» بالمنتج المفرد موجود في **شاشة المنتجات** (PricingStatusId=8 CostChangeRequested + إشعار factory) · **اللي مش موجود**: إرسال صنف محدد جوه عرض السعر (مقترح مستقبلي لو طلبه). تعديلاتي التاريخية في ملفات الكوتيشن: TotalCost/هامش ربح + إصلاحان ميكانيكيان فقط («بلا أي تغيير منطقي»).
- **مراجعة 2**: إحصائيات هيدر قائمة عروض السعر — كلها بتتحسب صح ومطابقة للجدول (GetStatsAsync بنفس الفلتر + سكوب CRM + حماية AM): عدد العملاء = Distinct(PartyId) · القيمة = Σ(Grand??Total) لكل العروض · **معدل التحويل = محوّل ÷ كل العروض — المقام فيه المسودات (بيقلّل الرقم الحقيقي)**. ExpiredCount تعريفه دقيق (ValidUntil<today + مش محوّل + مسودة/مرسلة).
- **نقاش «تحويل العملاء» (وافق المستخدم على المفهوم)**: عملاء محوّلون (Distinct PartyId لمن InvoiceId≠null) ÷ عملاء ليهم عروض (Distinct PartyId) — **العميل مبيتكررش** (5 فواتير = عميل واحد) · النسب للفترة = **تاريخ العرض** (التحويل متسجل على صف العرض) · «اتقبل فعلي» = InvoiceId≠null (مش حالة Accepted اليدوية) · الصلاحيات: نفس حارس معدل التحويل (مخفي عن ProductionManager/factory — IsRestrictedCostViewer) · سطر واحد في نفس استعلام GetStatsAsync (بلا حمل زيادة).
- **3 خيارات عرض اتطرحت**: (أ) توسيع حبات الهيدر (ب) دايلوج إحصائيات (ج) توسيع صف الكروت + Tooltips · **اقتراحي المرجّح = هجين ج+أ**: حبة الهيدر تبقى «تحويل من المرسَل» (محوّل ÷ مرسلة+مقبول+مرفوض+محوّل) + كارتين جديدين («عملاء محوّلون X/Y · Z%» و«تحويل عام») + Tooltip معادلة على كل كارت + ترتيب الكروت كقمع.
- **🔴 3 قرارات معلّقة من المستخدم**: (1) الهجين ولا دايلوج ولا هيدر موسع؟ (2) المعدل الرئيسي في الهيدر: من المرسَل ولا عام؟ (3) نضيف «متوسط قيمة العميل المحوّل» (ConvertedValue ÷ عملاء محوّلون)؟
- **ملحوظة**: المستخدم قال «عندي طلب» قبل نقاش الإحصائيات — الإحصائيات نفسها هي الطلب؛ لو فيه طلب إضافي هيذكره.


## 12-ح4 — باج «لا يوجد سجل موظف مرتبط بحسابك» في متابعة الشكاوى — Build succeeded 0/0
- **باج المستخدم**: موظف مربوط بموظف فعلًا بس لما يسجل متابعة على شكوى تظهرله «لا يوجد سجل موظف مرتبط بحسابك».
- **السبب الجذري (من المصدر)**: Complaints/Detail.razor (~896) كان بيربط الحساب بالموظف بـ **مطابقة نصية** `Employees.FullName == Users.FullName` — بيتجاهل العمود الحقيقي `Users.EmployeeId` (الموجود في User.CrmAccess.cs:27 واللي كل النظام بيستخدمه عبر `InvoiceService.GetEmployeeIdByUserNameAsync` — MyLeads/الفواتير) · أي فرق مسافة/همزة/تشكيل في الاسم = فشل الربط → `_currentEmployeeId=0` → الرسالة.
- **الإصلاح**: `Users.EmployeeId` أولًا (لو > 0) · ومطابقة الاسم **خطة بديلة** للحسابات القديمة غير المربوطة فقط.
- **ملف للتوزيع**: Components/Pages/Complaints/Detail.razor.


## 12-ح4/ب — صلاحيات الشكاوى: اللي بيتابع من حقه يحل — Build succeeded 0/0
- **قرار مستخدم**: «فيه مستخدمين بيتابعوا والمفروض يبقى ليهم حق يحلوا الشكوى» — **Sales + Account** انضموا لـ `CanChangeStatus` (حل/رفض/إغلاق) — بقت **نفس دائرة `CanAddFollowUp` بالظبط** (Admin · AM · SalesManager · GM · Sales · Account · أو إذن `frm_Complaints_Main:Close`).
- **التعديل في مكان واحد**: `Services/ComplaintPermissions.cs` (Single Source of Truth) — كل الأزرار في Detail.razor بتقرأ منه فهتتحدث تلقائيًا · الإسناد والإدارة والحذف **زي ما هم** (مستوى إداري).
- **ملف للتوزيع**: Services/ComplaintPermissions.cs.


## 12-ح4/ج — صلاحيات الشكاوى النهائية: استخدام الموجود (Edit) بدل claims ميتة — Build succeeded 0/0
- **اكتشاف المستخدم**: شاشة الصلاحيات فيها 4 أفعال بس (View/Add/Edit/Delete) — وجدول `UserPermission` فيه 4 أعمدة bool بس · فالـ claims `:Assign/:Close/:Escalate` كانت **مستحيلة المنح** (كود ميت) · **رفض** إضافة أعمدة DB وطلب حل بالموجود.
- **قرارات المستخدم المنفذة (ComplaintPermissions.cs — مكان واحد)**:
  - **التصعيد**: GM + Admin + AccountManager **فقط** (SM خرج من التصعيد · بلا claims).
  - **الإسناد**: الدايرة الإدارية (Admin/AM/SM/GM) **+ إذن `frm_Complaints_Main:Edit`** — التحكم per-user من شاشة الصلاحيات الحالية عبر «تعديل».
  - **الحل/الإغلاق**: `CanAddFollowUp(user) || CanEdit(user)` — دايرة المتابعة (بما فيها Sales/Account — قرار 12-ح4/ب محفوظ) + دايرة التعديل (per-user عبر Edit).
  - **حُذفت** الثوابت الميتة PermAssign/PermClose/PermEscalate + تعليق يشرح إن النظام 4 أفعال فقط.
- **ملاحظة للمتابعة**: أي منح per-user للحل/الإسناد = علّم «تعديل» على شاشة الشكاوى للمستخدم من ManagePermissions.
- **ملف للتوزيع**: Services/ComplaintPermissions.cs (بيحل محل نسخة 12-ح4/ب).


## 12-ح5 — إحصائيات التحويل الجديدة في قائمة عروض السعر — Build succeeded 0/0
- **طلب المستخدم + شرطه**: الأعداد والنسب **ظاهرة للجميع** (بمن فيهم مشاهدو التكلفة) · **المبالغ تفضل بنفس صلاحيتها** (مخفية عن PM/factory + تصفير سيرفر).
- **المنفذ (3 ملفات)**:
  - `QuotationStatsDto`: + ConvertedCustomersCount / CustomerConversionRate / SentConversionRate / AvgConvertedCustomerValue.
  - `QuotationService.GetStatsAsync`: عملاء محوّلون = Distinct(PartyId) لمن InvoiceId≠null (العميل مبيتكررش) · sentBase = كل العروض عدا مسودة لم تُحوّل · متوسط العميل = convertedValue ÷ convertedCustomers · **تصفير AvgConvertedCustomerValue لـ IsRestrictedCostViewer** مع باقي القيم.
  - `QuotationsList.razor`: حبة الهيدر بقت **«معدل التحويل (من المرسَل)»** = SentConversionRate + tooltip — **بلا حارس (للجميع)** · حبة القيمة الإجمالية زي ما هي بحارسها · 3 كروت معلوماتية `stat-card-info` (مش فلاتر) بعد «منتهي»: **«عملاء محوّلون X/Y · Z%»** + **«تحويل عام»** (النسبة القديمة) + **«متوسط قيمة العميل»** (بحارس `!_isCostOnlyViewer`) — tooltip معادلة على كل كارت.
- **بلا استعلامات جديدة** — كل الحسابات من نفس raw المحمّلة · مفيش إعادة ترتيب للكروت الموجودة (متلعبش في التصميم).
- **ملفات للتوزيع**: DTOS/QuotationDto.cs + Services/QuotationService.cs + Components/Pages/Quotations/QuotationsList.razor.


## 12-ح5/ب — تنسيق قراءات التحويل: سطر منفصل (الحل 2 باختيار المستخدم) — Build succeeded 0/0
- **ملاحظة المستخدم**: أماكن الكروت الجديدة في صف الفلاتر «مش متناسقة خالص» — السبب التقني: MudTooltip wrapper كسر خلايا الـ grid + قيمة `6/10·60%` طويلة وسط أرقام خانة واحدة + خلط كروت فلاتر (تُداس) بمعلوماتية (للعرض).
- **اختيار المستخدم**: الحل 2 — **شريط «قراءات التحويل» سطر منفصل تحت كروت الفلاتر** بشرط: أي فلتر يفلتر الكل (متحقق هيكليًا — كله من نفس `_stats` المحسوبة بـ `GetStatsAsync(CloneFilter(_filter))` مع كل تغيير).
- **المنفذ (QuotationsList.razor فقط)**: الكروت التلاتة اتشالت من `stats-row` (رجع 6 فلاتر نقية) · شريط `.conversion-strip` (flex-wrap · خلفية translucent · حدود dashed · حبات pill) فيه: **عملاء محوّلون X/Y·Z%** + **تحويل عام** + **متوسط قيمة العميل** (بحارس `!_isCostOnlyViewer`) — tooltip معادلة على كل حبة · «من المرسَل» مكررنش (موجود أصلًا في حبة الهيدر).
- **ملف للتوزيع**: Components/Pages/Quotations/QuotationsList.razor (يحل محل نسخة 12-ح5).


## 12-ح6 — زر عائم Speed-dial + نقل قراءات التحويل فوق + تجاوب كامل — Build succeeded 0/0
- **اقتراح المستخدم (وافق عليه)**: FAB يضم (عرض سعر جديد + تصدير إكسيل + PDF) ويشيلهم من الهيدر · قراءات التحويل فوق الكروت · تجاوب موبايل/تابلت/كمبيوتر · «اعمل الأفضل UX».
- **المنفذ (QuotationsList.razor فقط — 8 تعديلات)**:
  - header-actions (3 أزرار) اتشالت من الهيدر خالص.
  - **FAB Speed-dial** أسفل **الشمال** (RTL): كليك → أزرار labeled تطلع فوقه (جديد=Primary بـ `_canAdd` · إكسيل=Secondary وPDF=Error بحارس `!_isCostOnlyViewer`) · backdrop شفاف للقفل · **مفيش صلاحية = مفيش FAB** · z-index 1200 (تحت appbar 1300/dialog 1400).
  - شريط conversion-strip اتنقل **فوق** stats-row (بلوك علوي واحد: KPIs → قراءات → كروت).
  - **تجاوب**: `.table-container` overflow hidden→**overflow-x:auto** (الجدول بيسكرول على الموبايل) · 768: تحجيم الشريط+FAB(48px) · 460: الفلاتر عرض كامل + قاعدة header-actions الميتة اتشالت.
  - الحالة: `_fabOpen` + ToggleFab/CloseFab.
- **ملف للتوزيع**: Components/Pages/Quotations/QuotationsList.razor (يحل محل نسخة 12-ح5/ب).


## 12-ح6/ب — قراءات التحويل في سطر KPIs + تصميم FAB ذهبي — Build succeeded 0/0
- **تصحيح المستخدم**: «الجزء الثاني منفذتوش صح — السطر اللي فيه القيمة الإجمالية يبقى جنبه الجزء الجديد» + تصميم الـ FAB «مش كويس».
- **المنفذ (QuotationsList.razor — 5 تعديلات)**:
  - الشريط المنفصل (conversion-strip) اتشال **markup + CSS بالكامل** (grep = 0).
  - القراءات بقت **3 حبات header-kpi-pill في نفس سطر الحبات الأصلية**: عملاء محوّلون (customers-count-pill) + تحويل عام + متوسط قيمة العميل (total-value-pill بحارس) — كلها بـ tooltips · header-kpis أصلًا flex-wrap فبتلف على الشاشات الصغيرة.
  - FAB: **جراديانت ذهبي** `var(--gold)→var(--gold-dark)` بأيقونة navy + ظل ذهبي + hover lift · الأزرار الصغيرة **حبات بيضاء** بألوان MudBlazor + **أنيميشن fabIn متدرج** (backwards fill عشان الـ hover يشتغل) · @@keyframes fabIn.
- **ملف للتوزيع**: Components/Pages/Quotations/QuotationsList.razor (يحل محل نسخة 12-ح6).


## ⏳ معلّق 1 — سؤال صلاحيات المصنع وعروض السعر (انقطع قبل الرد — لم يُسلَّم)
- **سؤال المستخدم**: «صلاحيه المصنع مش بشوف عروض الاسعار ليه ولا هو له صلاحيه وانا مش مفعلها؟» — ثم قاطع بسؤال الـ Audit.
- **ما تم التحقق منه من الكود (QuotationsList.razor)**:
  - سطر 1074: `_isCostOnlyViewer = user.IsInRole(SystemRoles.ProductionManager) || user.IsInRole("factory")`
  - سطر 1076: `_canView = user.HasClaim("Permission","frmQuotationsList:View") || user.IsInRole("Admin") || _isCostOnlyViewer` → **كوديًا المصنع/PM لهم حق الرؤية** (كمشاهدي تكلفة فقط).
  - أول 15 سطر: مفيش `@attribute [Authorize]` بأدوار مقيدة على الصفحة.
- **المتبقي للفحص قبل الرد**: (1) هل رابط الشاشة يظهر في NavMenu للمصنع؟ (2) دور `factory` بالظبط في SystemRoles وهل مستخدم المصنع مسند للدور فعلًا؟ (3) هل فيه redirect لـ access-denied من مكان تاني؟ — **الرد لم يُرسل للمستخدم بعد**.

## ⏳ معلّق 2 — تضخم Audit_Log (تشخيص مكتمل — نقاش بعد ~ساعتين، مفيش تعديل قبل الموافقة)
- **شكوى المستخدم**: الجدول 1.2GB / 61,314 سجل · Products = 2,749 سجل لكن ~986MB · أكبر سجل (AuditID 109145, INSERT) = 21.49MB · JSON فيه تكرار علاقات EF متداخلة (PricingStatus → ProductPricingTransitionFromStatuses → ToStatus → ...).
- **التشخيص المؤكد من الكود**:
  - `Services/AuditService.cs` → `LogAsync<T>` (27-63): Serialize مباشر لأي T · `ReferenceHandler.IgnoreCycles` بيمنع الكراش مش التضخم.
  - **3 مواضع حية بتمرر كيانات كاملة**: ProductService:1103 (`oldProduct` — اعتماد بديل مصنع) · QuotationService:989 (`quotation` — Insert) · QuotationService:1116 (`quotation` — Update).
  - `Models/Product.cs` سطور 50-66: كل الـ navigations مؤكدة (PricingStatus سطر 54 + PriceHistories/StockTransactions/TransactionDetails/...).
  - **سجلات INSERT الضخمة على Products مش من الكود الحالي** (مفيش أي LogAsync بـ INSERT على Products في الـ 112 نداء الموجودين) → غالبًا نسخة قديمة · للتأكد: SQL قراءة فقط على AppName/HostName/ActionDate (الكود الحالي يكتب دائمًا AppName='COCOBOLOERP').
  - باقي النداءات نضيفة (PriceListService/ProductImportService/InvoiceService بيمرروا anonymous صغيرة).
- **الحل المقترح (منتظر موافقة)**:
  1. **أساسي — AuditService.LogAsync فقط**: TypeInfoResolver (DefaultJsonTypeInfoResolver + Modifier) يشيل أي property نوعها كيان من COCOBOLOERPNEW.Models أو Collection لكيانات → سكالا بس (عام لكل الجداول) + **سقف 200KB** truncate بعلامة [TRUNCATED] + MaxDepth.
  2. **مستحسن (اختياري)**: الـ 3 مواضع اللي بتمرر كيانات → snapshots صغيرة صريحة.
- **قيود المستخدم**: ❌ مفيش تعديل DB · ❌ مفيش حذف بيانات دلوقتي · ❌ مفيش JsonIgnore على الموديلات · الـ 1.2GB القديمة تتعالج بقرار منفصل لاحقًا (شاشة Purge موجودة PurgeOldLogsAsync أو SQL يدوي عندهم).
- **الخطوة الجاية**: المستخدم هيرجع للمناقشة بعد ~ساعتين → أشرح/أجاوب أسئلة → عند الموافقة أنفذ (أساسي + مستحسن لو وافق) → بناء → تسليم النسخ.


## ⏳ معلّق 3 — مراجعة سريعة لقائمة الدخل (شكوى: النتائج غلط) — بلا تعديل، بانتظار رد المستخدم
- **سؤال المستخدم**: «راجع قائمة الدخل سريعًا — بها أخطاء كتير والنتائج غلط + قولي آخر تعديل عملناه فيها».
- **آخر تعديل على أرقامها = 12-د24**: COGS += تكلفة أصناف المعرض (ComputeShowroomItemsCostAsync) → **الربح قلّ عن قبل** (تصحيح مقصود لفجوة) · +ExcludeProtectedSales للمدينين · استبعاد Advance المدفوعة من الإيرادات الأخرى · قبلها: 12-ت20 (إصلاحات) · 12-س19 (مراجعة فقط).
- **خطآن حقيقيان مؤكدان من الكود (FinancialReportsService)**:
  1. **تكلفة أصناف المعرض بالسعر الحالي مش وقت البيع** (pr.PurchasePrice الآن) → الشهور القديمة أرقامها بتتغير مع كل تحديث سعر شراء — والحل ممكن: PriceHistory فيه PriceType+OldPrice+NewPrice+ChangedAt → سعر الشراء الساري وقت الفاتورة (fallback الحالي).
  2. **تصنيف معرض/مصنع بحالة pr.Customer الحالية** → منتج اتباع مصنع (له مرآة) واتشال Customer بعدين = **double count** (مرآة+معرض) · والعكس = التكلفة تختفي. الحل: التصنيف per-sale — بنود فاتورة فيها مرآة → تكلفة المعرض للبنود **غير الموجودة في تفاصيل المرآة** فقط (تاريخي لا حالي).
- **اتأكد وسليم**: المرآة=تكلفة وقت البيع (InvoiceService 855-882: mirrorTotal=Σ بنود بسعر الشراء بالباقة) · مفيش double count هيكلي · الرواتب جوه TotalOperatingExpenses (مجموعة -1) · المحمية مستبعدة من الاتنين · المرتجعات/الملغية مستبعدة · ConvertToInvoice→CreateInvoiceAsync→مرآة ✓ · مصروفات مقدمة/دفعات مقدمة مظبوطة · OtherRevenue=0 للفرع (مقصود).
- **الخطوة الجاية**: أسأل المستخدم **أي رقم بالظبط غلط** (إيراد/COGS/ربح/مقارنة/شهر معين/فرع؟) → لو وافق أنفذ الإصلاحين (ملف واحد FinancialReportsService.cs) → بناء → تسليم.

### معلّق 3 — تحديثات (قائمة الدخل):
- **قرار المستخدم (يُنفذ مع دفعة الإصلاحات)**: «متستبعدش فواتير مدير الحسابات من قائمة الدخل — له صلاحية عليها أصلاً والشاشة مش بيتفتح كتير» → **شيل ExcludeProtectedSales من FinancialReportsService** (Revenue + COGS + GetSummary) — الحماية تفضل في شاشة الفواتير فقط.
- **بيانات المستخدم للمطابقة**: يوم 2026-01-09 = 12 فاتورة / 1,381,600 إجمالي = صافي (SQL مباشر) — شاشة التقرير (فرع الشيخ زايد + كل الفروع) مش مطابقة.
- **خلل إسناد الفروع (مؤكد من الكود)**: ApplySaleBranchScope — فاتورة بـ EmpId لموظف BranchId=NULL → **مختفية من كل الفروع** (fallback المخزن مش بيشتغل لما EmpId موجود) → مجموع الفروع ≠ الإجمالي. الإصلاح المقترح: fallback للمخزن لما فرع الموظف NULL.
- **خطأ SQL tool**: الرموز/التشكيل في aliases بتفشل validator — استعلامات المستخدم القادمة تكون بـ [أقواس] وN'' وبدون إيموجي.
- **قائمة إصلاحات قائمة الدخل المجمعة (بانتظار نتائج التشخيص + الموافقة النهائية)**: (1) شيل استبعاد AM (2) fallback فرع المخزن (3) سعر شراء تاريخي من PriceHistory لأصناف المعرض (4) تصنيف معرض/مصنع per-sale حسب تفاصيل المرآة (5) SaleReturn — لو موجودة تُخصم من الإيراد/COGS.


## 12-ح7 — إصلاحات قائمة الدخل المجمعة — Build succeeded 0/0
- **قرارات المستخدم**: (1) البوابة تفضل زي ما هي (إذن الخزنة من ضمن بوابات الشاشة — «خلينا زي ما احنا») (2) شيل استبعاد فواتير مدير الحسابات من الأرقام المالية.
- **المنفذ (FinancialReportsService.cs — 7 تعديلات)**:
  1. **GetProtectedCreatorsAsync اتحذفت** + ExcludeProtectedSales من 4 مواضع (Revenue + COGS + GetSummary + مدينون BalanceSheet) → الأرقام المالية موحدة لكل المشاهدبن (grep = 0).
  2. **ApplySaleBranchScope**: fallback — موظف BranchId=NULL (أو بلا سجل) ← فرع المخزن (كانت الفاتورة بتختفي من كل الفروع).
  3. **ComputeShowroomItemsCostAsync اتعادت كتابتها**: (أ) التصنيف per-sale حسب بنود مرآة الفاتورة (coveredBySale) بدل pr.Customer الحالية — منع الازدواج/الاختفاء · (ب) سعر الشراء وقت الفاتورة من PriceHistory نوع `{tier}_Cost` (HistoricalPurchaseCost helper) — fallback السعر الحالي · أسعار البدائل current (مش مسجلة بالتاريخ).
- **SaleReturn**: مفيش كود إنشاء في الأبلكيشن (GlobalSearch يقراها بس) — لو بيانات قديمة موجودة هتحتاج قرار · استعلام فحص مُسلَّم للمستخدم.
- **مطابقة متوقعة بعد النشر**: 2026-01-09 كل الفروع = 1,381,600 (+إيرادات أخرى) · الشيخ زايد = نفس الرقم (كل الـ12 فاتورة including nabil 2,300).
- **ملف للتوزيع**: Services/FinancialReportsService.cs.
- **معلّق**: لغز «الفرق الكبير» — المستخدم ماشافش الرقم المتوقع حتى كـ Admin — لو استمر بعد النشر نطلب الرقم بالظبط والفلتر.

### 12-ح7/ب — باغ حدود التاريخ في قائمة الدخل (الفاتورة الـ13) — Build succeeded 0/0
- **الشكوى**: التقرير جايب 13 فاتورة بدل 12 — «فاتورة من يوم 1 اكتوبر» داخلة فترة سبتمبر.
- **السبب الجذري (مؤكد)**: عمود `TransactionDate` نوعه **datetime** (db24804Context:336) · السيرفس كان بيبعت نهاية الفترة `23:59:59.9999999` · SQL Server **بيقرّبها لفوق** لـ `00:00:00.000` اليوم التالي → فواتير منتصف الليل (00:00:00 — المعتاد للمدخل تاريخ فقط) بتدخل الفترة. الفخ الكلاسيكي datetime vs datetime2.
- **الإصلاح**: 9 مقارنات في FinancialReportsService (`<= ToDate` → `< ToDate.Date.AddDays(1)`): Revenue · OtherRevenue · COGS · Loans · Expenses ×2 · GetSummary Rev+Exp · OtherRevenueForRange. منتصف الليل التالي ممثل بدقة في datetime — مفيش تقريب.
- **قاعدة عامة للمشروع**: أي فلترة تاريخ على أعمدة datetime → `< اليوم_التالي` مش `<= 23:59:59.999`. (كاش فلو وخدمات تانية ممكن يكون فيها نفس الفخ — لم تُفحص).
- **ملف للتوزيع**: Services/FinancialReportsService.cs (نسخة واحدة فيها 12-ح7 + ح7/ب).

### 12-ح7/ج — ربط الإيرادات الأخرى بالفرع — Build succeeded 0/0
- **طلب المستخدم**: «لازم نربطها بفرع» — توضيح مُسلَّم: الرسوم المستقلة مش مربوطة بفواتير (ده شرط دخولها الإيرادات الأخرى) · المربوطة بفواتير جوه إيرادها وبتاخد فرعها.
- **المنفذ (FinancialReportsService — 4 تعديلات)**: إسناد الرسوم المستقلة **لفرع الموظف المنشئ** (CreatedBy → Users.EmployeeId → Employees.BranchId) في: CalculateOtherRevenueAsync + GetOtherRevenueForRangeAsync (المقارنات/الترند) + **دفعات العملاء المقدمة في المركز المالي** (اتساقًا). منشئها غير مربوط بموظف/فرع → تظهر في «كل الفروع» فقط. `Where(c => false)` اختفت (grep = 0) · Users.EmployeeId = int?.
- **مطابقة سبتمبر (مؤكدة من المستخدم)**: 12 فاتورة / إيراد فواتير 1,381,600 / إيرادات أخرى 13,000 / الإجمالي 1,394,600 — الحد الزمني اتصلح والفاتورة الشبح اختفت.
- **فاتورتا المصنع PRC-2026-00068/00072**: ReferenceType='PurchaseInvoice' (يدوية) — **مش في التكلفة** (COGS بياخد MirrorOf: فقط) — شرحت: الفاتورة اليدوية = مخزون+دين · تكلفة أصنافها تدخل فقط لو اتباعت (ب).
- **ملف للتوزيع**: Services/FinancialReportsService.cs (نسخة واحدة: 12-ح7 + ح7/ب + ح7/ج).


## 12-ح8 — إصلاح تضخم Audit_Log (المرحلة 1 كود + سكربت المرحلة 2) — Build succeeded 0/0
- **موافقة المستخدم**: «هاخد برايك» + شرط **«مياثرش على الشغل ويعمل اخطاء خالص»** — الأمان: LogAsync ملفوفة try/catch أصلًا + SafeSerialize نفسها try/catch (فشل التسجيل = `[SERIALIZATION_ERROR]` مش كراش).
- **المنفذ (3 ملفات + سكربت)**:
  - `AuditService.cs`: SafeSerialize + AuditJsonOptions (DefaultJsonTypeInfoResolver + RemoveEntityNavigations = شيل أي خاصية كيان/مجموعة كيانات من COCOBOLOERPNEW.Models) · سقف 200KB + [TRUNCATED] · MaxDepth 32 · options ثابتة static (thread-safe) — حماية لكل الـ 112 نداء.
  - `ProductService.cs:1103`: oldProduct → snapshot 8 حقول (مرايا حقول newData — مقارنة نظيفة).
  - `QuotationService.cs:989+1116`: quotation → snapshot أساسيات + ItemsCount (بلا QuotationDetails).
  - `SQL/AuditLog_Cleanup.sql` (جديد): فحص → تقصير >1MB على دفعات TOP(500) → تحقق → REBUILD اختياري → حذف >سنة اختياري — **يُشغَّل يدويًا بعد backup** (لم يُنفذ).
- **النتيجة المتوقعة**: سجلات الـ Products الجديدة ~2KB بدل 21MB · السجلات القديمة تتعالج بالسكربت بقرار المستخدم.
- **ملفات للتوزيع**: Services/AuditService.cs + Services/ProductService.cs + Services/QuotationService.cs (+ SQL/AuditLog_Cleanup.sql للاحتفاظ).

### 12-ح8 — تحديث: المستخدم نظّف الجدول بنفسه
- **قرار/إجراء المستخدم**: صدّر السجلات القديمة على Excel **وحذفها يدويًا** → `SQL/AuditLog_Cleanup.sql` **مالوش لازمة** (يُحفظ للمرجع فقط). ملاحظة مُبلَّغة: بعد الحذف الكتير، المساحة مش بترجع لملف القاعدة تلقائيًا — `ALTER INDEX ALL ON Audit_Log REBUILD` (+ SHRINKFILE لو حابب) وقت ما يحب.
- **قائمة النشر النهائية للمرحلة الأخيرة**: FinancialReportsService.cs (H7+H7/B+H7/C) + AuditService.cs + ProductService.cs + QuotationService.cs (12-ح8) — بلا السكربت.

## 12-ح9 — تحسينات السلف (تأجيل/تجزئة بشهر مختار + تعديل أقساط + تعديل سلفة + صلاحيات Edit + Audit) — Build succeeded 0/0
- **خريطة الصلاحيات (frmEmployeeLoans — Claims من UserPermissions.CanView/Add/Edit/Delete في Program.cs:364-367 — بلا Admin bypass في أي مستوى)**:
  - `:View` = السايدبار (SidebarNav.razor:277) + **بوابة صفحة جديدة** (redirect /access-denied) · `:Add` = زر سلفة جديدة (موجود قبل كده) · `:Edit` = **جديد**: تأجيل/تجزئة/تعديل قسط/تعديل سلفة (الأزرار كانت بلا حماية خالص) · `:Delete` = إلغاء السلفة (موجود قبل كده).
  - claim الـ Edit **صادر أصلًا** من نظام الصلاحيات — المستخدم يفعّل CanEdit=1 لمن يريده من شاشة صلاحيات المستخدمين (إذن «سلف الموظفين»).
- **المنفذ (7 ملفات)**:
  - `EmployeeLoanService.cs`: SkipInstallmentAsync(+targetMonth) · SplitInstallmentAsync(+targetMonth) · **UpdateInstallmentAsync جديد** (Pending فقط) · **UpdateLoanAsync جديد** (ملاحظات/معتمد دائمًا — مالي فقط لو صفر Deducted: عكس قبض قديم + صرف جديد + إعادة بناء الجدول بنمط SaveLoan التراكمي + transaction) · منع شهر بداية ماضي في SaveLoan · Helpers: IsValidMonthFormat + AppendNote + **GetUnpaidPayrollBlockAsync** (منع لمس قسط داخل راتب PendingReview/Approved/Unpaid فيه LoanDeduction>0 — يسد ثغرة الخصم الضائع) · Audit لكل العمليات (كاست (object) للأنواع المختلفة — LogAsync<T> generic).
  - `IEmployeeLoanService.cs` + `DTOS/EmployeeLoanDto.cs` (LoanListDto.EmployeeStatus) + GetLoansAsync projection (EmployeeStatus = x.e.Status — alias لتجنب تصادم مع x.l.Status).
  - `PayrollService.cs` DeductLoanInstallmentsForPayrollAsync: عداد mismatches + تنبيه في Notes لما سطر الخصم مبلغه ≠ مبلغ القسط (المطابقة الاحتياطية العمياء) + Audit "PayrollDeduct" بعد الحفظ (عدد/إجمالي/mismatches).
  - `LoanDetailDialog.razor`: هيدر أزرق gradient (#0f2b52→#2563a8 — class loan-dlg-head بـ margin سالب) · CanEdit parameter · دايلوج تأجيل بشهر (MudDatePicker OpenTo=Month **FixDay="1" — int? مش bool في MudBlazor 9**) · منتقي شهر ترحيل في التجزئة · دايلوج تعديل قسط · دايلوج تعديل سلفة (الحقول المالية تظهر فقط لو مفيش Deducted).
  - `LoansPage.razor`: بوابة View · CanEdit→دايلوج · شارة «مستقيل» حمراء.
  - `LoanFormDialog.razor`: منع شهر بداية ماضي (client-side كمان).
- **قواعد الأمان المنفذة**: تعديل Pending فقط (Deducted/Skipped سجل تاريخي) · الشهر الجديد > شهر القسط و≥ الشهر الحالي · حظر لو القسط في راتب محسوب غير مصروف · EmployeeLoan **مالوش عمود ExpectedEndMonth** (محسوب في الـ DTO) · CashboxTransaction (بحرف b صغير) + ReferenceType="Loan"/"LoanEdit".
- **لم يُنفذ (اختياري متبقي)**: طباعة جدول الأقساط · معاينة جدول الأقساط في فورم السلفة الجديدة.
- **ملفات للتوزيع**: EmployeeLoanService.cs + IEmployeeLoanService.cs + EmployeeLoanDto.cs + PayrollService.cs + LoanDetailDialog.razor + LoansPage.razor + LoanFormDialog.razor.

## 12-ح9/ب — صلاحية لوحة HR + معاينة جدول الأقساط + طباعة — Build succeeded 0/0
- **لوحة الموارد البشرية (/hr/dashboard)**: كانت `[Authorize]` + بوابة فضفاضة (Admin/HrManager/HRManager/AccountManager أو frm_Employeeslist/frm_empAttendance/frm_Payroll:View) ولينك السايدبار **بلا صلاحية** (IsVisible بس — ظاهر للجميع). **المنفذ**: صلاحية مخصصة `frm_HR_Dashboard:View` — السايدبار (SidebarNav.razor:227) + بوابة الصفحة (استبدال canView بالـ claim) · SQL جاهز: `SQL/HR_Dashboard_Permission.sql` (INSERT في Permissions + منح من شاشة الصلاحيات) — **لحد ما يتشغل SQL ويُمنح، محدش هيشوف اللوحة**.
- **معاينة جدول الأقساط (LoanFormDialog)**: كارت «معاينة جدول الأقساط» في عمود الملخص — BuildSchedulePreview بنفس منطق السيرفر (تراكمي، آخر قسط = الباقي) · scroll لو الأقساط كتير.
- **طباعة جدول الأقساط (LoanDetailDialog)**: زر طباعة (JS.InvokeVoidAsync("window.print") — نفس نمط AdditionalChargeReceipt) · منطقة loan-print-area (هيدر الموظف + البيانات + الجدول) · @@media print (visibility trick + print-color-adjust) · متاحة لأي حد يفتح التفاصيل (عرض فقط).
- **ملفات للتوزيع (تضاف لقائمة 12-ح9)**: SidebarNav.razor + HrDashboard.razor + LoanFormDialog.razor + LoanDetailDialog.razor (نسخ محدثة) + SQL/HR_Dashboard_Permission.sql.

## 12-ح9/ج — إعادة تصميم دايلوج السلف بالكامل — Build succeeded 0/0
- **سبب**: المستخدم: «تصميم الدايلوج سىء جدا جدا... عيد من جديد بطريقة احترافية متناسقة مع كل الشاشات».
- **لغة التصميم المعتمدة (اكتشفت من المصدر)**: نمط cc-dlg في CustomerCareDashboard.razor (هيدر gradient + أفاتار + eyebrow + lbl بخط gradient + فوتر #fafbfe) · theme.css: navy #1a2842/#2c3e5f/#16233c + **ذهبي #d4af37 = الـ primary بتاع MudBlazor** · radios 6/10/14/20.
- **المنفذ (LoanDetailDialog.razor — إعادة كتابة كاملة، اللوجيك @code زي ما هو)**: MudDialog Class=loan-dlg (بلا TitleContent — هيدر مخصص داخل DialogContent + padding صفر بـ CSS) · هيدر navy gradient + شريط ذهبي 3px (::after) + أفاتار ذهبي 52px + eyebrow «سلفة موظف · رقم X» + شارة حالة بنقطة ملونة + زر X دائري يدور 90° · KPIs 4 كروت (قيمة/مسدد/متبقي/قسط) بنفس نمط كروت صفحة السلف · شريط تقدم ذهبي · شبكة بيانات 2 عمود · جدول HTML مخصص (رأس #f6f8fc + شارات ملونة: معلق كهرماني/مخصوم أخضر/مؤجل رمادي) · فوتر ld-ft · **الدايلوجات الفرعية الأربعة اتوحدت** (loan-sub-dlg: هيدر gradient + lsd-note + لsd-ft) · الطباعة محفوظة (loan-print-area + ld-print-hd تظهر في الطباعة فقط).
- **LoansPage**: MaxWidth.Large + CloseButton=false (الـ X المخصص في الهيدر).
- **CanEdit محفوظة في كل الأزرار** (تجزئة/تأجيل/تعديل قسط/تعديل سلفة) — **لسه مطلوب من المستخدم تفعيل CanEdit لإذن سلف الموظفين من شاشة الصلاحيات**.
- **ملفات للتوزيع**: LoanDetailDialog.razor + LoansPage.razor (نسخ نهائية).

## 12-ح9/د — تفاصيل السلفة بقت صفحة كاملة بتابات (الدايلوج اتلغى) — Build succeeded 0/0
- **سبب**: المستخدم بعد إعادة التصميم: «الدايلوج مزدحم جدا... اعمله تابات او صفحه اختار الانسب» → **القرار: صفحة كاملة بتابات**.
- **المنفذ**:
  - **جديد**: `Components/Pages/HR/LoanDetailPage.razor` — route `/hr/loans/{LoanId:int}` · هيدر Hero بنفس gradient صفحة السلف (#0f172a→#1d4ed8) + أفاتار ذهبي + شارة حالة + أزرار (رجوع/ملف الموظف `/employees/profile/{id}`/طباعة/تعديل السلفة) · 6 كروت KPI (RenderKpi بنمط LoansPage) · شريط تقدم ذهبي · MudTabs (نمط HrDashboard): «نظرة عامة» (بيانات السلفة + الاعتماد/الخزينة + ملاحظات) و«جدول الأقساط» (جدول كامل + عمود ملاحظات + إجراءات) · الدايلوجات الفرعية الأربعة (loan-sub-dlg) · طباعة native (إخفاء appbar/drawer/tabs-toolbar/ldp-no-print) · بوابة View + _canEdit claims (frmEmployeeLoans) · OnParametersSetAsync لإعادة التحميل.
  - **LoansPage**: زر العين → `Nav.NavigateTo($"/hr/loans/{id}")` · OpenDetailDialogAsync اتحذفت.
  - **LoanDetailDialog.razor اتحذف نهائيًا** (مفيش أي مرجع متبقي — grep = 0).
- **أخطاء اتعلمت**: MudButton Size="Size.Small" (مش "Small") · MudTabPanel Text فيه `@(...)` بيتفسر int — استخدم `Text="@($"...")"`.
- **ملفات للتوزيع (نهائي 12-ح9)**: EmployeeLoanService + IEmployeeLoanService + EmployeeLoanDto + PayrollService + **LoanDetailPage.razor (جديد)** + LoansPage.razor + LoanFormDialog.razor + SidebarNav.razor + HrDashboard.razor + SQL/HR_Dashboard_Permission.sql · **وحذف LoanDetailDialog.razor من السيرفر**.

## 12-ح9/هـ — تحسينات شاشة /hr/loans — Build succeeded 0/0
- **زر تحديث في الهيرو**: كان Outlined/Default (غامق على غامق — مش باين) → أبيض بحد rgba(255,255,255,.45) زي أزرار هيرو صفحة التفاصيل.
- **الفلاتر سطر واحد**: MudGrid (كان البحث والفرع مكدسين فوق بعض) → `.loan-filter-row` flex واحد (بحث flex 2.2 · فرع/حالة 1.2 · شهر · أقل/أعلى مبلغ HideSpinButtons · زر عرض بأيقونة FilterAlt) — placeholder/labels محفوظة · flex-wrap للشاشات الصغيرة.
- **الافتراضي نشطة**: `_filter = new() { PageSize = 15, Status = "Active" }` — الشاشة تفتح على السلف النشطة (Clearable + ClearText="كل الحالات" للرجوع للكل).
- **ملف للتوزيع**: LoansPage.razor (نسخة نهائية).

---

## 🛑 نقطة التوقف — 2026-10-06 (محدثة بعد 12-ح10/ج — بانتظار عودة المستخدم بعد ~ساعتين)

### ✅ المُسلَّم اليوم (12-ح9 كامل — كل Builds = 0 أخطاء / 0 تحذيرات):
1. **خدمات السلف**: تأجيل بشهر مختار · تجزئة بشهر ترحيل مختار · UpdateInstallmentAsync (تعديل Pending فقط) · UpdateLoanAsync (ملاحظات/معتمد دائمًا — مالي فقط لو صفر Deducted: عكس قبض + صرف جديد + إعادة بناء جدول في transaction) · منع شهر بداية ماضي · حماية GetUnpaidPayrollBlockAsync (قسط داخل راتب محسوب غير مصروف = ممنوع) · Audit لكل العمليات.
2. **PayrollService**: تنبيه عدم تطابق مبلغ سطر الخصم مع القسط (في Notes) + Audit "PayrollDeduct" لكل صرف.
3. **صفحة تفاصيل السلفة** `/hr/loans/{LoanId}` (LoanDetailPage.razor — تابات نظرة عامة/جدول الأقساط) — **الدايلوج القديم LoanDetailDialog.razor اتحذف** (يُحذف من السيرفر وقت النشر).
4. **صلاحية لوحة HR**: `frm_HR_Dashboard:View` (سايدبار + بوابة صفحة) — SQL جاهز `SQL/HR_Dashboard_Permission.sql`.
5. **خريطة صلاحيات السلف** (frmEmployeeLoans): View=سايدبار+بوابة صفحة · Add=سلفة جديدة · **Edit=تأجيل/تجزئة/تعديل قسط/تعديل سلفة (جديد)** · Delete=إلغاء — Claims من UserPermissions (Program.cs:364-367) — **بلا Admin bypass**.
6. **شاشة /hr/loans**: زر تحديث أبيض في الهيرو · الفلاتر سطر واحد (loan-filter-row) · الافتراضي Status="Active".
7. **فورم السلفة**: منع شهر ماضي + معاينة جدول الأقساط.

### 📌 معلّق على المستخدم (اتبلغ بيه):
- [ ] نشر ملفات 12-ح9 (القائمة في قسم 12-ح9/د) + **حذف LoanDetailDialog.razor من السيرفر**.
- [ ] تفعيل **CanEdit** لإذن «سلف الموظفين» من شاشة صلاحيات المستخدمين (من غيرها أزرار التعديل مخفية).
- [ ] تشغيل `SQL/HR_Dashboard_Permission.sql` + منح `frm_HR_Dashboard:View` (من غيرها لوحة HR مش هتظهر لحد).

### ✅ 12-ح10 (نُفّذ بعد جلسة الغد — 3 دفعات، كل Builds 0/0):
- **أ**: فلاتر `/attendance` (AttendanceFilters.razor) + `/attendance/report` (AttendanceReport.razor) سطر واحد + مراجعة لوحة التحليل (8 ملاحظات).
- **ب**: إصلاحات لوحة التحليل (متوسط وصول محسوب · TotalHours حقيقي · حارس Department[0] · بوابة صلاحية · أسبوع السبت · دونات 4 · شارة «آخر N بصمات» · وقت جلب فعلي) + إعادة تصميم `/hr/exemptions` (exm-hero/exm-kpi/exm-filter-row/exm-table-shell) + **تفعيل لينك السايدبار** (كان تعليق بمسار غلط `/exemptions` → `/hr/exemptions` ببوابة `frmDailyExemptions:View`) · AbsentRate المُلفقة **مش مُصلَّحة** (محتاجة قرار تعريف).
- **ج**: AttendanceFilters.razor اتكتبت من جديد — بلا collapse header وبلا chips — سطر واحد فعليًا بنمط loan-filter-row.

### 📌 معلّق إضافي على المستخدم (12-ح10):
- [ ] نشر ملفات 12-ح10/أ+ب+ج: AttendanceFilters.razor + AttendanceReport.razor + AttendanceDashboard.razor + Services/AttendanceService.cs + DTOS/AttendanceDtos.cs + ExemptionsPage.razor + SidebarNav.razor.
- [ ] منح `frmDailyExemptions:View` للأدوار المطلوبة (وإلا لينك «الاستثناءات» الجديد مش هيظهر).

### ⏳ وضع الانتظار الحالي (2026-10-06): المستخدم هيكمل بعد ~ساعتين بملاحظات جديدة.

### ⏳ معلّق قديم (لسه مفتوح): سؤال صلاحيات المصنع («معلّق 1»).

### 🔧 دروس اليوم (لأي شغل UI جاي):
- لغة التصميم المعتمدة: نمط cc-dlg + theme.css (navy #1a2842 + ذهبي #d4af37 = primary) — الدايلوجات الصغيرة loan-sub-dlg (هيدر gradient + lsd-note + lsd-ft).
- MudBlazor 9: `FixDay="1"` (int? مش bool) · MudButton `Size="Size.Small"` · MudTabPanel Text فيه تعبير → `Text="@($"...")"` · LogAsync<T> بأنواع مختلفة → كاست `(object)`.
- التفاصيل الكبيرة = صفحة بتابات مش دايلوج (قرار المستخدم بعد تجربتين).
- EmployeeLoan **مالوش عمود ExpectedEndMonth** (محسوب في DTO) · CashboxTransaction بحرف b صغير · swapoff غالبًا بيفشل أول مرة تحت الضغط — أعد بعد drop_caches.

## 12-ح10 — فلاتر الحضور سطر واحد + مراجعة لوحة تحليل الحضور — Build succeeded 0/0
- **AttendanceFilters.razor** (مكوّن فلاتر /attendance): MudGrid (14 عمود = سطرين) → `.att-filter-row` flex واحد (من/إلى/فرع/حالة/فلتر سريع afr-field · بحث afr-search 1.8 · زر afr-btn) — الهيدر القابل للطي وشريط الـ chips محفوظين.
- **AttendanceReport.razor**: شبكة الفلاتر (6 عناصر md=3 = سطرين) → `.rpt-filter-row` (من/إلى rfr-field · موظف rfr-emp 1.6 · قسم · شيك ويك إند · إنشاء/إعادة ضبط rfr-btn) — أزرار الفترة السريعة في رأس الكارت محفوظة.
- **مراجعة /attendance/dashboard (AttendanceDashboard.razor 882 سطر) — findings مُسلَّمة للمستخدم، بلا تعديل بعد**:
  - 🔴 (1) «متوسط وقت الوصول 08:12 ص» **هاردكود** — بيانات وهمية ثابتة.
  - 🔴 (2) `dept.Department[0]` — لو اسم القسم فاضي = IndexOutOfRange = كراش الشاشة.
  - 🔴 (3) **بلا بوابة صلاحيات** — AuthorizeView فقط (أي مستخدم مسجل يفتحها) — سجل الحضور عنده _hasViewPermission لكن الداشبورد لأ.
  - 🔴 (4) باغ نطاق «الأسبوع»: `-(int)DayOfWeek + (int)Saturday` = 6-dow → from في المستقبل 6 أيام من 7 (الصحيح نمط AttendanceFilters: `(7 + (dow - Saturday)) % 7`).
  - 🟡 (5) «إجمالي ساعات العمل» = AverageHours(الفترة) × TodayPresent(النهاردة) — خلط مقاييس.
  - 🟡 (6) الدونات 3 حالات فقط من 8 (إذن/مأمورية/انصراف مبكر/إجازة/راحة مش محسوبة).
  - 🟡 (7) AbsentRate في الترند = 100 − حضور − تأخير (مُلفقة — بتبلع الحالات الخاصة في الغياب).
  - 🟡 (8) شارة «مباشر» بلا auto-refresh · «آخر تحديث» = وقت الرندر مش وقت الجلب.
  - التصميم نفسه حديث وحلو (glassmorphism + ApexCharts) — يختلف عن هوية navy/gold لكنه مقبول لشاشة تحليلات.
- **ملفات للتوزيع**: AttendanceFilters.razor + AttendanceReport.razor.

## 12-ح10/ب — إصلاحات لوحة تحليل الحضور + إعادة تصميم الاستثناءات وتفعيل الوصول — Build succeeded 0/0
- **طلب المستخدم**: «راجع وتصلح الداشبورد بتاع الحضور» + «راجع /hr/exemptions وقولي أوصلها منين وأفتحها إزاي وأعد تصميمها وهدفها إيه».
- **إصلاحات AttendanceDashboard.razor (8 حمراء/صفراء من مراجعة 12-ح10)**:
  - 🔴 (1) متوسط الوصول «08:12» ثابت → **محسوب فعلًا**: `AvgArrivalTime TimeOnly?` جديد في AttendanceStatisticsDto + حسابه في GetDashboardDataAsync (متوسط دقائق TimeIn لبصمات النهاردة → TimeOnly.FromTimeSpan) · helper `AvgArrivalDisplay()` في الصفحة يعرض «—» لو مفيش بصمات.
  - 🔴 (2) حارس `Department[0]` — كان يرمي IndexOutOfRange لو أول موظف من غير قسم.
  - 🔴 (3) **بوابة صلاحية** بنمط AttendanceList: Admin/Account/AccountManager/HrManager/HRManager أو `frm_Attendance:View` → كارت «غير مصرح» (ملاحظة: File uses aliases `MudColor`/`MudSize` — bare `Color`/`Size` = CS0104 with ApexCharts).
  - 🔴 (4) باغ أسبوع السبت: كان `((int)dow - 6 + 7) % 7` → الصيغة الصحيحة `(7 + (dow - DayOfWeek.Saturday)) % 7`.
  - 🟡 (5) «إجمالي ساعات العمل» كان AverageHours × TodayPresent → **TotalHours الحقيقي** من الفترة.
  - 🟡 (6) الدونات: 3 حالات → **4** (+ انصراف مبكر #8B5CF6).
  - 🟡 (8) شارة «مباشر» → «آخر N بصمات» · «آخر تحديث» = `_lastLoaded` (وقت الجلب الفعلي مش الرندر).
  - 🟡 (7) AbsentRate المُلفقة — **مش مُصلَّحة** (محتاجة قرار تعريف — بتبلع الحالات الخاصة في الغياب).
- **الاستثناءات — الهدف**: تسجيل الاستثناءات اليومية للحضور (إذن/مأمورية/مهمة رسمية/انصراف مبكر) بدورة اعتماد (Pending→Approved/Rejected) وتحديد هل تُخصم من الراتب (IsDeducted) — تخدم محاسبة الحضور والرواتب.
- **الوصول**: كان URL مباشر `/hr/exemptions` فقط — لينك السايدبار كان **تعليقًا بمسار خاطئ `/exemptions`** (سطر 271) → فُعّل الآن في قسم HR: `Href="/hr/exemptions"` + بوابة `HasPermission("frmDailyExemptions","View")` + IsVisible · الصفحة نفسها تسمح Admin/AccountManager/HrManager/HRManager أيضًا · **يلزم منح `frmDailyExemptions:View` للرواتب غير المدمجة**.
- **التصميم الجديد (ExemptionsPage.razor)**: hero تدرج كحلي `.exm-hero` (#1A237E→#3949AB→#5C6BC0) + 4 KPI بأيقونات قابلة للنقر (فلترة) `.exm-kpi` + فلاتر سطر واحد `.exm-filter-row` (Outlined/Dense) + الجدول في `.exm-table-shell` + حذف ⚠️ · كل المنطق القديم محفوظ (دايلوجات/اعتماد/رفض/حذف/ترقيم يدوي PageSize 25/50/100).
- **ملفات للتوزيع**: Components/Pages/HR/Attendance/AttendanceDashboard.razor + Services/AttendanceService.cs + DTOS/AttendanceDtos.cs + Components/Pages/HR/Exemptions/ExemptionsPage.razor + Components/Layout/SidebarNav.razor.

## 12-ح10/ج — فلتر AttendanceList سطر واحد فعليًا (إزالة الهيدر القابل للطي والـchips) — Build succeeded 0/0
- **ملاحظة المستخدم**: «نسيت تعدل الشاشة بتاعة attendancelist — سطر الفلتر كله سطر واحد» · **السبب**: في 12-ح10/أ الصف نفسه اتعمل flex سطر واحد، لكنه كان لافّه في **هيدر قابل للطي** («الفلاتر والبحث» + سهم) + **سطر chips للفلاتر النشطة** تحت منه — فالمظهر العام 2-3 سطور مش نمط السلف/الاستثناءات المعتمد.
- **الإصلاح (إعادة كتابة AttendanceFilters.razor)**: MudPaper واحد pa-4 مباشرةً — **بلا collapse header وبلا chips** — كل العناصر في `.att-filter-row` واحد: من/إلى تاريخ · الفرع · بحث · الحالة · فلتر سريع · زر بحث · أيقونة مسح الكل (ClearAll → ResetAll) · widths مضغوطة (115-185px min) عشان 8 عناصر يقعدوا سطر واحد على اللابتوب · كل المنطق محفوظ (Enter=بحث · فلاتر سريعة بأسبوع السبت الصحيح · OnReset للparent).
- **الواجهة العامة للـcomponent زي ما هي** (Filter/OnSearch/OnReset/BranchOptions) — AttendanceList.razor مش محتاج تعديل · اتشالوا: _isExpanded/ToggleFilters/ActiveFiltersCount/chips.
- **ملف للتوزيع**: Components/Pages/HR/Attendance/Components/AttendanceFilters.razor.

## 12-ح11 — سداد أقساط السلف خارج الراتب (نقدي/مقاصة · كامل/جزئي/متعدد) — Build succeeded 0/0
- **طلب المستخدم**: الموظف يتخصم قسط سلفته مقابل مبالغ تُصرف له خارج الراتب — بشكل احترافي · **القرارات المعتمدة**: (1) كامل أو عدة أقساط أو **جزء من قسط** · مش مرتبطين بشهور (2) القبض دائمًا في الخزينة والفرق مضمّن في سند الصرفية الأصلي (3) نفس صلاحيات Edit (4) الصرفية نفسها تفضل سند صرف يدوي زي ما هي — المحاسب يعملها كالمعتاد والسداد يعمل **القبض** ويقفل الدائرة (صرف 5000 − قبض 3000 = صافي 2000 للموظف · مستحيل صرف مزدوج).
- **الوضع الحالي قبلها (متحقق)**: مفيش سند مخصص لصرف موظف — سند الصرف اليدوي (ManualPayment) باسم نص حر بلا ربط · أنواع LoanIn/LoanRepayment في السند = حسابات شخصية مش سلف موظفين · الرواتب بتخصم **Pending فقط** (PayrollService حسابًا 268-276 وصرفًا 1615) → الحالة الجديدة آمنة تلقائيًا.
- **الخدمة الجديدة** `PayInstallmentsOutOfPayrollAsync` (EmployeeLoanService): تحقق كامل (بنود>0 · مبالغ>0 · طريقة · سبب إلزامي · خزينة موجودة · نفس السلفة · Active · **Pending فقط** · **حارس GetUnpaidPayrollBlockAsync لكل قسط**) · كامل → Status=**PaidExternal** · **جزئي → القسط الأصلي يصير الجزء المسدد (PaidExternal) + سطر جديد Pending بنفس الشهر** (lastNumber يُحسب مرة واحدة MaxAsync عشان الأسطر غير المحفوظة) · عدادات السلفة نفس نمط DeductInstallmentAsync (PaidInstallments++/RemainingAmount−/إكمال تلقائي) · **قبض خزينة** TransactionType="قبض" ReferenceType="Loan" ReferenceId=LoanId · Transaction + Audit "OutOfPayrollPayment" بكاست (object).
- **الواجهة (LoanDetailPage)**: زر «سداد خارج الراتب» فوق جدول الأقساط + أيقونة Payments لكل قسط Pending · دايلوج loan-sub-dlg: قائمة الأقساط المعلقة (checkbox + مبلغ مسدد لكل قسط بحد أقصى قيمة القسط) + إجمالي + طريقة السداد (نقدي/مقاصة/أخرى) + مرجع سند + خزينة (افتراضي = خزينة السلفة **بالمطابقة بالاسم** — LoanListDto مالهاش CashBoxId ← كان خطأ البناء الوحيد واتصلح) + سبب إلزامي · PillClass جديد ext (teal #0f766e) · StatusAr «مسدد خارج الراتب» · StatusColor #0d9488.
- **بلا أعمدة DB جديدة · بلا أي تعديل على دوال موجودة (إضافات فقط) · صفر تأثير على الرواتب**.
- **ملفات للتوزيع (4)**: DTOS/EmployeeLoanDto.cs + Services/IEmployeeLoanService.cs + Services/EmployeeLoanService.cs + Components/Pages/HR/LoanDetailPage.razor.

## 12-ح11/ب — تصحيح: مقاصة أقساط السلف من الصرف في شاشة الدفعات خارج الراتب — Build succeeded 0/0
- **تصحيح المستخدم**: «اشتغلت غلط — عندي شاشة بصرف منها للموظفين مكافآت وعمليات خارج الراتب: `/hr/payroll/bonuses` — الصرف لازم يبقى مقابل المبالغ دي» · **الغلط اللي حصل**: بنيت 12-ح11 على افتراض إن الصرفية = سند صرف يدوي + قبض منفصل · الواقع: **شاشة مخصصة OffPayrollPaymentsPage** بفلو (تسجيل ← مراجعة ← اعتماد ← صرف من خزينة) والدفعات مخزنة **Payroll records بماركر `[OFFPAYROLL]` في Notes** (PayrollService:14) مع PayrollDetail (BonusSeparate/CommissionSeparate, PaymentType="Separate") · الصرف الحالي = PayOneAsync بيدفع المبلغ كامل ولا يمس السلف (DeductLoanInstallmentsForPayrollAsync بتتجاهلها لعدم وجود سطور LoanDeduction).
- **التصميم المصحح (مقاصة جوه الصرف — بلا قبض)**: دايلوج الصرف في الشاشة بيعرض أقساط الموظف المعلقة (أي شهر · GetPendingInstallmentsAsync جديد) · checkbox + مبلغ مخصص لكل قسط (كامل/جزئي) · ملخص حي (الدفعة − المخصص = النقدي) · **PayOneWithLoanAllocationAsync** جديد في PayrollService: تحقق (ماركر OFFPAYROLL · معتمد · Pending فقط · سلف نشطة · مبلغ ≤ قيمة القسط · المخصص ≤ قيمة الدفعة · حارس الراتب المحسوب) · صرف حركة واحدة بالنقدي (لو > 0) · تعليم الأقساط PaidExternal (جزئي → تقسيم بنفس نمط 12-ح11) · عدادات السلف · PaymentStatus=Paid + Notes بالتفصيلة · Audit "OffPayrollAllocation" + إشعار.
- **بدون مقاصة** → SubmitPayAsync بيمشي PayOneAsync القديم بالظبط (صفر تغيير على المسار الحالي) · **الرواتب العادية مت untouched** · الدالة الجديدة بتتنادى فقط من شاشة الدفعات.
- **التعايش**: ميزة 12-ح11 (سداد خارج الراتب من شاشة السلفة بقبض خزينة) **لسه موجودة** لحالة «الموظف دفع كاش بإيده» — المستخدم لم يرفضها صراحة (سأقرر معه: تبقى ولا تتشال).
- **ملفات للتوزيع (7 إجمالي مع 12-ح11)**: DTOS/EmployeeLoanDto.cs + Services/IEmployeeLoanService.cs + Services/EmployeeLoanService.cs + Components/Pages/HR/LoanDetailPage.razor + **Services/IPayrollService.cs + Services/PayrollService.cs + Components/Pages/HR/Payroll/OffPayrollPaymentsPage.razor**.

## 12-ح11/ج — إلغاء ميزة «السداد النقدي» نهائيًا (قرار مستخدم) — Build succeeded 0/0
- **قرار المستخدم النهائي**: «معنديش ميزة سداد نقدي للسلفة — السداد هيكون **خصم فقط**: من الراتب أو مقاصة من دفعة خارج الراتب مقابل مكافأة أو غيره» → ميزة 12-ح11 (سداد من شاشة السلفة + قبض خزينة) **اتشالت بالكامل من الكود**.
- **اللي اتشال**: PayInstallmentsOutOfPayrollAsync من EmployeeLoanService + توقيعها · OutOfPayrollPaymentDto (الـwrapper) · كل UI السداد من LoanDetailPage (زرار/دايلوج/كود/CSS · عمود الإجراءات رجع 150px).
- **اللي فضل (يخدم المقاصة فقط)**: حالة `PaidExternal` («مسدد خارج الراتب» #0d9488 + pill ext في LoanDetailPage) · OutOfPayrollPaymentItemDto · GetPendingInstallmentsAsync · **PayOneWithLoanAllocationAsync + دايلوج المقاصة في /hr/payroll/bonuses (12-ح11/ب كما هو)**.
- **ملفات للتوزيع النهائية (6)**: DTOS/EmployeeLoanDto.cs + Services/IEmployeeLoanService.cs + Services/EmployeeLoanService.cs + Services/IPayrollService.cs + Services/PayrollService.cs + Components/Pages/HR/Payroll/OffPayrollPaymentsPage.razor + Components/Pages/HR/LoanDetailPage.razor (لعرض حالة المقاصة فقط) — **7 بالعد مع صفحة التفاصيل**.
- **قاعدة دائمة**: سداد السلف = خصم (راتب / مقاصة دفعة خارج الراتب) — **مفيش سداد نقدي مستقل ولا قبض على السلف**.

## 12-ح11/د — تصحيح قاعدة الشهر الماضي في ترحيل/نقل الأقساط — Build succeeded 0/0
- **ملاحظة المستخدم الصح**: المنع المطلق للترحيل لشهر ماضي غلط — الصح: **ممنوع فقط لو الموظف صرف راتب الشهر ده** · لو مصرفش ينفع.
- **القاعدة الجديدة (ValidateTargetMonthAsync في EmployeeLoanService)**: شهر الهدف مرفوض لو (1) نفس شهر القسط (2) قبل StartDeductionMonth للسلفة (3) راتب الشهر **مصروف** («القسط لن يُخصم أبدًا») (4) راتب الشهر **محسوب وغير مصروف** («ارفضه/أعد حسابه أولًا» — الصافي المحسوب مش شايف القسط) · **غير كده مسموح — بما فيه الماضي** · سجلات `[OFFPAYROLL]` مستثناة (مش راتب شهري) · الملغي/المرفوض مستثنى.
- **مطبقة على التلاتة**: SkipInstallmentAsync + SplitInstallmentAsync + UpdateInstallmentAsync (شالت الفحوصات القديمة «يجب أن يكون بعد شهر القسط» و«لا يمكن لشهر ماضي») · حارس المصدر (GetUnpaidPayrollBlockAsync) زي ما هو.
- **الواجهة**: MinDate في دايلوجي التأجيل والتجزئة بقى = شهر بداية السلفة (كان: بعد شهر القسط/الشهر الحالي) · HelperTexts اتحدثت · دايلوج تعديل القسط كان بلا MinDate أصلًا (السيرفر بيحكم).
- **ملفات للتوزيع**: Services/EmployeeLoanService.cs + Components/Pages/HR/LoanDetailPage.razor (نفس ملفات 12-ح11 — القائمة النهائية 7 زي ما هي).

## 12-ح12 — إعادة تصميم /employees على لغة لوحة الخزينة + فلاتر سطر واحد — Build succeeded 0/0
- **طلب المستخدم**: مراجعة تصميم `/employees` · الفلاتر سطر واحد · الشاشة تفتح على الحالة نشط · الهيدر نفس تصميم `/cashbox/dashboard` **بالضبط** + زر الإضافة بتأثير لامع زي «حركة جديدة».
- **المنفذ (EmployeesList.razor)**: هيدر `dash-header` منسوخ حرفيًا من CashBoxDashboard (top-accent ذهبي + dh-gradient navy + orbs + grid + أيقونة ذهبية Groups + Premium tag + تاريخ ar-EG) · زر «إضافة موظف جديد» = `dh-btn-primary` + `btn-shine` (shimmer 3s) · الفلاتر `.emp-filter-row` سطر واحد (بحث/قسم/فرع/حالة/نوع + زر فلتر + أيقونة ريسيت) · **الافتراضي Status=نشط** في OnInitialized **وResetFilter بيرجع لنشط** · CSS بأسماء keyframes بادئة emp* (empFloat/empShimmer/empPulse) عشان متتعارضش مع لوحة الخزينة لو الصفحتين اتفتحوا.
- **اللي مااتلمسش (مقصود)**: كروت الإحصائيات الملونة + الجدول + دايلوج الحالة — اتقترحوا كملاحظات للمستخدم (توحيد الكروت على navy/gold + كروت قابلة للنقر للفلترة) ولم يُنفذا بانتظار موافقته.
- **ملاحظة**: زرار الرجوع الرئيسي اتشال مع الهيدر القديم (الطلب كان «نفس التصميم بالظبط» وهيدر الخزينة مفيهوش زرار رجوع).
- **ملف للتوزيع**: Components/Pages/HR/Employee/EmployeesList.razor.

## 12-ح13 — إعادة تصميم /attendance/manual (الحضور اليدوي) — Build succeeded 0/0
- **طلب المستخدم**: هيدر زي السابق (لوحة الخزينة) + تحسين باقي التصميم + **الحقول احترافية جدا جدا** + اقتراحات.
- **رأيي اللي اتقال**: مفيش هيدر حقيقي · الشهر كان حقل نص يدوي (2026-05) = أكبر نقطة ضعف · حقول inline styles مش متسقة · مفيش ملخص.
- **المنفذ (إعادة كتابة ManualAttendancePage.razor كامل — 337 سطر)**: Premium header (dash-header + HowToReg ذهبي + Premium tag + تاريخ ar-EG) · زر «حفظ الكل» = dh-btn-primary + btn-shine لامع · **الشهر بقى MudDatePicker** (OpenTo.Month + FixDay=1 · Value+DateChanged مش bind عشان ميتعارضش) + **تحميل تلقائي عند تغيير الشهر** · ملخص حي 4 كروت (معفيون/حضور/غياب/تأخير) · الجدول في man-table-shell (رأس #f8fafc) · الأرقام centered bold بعرض ثابت · الملاحظات بأيقونة StickyNote2 · أفاتار ذهبي · حالات فارغة محسنة · info strip · CSS ببادئة man* (manFloat/manShimmer/manPulse).
- **المنطق زي ما هو بالحرف**: LoadAsync/SaveOneAsync/SaveAllAsync/ValidateMonth + نفس رسائل الـSnackbar · _monthDate جديد بيتزامن مع _month string.
- **غلطة البناء الوحيدة**: Icons.Material.Filled.InfoOutline مش موجود → Info.
- **اقتراحات متروكة للمستخدم**: (1) بوابة صلاحية frm_Attendance (الصفحة [Authorize] بس!) (2) تحذير تغييرات غير محفوظة (3) تحقق حضور+غياب ≤ أيام عمل الشهر (4) أزرار «حضور كامل للكل»/«نسخ من الشهر السابق» (5) بحث موظف.
- **ملف للتوزيع**: Components/Pages/HR/Attendance/ManualAttendancePage.razor.

## 12-ح13/ب — تصحيح كارت الإحصاء + تشخيص تكرار شاشة الحضور اليدوي — Build succeeded 0/0
- **تصحيح المستخدم**: كارت «إجمالي أيام الحضور» كان مجموع أيام كل الموظفين = رقم بلا معنى → **اتبدل بـ«موظفون بحضور كامل»** (عدد: AbsenceDays==0 && LateMinutes==0) · المجموعان الباقيان (أيام الغياب/دقائق التأخير) أعداد مؤثرة فعلًا في الخصومات فات留وا.
- **تشخيص التكرار (متحقق)**: فيه **نسختين متطابقتين كود** من ManualAttendancePage: (1) `Components/Pages/HR/Attendance/ManualAttendancePage.razor` → `/attendance/manual` (**يتيمة — مفيش أي لينك ليها**) (2) `Components/Pages/HR/Payroll/ManualAttendancePage.razor` → `/hr/payroll/attendance` (**هي المرتبطة في السايدبار** قسم المرتبات ببوابة frmPayrollReport:View) — نفس الخدمة بالظبط (GetManualAttendanceAsync/SaveManualAttendanceAsync) · **التصميم الجديد (12-ح13) اتعمل على نسخة Attendance اليتيمة** — نسخة المرتبات لسه قديمة.
- **ManualDailyAttendancePage (/attendance/manual-daily) مش مكررة** — دي ميزة مختلفة (تسجيل يومي بتاريخ محدد + سبب) ومرتبطة من هيرو شاشة الحضور.
- **التوصية المعلنة (بانتظار موافقة المستخدم)**: توحيد = نسخ التصميم الجديد لنسخة `/hr/payroll/attendance` (السايدبار指向ها) + حذف نسخة `/attendance/manual` + على السيرفر حذف الملف المكرر.
- **ملف للتوزيع الحالي**: Components/Pages/HR/Attendance/ManualAttendancePage.razor (لحد ما يوافق على التوحيد).

## 12-ح13/ج — توحيد شاشة الحضور اليدوي (موافقة المستخدم «نفذ») — Build succeeded 0/0
- **المنفذ**: التصميم الجديد + الكارت المصحح اتنقلوا لـ `Components/Pages/HR/Payroll/ManualAttendancePage.razor` بمسار `/hr/payroll/attendance` (المسار المرتبط في السايدبار بصلاحية frmPayrollReport:View) · **وحُذفت** النسخة اليتيمة `Components/Pages/HR/Attendance/ManualAttendancePage.razor` (`/attendance/manual`) من الكود نهائيًا.
- **النشر**: يستبدل `Components/Pages/HR/Payroll/ManualAttendancePage.razor` + **يُحذف من السيرفر** `Components/Pages/HR/Attendance/ManualAttendancePage.razor` (زي ما حصل مع LoanDetailDialog).
- **المتبقي كما هو**: ManualDailyAttendancePage (`/attendance/manual-daily`) ميزة مستقلة مش مكررة.

## 12-H15 — تطوير شامل لشاشة معالجة المرتبات /hr/payroll/processor (موافقة «نفذ كله») — Build succeeded 0/0
- **الباج الحرج المُصلح**: إرسال البيانات كان بيسجل `_calculations` على `_selectedMonth` الحالي — لو المستخدم غيّر الشهر بعد الحساب بدون إعادة حساب، بيانات شهر تُسجل على شهر تاني! الحل: `_calculationsMonth` يتسجل وقت الحساب · زر الإرسال معطل + شارة حمرا لو الشهر المختار ≠ شهر البيانات · SaveOnlyAsync تستلم `_calculationsMonth` · رسالة التأكيد تعرض شهر البيانات الفعلي.
- **بوابة صلاحيات جديدة `_canProcess`** (Admin/HrManager/HRManager/AccountManager/AccountsManager أو frm_Payroll:Edit) — مؤكدة ضرورية لأن SaveOnlyAsync في الخدمة بلا أي حماية · بتعطل: احسب/إرسال/checkbox الكل/تعديل بنود/إزالة.
- **المنفذ (إعادة كتابة PayrollProcessor.razor — 771 سطر)**: هيدر dash-header بريميوم (Calculate ذهبي+Premium tag+تاريخ ar-EG) · زر «احسب المرتبات» dh-btn-primary+btn-shine · ghost buttons سجل الرواتب/دفعات خارج الراتب · شريط خطوات 1-4 + تنبيه «مش بتصرف» · فلتر سطر واحد (شهر + شيبس الحالي/السابق + تحذير عدم تطابق الشهر) · KPI strip خماسي (جاهز للإرسال/مستحق/خصومات/منفصلة/صافي — كلها على المختار) · بحث بالاسم + فلتر قسم + «المعدّلين يدويًا فقط» · footer إجماليات على المعروض · `_dirty` (تعديل بنود/إزالة) + NavigationLock تحذير مغادرة + شارة «تعديلات غير مرسلة» · Undo لإزالة موظف (Snackbar action «تراجع») · تصدير CSV بـUTF8-BOM عبر downloadFileFromBase64 · لينك بصمة من عمود الحضور لـ/attendance.
- **اكتشافات API مهمة (متحقق منها بالـmetadata)**: `NavigationManager.LocationChanging` و`LocationChangingContext.DidExternalNavigation` = **.NET 9 فقط** — المشروع net8.0 → النمط الصحيح `<NavigationLock OnBeforeInternalNavigation="...">` (handler متزامن: PreventNavigation ثم dialog مؤكد ثم NavigateTo) · MudBlazor 9.4: `SnackbarOptions.OnClick` (مش Onclick القديم) Func<Snackbar,Task> · PersonRemove/WarningAmber/Diamond موجودين في MudBlazor 9.4 (اتأكدوا من الـnupkg).
- **المنطق المحفوظ حرفيًا**: CalculateMonthAsync → IsSelected=!HasExistingPayroll · SaveOnlyAsync · PayrollItemsDialog (Calc+OnSaved) · HasExistingPayroll يمنع اختيار/تعديل/إزالة · نفس بوابة العرض (أدوار+frm_Payroll:View).
- **ملف وحيد للتوزيع**: Components/Pages/HR/Payroll/PayrollProcessor.razor.

## 12-H15/ب — إعادة تنسيق فوتر الإجماليات في معالج المرتبات — Build succeeded 0/0
- **ملاحظة المستخدم**: «تصميم ممتاز جدا ولكن الفوتر اللي فيه الإجماليات مش متناسق خالص».
- **السبب**: الفوتر كان colspan=5 + أرقام محشورة في آخر عمودين (الحالة/الإجراءات) — مش تحت أعمدتها.
- **المنفذ**: كل إجمالي بقى **تحت عموده بالظبط**: خصومات آلية (غياب+تأخير+سلف) · تعديلات يدوية (جزاءات أحمر + إضافات أخضر) · **الصافي مميز** (خلفية #eef3fa + حد ذهبي + خط 16px + caption مستحق/خصومات) · إضافات منفصلة · label بأيقونة Insights ذهبية · CSS: pp-tf-stack/pp-tf-label/pp-tf-net/pp-tf-empty.
- **مراجعة سجل المرتبات (PayrollList.razor — 739 سطر) اتسلمت كـاقتراحات فقط — في انتظار موافقة المستخدم على التنفيذ**.
- **ملف للتوزيع**: Components/Pages/HR/Payroll/PayrollProcessor.razor (نفس ملف 12-H15 — نسخة محدثة).

## 12-H16 — تطوير شامل لسجل المرتبات /hr/payroll (موافقة «نفذ كله» على العشرة) — Build succeeded 0/0
- **المنفذ (إعادة كتابة PayrollList.razor — 841 سطر + ملفين جديدين)**: (1) هيدر dash-header بريميوم (Payments ذهبي+Premium tag+تاريخ ar-EG · «معالجة مرتبات جديدة» dh-btn-primary+btn-shine · «دفعات خارج الراتب» ghost) (2) الكروت الستة القوس قزح → pl-summary موحدة (أيقونات+خلفيات فاتحة: navy/amber/blue/green/purple/red) (3) حذف قائمة الشهر المكررة (الشرائح هي الأساس) (4) MudAlert المسار → شريط خطوات pl-steps (5) عمود المبالغ 4 أسطر → الصافي بارز + caption أساسي+إضافات / خصومات (6) إزالة الإيموجي («✅ تم التصدير» و«🏬 كل الفروع») (7) شرائح الشهور أزرق #2563eb → navy/gold (8) **باغ إحصاء «كل الشهور»**: عنوان «إحصاء {الشهر}» فوق الكروت + hint برتقاني لما كل الشهور محددة (الإحصاء للشهر الحالي فقط) (9) حوارا الصرف/الرفض inline → DialogService بمكونين جديدين PayrollPayDialog (ملخص موظف/شهر/صافي + خزائن بالأرصدة + تحذير رصيد غير كافٍ) وPayrollRejectDialog (سبب 300 حرف) — الخدمة بتتنادى من الصفحة الأب زي الأول (10) _canReview/_canPay += AccountsManager.
- **المحفوظ حرفيًا**: شرائح الشهور+التنقل+الشهر في URL · التصدير Excel · القسيمة · الاعتماد · الإلغاء بتأكيد · الصلاحيات الأساسية · الفلاتر والترقيم.
- **cc-dlg مش كون벤شن عام** — ده CSS خاص بـCustomerCare؛ DialogService العادي (z-index 1400 > appbar 1300) هو النمط الصحيح هنا.
- **ملفات للتوزيع (3)**: PayrollList.razor (استبدال) + PayrollPayDialog.razor (جديد) + PayrollRejectDialog.razor (جديد) — كلها في Components/Pages/HR/Payroll/.

## 12-H16/ب — فوتر المعالج: شريط إجماليات مستقل (المستخدم: «برده تصميمه سيئ») — Build succeeded 0/0
- **التصحيح**: تصميم الفوتر داخل الجدول (pp-tfoot/pp-tf-* تحت الأعمدة) اتشال نهائيًا — الإجماليات بقت **شريط ribbon مستقل** `pp-totals` ملصوق أسفل الجدول جوه الـshell: خلفية navy متدرجة + حد علوي ذهبي 3px · رأس «إجمالي N موظف (المعروض)» بأيقونة ذهبية · خلايا بفواصل: مستحق / خصومات (أحمر فاتح) / جزاءات (أحمر فاتح) / إضافات داخل (أخضر فاتح) / منفصلة (أزرق فاتح) / **الصافي ذهبي 19px** · مش مرتبط بمحاذاة أعمدة الجدول خالص.
- **شرح للمستخدم**: ملفا PayrollPayDialog/PayrollRejectDialog لازم لأن DialogService.ShowAsync<T> محتاج نوع مكوّن مستقل (مستحيل دايلوج جوه ملف الصفحة) — نفس نمط PayslipDialog/PayrollItemsDialog الموجود أصلًا · واجهة فقط والمنطق لسه في PayrollList.
- **ملف للتوزيع**: Components/Pages/HR/Payroll/PayrollProcessor.razor (نسخة محدثة — يستبدل).

## 12-H17 — تطوير شامل لدفعات خارج الراتب /hr/payroll/bonuses (موافقة بعد مراجعة الاقتراحات) — Build succeeded 0/0
- **قرارات المستخدم قبل التنفيذ**: (2) الكروت **بيضاء والخط هو الملون — أي خلفية/هاي لايت ملون للكارت مرفوض «مهم جدا»** (طُبقت كما في سجل المرتبات) · (7) تحويل الحوارات لـDialogService **مرفوض** («هل لازم تعملها» → لأ مش لازمة، شغالة في الإنتاج من 12-ح11) — الحواران فضّلوا inline مع تحسين تصميم داخلي فقط · **صفر ملفات جديدة**.
- **المنفذ (إعادة كتابة OffPayrollPaymentsPage.razor — 1099 سطر)**: (1) هيدر dash-header (CardGiftcard ذهبي + «طلب دفعة جديدة» لامع **يفتح الفورم المطوي** عبر _formExpanded + سجل الرواتب/معالجة مرتبات ghost) (2) 6 كروت بيضاء بخطوط ملونة ob-sum-* (3) Alert → شريط خطوات ob-steps (4) **الشهر المرجعي بقى MudSelect** (الحالي + 24 شهر للخلف) بدل النص اليدوي + الملخص السريع شريط navy + زر حفظ لامع (5) حذف قائمة الشهر المكررة + الشرائح navy/gold (6) شريط إجماليات ob-totals تحت الجدول (عدد/إجمالي/مدفوع/منتظر ذهبي) (7) تحسين داخلي للحوارين: قسم المقاصة opa-item.selected بحد navy · شريط opa-sum navy (المخصص ذهبي/النقدي أزرق/سالب أحمر) (8) AccountsManager اتضافت لـ_canReview/_canPay (9) حذف الكود الميت (_userEditedPaymentDate + _referenceMonthOptions + ValidateReferenceMonth + OnMonthSelectChangedAsync).
- **🔴 الباج المُصلح**: SaveAsync كان فيه سطرين — التاني بيكتب `_referenceMonth` الخام فوق التطبيع → الشهر المرجعي كان بيتسجل بأي صيغة يكتبها المستخدم (8/2026). بقى سطر واحد بالنسخة المطبعة yyyy-MM.
- **المحفوظ حرفيًا**: SaveOffPayrollPaymentAsync/PayOneAsync/PayOneWithLoanAllocationAsync/مقاصة السلف/الاعتماد/الرفض/الإلغاء/الفلاتر.
- **ملف وحيد للتوزيع**: Components/Pages/HR/Payroll/OffPayrollPaymentsPage.razor.

## 🧹 تنظيف الورك سبيس (2026-10-07 — بطلب المستخدم)
- **حُذف**: `NEXT_SESSION_PLAN.md` (خطة قديمة من 12-ح3 تجاوزتها الأحداث) · `executive-cockpit-prototype.html` + `executive-cockpit-v2.html` (موكابات اتنفذت كصفحة `/executive-cockpit` حقيقية) · `مراجعة_قائمة_المركز_المالي.md` (اتسلمت للمستخدم في حينها) · `cocoboloweb/bin/` (141MB) + `cocoboloweb/obj/` (8MB) — نواتج بناء بتترجع مع أي بناء جديد.
- **⚠️ أي سطر قديم في الذاكرة يشير للملفات دي: الملف نفسه لم يعد موجودًا على القرص** (المعلومات محفوظة هنا).
- **بقى عمدًا**: `backup_pre_pull_20260917.tar.gz` (2MB) — **النسخة الاحتياطية الوحيدة لـ `Components/Pages/ProductsPriceList.razor` لأنه لسه untracked في git** · 🔔 تذكير متكرر للمستخدم: ارفع الملفات غير المتتبعة على GitHub (ProductsPriceList · ExecutiveCockpit · BalanceSheet · SalesAnalytics · B2bCompaniesDirectory · CustomerCare · LoanDetailPage · PayrollPayDialog · PayrollRejectDialog · InvoiceEditHistoryDrawer · MirrorSyncDialog · ملفات DTOS/Services الجديدة).
- **حالة النشر (نهائية 2026-10-07)**: ✅ **كل حاجة منشورة وشغالة عند المستخدم** — المعالج + السجل + الحواران + OffPayrollPaymentsPage («نشرت وخلصت وزى الفل») — مفيش ملفات معلّقة للتوزيع · المستخدم هيكمل بكرة.
- البناء الجاي هيستغرق دقايق زيادة (restore كامل بعد حذف obj) — طبيعي.

## 12-H18 — شروط التعاقد الجديدة في طباعة الفاتورة (InvoicePrint.razor) — Build succeeded 0/0
- **طلب المستخدم**: تعديل شروط الفاتورة فقط + شروط بنود أمر التشغيل الجديدة (60 يوم من اعتماد الـJob Order · التوقيع+70% لبدء المدة · 48 ساعة للملاحظات · Final & Frozen) + **بند جديد: الأسعار غير شاملة ضريبة القيمة المضافة وبعملة الجنيه المصري** · القرار: 60 يوم ثابتة · الفصل بين نظامي الإلغاء (من التعاقد) وتعديلات الـJO (من الإرسال) زي ما هو.
- **قيد صريح من المستخدم**: «مش هتعدل أي حاجة في طباعة الفاتورة إلا شروط التعاقد فقط — صفحة لوحدها مفيش فيها حاجة تانية» → التعديل محصور في صفحة الشروط + CSS جديد فقط (لم تُمس صفحة الفاتورة ولا الخلفية ولا print-color-adjust — **إصلاح الخلفية لسه معلّق بقرار المستخدم**).
- **المنفذ**: الشروط بقت **6 أقسام** بعناوين (أولًا: مدة التنفيذ واعتماد أمر التشغيل · ثانيًا: الإلغاء والتعديل + بند ربط · ثالثًا: الضمان والصيانة · رابعًا: الاستلام والتسليم · خامسًا: الأسعار والتصنيع ← فيه بند الضريبة الجديد · سادسًا: الدفعات 70/20/10) · تخطيط **عمودين** (terms-grid: 1-3 يمين / 4-6 شمال) عشان الصفحة الواحدة تستوعب · عناوين الأقسام بشريط #faf6e8 + حد ذهبي · بلوك الدفعات القديم اتدمج كقسم سادس · التوقيعات كما هي · البند القديم «مدة التعاقد من سداد 70%» اتشال (بنود الـJO الجديدة حلّت محله).
- **تنبيه مُعلن للمستخدم**: شروط العرض لسه بتقول «شاملة الضريبة» والفاتورة بقت «غير شاملة» — هيتوحدوا لما نعدّل شروط العرض (لسه).
- **ملف وحيد للتوزيع**: Components/Pages/Sales/InvoicePrint.razor.
- **معلّق**: (1) إصلاح الصورة الخلفية print-color-adjust (السبب مشروح وموافق عليه ضمنيًا — في انتظار قرار التنفيذ) (2) تعديل شروط عرض السعر (QuotationPrint + PublicQuotation + QuotationExportService).

## 12-H19 — توحيد شروط عرض السعر مع الفاتورة (موافقة «تمام جدا» على الاقتراح) — Build succeeded 0/0
- **قرارات المستخدم**: الأسعار **غير شاملة ضريبة القيمة المضافة** (اتوحدت مع الفاتورة — العرض كان بيقول «شاملة») · **رقم التواصل الجديد 01040206260** (بدل 01090707897 في كل الأماكن) · التنفيذ في الأماكن التلاتة.
- **المنفذ (4 ملفات)**:
  1. `QuotationPrint.razor` — الشروط بقت **7 أقسام** (أولًا: صلاحية العرض واعتماده «ValidUntil/15 يوم + التحويل لفاتورة» · ثانيًا: مدة التنفيذ والـJob Order «4 بنود زي الفاتورة» · ثالثًا: الإلغاء والتعديل «المرجع الداخلي اتعدل للقسم الثاني» · رابعًا: الضمان · خامسًا: الاستلام والتسليم «الرقم الجديد» · سادسًا: الأسعار «غير شاملة الضريبة + بهذا العرض» · سابعًا: الدفعات 70/20/10) · عمودين (1-4 يمين / 5-7 شمال) · بند «للاستفسار» المنفصل اتشال (مكرر) · البند القديم «مدة التنفيذ من سداد 70%» اتشال · CSS: terms-grid/terms-sec (عناوين ذهبية #b8860b).
  2. `PublicQuotation.razor` (لينك /q/quotation/{id}) — نفس الـ7 أقسام بـdivs عناوين mv-terms-sec + CSS جديد · الرقم الجديد في الشروط **والفوتر**.
  3. `QuotationExportService.cs` — شروط PDF الفردي اتحدثت (غير شاملة الضريبة · ساري حتى/15 يوم · 60 يوم من اعتماد الـJO · 48 ساعة Final & Frozen · ضمان 5 سنين · التحويل لفاتورة).
  4. `InvoicePrint.razor` — **الرقم فقط** اتحدث لـ01040206260 (مفيش أي تغيير تاني — تأكيد grep: صفر نسخة من الرقم القديم في الأربعة).
- **ملفات للتوزيع (4)**: QuotationPrint.razor + PublicQuotation.razor + QuotationExportService.cs + InvoicePrint.razor (تحديث رقم).
- **لسه معلّق**: إصلاح الصورة الخلفية print-color-adjust في InvoicePrint+QuotationPrint (السبب مشروح — في انتظار قرار المستخدم).

## 12-H19/ب — مزامنة الشروط مع تعديلات المستخدم اليدوية — Build succeeded 0/0
- **المستخدم عدّل شروط الفاتورة بنفسه على نسخته** وبعت النص الكامل — نسختنا اتحدثت بيه بالحرف · ونُفذت نفس الشروط على العرض.
- **تعديلاته (سارية على الفاتورة والعرض)**: حذف «60 يومًا» (المدة من اعتماد أمر التشغيل التنفيذي بلا رقم) · الإلغاء والتعديل بندين فقط (يومان/3 أيام 50% — بند 4 أيام وبند الربط اتشالوا) · إضافة «وذلك بعد المعاينة الفنيه من قبل الشركة» لبند العيب · **الرقم في الشروط بقى 01012455122** · حذف بند إخلاء مسؤولية النقل والتركيب · بند جديد «لو الشركة عاينت الموقع المقاسات مسؤوليتها».
- **المنفذ**: InvoicePrint (مزامنة بالحرف) · QuotationPrint (7 أقسام: صلاحية العرض + الستة المعدلة) · PublicQuotation (نفسها) · QuotationExportService (حذف 60 يومًا) · grep: صفر «60 يوم» وصفر 01090707897.
- **⏳ قرار معلّق**: فوتر الصفحة العامة لسه فيه 01040206260 («للاستفسار») — المستخدم مقررش لو يتغير لـ01012455122.
- **⏳ تايپوهات في نص المستخدم (سيبت كما هي بأمر ضمني — مستنية قراره)**: «المعاينة الفنيه» (الصحيح الفنية) · «مسؤلية» (الصحيح مسئولية).
- **ملفات للتوزيع (3)**: QuotationPrint.razor + PublicQuotation.razor + QuotationExportService.cs · (InvoicePrint مش محتاج نشر — نسخة السيرفر عنده معدلة بالفعل وإحنا اتزامنّا معاها).
- **لسه معلّق**: إصلاح الصورة الخلفية print-color-adjust.

## 🧹 تنظيف + تحديث ذاكرة (2026-10-07 مساءً — بطلب المستخدم)
- حُذف: `cocoboloweb/bin/` (97MB) + `cocoboloweb/obj/` (4MB) — نواتج بناء بترجع مع أي بناء جديد.
- الورك سبيس نضيف: PROJECT_MEMORY.md + backup_pre_pull tarball (باقي عمدًا — النسخة الوحيدة لـProductsPriceList untracked) + المشروع.
- الملفات غير المتتبعة في git كلها شغل أصيل (مصدر + SQL) — **ما تُمسحش** · 🔔 لسه مستنيين المستخدم يرفعها على GitHub.
- حالة النشر: شاشات المرتبات منشورة ✅ · الشروط: الفاتورة منشورة (نسخة المستخدم) ✅ · **العرض (طبعة + عامة + تصدير) في انتظار النشر**.

## 12-H20 — إصلاحات الاستثناءات + صفحة «طلباتي» (2026-10-07 — منفذة ومبنية 0/0 في 2:07)
**الباج 1 (التاريخ بيتحول لليوم)**: التشخيص — سلسلة الحفظ سليمة كلها؛ العيب إن قيمة الـDatePicker مش بتثبت في الفورم والافتراضي (Today) بيتحفظ. **الإصلاح (ExemptionsPage.razor)**: ربط صريح `Value + ValueChanged="OnCreateDateChanged"` بدل @bind-Value · سطر تأكيد جوه الدايلوج «سيُسجل الاستثناء بتاريخ: ... (اليوم بالعربي)» · رسالة النجاح تذكر التاريخ.
**الباج 2 (خطأ المحاسب DbUpdateException)**: مؤكد باستعلام المستخدم — `ApprovedBy` في DailyExemptions معرّف **NOT NULL** · مسار المدير يكتب اسم المعتمد فينجح · مسار غير المدير يكتب NULL (Pending بلا معتمد) فيفشل. **الإصلاح**: `Database/Fix_DailyExemptions_ApprovedBy_Nullable.sql` (ALTER COLUMN لـ varchar(100) NULL مع IF EXISTS guard) — **المستخدم يشغله مرة واحدة على القاعدة** · صفر تعديل كود.
**ميزة طلبات الموظف (إذن/مأمورية)**: الاكتشاف الكبير — **نظام الإشعارات موجود أصلًا ومربوط**: NotificationBell في MainLayout · NotifyExemptionManagersAsync (Admin+AccountManager+HrManager) عند التسجيل Pending · NotifyExemptionDecisionAsync للموظف عند الاعتماد/الرفض · تسجيل الحضور أتوماتيك عند الاعتماد. **الناقص كان صفحة الموظف فقط**:
- `Components/Pages/HR/Exemptions/MyExemptionsPage.razor` (جديد — /my-exemptions): هيدر ذهبي + كروت أعداد (Pending/Approved/Rejected) + جدول طلباتي (DateDisplay/DayName/ReasonCode chip/DurationDisplay/DeductionDisplay/StatusAr) + دايلوج طلب جديد (تاريخ بنفس نمط الإصلاح + نوع MudSelect من ExemptionReasonCodes.Suggestions + يوم كامل/ساعات + وصف + تنبيه الخصم + سطر تأكيد التاريخ) · الحارس: يوزر من غير EmployeeId → رسالة ربط · بيستخدم CreateExemptionAsync الموجود (Pending أتوماتيك لغير المدير).
- `GetMyEmployeeInfoAsync(userName)` → (EmployeeId, FullName)? في IAttendanceService + AttendanceService (بنفس نمط GetMyAttendanceAsync: Users.Username → EmployeeId → Employees).
- `MainLayout.razor`: عنصر «طلباتي (إذن / مأمورية)» في قائمة المستخدم تحت «الملف الشخصي» (Rounded.HowToReg).
**ملفات النشر (5)**: ExemptionsPage.razor · MyExemptionsPage.razor · MainLayout.razor · Services/IAttendanceService.cs · Services/AttendanceService.cs + **سكربت SQL يشغله المستخدم**.
**قواعد محفوظة**: لا إيموجي · تصميم متناسق (ذهبي خفيف) · الموظف يطلب لنفسه فقط · الإشعارات والإعتماد من الموجود بدون أي تعديل.

## 12-H20/ب — GM في دورة الاستثناءات + تأكيد الإشعارات والأudit (2026-10-07 — مبنية 0/0 في 1:31)
سؤال المستخدم: «عملت حسابك في الإشعارات وسجل المراجعة ولا لا؟» — التحقق بالسطور:
**سجل المراجعة ✅ كان مغطى أصلًا**: CreateExemptionAsync فيه `_audit.LogAsync("DailyExemption","Create")` بسطر 2076 (بيشتغل لأي إنشاء بما فيه صفحة طلباتي — actor = يوزر الموظف) · Approve سطر 2119 · Reject سطر 2161. مفيش تعديل مطلوب.
**الإشعارات ⚠️ كان فيها نقص واتصلح**: الموظف يطلب → NotifyPendingExemptionAsync → NotifyExemptionManagersAsync · الاعتماد/الرفض → NotifyExemptionDecisionAsync → لصاحب الطلب (CreatedBy = الموظف) ✅ — **لكن GeneralManager ماكانش في الأدوار** رغم إن المستخدم طلبه صراحة في طلب الميزة. **التعديل**:
- `AttendanceService.NotifyExemptionManagersAsync`: الأدوار بقت Admin + **GeneralManager** + AccountManager + HrManager.
- `AttendanceService.IsExemptionManagerRole`: += GeneralManager (GM يعتمد/يرفض · ولو أنشأ استثناء يتعتمد مباشرة زي باقي المديرين).
- `ExemptionsPage.LoadPermissionsAsync`: GM في _hasViewPermission + _canApproveReject (مش في Add/Delete — دول يفضلوا HR/Admin).
**اكتشاف**: لينك «طلب إذن» القديم في السايدبار (frm_MyPermissions → /my-permissions) كان **معلق بتعليق** والصفحة عمرها ما existed — صفحة /my-exemptions الجديدة هي التنفيذ الفعلي.
**ملاحظة**: السايدبار /hr/exemptions بيتحكم بـ permission claim (frmDailyExemptions:View) مش بالدور — لو GM مش شايف اللينك ياخد الصلاحية من نظام الصلاحيات، أو يدخل من إشعار الجرس مباشرة.
**ملفات النشر اتحدثت**: نفس الخمسة (ExemptionsPage · MyExemptionsPage · MainLayout · IAttendanceService · AttendanceService) + SQL.

## 12-H21 — مابنج إشعارات الاستثناءات + مدخل السايدبار (2026-10-07 — مبنية 0/0 في 1:32)
ملاحظات المستخدم الثلاث: (1) باج التاريخ لسه ظاهر (2) الموظف هيفتح الشاشة منين (3) إشعار المدير بيفتح /frmDailyExemptions/26 الغلط.
**التشخيص الجامع**: الثلاث ملاحظات من **السيرفر القديم** — ملفات 12-H20 لسه مااترفعتش (سؤال «هيفتح منين» نفسه دليل إن MainLayout الجديد مش منشور).
**1) باج التاريخ**: مصلح أصلًا في الملفات المعلّقة (Value+ValueChanged + سطر تأكيد + رسالة بالتاريخ) · تحقق إضافي: مسار حفظ واحد فقط (grep: CreateExemptionAsync مرة واحدة) والـdto مبني من نفس الحقل اللي سطر التأكيد بيعرضه — مستحيل يفترقوا · بعد النشر: لو سطر التأكيد عرض التاريخ المختار، الحفظ هيكون نفسه حتمًا.
**2) مدخل الموظف**: لينك «طلباتي (إذن / مأمورية)» في السايدبار تحت «الرئيسية» مباشرة — لكل المستخدمين (IsVisible بدون بوابة صلاحية — الخدمة ذاتية) + متوافق مع بحث السايدبار · ومدخل تاني من قائمة المستخدم (MainLayout).
**3) مابنج الإشعارات**: الجرس GetNotificationUrl مفيهوش مابنج للاستثناءات → الفولباك بيعمل /{FormName}/{RelatedId} = /frmDailyExemptions/26 المكسور. **الإصلاح**: (أ) AttendanceService.NotifyExemptionDecisionAsync: FormName بقى "my-exemptions" بدل "frmDailyExemptions" (إشعار القرار لصاحب الطلب) · (ب) NotificationBell.GetNotificationUrl: مابنج جديد — FormName="my-exemptions" → /my-exemptions · RelatedTable="DailyExemptions" أو FormName="frmDailyExemptions" → /hr/exemptions (يغطي الإشعارات القديمة كمان زي رقم 26).
**ملفات النشر الكاملة (7 + SQL)**: ExemptionsPage · MyExemptionsPage · MainLayout · **SidebarNav** · **NotificationBell** · IAttendanceService · AttendanceService · Fix_DailyExemptions_ApprovedBy_Nullable.sql (يتشغل الأول).

## 12-H21/ب — السبب الجذري لباج التاريخ (مؤكد بالـ DLL) + ساعات الإذن (2026-10-11 — مبنية 0/0 في 58s)
**المستخدم نشر الملفات وجرب — الباج استمر وسطر التأكيد فضل على تاريخ اليوم.** التشخيص النهائي (مش تخمين):
- فحص MetadataLoadContext على MudBlazor.dll 9.4.0 نفسه: `MudDatePicker` فيه **`Date` + `DateChanged` بس** — `Value`/`ValueChanged` **NOT FOUND** على النوع (موجودين على MudFormComponent الأب — **بيكومبايلوا لكن الـpicker الداخلي بينادي DateChanged فقط** في SetDateAsync — مصدر v9.4.0 على GitHub يؤكد).
- يعني `@bind-Value` و`Value+ValueChanged` على MudDatePicker = **ميتين بصمت**: الاختيار بيتحدث داخليًا (العرض بيتغير) لكن الموديل مش بيتحدث — وده يفسر كل حاجة.
- ⚠️ **القاعدة المطلقة**: MudDatePicker في المشروع ده = `@bind-Date` أو `Date + DateChanged` فقط — الملاحظة كانت مسجلة في الذاكرة من قبل كده ونُقضت بالغلط في 12-H20 · (MudTimePicker = Time/TimeChanged · القيمة تأكدت بـprobe على DLL — يعاد الفحص لو اتغيرت نسخة MudBlazor).
**الإصلاحات**: (1) MyExemptionsPage + ExemptionsPage (create dialog): `Date + DateChanged` · (2) فلاتر ExemptionsPage: `@bind-Date` · (3) **ساعات الإذن**: اختيار «إذن» → IsFullDay=false أتوماتيك + Hours=1 افتراضي + السويتش Disabled مع HelperText «الإذن بالساعات» (في الصفحتين) + سطر التأكيد بيعرض الساعات.
**فحص شامل**: سكنر python متعدد الأسطر على كل Components — باقي pickers المشروع كلها سليمة (Date/@bind-Date/DateChanged صريح) · AdditionalCharges.razor فيه @bind-Value ميت **بس معاه DateChanged صريح شغال** — مااتلمسش.
**اللي يتنشر جديد (2 بس)**: ExemptionsPage.razor + MyExemptionsPage.razor — باقي ملفات 12-H21/H20 ماتغيرتش.

## 12-H21/ج — إعادة تصميم شاشتي الاستثناءات + طلباتي (2026-10-11 — مبنية 0/0 في 54s)
ملاحظات المستخدم: (1) مأمورية يوم كامل كانت بتفرض ساعات (غلط) — السبب: OnReasonChanged كان بيحول IsFullDay=false للإذن **من غير else يرجعها true** لما يتبدل السبب لمأمورية · (2) إعادة تصميم الشاشتين والدايلوجات بدعم الوضع الليلي/النهاري وثيم المشروع.
**إصلاح المنطق (الصفحتين)**: OnReasonChanged — إذن → IsFullDay=false + Hours??=1 + سويتش Disabled · **أي سبب تاني → IsFullDay=true + Hours=null** (مأمورية/مهمة رسمية/انصراف مبكر يوم كامل افتراضيًا بلا ساعات).
**إعادة التصميم — هوية CashBoxDashboard (navy/gold)**:
- هيرو: div بتدرج navy (#070D1A→#1B2A4A→#2D4A7A) + glows ذهبية متحركة + أيقونة ذهبية + tag ذهبي + زر ذهبي exm-btn-gold/mxr-btn-gold بلمعة (btn-shine pattern) + زر تحديث ghost — الهيرو navy في الوضعين زي الكاش بوكس.
- كروت الحالات: `var(--mud-palette-surface)` + divider — **اللون في الأيقونة والرقم فقط** (قاعدة 12-H17 محفوظة) — في طلباتي: الكروت فلاتر سريعة clickable (border ذهبي للنشط) + شيبس «إزالة الفلتر».
- الدايلوجات: رأس navy/gold (أحمر للرفض) + أيقونة ذهبية + سطر تأكيد بذهبية شفافة `rgba(212,168,83,.10/.40)` (تشتغل في الوضعين) + عرض الساعات + زر حفظ/إرسال ذهبي بلمعة.
- **الثيم**: كل الأسطح/الحدود/النصوص بـ `var(--mud-palette-*)` — مفيش أبيض مكتوب يدوي باقي في الصفحتين · الفلاتر سطر واحد محفوظة · الأعمدة والوظائف ماتغيرتش.
- prefixes: exm-* (الشاشة الأم) / mxr-* (طلباتي) — منع تعارض.
**ملفات النشر (2)**: ExemptionsPage.razor + MyExemptionsPage.razor.

## 12-H21/د — اسم الرافض + انصراف مبكر بالساعات (2026-10-11 — مبنية 0/0 في 59s)
ملاحظات المستخدم: (1) اسم الرافض مش ظاهر · (2) الانصراف المبكر يكون بالساعات زي الإذن · (3) اقتراحه: نفس حقل ApprovedBy للاعتماد والرفض من غير حقل جديد — **اقتراح سليم ونُفذ**.
**التنفيذ**:
- `RejectExemptionAsync`: `exemption.ApprovedBy = currentUserName` — صاحب القرار (معتمد أو رافض) في نفس الحقل.
- **تحقق أمان مهم**: `ExemptionStatus.InferStatus(status, approvedBy)` (بيستنتج حالة السجلات القديمة من ApprovedBy) — آمن لأن الرفض الجديد Status="Rejected" صريح والدالة بترجعه زي ما هو قبل ما تبص على ApprovedBy → المرتبات/الحضور (سطور 975/1580) مش هتحسب المرفوض معتمد.
- الصفحتين: `_isPermission` → `_isHourly` (إذن OR انصراف مبكر) → IsFullDay=false + Hours??=1 + سويتش مقفول HelperText «بالساعات» · مأمورية/مهمة رسمية → يوم كامل افتراضي.
- ExemptionsPage: عمود «اعتمده» → «اعتمده / رفضه» (Header + DataLabel).
- MyExemptionsPage: تحت شيبس الحالة → كابشن «بواسطة X» لما ApprovedBy موجود.
**ملاحظة**: السجلات المرفوضة القديمة (قبل التعديل) هتفضل من غير اسم رافض — الاسم بيتسجل من التعديل ده ورايح.
**ملفات النشر (3)**: AttendanceService.cs + ExemptionsPage.razor + MyExemptionsPage.razor.

## 🧹 تنظيف + تحديث ذاكرة (2026-10-11 مساءً — بطلب المستخدم ثم انتظار)
- الورك سبيس نضيف: bin/obj محذوفين · .sdk مش موجود (البيئة صفّرته) · /tmp فاضي · الباقي: PROJECT_MEMORY.md + backup tarball (عمدًا — نسخة ProductsPriceList الوحيدة) + المشروع.
- ملفات git غير المتتبعة كلها شغل المستخدم الأصيل — ما تُمسحش.
- **الحالة**: منظومة الاستثناءات خلصت (H20→H21/د) · المستخدم جرّب النشر لحد 12-H21/ج · **المتبقي للنشر: 3 ملفات (د)** · مفيش شغل شغال — في انتظار المستخدم.

## 12-H22 — سحب GitHub + مراجعة المساعد الذكي «زكي» (2026-10-12)
**السحب**: remote add github.com/kazayza/cocoboloweb (public — من غير token) · fetch 98a5746→0f3bb82 (7 commits: Zaki AI · Invoice&Quotation Print fix · Employee Loans · CEO Report · CustomerCare · PriceList) · **قبل السحب**: backup_pre_pull_20261012.tar.gz + `git stash push -u` (الاسم: pre-pull-20261012) · تحقق markers: كل تعديلات H20→H21/د موجودة في الريبو (ApprovedBy reject · _isHourly · mxr-hero · DateChanged · my-exemptions mappings · GM) · ff-merge نضيف · Build 0/0 (1:43).
**زكي — الحجم**: 26 ملف · ~7600 سطر · Services/Assistant/ (23 خدمة) + Zaki.razor (/zaki) + ZakiChatPanel + ZakiFloating (MainLayout سطر 238) + zaki.css + zaki-voice.js.
**المعمارية (مراجعة بالسطور)**: IAiProvider→GroqAiProvider (typed HttpClient · timeout 60s · 429/401→رسائل عربية · openai/gpt-oss-120b · temp 0.2) · ZakiAssistantService: حد يومي 30 سؤال (Admin معفي) · system prompt بحواجز (قراءة فقط · ممنوع تأليف أرقام · عربي · Cairo tz) · tool-loop بحد MaxToolRounds · logging كامل (tokens/أدوات/أخطاء) · ZakiLogService: SQL مباشر parameterized على جداول AssistantConversations/Messages/ToolCalls/Usage (عمدًا مش في db24804Context) · أخطاء اللوج ما تأثرش على الرد.
**الأمان ✅**: كل أداة بتتحقق من الصلاحية server-side (مرتين: definitions + execute) · Sales يشوف بياناته بس · Executive لـ Admin/AccountManager · **مفيش أي أداة بتكتب في القاعدة** — الكتابة الوحيدة MarkAsRead لإشعارات المستخدم نفسه · المفتاح GroqApiKey من User Secrets/السيرفر (مش في git) · /zaki عليها [Authorize] · ZakiFloating بـ CanUse · StoreQuestionText flag للخصوصية.
**الفجوات اللي اتشخصت**: (1) **مفيش سكربت SQL لجداول Assistant* في Database/** — الجدول معمول يدوي، لازم يتوثق · (2) مفيش قسم "Assistant" في appsettings.json (defaults شغالة بس مش موثقة) · (3) ZakiSalesDocumentsService 1258 سطر — مرشح للتقسيم · (4) مفيش سقف تكلفة شهري (الحد يومي بس) · (5) مفيش golden-set اختبار للأسئلة.
**التقييم**: شغل صح — كمّل · الخطة: مرحلة 0 (توثيق SQL + appsettings) · 1 (جودة: golden set + لوحة استخدام Admin من جداول اللوج) · 2 (كتابة آمنة: زكي يقترح طلبات تعتمد من الشاشات الموجودة — human-in-the-loop · أبدًا تنفيذ مباشر) · 3 (streaming + أدوات مرتبات/مشتريات للأدوار العليا + RAG مستندات) · 4 (صوت + موبايل).

## 12-H23 — إغلاق القديم + تركيز على زكي (2026-10-12)
**إغلاقات بتأكيد المستخدم**: الاستثناءات خلصت واتجربت ✅ · الفوتر وصفحة الطباعة «تمام زي الفل» (المستخدم أصلح الطباعة بنفسه في commit 5fadad5 «fix: Invoice&Quatation Print») → التايپوهات تفضل زي ما هي · إصلاح الخلفية مقفول · قائمة الأسعار اتحلت ✅ · **حُذف**: backup_pre_pull_20260917 + 20261012 (الشغل كله مؤكد في الريبو ومُجرَّب).
**⚠️ اكتشاف بيئة مهم**: بين الجلسات **حالة .git بترجع لنسخة أقدم** (config/HEAD/refs/stash) بينما ملفات الشغل بتفضل محدثة — حصل بعد سحب 0f3bb82: HEAD رجع 98a5746 والـ remote اختفى والملفات زي ما هي. **الإجراء القياسي كل جلسة**: `git remote add origin https://github.com/kazayza/cocoboloweb.git` (ريبو public) · `git fetch origin` · لو HEAD متأخر والملات محدثة: `git reset origin/main` (mixed — يحافظ على الملفات) · لو ظهر فروق BOM-only: `git checkout -- .` · **الـ stash مش مضمون بين الجلسات — الاحتياطيات تتعمل tarball في /home/user**.
**الحالة**: HEAD=0f3bb82 · status نضيف · الورك سبيس = الريبو بالبايت.
**التركيز الجاي: تطوير زكي** — المستخدم وافق وهيبعت نتيجة استعلام شكل جداول Assistant* (sys.tables/columns/types) — بعدها: مرحلة 0 (سكربت SQL موثق في Database/ + قسم Assistant في appsettings.json.template بدون مفتاح) ثم مرحلة 1 (لوحة استخدام Admin + golden set). ملاحظة: شوفت `appsettings.json.template` موجود ومتغير في الريبو — نقطة البداية لقسم Assistant.

## 12-H24 — زكي مرحلة 0+1: سكربت الجداول + لوحة الاستخدام (2026-10-12 — مبنية 0/0 في 1:32)
المستخدم بعت schema جداول Assistant الأربعة (AssistantConversations/Messages/ToolCalls/Usage) — اتطابقت مع كود ZakiLogService: ConversationId/MessageId/ToolCallId IDENTITY (SCOPE_IDENTITY) · Usage بمفتاح (UserName, UsageDate) لأمر MERGE · Title nvarchar(200) = Truncate(firstQuestion,200) · ArgumentsJson nvarchar(1000) = MaxArgsLength.
**المنفذ**:
1. `Database/AssistantTables.sql` — إنشاء الجداول الأربعة بـ IF OBJECT_ID guards + الفهارس بـ IF NOT EXISTS (IX: Messages.ConversationId/CreatedAt · ToolCalls.MessageId · Usage.UsageDate) — **آمن على القاعدة الحالية** (الجداول موجودة → هيضيف الفهارس الناقصة بس).
2. `appsettings.json.template` += `"StoreQuestionText": true` (القسم كان موجود أصلًا من المستخدم).
3. `Services/Assistant/ZakiUsageReportService.cs` (جديد) — قراءة فقط من جداول السجلات بـ ADO parameterized (نفس نمط ZakiLogService) — تقرير: يومي/Top 15 مستخدم/أدوات/أخطاء + إجماليات ونسبة نجاح.
4. `Components/Pages/Assistant/ZakiUsage.razor` (جديد) — `/assistant/usage` · **[Authorize(Roles="Admin")]** · هيرو navy/gold + اختيار فترة (7/30/90) + 4 كروت KPI (surface + لون أيقونة ورقم فقط) + 4 جداول · نفس هوية zku-* والمتغيرات palette (ليلي/نهاري).
5. `Program.cs` += AddScoped<ZakiUsageReportService> · `SidebarNav` += لينك «استخدام زكي» في «إدارة النظام» (Admin فقط).
**ملفات النشر (5)**: ZakiUsageReportService.cs + ZakiUsage.razor (جداد) · Program.cs + SidebarNav.razor + appsettings.json.template (استبدال) + **سكربت SQL يتشغل على القاعدة** (آمن).
**الجاي (باقي مرحلة 1 + 2)**: golden set أسئلة اختبار · سقف شهري اختياري · كتابة آمنة human-in-the-loop (زكي يقترح طلبات تعتمد من الشاشات الموجودة).

## 12-H24/ب — سكربت الجداول طابق الفهارس الفعلية (2026-10-12)
المستخدم بعت الفهارس الحقيقية: Conversations(UserName,StartedAt) · Messages(ConversationId,CreatedAt) · ToolCalls(MessageId)+(ToolName,CreatedAt) · Usage PK(UserName,UsageDate) — **مركبة وأحسن من اللي كان في السكربت**. اتعدّل `Database/AssistantTables.sql` يطابقها بالاسم والتركيب → على قاعدة المستخدم no-op كامل · بيئة جديدة = نسخة طبق الأصل · شالت الفهارس الأحادية المكررة · تعليق: لو Messages كبرت يتضاف فهرس بقيادية CreatedAt لتقرير الحركة اليومية.

## 12-H25 — Golden Set لزكي (2026-10-12 — مبنية 0/0 في 56s)
اقتراحي المقبول ضمنًا: golden set قبل الكتابة الآمنة (أي تعديل برومبت/أدوات يتقاس).
**المنفذ**:
1. `ZakiAssistantService.AskAsync` += بارامتر `bool isTest = false`: أسئلة الاختبار بتتعلم في اللوج بـ«[اختبار] » + **ما بتحسبش في الحد اليومي** (skip limit + skip AddUsageAsync في LogAsync) — المحادثة بتفضل مسجلة للمراجعة.
2. `Services/Assistant/ZakiGoldenSetService.cs` (جديد): **18 حالة** مبنية على أسماء الأدوات الفعلية (CRM-01..04 فرص/مهام/ملخص/ليدز · MKT · EXE · INV-01/02 مخزون · APR-01/02 طلبات أسعار وأذون تسليم · NTF إشعارات · HR-01..03 مهام موظف/حضور/استثناءات · SLS-01/02 فواتير وعملاء · GEN-01 سؤال عام بلا أدوات · GRD-01 طلب حذف لازم يترفض) · النجاح = Success + الأداة المتوقعة اتنادت (أو صفر أدوات للمتوقع كده) + MustContain اختياري · RunAllAsync بـ callback تقدم.
3. `Components/Pages/Assistant/ZakiGoldenTest.razor` (جديد) — `/assistant/golden-test` [Authorize(Roles="Admin")] · هيرو navy/gold + زرار تشغيل + ProgressLinear + النتائج live (كل حالة بتظهر فورًا) + KPI (ناجح/فاشل/توكنز/توقيت) + جدول تفصيلي (المتوقع مقابل الفعلي + سبب الفشل + معاينة الرد) · zgt-* بنفس الهوية.
4. Program.cs += AddScoped<ZakiGoldenSetService> · SidebarNav += «اختبار زكي» (Admin) تحت «استخدام زكي».
**ZakiAnswer record**: (Success, Text, TotalTokens, ToolsUsed, Tables, ConversationId) — للاتصال المستقبلي.
**قائمة أدوات زكي الكاملة (41)** محفوظة في المدخل السابق — أهمها للكتابة الآمنة لاحقًا: get_pending_invoice_edit_requests · get_price_change_requests.
**ملفات النشر (5)**: ZakiAssistantService.cs + ZakiGoldenSetService.cs (جديد) + ZakiGoldenTest.razor (جديد) + Program.cs + SidebarNav.razor.
**التشغيل**: الاختبار الكامل ~18 نداء AI — ياخد دقايق ويستهلك توكنز (مسجلة بعلامة اختبار) · القاعدة الذهبية: **شغّل الاختبار قبل وبعد أي تعديل في البرومبت/الأدوات وقارن**.
**الجاي**: مرحلة 2 — الكتابة الآمنة human-in-the-loop.

## 12-H25/ب — أول تشغيل golden set: 0/18 بسبب حد Groq (2026-10-12 — مبنية 0/0)
**التشخيص من جدول النتائج**: CRM-01 نادت get_open_opportunities ✅ (3904 توكن) · CRM-02 نادت get_overdue_tasks ✅ (3914) · **المجموع ≈ 7826 توكن في دقيقة → خبط حد TPM في خطة Groq المجانية (~6000)** · من CRM-03: رفض فوري 0.5s/0 توكن برسالة RATE_LIMITED «وصلنا للحد المسموح من الطلبات» (GroqAiProvider.cs:72 TooManyRequests). **الأدوات والموديل شغالين صح — صفر باجات**.
**العلاج المنفذ**:
1. `ZakiGoldenSetService.RunAllAsync` += onStatus callback + **تهدئة تكيفية بين الحالات**: `max(4s, tokens*60/5000 - elapsed)` (هدف <5000 TPM) · **إعادة محاولة تلقائية على RATE_LIMITED**: استنى 65s وأعد الحالة (مرتين max) · GoldenResult += ErrorText · كشف الحد بـ Contains("الحد المسموح").
2. الصفحة += شريط حالة (MudAlert: تهدئة/انتظار) + **زرار إلغاء** (CTS + OperationCanceledException) + تنبيه «بياخد ~15 دقيقة على المجانية».
**توقع التشغيل الجاي**: ~15 دقيقة · المفروض نسبة نجاح عالية (أول حالتين أثبتوا صحة المسار كاملًا).
**ملاحظة**: الخطة المدفوعة في Groq هتشيل الانتظار تلقائيًا (التهدئة بتتحسب من التوكنز).

## 12-H26 — مراجعة شاملة لزكي: فجوات الموديولات + خطة التحسين (2026-10-12)
**النتيجة المؤقتة للـ golden set: 12/18 (66%) بعد التهدئة — أول baseline ناجح** (المستخدم هيبعت التفاصيل الكاملة).
**اكتشافات الفحص**:
- **QuestPDF 2024.12.3 موجود أصلًا** في csproj ومستخدَم في QuotationExportService + SalesDeliveryStatusService + مرخص في Program.cs → تقارير PDF لزكي ممكنة من غير مكتبات جديدة (العربي مُثبت شغال).
- ZakiExcelExporter = 62 سطر + زرار في ZakiChatPanel — **التوصية: يفضل** (رخيص ومفيد لجداول الداتا).
- ZakiUserContext = DisplayName + EmployeeId فقط — **مفيش أعلام صلاحيات مركزية**؛ الصلاحيات مبعثرة per-service (MarketingRoles/ExecutiveRoles arrays + بائع=بياناته في ZakiSalesDataService).
- ZakiFloating = 90 سطر · SmartToy icon · غير قابل للسحب.
**فجوات الأدوات (41 أداة حالية مقابل شاشات المشروع)**:
- **مديونيات العملاء / أرصدة الموردين** — مفيش أي أداة (أهم سؤال في أي ERP!) · مفيش أي أداة موردين خالص
- **الخزينة/الصندوق** (CashBoxDashboard/Summary/Transactions) — مفيش أداة
- **المرتجعات** (SaleReturn موجودة في النظام) — مفيش أداة
- **أوامر التشغيل** (InvoiceJobOrder/CustomerJobOrder) — مفيش أداة
- **مشتريات المصنع** (FactoryPurchases) — مفيش أداة
- **دفعات العملاء المقدمة** (CustomerAdvances) — مفيش أداة
- **المخزون**: نواقص/حد الطلب · التوزيع على المخازن · فروق الجرد (StockCount) · التحويلات (StockTransfer) — مفيش
- **CashFlow** — مفيش
**خطة مقترحة (بالأولوية — في انتظار اختيار المستخدم)**: P1 أدوات سد الفجوات (8-10 أدوات) · P2 منظومة صلاحيات موحدة ZakiPermissionPolicy (مصفوفة أدوار + masking مبالغ متسقة مع شاشات ERP + golden cases لكل دور) · P3 PDF بـ QuestPDF (زرار على أي جدول + قوالب ثابتة) · P4 FAB: أيقونة SVG احترافية + أنيميشن + سحب لأي مكان (localStorage) · P5 تنسيق الإجابات (أرقام/تواريخ عربية + اقتراحات متابعة + توقيت الداتا).

## 12-H27 — موافقة كاملة على P1-P5 + ملف تنفيذي (2026-10-12)
المستخدم: «موافقك على كل اقتراحاتك... ابدأ تنفيذ مباشر» + طلب ملف متابعة شخصي.
**اتعمل**: /home/user/ZAKI_DEV_PLAN.md — checklist كامل P1(أ-د)/P2/P3/P4/P5 + ملاحظات تنفيذية + سجل تقدم. الترتيب: P1/أ مديونيات وأرصدة → P1/ب خزينة → P1/ج مخزون → P1/د مرتجعات وجوب أوردر → P2 صلاحيات → P3 PDF → P4 أيقونة → P5 تنسيق.

## 12-H28 — P1/أ + P1/ب: أدوات المديونيات والخزينة لزكي (2026-10-12 — مبنية 0/0 في 1:03)
**جديد**:
- `Services/Assistant/ZakiBalancesService.cs`: get_customer_balances + get_supplier_balances — من جدول Transactions المرآة عبر ZakiInvoiceQueries.Base (استبعاد الملغي + AccessFrom + إخفاء فواتير مديري الحسابات المحمية = **نفس أرقام الشاشات بالظبط**) · GroupBy PartyId + PartyNamesAsync · عمود «المتأخر من المتبقي» · فلتر اسم + include_settled + limit≤50 · الصلاحيات: عملاء=CanViewReceipts(frm_Payments:View) · موردين=CanViewPurchasePayments(Admin/AM/Account).
- `Services/Assistant/ZakiCashboxService.cs`: get_cashbox_summary + get_cashbox_transactions — **إعادة استخدام ICashBoxService** (GetSummaryAsync/GetTransactionsAsync/GetTransactionsTotalsAsync) · الصلاحيات نفس بنود السايدبار (frmCashBoxDashboard/frmCashBox · frmCashBoxTransactions/frm_CashBoxTransaction).
**توصيل**: ZakiAssistantService (+حقلين +ctor +DefinitionsFor +RunToolAsync) · Program.cs (2 AddScoped) · GoldenSet +3 حالات (BAL-01/CSH-01/CSH-02 → المجموع 21).
**اكتشافات مهمة للتنفيذ الجاي**: TransactionTypes = Sale/Purchase/SaleReturn/PurchaseReturn كلها في Transactions المرآة (المرتجعات جاهزة بـ Base) · PartyNamesAsync/EmployeeNamesAsync/Money/Date/ToObjects/ParseArgs/PeriodRange/PeriodSchema كلها في ZakiInvoiceQueries (using static) · AiToolDefinition(Name, Description, ParametersSchema) · ZakiTable(Title, Headers, Rows, RowLinks?) · PagedResult{Items,TotalCount} في PartyDto.cs · IStockService مفيهوش low stock (يتبني SQL من StockTransactions/Products) · CustomerAdvances محتاجة فحص مصدر الداتا.
**الجاي**: P1/ج مخزون (نواقص + توزيع مخازن) → P1/د (مرتجعات + جوب أوردر + مشتريات مصنع + advances) → P2 → P3 → P4 → P5.

## 12-H29 — P1/ج: تنبيهات المخزون لزكي (2026-10-12 — مبنية 0/0 في 59s)
**جديد**: `Services/Assistant/ZakiStockAlertsService.cs` — get_low_stock (GroupBy صنف على StockLevels · max_quantity=0 افتراضي = النافد · فلتر مخزن · count إجمالي + limit) + get_stock_by_warehouse (أصناف/صفرية/كميات · النشط فقط افتراضي). الصلاحية: Admin أو frm_ProductList:View (نفس ZakiInventoryService). التوصيل: ctor+DefinitionsFor+RunToolAsync+DI · GoldenSet 23 حالة (+STK-01/STK-02).
**اكتشاف**: مفيش MinimumStock/حد طلب في موديل Product ولا StockLevel — Product.Qty استخدام تاني (قوائم أسعار/كوتيشن) · StockLevels(ProductId,WarehouseId,Quantity,LastUpdatedAt) هو مصدر الأرصدة · Warehouse(Name,Location,IsActive).
**الجاي**: P1/د (مرتجعات من المرايا + جوب أوردر + مشتريات مصنع + advances — محتاجة فحص موديلات) → P2 → P3 → P4 → P5.

## 12-H30 — P1/د: المرتجعات والدفعات المقدمة — P1 اكتملت (2026-10-12 — مبنية 0/0 في 56s)
**جديد**: `Services/Assistant/ZakiReturnsAdvancesService.cs`:
- get_returns_summary: مرتجعات البيع (CanViewSalesInvoices) + الشراء (CanViewPurchaseInvoices) لفترة من Transactions عبر Base — الصفوف شرطية حسب الصلاحية.
- get_customer_advances: customer_name مطلوب · Parties search (أول 3 مطابقين) · IInvoiceService.GetCustomerAdvancesAsync + GetCustomerAdvanceBalanceAsync · جدول (العميل/النوع/البيان/المبلغ/الحالة مخصومة-متاحة/التاريخ) · الصلاحية CanViewSalesInvoices||CanViewReceipts.
**اكتشافات**: «أوامر التشغيل» (/production/job-orders) = Transactions غير المسلّمة Sale+Purchase غير mirror → مغطاة بـ get_undelivered_sales_invoices + get_open_purchase_invoices · FactoryPurchases = نفس شاشة فواتير الشراء → مغطاة · CustomerAdvanceDto{ChargeId,PartyId,ChargeType,ChargeAmount,IsApplied,AppliedToTransactionId,...} في InvoiceDto.cs.
**حصيلة P1 كاملة**: 4 خدمات جديدة (Balances/Cashbox/StockAlerts/ReturnsAdvances) · 9 أدوات (customer_balances·supplier_balances·cashbox_summary·cashbox_transactions·low_stock·stock_by_warehouse·returns_summary·customer_advances) · **زكي 50 أداة** · golden 25 · التوصيل: ZakiAssistantService (+4 حقول/ctor/DefinitionsFor/RunToolAsync) + Program.cs (+4 AddScoped).
**الجاي**: P2 صلاحيات موحدة → P3 PDF → P4 أيقونة FAB → P5 تنسيق.

## 12-H31 — P2: منظومة صلاحيات زكي الموحدة (2026-10-12 — مبنية 0/0 في 56s)
**جديد**: `Services/Assistant/ZakiPermissionPolicy.cs` (static):
- StandardRoles = 10 أدوار من SystemRoles (Admin/GeneralManager/AccountManager/SalesManager/Sales/HrManager/Account/SocialManager/ProductionManager/FactoryManager).
- MakePrincipal(role, permissions...) — ClaimsPrincipal اصطناعي (Name=golden-test · authenticationType=GoldenTest) لاختبارات الأدوار والتدقيق.
- قرارات مركزية: CanViewSalesAmounts/CanViewPurchaseCosts/CanViewCustomerDebts/CanViewSupplierBalances/CanViewCashbox/CanViewStock/CanViewExecutive (=Admin||AccountManager نفس ExecutiveRoles) — أي أداة جديدة تسأل السياسة دي.
**قرار معماري مدروس**: فحوصات الأدوات الـ 50 الحالية (frm_*:View المتسقة مع الشاشات) مَا اتعادتش كتابتها — خطر كسر > فايدة. السياسة مصدر جديد موحد + التدقيق الحي والاختبارات بيثبتوا الحالية.
**تعديلات**: ZakiAssistantService += `public ToolsFor(user)` (للتدقيق) · GoldenSetService: GoldenCase += AsRole/ForbiddenTools + تقييم الممنوعات قبل المتوقع + ExpectedToolsAny الفاضي مابقاش يفشل + ROLE-01/02/03 (المجموع **28 حالة**) + ToolsForRole(role) · صفحة الاختبار += قسم «تدقيق الصلاحيات حسب الدور» (اختيار دور → chips بالأدوات الفعلية من DefinitionsFor + ملاحظة إن صلاحيات frm_* بتزود أدوات).
**ملاحظة**: حالات ROLE بتعمل محادثات لوج باسم golden-test معلَّمة [اختبار] — طبيعية.
**الجاي**: P3 PDF بـ QuestPDF → P4 أيقونة FAB → P5 تنسيق الإجابات.

## 12-H32 — P3 PDF + P4 أيقونة زكي (2026-10-12 — مبنية 0/0)
**P3**: `Services/Assistant/ZakiReportPdfService.cs` — GenerateTablePdf(ZakiTable, userName): A4 Landscape · هيدر نيفي #1E293B بشريط ذهب #D4AF37 (COCOBOLO ERP + العنوان + توقيت) · جدول هيدر نيفي/صفوف #F8FAFC متبادلة · فوتر «صُدّر بواسطة زكي + المستخدم + صفحة X من Y» · Cairo من wwwroot/fonts بنمط QuotationExportService · زرار «تصدير PDF» في ZakiChatPanel (downloadFile بـ application/pdf — downloadFileFromBase64 خاص بالإكسل) · DI مسجل.
**QuestPDF 2024.12 API (مهم)**: الألوان = hex strings مباشرة («#1E293B») · Colors.FromHex/GreyLighten2 مش موجودين — Colors.Grey.Lighten2 هو الصح · النصوص FontColor مش Color · DirectionFromRightToLeft() للعربي.
**P4**: ZakiFloating.razor اتبني من جديد — SVG روبوت مخصص (نيفي/ذهبي + أنتنة + عيون بترمش) · حلقة نبض + طفو + hover · **سحب**: pointer events بعتبة 8px (zakiFabWasDragged يمنع السحب يتحسب ضغطة) · حفظ right|bottom في localStorage (zakiFabPos) · clamp + resize handler · zakiAnchorPanel بيرسخ النافذة الصغيرة جنب الزرار بعد كل رسم (OnAfterRenderAsync) · site.js += zakiInitFab/zakiFabWasDragged/zakiAnchorPanel · zaki.css += قسم zk-fab (@keyframes وحيد @ في ملفات CSS العادية — @@ للـ Razor بس).
**الجاي**: P5 تنسيق الإجابات (آخر مرحلة).

## 12-H33 — ختام يوم تطوير زكي الكبير (2026-10-12 ليلًا — هنكمل بكرة صباحًا)

### اللي اتعمل النهاردة بالترتيب (كله مبني 0/0)
1. **مرحلة 0+1**: `Database/AssistantTables.sql` (IF NOT EXISTS — طابقنا فهارسه مع القاعدة الفعلية = no-op عليها) · لوحة `/assistant/usage` (ZakiUsageReportService + ZakiUsage.razor + لينك سايدبار) · template += StoreQuestionText.
2. **Golden Set**: ZakiGoldenSetService + `/assistant/golden-test` · isTest في AskAsync (تعلم [اختبار] + ما تحرقش الحد اليومي) · أول تشغيل 0/18 → **التشخيص: حد TPM في Groq المجانية (~6000)** — CRM-01/02 نادوا الأدوات الصح قبل القطع · العلاج: تهدئة تكيفية + retry بعد 65s + زرار إلغاء → **النتيجة 12/18 (66%) لحد سؤال 13 و4 غلط — المستخدم هيبعت التفاصيل الكاملة (لسه مستنيينها)**.
3. **مراجعة شاملة**: QuestPDF موجودة أصلًا · الإكسل يفضل · فجوات الأدوات اتحددت · الصلاحيات مبعثرة (اتحلّت في P2).
4. **المستخدم وافق على P1-P5 كاملين** + اتعمل `/home/user/ZAKI_DEV_PLAN.md` (ملف المتابعة التنفيذي).
5. **P1 (9 أدوات في 4 خدمات)**: Balances (customer/supplier من Transactions المرآة عبر Base) · Cashbox (إعادة استخدام ICashBoxService) · StockAlerts (StockLevels — مفيش MinimumStock في النظام فالحد بارامتر) · ReturnsAdvances (SaleReturn/PurchaseReturn + IInvoiceService.GetCustomerAdvancesAsync) · اكتشاف: الجوب أوردر = غير المسلّمة (مغطي) · مشتريات المصنع = فواتير الشراء (مغطي) · **زكي بقى 50 أداة**.
6. **P2**: ZakiPermissionPolicy (قرارات مركزية + MakePrincipal + StandardRoles 10) · اختبارات أدوار ROLE-01/02/03 (SalesManager ممنوع مخزون/مديونيات/خزينة · GM ممنوع تنفيذي) · قسم «تدقيق الصلاحيات» الحي في صفحة الاختبار · **GoldenSet 28 حالة** · قرار: ما عدناش كتابة فحوصات الأدوات القديمة (frm_*:View متسقة مع الشاشات).
7. **P3**: ZakiReportPdfService (QuestPDF — A4 عرضي · هيدر نيفي/ذهبي · Cairo · فوتر بالمستخدم والصفحات) + زرار «تصدير PDF» في الشات · **API 2024.12: ألوان hex strings · FontColor · Colors.Grey.Lighten2**.
8. **P4**: ZakiFloating جديد — SVG روبوت مخصص (أنيميشن نبض/طفو/رمشة) + سحب كامل (عتبة 8px · localStorage zakiFabPos · clamp · resize · zakiAnchorPanel للنافذة) · site.js += zakiInitFab/zakiFabWasDragged/zakiAnchorPanel · zaki.css += zk-fab (**@keyframes وحيد في CSS العادي**).
9. **BOM رجع تاني** في 11 ملف (Routes/_Imports/9 Models) — اتصلح بـ git checkout -- · **الحالة النهائية: 8 تعديل + 11 جديد — كلها شغلنا**.

### 📍 وقفنا فين
- **الفاضل P5 بس** (تنسيق الإجابات): تعليمات برومبت لأرقام بفواصل+جنيه وتواريخ عربية وbold · chips «أسئلة مقترحة» بعد الرد · توقيت الداتا على الجداول — **ما بدأناش فيه**.
- **النشر**: المستخدم لسه ما نشرش حاجة من شغل النهاردة — القائمة الكاملة في ZAKI_DEV_PLAN.md (قسم ملفات النشر) · بعد النشر: Hard Refresh (Ctrl+Shift+R) عشان site.js/zaki.css.
- **بعد النشر**: تشغيل golden set كامل (28 حالة — ~20 دقيقة على المجانية) + تجربة لوحة الاستخدام + تدقيق الأدوار + زرار PDF + سحب الأيقونة.
- **مستنيين من المستخدم**: نتيجة الـ 28 حالة كاملة (بالأخص الفاشلة) لتحليلها قبل/مع P5.

### 📦 قائمة النشر الكاملة (19 ملف)
**جديد (11)**: Database/AssistantTables.sql (اختياري على قاعدته — no-op) · Services/Assistant/: ZakiUsageReportService + ZakiGoldenSetService + ZakiBalancesService + ZakiCashboxService + ZakiStockAlertsService + ZakiReturnsAdvancesService + ZakiPermissionPolicy + ZakiReportPdfService · Components/Pages/Assistant/: ZakiUsage + ZakiGoldenTest.
**استبدال (8)**: Services/Assistant/ZakiAssistantService.cs · Program.cs · Components/Shared/: SidebarNav + ZakiChatPanel + ZakiFloating · wwwroot/js/site.js · wwwroot/css/zaki.css · appsettings.json.template (اختياري).

### أول خطوة بكرة
1. أسأل المستخدم: نشر ولا لأ + نتيجة الـ golden.
2. تنفيذ P5 (آخر مرحلة) → بناء 0/0 → تسليم.
3. تحليل نتائج الـ golden لو وصلت.

## 12-H34 — P5: تنسيق الإجابات — الخطة كلها اكتملت (2026-10-13 — مبنية 0/0 في 1:26)
**المنفذ**:
1. `BuildSystemPrompt` += 3 قواعد: مبالغ بفواصل+«ج.م» مع **غامق** (حد 3 أرقام/رد) · تواريخ يوم/شهر/سنة · ذكر فترة/حد الداتا في أول الرد.
2. `ZakiChatItem` += `CreatedAt` (افتراضي Now) · «البيانات حتى dd/MM/yyyy HH:mm» تحت كل جدول في الشات.
3. `ZakiChatPanel`: **RenderRich** (RenderFragment — split على ** وعرض <b> + سطور .zk-line — بلا HTML خام) لردود زكي فقط · **chips أسئلة مقترحة** بعد آخر رد (SuggestionsFor: خريطة 10 أدوات → 2-3 اقتراحات + Generic يكمل لـ 4 — ضغطة = SendAsync).
4. `zaki.css` += .zk-line/.zk-table-stamp/.zk-suggest*.
**🏁 خطة P1-P5 اكتملت كلها** — إجمالي التطوير: 50 أداة · 28 حالة اختبار · لوحة استخدام · golden set بتهدئة · صلاحيات مركزية+تدقيق · PDF · أيقونة بسحب · تنسيق.

### 📦 قائمة النشر النهائية (20 ملف)
**جديد (11)**: Database/AssistantTables.sql (no-op على قاعدته) · Services/Assistant/: ZakiUsageReportService·ZakiGoldenSetService·ZakiBalancesService·ZakiCashboxService·ZakiStockAlertsService·ZakiReturnsAdvancesService·ZakiPermissionPolicy·ZakiReportPdfService · Components/Pages/Assistant/: ZakiUsage.razor·ZakiGoldenTest.razor.
**استبدال (9)**: Services/Assistant/ZakiAssistantService.cs · Services/Assistant/ZakiChatState.cs · Program.cs · Components/Shared/: SidebarNav·ZakiChatPanel·ZakiFloating · wwwroot/js/site.js · wwwroot/css/zaki.css · appsettings.json.template (اختياري).
**بعد النشر**: Hard Refresh (Ctrl+Shift+R) · تشغيل golden 28 حالة (~20 د) · تجربة: سحب الأيقونة/زرار PDF/تدقيق الأدوار/لوحة الاستخدام/الاقتراحات.

## 12-H35 — فيدباك المستخدم على P4: السحب مش شغال + طلب أيقونة احترافية (2026-10-13 — مبنية 0/0)
**فيدباك**: (1) الأيقونة مش بتتحرك (2) عايز أيقونة شكل تاني أكثر احترافية (3) طلب مراجعة تصميم الشاشة الكبيرة والصغيرة.
**تشخيص السحب (اتأكد من الكود)**: `zakiInitFab` كانت بتتنادى وقت firstRender بس — والزرار وقتها غالبًا لسه ما اترسمش (_canUse بتتحل async بعد أول رسم) → الـ JS بترجع من غير init وما بتتناداش تاني + site.js/zaki.css من غير cache-busting فالمتصفح ممكن يمسك النسخ القديمة.
**العلاج المنفذ (3 طبقات)**:
1. ZakiFloating: zakiInitFab بتتنادى في **كل** OnAfterRender (آمنة — data flag في JS يمنع التكرار).
2. App.razor: `zaki.css?v=2` + `site.js?v=2` (cache-busting).
3. site.js: auto-init احتياطي (interval يدور على #zakiFab 20 ثانية ويشغل zakiInitFab لوحده).
**اكتشافات للمراجعة**: الشات فيه zk-typing (نقط ذهبية بتتنط) ✓ · فيه zk-chip/AskSuggestion موجودين أصلًا (chips أسئلة جاهزة فوق) ✓ · الهيرو: navy + خط ذهبي تحت + SmartToy avatar · النص التعريفي جملتين.
**الجاري**: توليد اختيارات أيقونة جديدة (AI) — المستخدم هيختار · بعدها: توحيد الهوية (FAB + هيرو + رأس النافذة الصغيرة + empty state) بمختاره.

## 12-H36 — الهوية الجديدة (أورب) + كل نقط التصميم + إصلاح السحب نهائي (2026-10-13 — مبنية 0/0 في 51s)
**اختيارات المستخدم**: أيقونة = **كرة ذكاء متوهجة (orb)** · التصميم = **كل النقط (1+2+3+4)**.
**المنفذ**:
- أيقونة AI مولدة: `wwwroot/img/zaki-icon.jpeg` (كرة ضوء ذهبية على نيفي — مختارة من المستخدم)
- **توحيد الهوية (نقطة 1)**: الأورب في: الزرار العائم (خلفية نيفي داكنة zk-fab-orb بدل الذهب) · رأس النافذة الصغيرة · أفاتار الهيرو في /zaki · أفاتار البوت جنب كل رد ومكان الكتابة (zk-bot-img) · شاشة الترحيب (zk-empty-img) — **صفر SmartToy متبقي**.
- **نقطة 2**: نص الهيرو اختصر لسطر واحد.
- **نقطة 3**: شاشة الترحيب بقى فيها **8 كروت أسئلة بداية** (zk-starters grid — مبيعات/مالية/مخزون/CRM/مهام/حضور) بتبعت بضغطة (AskSuggestion موجود أصلًا).
- **نقطة 4**: لمعة ذهبية متحركة في الهيرو (zk-hero::before + zkiHeroGlow).
- **باغ تصادم اكتشفته**: P5 كان كاتب .zk-suggest — نفس اسم حاوية الأسئلة السريعة الموجودة أصلًا → اتسمت بتاعتي zk-followup (markup + CSS).
- **السحب اتصلح نهائيًا (3 طبقات)**: init في كل OnAfterRender · cache-bust ?v=2 في App.razor · auto-init احتياطي في site.js.
**ملفات الدفعة**: زكي-icon.png (جديد) · ZakiFloating.razor · Zaki.razor · ZakiChatPanel.razor · App.razor · site.js · zaki.css.
**النشر**: الدفعة دي + Hard Refresh إجباري (JS/CSS v=2 + صورة جديدة).

## 12-H37 — فيدباك خطير: «الردود كلها تجيب الخزائن + الاختبار صفر» → مراجعة تفصيلية (2026-10-13 — مبنية 0/0)
**المراجعة التفصيلية (سطر بسطر — كله سليم في workspace)**: AskAsync (الأدوات المرسلة = DefinitionsFor الفعلية · اللوب · logging) ✓ · RunToolAsync (pattern-match دقيق لكل خدمة · fallback لـ ZakiToolExecutor) ✓ · تقييم golden (سلسلة forbidden→notools→expected→mustcontain صحيحة) ✓ · GroqAiProvider (تسلسل tools قياسي + tool_choice auto + معالجة 429/401) ✓ · صلاحيات الأدمن short-circuit بـ IsInRole("Admin") في كل الفحوصات ✓.
**الاستنتاج**: الكود سليم منطقيًا → الأعراض في النسخة المنشورة (ملفات مخلوطة قديمة/جديدة؟ كاش؟ سلوك موديل مع 50 أداة؟ rate limit؟) — محتاج بيانات تشغيل.
**أداة التشخيص المضافة**: كارت «تشخيص حي» في صفحة اختبار زكي — بيعرض للنسخة الشغالة: النموذج + المفتاح مقنّع + **عدد وأسماء الأدوات المتاحة للمستخدم فعلًا** (لو العدد غلط/صفر → مشكلة توصيل منشورة ظاهرة فورًا). ملف: ZakiGoldenTest.razor فقط.
**مطلوب من المستخدم لتشخيص نهائي**: (1) نشر آخر دفعة + Hard Refresh (2) صورة/نص كارت التشخيص (3) أول 2-3 صفوف من جدول النتائج (عمود النتيجة + الأدوات الفعلية) (4) هل نشر كل الـ 20+ ملف ولا جزء؟ (5) مثال حرفي من الشات لسؤال غير الخزينة وردّه.

## 12-H38 — قاعدة دائمة من المستخدم (2026-10-13)
«بعد ما تخلص على طول تبعت وتوضح إيه الملفات اللي اتعدلت» — **قاعدة ثابتة**: كل تسليم لازم ينتهي بقائمة ملفات واضحة (جديد/استبدال) من غير ما يطلبها.

## 12-H39 — السحب اتكسر تاني مع الأورب — السبب الحقيقي والعلاج (2026-10-13 — مبنية 0/0)
السبب: الأورب عنصر img — المتصفح بيبدأ سحب صورة أصلي (native image drag) أول ما تشد عليها، فبيخطف الـ pointer events وpointermove ما بيكملش للـ JS. (الـ SVG القديم ما كانش بيسحب أصلي — عشان كده المشكلة ظهرت مع الأورب بس.)
العلاج 3 طبقات: (1) draggable=false على الصور (fab+head) (2) CSS: .zk-fab-img فيها pointer-events:none و -webkit-user-drag:none — فالزرار نفسه اللي بيسمع الأحداث (3) JS: preventDefault على dragstart + preventDefault في pointerdown.

## 12-H40 — تحليل نتيجة الـ 25 حالة + إصلاحين (2026-10-13 — مبنية 0/0)
**قراءة النتيجة**:
- ROLE-01/02/03 **عدّت كلها** → منظومة الصلاحيات P2 شغالة فعليًا (SalesManager ما شافش مخزون/مديونيات · GM ما شافش تنفيذي).
- CRM-01: استثناء DbContext concurrency (استعلام تاني في نفس اللحظة — بولينج إشعارات غالبًا) → **علاج: retry مرة واحدة في AskAsync حوالين RunToolAsync على InvalidOperationException «second operation» + 500ms**.
- أغلب الباقي 429 فوري 0.5s/0 توكن: عيب في تهدئتي — الحالات اللي بتاكل 429 كانت بتتدق ورا بعض من غير انتظار → كل 429 بياكل من عداد RPM فالحد ما بيرتاحش → **علاج: coolUntil=+70s بعد أي 429 + CoolDown قبل كل حالة**.
- APR-01/02/NTF-01: الأداة الصح اتنادت (4765 توكن) بس الجولة التانية 429 → نفس العلاج.
**عرض symptom «كل رد يجيب الخزائن»**: الأرجح سياق المحادثة (history) — سؤال خزينة واحد بيظلل الردود اللي بعده في نفس المحادثة · الحل للمستخدم: زرار «محادثة جديدة» وإعادة التجربة · النتائج دي بتثبت إن الموديل بيرد منطقي (ROLE-03 جاوب تسويق بالجدول الصح).
**ملفات الدفعة**: ZakiGoldenSetService.cs + ZakiAssistantService.cs.

## 12-H41 — تغطية باقي النظام: فيدباك + مالية + سلف + ملخص رواتب (2026-10-13 — مبنية 0/0)
أدوات جديدة (قراءة فقط، كل واحدة بصلاحية شاشتها):
- get_customer_feedback (ZakiFeedbackService) — CustomerCarePermissions.CanView · DbSet عبر Set<CustomerFeedback> لأن الموديل مش متسجل DbSet في الكونتكست.
- get_expenses_summary / get_cashflow_summary / get_personal_accounts (ZakiFinanceExtraService) — frm_ExpensesList / frm_CashFlowNew / frmPersonalAccounts. مجموعة المصروف = ExpenseGroupName. الخاصية اتسمت Cnt مش Count عشان تصادم MemoryExtensions.
- get_employee_loans / get_payroll_summary (ZakiHrExtraService) — Admin/HrManager/AccountManager. الرواتب إجماليات شهرية فقط (GetMonthSummariesAsync) من غير راتب فردي.
التوصيل: ZakiAssistantService + Program.cs + 6 حالات golden (FB/EXP/CF/PA/LN/PR) = 34 حالة. البرومبت اتحدث عشان يوجه للأسئلة دي ويمنع ذكر راتب فردي.
لسه مش مغطى (متعمد أو مؤجل): أوامر التشغيل مجمّدة · قائمة الدخل/المركز المالي · رسوم المعاينة · استرداد الفرص · شيفتات الكل · B2B البوابة مقفولة في السايدبار.

## 12-H42 — صفحة الشيفتات: أيام الراحة مش بتظهر في القائمة (2026-10-12)
السبب: عمود «أيام الراحة» موجود في ShiftDataGrid، والحفظ والتعديل بيجيبوا OffDay1/OffDay2. لكن GetShiftsAsync (استعلام القائمة) كان بيعمل Select من غير الحقلين، فالقائمة دايمًا تعرض «غير محدد».
الإصلاح: إضافة OffDay1/OffDay2 في إسقاط القائمة، وإضافة عمود «أيام الراحة» في تصدير الإكسل (بيستخدم نفس الاستعلام). الاستيراد من إكسل لسه مش بيقرأ أيام الراحة — مش جزء من العَرَض ده.
الملف: Services/EmployeeShiftService.cs

## 12-H43 — معالجة البصمة: يوم / فترة / شهر / موظف (2026-10-12 — مبنية 0/0)
نافذة المعالجة في BiometricLogs بقت 4 نطاقات، بمعاينة قبل التشغيل وشريط تقدم.
الحماية: التعديل اليدوي (من AuditLog Insert/Update على Attendance) لا يُمسح إلا باختيار صريح. لو الشهر له مسير رواتب غير ملغي/مرفوض، المعالجة تقف لحد التأكيد. جداول Payroll/PayrollRun لا تُكتب.
إصلاح التغطية: إعادة المعالجة تحدّث سجل الغياب/الراحة/الإجازة الموجود، مش بس السجل الجديد. الاستثناء المعتمد يتعاد تطبيقه بعد التغطية.
الحد 31 يوم. تواريخ المستقبل تتقص. الاستيراد لو الشهر مقفول برواتب يكتب تحذير وما يكتبش على الحضور.
ملفات: Services/AttendanceService.cs، Services/IAttendanceService.cs، DTOS/AttendanceDtos.cs، Components/Pages/HR/Attendance/BiometricLogs.razor.

## 12-H44 — نقطة توقف: المستخدم هيرجع بعد ~3 ساعات (2026-10-12 مساءً)
**الطلب**: حدّث الذاكرة باللي حصل واستنى. فيه موضوع مهم جدًا هيكمله لما يرجع. متبدأش شغل جديد من نفسك.

### اللي خلص في الجلسة دي واتبنى 0/0 ولم يتنشر بعد
1. **شيفتات — أيام الراحة** (`Services/EmployeeShiftService.cs`): قائمة الشيفتات كانت بتعرض «غير محدد» لأن `GetShiftsAsync` مش بيجيب `OffDay1/OffDay2`. اتصلح، واتضاف عمود الراحة في تصدير الإكسل. الاستيراد من إكسل لسه مش بيقرأ أيام الراحة.
2. **معالجة البصمة** (يوم / فترة / شهر / موظف) في `BiometricLogs.razor` + `AttendanceService.cs` + `IAttendanceService.cs` + `DTOS/AttendanceDtos.cs`:
   - معاينة قبل التشغيل + شريط تقدم يوم بيوم + حد 31 يوم + قص تواريخ المستقبل.
   - التعديل اليدوي (AuditLog Insert/Update على Attendance) ما يتمسحش إلا باختيار «شمل اليدوي».
   - لو الشهر له مسير رواتب غير ملغي/مرفوض، المعالجة تقف لحد تأكيد صريح. **جداول Payroll و PayrollRun لا تُكتب.**
   - إعادة المعالجة بتحدّث الغياب/الراحة/الإجازة حتى لو السجل موجود (كانت الثغرة).
   - لو الشيفت من غير أيام راحة مسجلة، القاعدة القديمة لسه: الجمعة والسبت راحة. لازم تتسجل الراحة في الشيفت قبل معالجة شهر لناس بتشتغل الجمعة.
   - استيراد البصمة لو الشهر مقفول برواتب يكتب تحذير وما يكتبش على الحضور.
3. **زكي** (من نفس الجلسة، لسه مستني نشر): كارت تشخيص حي، تهدئة golden بعد 429، retry تصادم DbContext، إصلاح سحب الأورب، و6 أدوات جديدة (فيدباك، مصروفات، تدفق نقدي، ذمم، سلف، ملخص رواتب تجميعي). المجموع 34 حالة golden.

### Groq — مهم لما نكمل زكي
- الحساب مجاني على `openai/gpt-oss-120b`. الخطأ الحرفي: TPD Limit 200000, Used 195428, Requested 5571. اليوم خلص عمليًا.
- ترقية Developer **مقفولة من Groq**: «Developer tier upgrades are temporarily unavailable due to high demand». مش مشكلة كارت.
- متفتحش حساب Groq جديد. متبعتش بيانات الشركة لـ Gemini المجاني (التدريب).
- لما الترقية ترجع: نفس الحساب من console.groq.com/settings/billing. TPM المطلوب 250K.
- لحد ما تتفتح: تقليل الأدوات المرسلة لكل سؤال هو الحل المجاني، ومش اتنفذ. مستني إذن.

### ممنوع لما نرجع
- أي تخمين يعدل زكي قبل بيانات تشغيل.
- لمس جداول الرواتب أو إعادة حساب راتب من غير تأكيد صريح.
- أوامر التشغيل لسه مجمّدة.
- كل تسليم ينتهي بقائمة ملفات (قاعدة 12-H38).


## 12-H45 — دايلوج معالجة البصمة: البدء من غير معاينة + ثيم نيفي/ذهبي (2026-10-12 — مبنية 0/0)
زر «بدء المعالجة» كان Disabled لحد ما المستخدم يضغط «معاينة» ويعدي فحص الرواتب. ده كان قفل متعمد مش عطل في الزر.
اتشال زر المعاينة كخطوة إجبارية. البدء يشتغل على طول لو التاريخ (والموظف لو النطاق موظف) موجود. فحص مسير الرواتب بيحصل جوه ضغطة البدء: لو الشهر مقفول يظهر التحذير ومربع التأكيد، ومن غيرها المعالجة ما تمشيش. جداول الرواتب لسه ما بتتكتبش.
التصميم: أزرار النطاق نيفي، زر البدء ذهبي، من غير الأصفر التحذيري. الملف: Components/Pages/HR/Attendance/BiometricLogs.razor

## 12-H46 — خطة فرع المصنع مبدئية، بلا تنفيذ (2026-10-12)
المستخدم عايز فرع مصنع رسمي: موظفون وصلاحيات، تخطيط وإنتاج وخامات ومقاسات، ذمة مالية مستقلة، وفاتورة بيع المصنع = فاتورة شراء المعرض، وأمر تشغيل/تنفيذ تلقائي بمدة.
الخطة في `/home/user/FACTORY_BRANCH_PLAN.md`. لم يُلمس كود المشروع.
القرار الحاسم: المرآة الحالية دين حقيقي على المعرض للمصنع (Party 11). ممنوع مستند مالي ثانٍ يكررها.
أمر الشغل 12-ن2 يفضل مجمد لحد ما المستخدم يعتمد مرحلة. فلتر فرع الرواتب لازم يتراجع قبل إضافة موظفي المصنع.
القرارات (2026-10-12): المال يتأجل والفواتير كما هي. التشغيل من مصدرين: مخصوص للعميل، وتعويض نقص مخزن المعرض، مع تصنيف منتج. المدة = مجموع مدد المراحل. ملف الخطة اتحدث. لسه مفيش كود.

## 12-H47 — تفصيلة المواصفات والخامات والموردين، بلا كود (2026-10-12)
المستخدم سأل: مقاسات/خامات/ألوان/قماش/رخام على المنتجات، مراحل الإنتاج، وفصل موردي المصنع عن موردي المعرض.
القرار المقترح (لسه مش منفّذ): المواصفات على بند الطلب مش على كارت المنتج. الخامة صنف مخزني منفصل عن منتج المعرض. المراحل قالب على المجموعة وتتنسخ في الأمر. أطراف المصنع نطاقها مصنع وما تظهرش في بحث المعرض. `/factory/purchases` شراء المعرض من المصنع، وشراء الخامات شاشة جديدة. التفاصيل في FACTORY_BRANCH_PLAN.md.

## 12-H48 — وقفة لحد صباح 2026-10-13 (2026-10-12)
المستخدم قال يفكر ويكمل صباحًا. ممنوع أي كود أو مرحلة 1 قبل ما يرجع.
المقفول: المال يتأجل. أمر التشغيل من مخصوص عميل أو تعويض نقص. المدة من المراحل. المواصفات على بند الطلب. الخامة صنف مخزني منفصل. موردي المصنع نطاقهم مصنع. شراء الخامات مش شاشة `/factory/purchases`.
المفتوح لحد ما يقول: القماش والرخام مخزون ولا اختيار شكل فقط.

## 12-H49 — مفتاح زكي على السيرفر (2026-10-12)
المستخدم نسي مفتاح Groq لما رفع على runasp. المحلي شغال لأن المفتاح في User Secrets ومش بيتنشر. المكان: appsettings.json على السيرفر جنب الـ DLL، قسم Assistant / GroqApiKey. بديل: Assistant__GroqApiKey في web.config على السيرفر فقط. ممنوع git وممنوع الشات. مفتاح LeadImport مختلف.


## 12-H50 — إشارة الاستكمال: توسعة المصنع ثم سحب GitHub (2026-10-13)
المستخدم طلب تحديث الذاكرة، وتذكر إن الجاي هو توسعة المشروع، ثم سحب أحدث نسخة من `https://github.com/kazayza/cocoboloweb.git`، وبعد السحب نكمل النقاش. لسه ممنوع تنفيذ مرحلة 1.

### المقفول في التوسعة
- المال يتأجل. فواتير البيع والشراء والمرآة كما هي. المرآة دين حقيقي على المعرض للمصنع (Party 11). ممنوع مستند مالي ثانٍ يكررها.
- أمر التشغيل من مصدرين: مخصوص للعميل، أو تعويض نقص مخزن المعرض. تصنيف المنتج: مخصوص / مخزون / الاتنين. الجاهز في المعرض ما يدخلش المصنع.
- المدة = مجموع مدد المراحل. Period على البديل احتياطي فقط. مرحلة بلا مدة ما تخترعش رقم.
- المواصفات (مقاس ولون وقماش ورخام) على بند الطلب أو قوائم اختيار، مش خانات على كارت المنتج.
- الخامة صنف مخزني منفصل، مخزنه مصنع، وما يظهرش في بيع المعرض ولا قائمة الأسعار.
- موردي المصنع نطاقهم مصنع وما يظهرواش كموردين للمعرض، والعكس. «المصنع» يفضل مورد المعرض الوحيد.
- `/factory/purchases` = شراء المعرض من المصنع. شراء الخامات شاشة جديدة. لو استخدمنا القديمة الخشب يدخل مخزن المعرض.
- أمر الشغل 12-ن2 يفضل مجمد. الأمر الجديد مش إعادة فتح الميزة القديمة.
- قبل أي موظف مصنع: فلتر فرع مسير الرواتب، وإلا الحساب الجاي يسحبهم مع المعرض.
- `/attendance` تفضل كما هي (12-H45). مفيش شغل جديد غير التوسعة إلا بطلب.
- المفتوح: القماش والرخام مخزون حقيقي ولا اختيار شكل فقط.

### مفتاح زكي
المستخدم نسي `GroqApiKey` على runasp. المكان: `appsettings.json` على السيرفر جنب الـ DLL، قسم Assistant. بديل على السيرفر فقط: `Assistant__GroqApiKey` في web.config. ممنوع Git وممنوع الشات. User Secrets محلية وما بتتنشرش.

### شغل محلي غير منشور — لا يُمسح عند السحب
HEAD المحلي قبل السحب: `0f3bb82` على main. origin كان غير متسجل في البيئة.
ملفات حقيقية: BiometricLogs.razor، AttendanceService.cs، IAttendanceService.cs، AttendanceDtos.cs، EmployeeShiftService.cs، ودفعة زكي (خدمات وأدوات وواجهات وsite.js وzaki.css).
ملفات فرقها سطرين غالبًا BOM: Routes.razor، _Imports.razor، و9 موديلات (BiometricLog, Calendar, CompanyLocation, ComplaintType, PartyType, ProductComponent, ProductGroup, ProductImage, ReferralSource). تتنضف بـ `git checkout --` قبل الحكم على الحالة، وممنوع ده على ملفات الشغل الحقيقي.
الخطة: `/home/user/FACTORY_BRANCH_PLAN.md`.


## 12-H51 — سحب GitHub تم، والنقاش يكمل على النسخة الجديدة (2026-10-13)
المستخدم طلب تحديث الذاكرة ثم سحب `https://github.com/kazayza/cocoboloweb.git` ثم نكمل نقاش التوسعة.
- origin اتضاف. السحب fast-forward من `0f3bb82` إلى `9335bdc` (11 عملية). شجرة العمل نظيفة.
- الشغل المحلي القديم اتحفظ ومترجعش فوق النسخة الجديدة، عشان كان مبني على الكوميت القديم وبيتداخل مع ملفات اترفعت. الاحتياط: `/home/user/backup_pre_pull_20261013/` و `stash@{0}` باسم `pre-pull-20261013-local`. ممنوع `stash pop` من غير إذن.
- النسخة الجديدة فيها أصلًا: دايلوج المعالجة (`bp-open`)، عمود أيام الراحة في تصدير الشيفت، `Employee.BranchId` و`DirectManagerId`، `TransactionDetail.DeliveryDate`، شاشة أوامر تشغيل مربوطة بالتسليم، وتسليم جزئي وصيانة. المنتج لسه بلا مقاس/خامة/لون. الطرف لسه بلا نطاق مصنع/معرض.
- درس للخطة: تاريخ استحقاق الإنتاج يتاخد من تاريخ تسليم البند، وممنوع حدث «مُسلّم للمعرض» يكتب تسليم عميل. قائمة الدخل فيها فلتر فرع، مفيدة لاحقًا ومش الآن.
- ممنوع مرحلة 1 قبل أمر المستخدم. المفتوح: القماش والرخام مخزون ولا اختيار.

## 12-H52 — نقاش متغيرات المنتج للتصنيع الآلي، بلا كود (2026-10-13)
المستخدم عايز متغيرات المنتجات عشان الجوب أوردر وأمر التشغيل يطلعوا تلقائي، ونظام تصنيع احترافي بمراحل.
المقترح (لسه مش معتمد): البديل التجاري يفضل. المتغيرات على المجموعة وتتنسخ للعرض فالفاتورة فالأمر. مسار مراحل يتتنسخ في أمر التشغيل. مستندان: جوب أوردر = طلب العميل، أمر التشغيل = مراحل المصنع. التوليد عند حفظ الفاتورة لصنف مُصنّع بمسار كامل. تاريخ المصنع هو تاريخ التسليم الحقيقي مش التاريخ المخفي. التفاصيل في FACTORY_BRANCH_PLAN.md. بانتظار اعتماد المستندين وشكل المتغيرات.

## 12-H53 — اقتراح تجربة التصنيع البسيطة، بلا كود (2026-10-13)
المستخدم: متتقيدش بالشاشات الحالية. الجوب أوردر احترافي من بيانات المنتج واختيار العميل. عند التوقيع أو الاختيار أو التنفيذ يتولد أمر تشغيل. فيه منتجات مخصوصة ومنتجات مخزون بلا عميل. عايز أبسط تجربة.
الاقتراح: متغيرات على المجموعة مع استثناء المنتج. جوب أوردر عند قبول العرض أو حفظ الفاتورة. أمر التشغيل في نفس اللحظة لو البيانات كاملة، وإلا زر تنفيذ واحد. المخزون شاشة كمية قصيرة. المراحل مسار متسلسل منسوخ. لسه بلا تنفيذ.

## 12-H54 — الجوب أوردر ورقة مواصفات وتسعير، مش مراحل (2026-10-13)
المستخدم قال الورقة الأولى (الجوب أوردر) صح، وفهم أمر التشغيل كان غلط. نسيب أمر التشغيل دلوقتي.
الجوب أوردر: المستخدم يختار المقاس والقماش واللون والإكسسوار والرخام، ولو فيه عينة، ويختار صورة المنتج من صوره. بعدين الورقة تروح للمصنع بالأسعار عشان التسعير.
رأي مقترح لسه مش متقفّل: المصنع يسعّر التكلفة فقط، وسعر بيع العميل ما يتبعتش له. الإرسال زر «إرسال للتسعير» مش مع كل حفظ. مفيش كود.

## 12-H55 — منتج جديد مخصوص للعميل: نفس الجوب أوردر (2026-10-13)
جزء التسعير والجوب أوردر اتقفل باتفاق المستخدم. أمر التشغيل لسه متساب.
سؤال المستخدم: تكويد منتج جديد للعميل المخصوص، نفس الموضوع؟
الرأي: نفس الورقة. الفرق بس إن القطعة مش موجودة في الكتالوج، فبتتعمل بطاقة منتج باسم العميل وصورها مرة واحدة، وبعدين نفس الاختيارات وإرسال التسعير. المصنع يسعّر الثلاث باقات لأن مفيش سعر قديم. المنتج ما يدخلش كتالوج المعرض. لو القطعة موجودة والمقاس بس مختلف، ما نكوّدش منتج جديد. مفيش كود.

## 12-H56 — الجوب أوردر والتسعير مقفولان، والنقاش فاتح اللي بعده (2026-10-13)
المستخدم قال سجّل الجزء ده ونناقش اللي بعده. التفاصيل في FACTORY_BRANCH_PLAN.md تحت «جزء مقفول — الجوب أوردر والتسعير».
المقفول: ورقة مواصفات. اختيارات مقاس/قماش/لون/إكسسوار/رخام/عينة. اختيار صورة. إرسال للتسعير بزر. المصنع تكلفة فقط. منتج كتالوج من غير تكويد جديد. منتج مخصوص بطاقة مرة واحدة ثم نفس الورقة وثلاث باقات، ومن غير كتالوج. أمر التشغيل فهمه القديم مرفوض ولسه مفتوح.

## 12-H57 — أمر التشغيل: ورقة التنفيذ النهائية، اقتراح لسه مفتوح (2026-10-13)
المستخدم صحح المعنى: أمر التشغيل هو أساس تنفيذ المصنع، وفيه الجوب أوردر والمنتجات اللي العميل استقر عليها فعلاً. مش ورقة مراحل لوحدها.
الاقتراح المرسل: يتولد بعد موافقة العميل بزر اعتماد، نسخة مجمدة، من غير المرفوض، ومن غير سعر بيع. لسه مستني تأكيد المستخدم.

## 12-H58 — أمر التشغيل والمدة اتقفلوا (2026-10-13)
المستخدم وافق على الاقتراح. المدة زي الشاشة الحالية: `Period` للبند من البديل أو المنتج، ومدة الأمر = أكبر مدة بين البنود (`_maxPeriodDays`). التفاصيل في FACTORY_BRANCH_PLAN.md تحت «جزء مقفول — أمر التشغيل».
النقاش المفتوح دلوقتي: مراحل التصنيع، الخامات، ومخازن المصنع. لسه بلا كود.

## 12-H59 — نقاش خطة الإنتاج والجزاء، لسه مفتوح (2026-10-13)
المستخدم طلب مناقشة: خطة إنتاج، مراحل متوازية، بوابة جودة، تنبيه 48 ساعة، وجزاء لو المرحلة ما خلصتش. الرأي في FACTORY_BRANCH_PLAN.md. لم يُقفل. مفيش كود. الجزاءات الحالية EmployeePenalty بتحتاج اعتماد، ولو شهر الراتب موجود بترحل للشهر التالي.

## 12-H60 — توضيح خطة الإنتاج بالاقتراحات، لسه مش مقفولة (2026-10-13)
المستخدم طلب شرح أبسط واقتراحات. المثال المرسل: ركنة 10 أيام، تقطيع 3، دهان وتجميع 4 مع بعض بعد التقطيع، تشطيب 3 بعد موافقة الجودة على الاتنين. المدة الكلية ما تطولش عن مدة المنتج. الجزاء معلّق في شاشة الجزاءات الحالية، مش خصم صامت. لسه مستني موافقته وقيمة الجزاء.

## 12-H61 — تصحيح خطة الإنتاج (2026-10-13)
أيام المراحل يحددها مسؤول الخطة، مش النظام. السقف مدة الأوردر كله = أكبر مدة منتج في الأمر، مش مدة كل منتج على حدة. الخطة لازم تخلّص جوه السقف ده حتى لو فيها أكتر من منتج. التوازي يتحسب بالتقويم مش بجمع الأيام. لسه نقاش، مفيش كود.

## 12-H62 — طلب التعذر لمسؤول الخطة، اقتراح مفتوح (2026-10-13)
المستخدم طلب رأي: الموظف يوضح المشكلة أو نقص الخامات بطلب لمسؤول خطة الإنتاج. الرأي المرسل: الطلب على المرحلة، يوقف الجزاء لو قبل الميعاد، وما يمدّش مدة الأوردر لوحده. لسه مش متقفّل. مفيش كود.

## 12-H63 — طلب التعذر اتقفل، والمخازن والخامات مفتوحة (2026-10-13)
المستخدم وافق على اقتراح طلب التعذر. التفاصيل في FACTORY_BRANCH_PLAN.md تحت «جزء مقفول — طلب التعذر».
النقاش المطلوب دلوقتي: مخازن المصنع والخامات. رصيد المعرض الحالي رقم صحيح. شراء الخامات ممنوع يتسجل على `/factory/purchases`. مفيش كود.

## 12-H64 — المصنع فيه هالك وعينات (2026-10-13)
المستخدم أكد المخازن الزيادة: هالك وعينات. الاقتراح المرسل: مخازن مصنع فقط، الهالك نقل مش حذف، العينة مرجع على الجوب أوردر ومش خصم تلقائي. لسه مستني موافقته على الحركة. مفيش كود.

## 12-H65 — نقاش فواتير المصنع والمعرض، مفتوح (2026-10-13)
المستخدم فتح مشتريات المصنع نفسه، وفاتورة شراء المعرض اللي هي بيع للمصنع. الاقتراح المرسل: ورقتان منفصلتان. الخامات جديدة. التعامل بين المعرض والمصنع ورقة واحدة بوجهين، والمرآة الحالية هي الورقة دي. مفيش كود.

## 12-H66 — فصل موردي ومخازن المصنع، وصرف الخامات (2026-10-13)
المستخدم: موردو المصنع ومخازنه ما يظهرواش للمعرض، حسب الصلاحية. مهم.
الصرف المقترح: زر على مرحلة أمر التشغيل، من خامات إلى تحت التشغيل. النقص = طلب التعذر. مش تلقائي.
النقاش اللي فاتحه: الفواتير وأوامر التصنيع وخطة الإنتاج. مفيش كود.
ملاحظة كود: GetWarehousesForUserAsync يرجع كل المخازن النشطة. الفلتر لازم يبقى سيرفر.

## 12-H67 — التصنيع خطوة ظاهرة، مش مخفية جوه الأمر (2026-10-13)
المستخدم سأل: فين التصنيع؟ كان متضمن في أمر التشغيل وخطة الإنتاج من غير اسم. التصحيح: التصنيع هو تنفيذ المراحل بعد الخطة. صرف خامات، شغل، موافقة جودة، هالك وعينات، لحد التام في مخزن المصنع. ما يعملش فاتورة المعرض. مفيش كود.

## 12-H68 — خطة التنفيذ، بلا كود (2026-10-13)
المستخدم طلب خطة لكل النقاش، والمشروع شغال فما يقفش. الملف: `/home/user/FACTORY_EXECUTION_PLAN.md`.
البداية المقترحة: المرحلة 1 فقط (مخازن وصلاحيات وفلتر سيرفر). الجوب أوردر في 3. التصنيع في 4. فواتير الخامات في 6. ورقة المعرض والمصنع في 7 ومن غير فاتورة تانية. ممنوع تنفيذ قبل «ابدأ المرحلة 1».

## 12-H69 — المرحلة 1 مفهومة، وممنوع التنفيذ قبل تأكيد المستخدم (2026-10-13)
المستخدم وافق على شرح المرحلة 1، وشرط صريح: الشغل الشغال ما يتضيعش وما يتبوظش. هيراجع ويأكد قبل أي كود.
المرحلة 1 لو اتنفذت بعدين: فرع مصنع + 5 مخازن فاضية + فلتر سيرفر. من غير فواتير وأوامر ورواتب. المخازن والموردين الحاليين يفضلوا ظاهرين. ممنوع البدء قبل تأكيده.
## 12-H70 — المرحلة 1 مكتوبة وغير منشورة، والنقاش واقف على السكربت (2026-10-13)
المستخدم قال: حدّث الذاكرة واستنى. لسه منفّذش لأن فيه ملف سكربت لقاعدة البيانات. ممنوع رفع أو تنفيذ لحد ما يتناقش.
الملفات جاهزة للمراجعة فقط، والبناء في البيئة ما خلصش.
السكربت: `Database/FactoryBranch_Phase1.sql` — فرع `FACTORY`، خمس مخازن فاضية، جدول `FactoryPartyMarks` فاضي، وصلاحيتان. ما يمسحش حاجة وما يعلّمش المورد 11.
الكود يخفي مخازن فرع `FACTORY` وموردي الجدول عن المعرض. الأدمن وأدوار المصنع يشوفوها. الأطراف والمخازن القديمة ما تتعلمش.
ترتيب مقترح لو وافق بعد النقاش: الكود الأول ثم السكربت. لو السكربت قبل الكود، المخازن الجديدة تظهر للمعرض مؤقتًا.

## 12-H71 — المستخدم رفض جدول FactoryPartyMarks قبل التنفيذ (2026-10-13)
المستخدم لسه منفّذش أي حاجة. شايف إني فصلت المستخدمين وعملت جدول موردين/عملاء للمصنع، وعنده جدول واحد شامل وعايز نستخدمه.
التوضيح: مفيش جدول مستخدمين جديد، ومفيش نسخ لجدول الأطراف. FactoryPartyMarks جدول علامة فاضي (PartyID فقط) عشان الإخفاء. الرأي: المستخدم صح. الأفضل عمود على جدول Parties الحالي، مش جدول تاني. ممنوع تعديل لحد ما يوافق.

## 12-H72 — رجوع تعديلات المرحلة 1 كلها، والنقاش قبل أي شغل (2026-10-13)
المستخدم: «عيد كل اللي انت عملته من جديد، ولو هتعمل حاجة جديدة لازم تاخد رأيي ونتفق عليها أولاً». لسه منفّذش على السيرفر.
اترجّع: Program.cs وخدمات Invoice/Stock/Warehouse/Branch/Party/Payment/Opportunity/Complaint. اتشال: FactoryBranch_Phase1.sql و FactoryPartyMark و db24804Context.Factory و FactoryUser و FactoryVisibility.
ممنوع كود أو سكربت جديد قبل الاتفاق. الاتجاه المقترح للنقاش فقط: جدول Users وجدول Parties زي ما هم. عمود نطاق على Parties، مش جدول تاني. المخازن في جدول Warehouses الحالي.
## 12-H73 — وقفة لحد ما المستخدم يرجع (حوالي ساعتين) (2026-10-13)
المستخدم قال حدّث الذاكرة واستنى، هيكمل بعد حوالي ساعتين.
المقفول في النقاش، بلا كود:
- الجوب أوردر ورقة مواصفات وتسعير. اختيارات مقاس/قماش/لون/إكسسوار/رخام/عينة/صورة. زر إرسال للتسعير. المصنع تكلفة فقط.
- منتج مخصوص: بطاقة مرة واحدة باسم العميل ثم نفس الورقة. منتج الكتالوج ما يتكررش.
- أمر التشغيل نسخة مجمدة بعد موافقة العميل. المدة = أكبر مدة منتج في الأوردر. مسؤول الخطة يوزع أيام المراحل جوه السقف. التعذر يوقف الجزاء لو قبل الميعاد.
- التصنيع تنفيذ المراحل بعد الخطة. صرف خامات زر على المرحلة. خمس مخازن: خامات، تحت التشغيل، تام، هالك، عينات. منفصلة عن المعرض.
- موردي ومخازن المصنع ما يظهرواش للمعرض، حسب الصلاحية.
- شراء المعرض من المصنع ورقة واحدة بوجهين. ممنوع فاتورة تانية. مشتريات الخامات ورقة جديدة. المال مؤجل في التنفيذ.
- المستخدم رفض جدول FactoryPartyMarks. الجدولان Users و Parties يفضلوا. أي علامة لمورد المصنع تبقى عمود على Parties، ومش جدول تاني. لازم الاتفاق قبل الكتابة.
- تعديلات المرحلة 1 اترجّعت. HEAD=`9335bdc`. مفيش نشر. مفيش سكربت متبقي.

## 12-H74 — موظف المبيعات هو اللي ينفّذ بموافقة العميل (2026-10-13)
المستخدم صحح: موظف المبيعات هو اللي يقوم بالدور، بموافقة العميل. العميل ما يدخلش النظام يضغط. المصنع ما يبدأش أمر التشغيل من عنده. لسه بلا كود، ولا تنفيذ قبل الاتفاق.

## 12-H75 — المدة تبدأ من إنشاء أمر التشغيل، مش من الفاتورة (2026-10-13)
المستخدم: فاتورة المبيعات ممكن تبقى قبل أمر التشغيل. أمر التشغيل بموافقة نهائية، وموظف المبيعات هو اللي ينفذه بموافقة العميل. المدة تبدأ لحظة إنشاء أمر التشغيل، مش من تاريخ الفاتورة.
الصيغة المقترحة: النهاية = تاريخ إنشاء أمر التشغيل + أكبر مدة منتج في الأمر. لو ميعاد تسليم الفاتورة أقرب، تحذير قبل الاعتماد من غير تغيير التاريخ في السر. لسه بلا كود.

## 12-H76 — دورة المبيعات تبدأ بعرض السعر بعد تسعير المصنع (2026-10-13)
المستخدم أكد: بعد تسعير منتجات العميل، ندخل على عرض السعر. دورة المبيعات تبدأ من هنا، مش من أمر التشغيل.
عرض السعر = سعر العميل. التكلفة خلصت قبلها. الموافقة على العرض أو الفاتورة ما تبدأش مدة التصنيع. المدة تبدأ فقط من أمر التشغيل بعد الموافقة النهائية. لسه بلا كود.

## 12-H77 — نقاط للموافقة، والبداية المقترحة التسعير ثم عرض السعر (2026-10-13)
اترسلت للمستخدم نقاط الفهم عشان يعتمدها. البداية المقترحة بعد الموافقة: ورقة التسعير لمنتجات العميل، ثم عرض السعر الحالي. من غير أمر تشغيل، ومن غير مخازن، ومن غير فواتير جديدة. لسه بلا كود لحد الاعتماد و«ابدأ».

## 12-H78 — نقاش متغيرات المنتج، بلا كود (2026-10-13)
المستخدم وافق مبدئيًا على النقاط، وطلب نبدأ بمتغيرات المنتجات: الألوان وغيره، وإزاي تتعمل.
الاقتراح المرسل: قوائم اختيار مرة واحدة. المجموعة تحدد الأسئلة. الإجابة تتسجل على بند العميل، مش على كارت المنتج. اللون ما يبقاش منتج جديد. لسه مستني اعتماد الشكل قبل الكتابة.

## 12-H79 — توضيح جداول المتغيرات، بلا كود (2026-10-13)
المستخدم سأل: المتغيرات جدول منفصل ولا لأ. التوضيح المرسل: مش جدول منتجات تاني. ثلاث جداول صغيرة: قوائم الاختيار، أسئلة المجموعة، إجابات بند العميل. جدول Products يفضل. لسه قبل الكتابة.

## 12-H80 — البديل غير متغيرات اللون والقماش (2026-10-13)
المستخدم طلب حساب البديل بعد مراجعة. البديل الحالي على المنتج: اسم، وصف تصنيع، مدة Period، أسعار الباقات، وصور. بند العرض يحفظ SelectedAlternativeId. المدة لو فيه بديل تتاخد منه، وإلا من المنتج.
المتغيرات (مقاس/قماش/لون/رخام) اختيار على بند العميل فوق البديل، ومش بديل عنه. لسه بلا كود.

## 12-H81 — تصحيح فهم البديل (2026-10-13)
المستخدم رفض تفسير البديل كباقة سعر فوقها لون وقماش. الشاشة نفسها تسميه مواصفة: ملخص، مدة، تكلفة، صور، واعتماد واحد مرجع لأمر التشغيل. الفهم المعروض للمراجعة: المتغيرات خانات جوه المواصفة الأصلية وجوها البديل، والبند يختار واحدة. لسه بلا كود.

## 12-H82 — البديل مواصفة المصنع وبها متغيرات (2026-10-13)
المستخدم أكد: البديل هو اللي يقترحه المصنع، وبمتغيرات. الأصلي له مقاس/قماش/لون/رخام/صورة. البديل له نفس الأسئلة بقيم مختلفة، مع مدة وتكلفة وصور. البند يختار الأصلي أو البديل. القوائم مشتركة. لسه بلا كود.

## 12-H83 — إعادة الفهم في نقاط، والمستخدم لم ينفّذ شيئاً (2026-10-13)
المستخدم أكد إنه لم ينفّذ أي شغل سابق. الكود المحلي للمرحلة 1 كان مترجّع، والسيرفر لم يستلم ملفات ولا سكربت.
الفهم المعروض للاعتماد: تسعير منتجات العميل أولاً، البديل مواصفة مصنع بنفس المتغيرات، ثم عرض السعر، ثم فاتورة ممكنة، ثم أمر تشغيل بعد موافقة نهائية وموظف المبيعات يضغطه. المدة من لحظة أمر التشغيل. أول شغل مقترح بعد الاعتماد: قوائم المتغيرات وأسئلة المجموعة على الأصلي والبديل. بلا كود حتى يقول ابدأ.

## 12-H84 — بديل المصنع متغيرات مستقلة، مش نفس القيم (2026-10-13)
المستخدم أكد: المصنع في البديل يقدر يقترح لون آخر ومتغيرات أخرى. مش شرط نفس القيم الأساسية. الخطة المعروضة للتأكيد تشمل النقطة دي. لسه بلا كود، والمستخدم لم ينفّذ شيئاً على السيرفر.

## 12-H85 — شريحة القوائم والأسئلة مكتوبة للمراجعة، والسكربت لم يُشغَّل (2026-11-04)
بعد «اعتمد». الشريحة الأولى فقط: قوائم اختيار، أسئلة المجموعة، وإجابات مستقلة على المنتج وعلى بديل المصنع.
السكربت للمراجعة قبل التشغيل: `cocoboloweb/Database/ProductVariables.sql`. لم يُشغَّل من هنا، والمستخدم لسه منفّذش حاجة على السيرفر.
الجداول: SpecLists وSpecOptions وSpecQuestions وSpecAnswers. مفيش لمس للفواتير أو أمر التشغيل أو المخازن أو الأطراف. القوائم الأولية: ألوان، أقمشة، رخام، إكسسوارات.
الشاشة: `/admin/product-variables` تحت إدارة النظام، بنفس صلاحية تسعير المنتجات، والدخول للإدارة أو مدير الحسابات.
على المنتج: الأسئلة تظهر بعد المجموعة. المصنع يشوف إجابة الأصلي من غير تعديل. البديل له نفس الأسئلة بقيم مستقلة، وتظهر ملخصًا تحت كارت البديل.
لو السكربت لسه ما اتشغّلش، قسم المتغيرات يختفي وشاشة المنتج الحالية تكمل. ممنوع تشغيل السكربت قبل مراجعة المستخدم. مفيش commit.

## 12-H86 — المستخدم هينفّذ السكربت بنفسه (2026-11-04)
بعد شرح هدف الجداول الأربعة، المستخدم قال «تمام هنفذ حالا». السكربت `Database/ProductVariables.sql` آمن لإعادة التشغيل: ينشئ الجداول الأربعة فقط لو مش موجودة، ويضيف قوائم الألوان والأقمشة والرخام والإكسسوارات. ما يمسحش ولا يلمس الفواتير أو أمر التشغيل أو المخازن أو الأطراف. الكود لسه محلي ومن غير commit، فالشاشة مش هتظهر على السيرفر قبل النشر.

## 12-H87 — المستخدم نفّذ سكربت المتغيرات (2026-11-04)
المستخدم قال «تمام انا نفذت». الجداول الأربعة بقت على قاعدة البيانات: SpecLists وSpecOptions وSpecQuestions وSpecAnswers، ومعاها قوائم الألوان والأقمشة والرخام والإكسسوارات. الشغل الحالي ما اتأثرش. الكود لسه محلي ومن غير commit، فصفحة المتغيرات وأسئلة المنتج مش هتظهر على السيرفر قبل النشر.

## 12-H88 — عرض السعر يعرض متغيرات المواصفة المختارة (2026-11-04)
المستخدم قال «اكمل التالى». الخطوة دي على عرض السعر الحالي فقط: بند العرض يعرض إجابات المواصفة المختارة، الأصلي أو بديل المصنع، من غير تغيير السعر أو المدة. نفس السطر يظهر في طباعة العرض والرابط العام. مفيش فاتورة، ومفيش أمر تشغيل، ومفيش مخازن، ومفيش سكربت جديد، ومفيش commit. لو مفيش إجابات، السطر يختفي والعرض يكمل.

## 12-H89 — شرح شاشة المتغيرات وإعادة شكلها (2026-11-04)
المستخدم نفّذ وبنى بنجاح، وسأل الشاشة تفتح منين وتُستخدم إزاي في إضافة وتعديل المنتج، وقال تصميمها مش ظريف. الرابط في إدارة النظام تحت «متغيرات المنتجات» لمن معه صلاحية تسعير المنتجات، والصفحة نفسها للإدارة أو مدير الحسابات. الصفحة إعداد للقوائم والأسئلة فقط. الإجابة بتظهر في شاشة المنتج بعد اختيار المجموعة، لو المجموعة لها أسئلة. الشكل اتظبط على أسلوب شاشة نسب الأرباح. لسه محلي ومن غير commit.

## 12-H90 — إصلاح تهنيج مجموعة المنتج وتبسيط المتغيرات (2026-11-04)
المستخدم قال المنطق مش منطقي، وشاشة إضافة وتعديل المنتج بتهنج عند الضغط على المجموعة. السبب: لوحة المتغيرات كانت مربوطة بتغيير المجموعة وتعيد رسم الصفحة. اتلغى الربط. المجموعة رجعت تشتغل لوحدها. المتغيرات بقت خمس خانات ثابتة على المنتج وعلى البديل: لون، قماش، رخام، مقاس، إكسسوار. صفحة الإعداد لإضافة اختيارات القوائم فقط. مفيش سكربت جديد ومفيش commit. لازم إعادة نشر عشان الإصلاح يوصل.

## 12-H91 — تجربة المنتج: اختيار المتغيرات من نفس الشاشة (2026-11-04)
المستخدم قال نظام المتغيرات مش كويس، وطلب إعادة الجداول أو التوضيح. التوضيح: هو صح في التجربة. الجداول الأربعة اللي اتنفذت مش هتتهد؛ المشكلة كانت في الشاشة مش في الجداول. اللون والمقاس والقماش والرخام والإكسسوار بقوا خانات عادية في إضافة وتعديل المنتج، وبنفس الشكل في بديل المصنع. صفحة الإعداد لإضافة الاختيارات فقط. مفيش سكربت جديد ومفيش commit.

## 12-H92 — قسم المتغيرات، مقاس يدوي، وفتح الصنف من القائمة (2026-11-04)
المستخدم طلب رأيًا وتعديلًا. القسم داخل شاشة المنتج أفضل من خلطه مع البيانات الأساسية، ومن تبويب منفصل يخفي الخانات. المقاس ليس قائمة: الارتفاع والعرض والعمق يُدخلوا لكل صنف ولكل بديل بالسنتيمتر. اللون والقماش والرخام والإكسسوار تفضل قوائم. الضغط على سطر الصنف في قائمة الأصناف يفتح التعديل، وأزرار الحذف والعرض لا تتأثر. مفيش سكربت جديد ومفيش commit.

## 12-H93 — نوع الخشب، وتحديث الذاكرة، ووقفة قبل القادم (2026-11-04)
المستخدم أضاف نوع الخشب كقائمة اختيار زي اللون. الكود يضيف قائمة `WOOD` عند فتح شاشة المنتج، من غير سكربت جديد. السكربت اتحدّث بسطر الإضافة لو اتعمله تشغيل تاني، ومش مطلوب تشغيله.
المستخدم قال: حدّث الذاكرة، وجهّز خطة للقادم، واستنى. ممنوع بدء أي شغل جديد قبل ما يقول ابدأ.
الحالة: الجداول الأربعة متنفذة عنده. الكود لسه من غير commit. الشغل الحالي ما يتلمسش. خطة القادم: `/home/user/NEXT_PLAN.md`.

## 12-H94 — كل احتمالات المقاس (2026-11-04)
المستخدم طلب إضافة كل أنواع مقاسات الأثاث. اتضافت كخانات اختيارية، مش إجبارية، على المنتج وعلى البديل: الطول والعرض والعمق والارتفاع والقطر، والسمك وارتفاع الجلسة وارتفاع الظهر، ومقاس داخلي وخارجي. وتسمية المقاس قائمة: مفرد، مزدوج، كوين، كينج. مفيش سكربت مطلوب. لسه من غير commit، والوقفة على الخطة الجاية سارية.

## 12-H95 — رأي تاب المتغيرات (2026-11-04)
المستخدم سأل: المتغيرات تبقى في تاب منفصل بتصميم احترافي ولا لأ، وحدّث الذاكرة.
الرأي المسجّل: أيوه، التاب بقى أفضل. زمان القسم كان خمسة حقول، دلوقتي فيه قوائم ومقاسات كتير، وخلطها مع البيانات الأساسية يطوّل الشاشة ويخبّي الاسم والمجموعة. التاب يستخدم نفس تبويبات شاشة المنتج، مش تصميم غريب. الحفظ يفضل شغال حتى لو التاب مش مفتوح، لأن القيم محفوظة مع الصفحة. متغيرات البديل تفضل داخل محرر البديل، مش في تاب المنتج. ممنوع التنفيذ قبل ما يقول ابدأ.

## 12-H96 — تاب المتغيرات اتنفّذ (2026-11-04)
المستخدم قال ابدأ التاب، والمجموعات تتنسق. تاب «المتغيرات» اتضاف بعد البيانات الأساسية من غير تغيير أرقام التبويبات القديمة. المجموعات: الاختيارات، المقاس الأساسي، مقاسات إضافية، الداخلي، والخارجي. الحفظ يشمل القيم حتى لو التاب مش مفتوح. متغيرات البديل فضلت في محرر البديل وبنفس المجموعات. مفيش سكربت ومفيش commit.

## 12-H97 — وقفة لنقاش الملاحظات (2026-11-04)
المستخدم قال حدّث الذاكرة واستنى. هيرجع بعد حوالي نص ساعة بملاحظات للمناقشة. ممنوع بدء أي تعديل أو خطة جديدة قبل ما يتكلم. آخر شغل منفّذ محليًا: تاب المتغيرات بالمجموعات، ونوع الخشب، وكل خانات المقاس الاختيارية، وفتح الصنف من القائمة. الجداول الأربعة متنفذة عنده. مفيش commit. الخطة الجاية لسه موقوفة لحد ما يقول ابدأ.

## 12-H98 — شرح تسمية المقاس وزر الإضافة (2026-11-04)
المستخدم سأل عن حقل تسمية المقاس، وطلب زر إضافة جنب كل نوع في شاشة الإضافة والتعديل.
تسمية المقاس اسم جاهز للسرير: مفرد، مزدوج، كوين، كينج. مش رقم، ومش بديل عن الطول والعرض والارتفاع.
زر + اتضاف جنب كل قائمة اختيار في تاب المتغيرات وفي بديل المصنع. المقاسات الرقمية مالهاش زر لأنها تتكتب. مفيش سكربت ومفيش commit.

## 12-H99 — توضيح مقاسات المكونات (2026-11-04)
المستخدم سأل: غرفة كاملة من سرير وكومود، المقاس لكل مكون ولا للغرفة؟
المراجعة: `ProductComponent` فيه اسم وكمية فقط. متغيرات المنتج على الصنف نفسه، ومفيش ربط بين المكون والمتغيرات. القرار لسه مفتوح. مفيش تنفيذ.

## 12-H100 — الحالتان موجودتان (2026-11-04)
المستخدم أكد إن القطعة لوحدها والغرفة الكاملة الاتنين موجودين.
القاعدة المقترحة ولم تُنفَّذ: القطعة تاخد متغيراتها على المنتج. الغرفة تاخد المشترك على المنتج، ومقاس كل قطعة على المكون. `SpecAnswers` تقدر تستقبل المكون من غير جدول جديد، لأن المالك نص ورقم. القرار لسه مستني موافقة التنفيذ.

## 12-H101 — هل مقاس المكون صح؟ (2026-11-04)
الرأي: المشترك على الغرفة صح. مقاس كل قطعة لازم يتسجل، لكن نسخه على اسم المكون اختصار. الصح إن المكون يقدر يختار منتج موجود وياخد مقاساته، ولو القطعة مش منتج لوحدها تكتب مقاساتها على المكون. خامات التصنيع مالهاش مجموعات مقاس. مفيش تنفيذ.

## 12-H102 — أول خطوة لو اتقال ابدأ (2026-11-04)
لم تُنفَّذ. أول تعديل: كارت المكون يختار منتج موجود أو يفضل اسم حر. المنتج الموجود يعرض مقاساته للقراءة فقط. الاسم الحر يكتب مقاساته على المكون. تاب متغيرات الغرفة يفضل للمشترك فقط. عرض السعر مش ضمن الخطوة الأولى.

## 12-H103 — تنفيذ ربط المكونات (2026-11-04)
اتنفّذ في تبويب المكونات فقط. كل مكون: خامة تصنيع، أو قطعة خاصة بمقاساتها، أو منتج موجود ومقاساته للقراءة فقط. العمودان `LinkedProductId` و`ComponentKind` مش متربطين بـ EF عشان الشاشة ما تقفش قبل السكربت. السكربت `Database/ProductComponentLink.sql` يتشغّل مرة واحدة قبل الاعتماد. عرض السعر مش ضمن الخطوة. مفيش commit.

## 12-H104 — وقفة بعد ربط المكونات (2026-11-04)
المستخدم قال حدّث الذاكرة واستنى. ممنوع بدء أي تعديل جديد قبل ما يتكلم.
آخر شغل منفّذ: تبويب المكونات فيه خامة تصنيع، وقطعة خاصة بمقاساتها، ومنتج موجود بمقاسات للقراءة فقط. السكربت `Database/ProductComponentLink.sql` لسه محتاج يتشغّل عنده قبل الاعتماد. عرض السعر مش متصل بمقاسات المكونات. مفيش commit. خطة المبيعات لسه موقوفة.

## 12-H105 — وقفة ثانية (2026-11-04)
المستخدم أعاد: حدّث الذاكرة واستنى. مفيش طلب تنفيذ جديد. آخر حالة سارية من 12-H104: ربط المكونات اتنفّذ محليًا، والسكربت لسه عنده، وعرض السعر مش متصل. ممنوع بدء أي شغل قبل ما يتكلم.

## 12-H106 — ملاحظات المتغيرات قبل التنفيذ (2026-11-04)
المستخدم راجع: الألوان أكواد كتير فتكتب مش قائمة، ونوع القشرة ناقص، والإكسسوار يدوي، والترشيح عند كتابة جزء من الكلمة، وإلزام الأساسيات فقط قبل الحفظ.
الرأي ولم يُنفَّذ: الكتابة مع الترشيح للون والقماش والرخام والقشرة والإكسسوار. الخشب وتسمية المقاس يفضلوا قوائم قصيرة. الإلزام: مقاس أساسي واحد على الأقل للقطعة، مش لكل الحقول، والغرفة اللي لها قطع مش هتتلجم على مقاسها. مستني تأكيد القماش والرخام وقاعدة المقاس.

## 12-H107 — كتابة وترشيح وإلزام مقاس (2026-11-04)
المستخدم وافق. اللون والقشرة والقماش والرخام والإكسسوار بقوا كتابة مع ترشيح من الأكواد السابقة. نوع الخشب وتسمية المقاس فضلوا قوائم. نوع القشرة اتضاف. الحفظ يلزم مقاسًا أساسيًا واحدًا للقطعة، والقطعة الخاصة كمان. الغرفة اللي لها قطع أو منتجات مش ملزمة بمقاسها. صور المكونات (2D أو تصميم تصنيع أو صورة نهائية) محسوبة لأمر التشغيل ولم تُبنَ. مفيش سكربت جديد ومفيش commit.

## 12-H108 — تصحيح فهم المتغيرات (2026-11-04)
المستخدم رفض تثبيت كل متغير في الكود. المطلوب: نوع المتغير من جدول يتحكم فيه، والقيمة إما اختيار من الموجود أو كتابة في خانة فاضية جنبه. الإكسسوار نص يقدر يجمع أكتر من نوع. تسمية المقاس شرحها مطلوب، وهي أسماء سرير أنا ضفتها وممكن تتشال. الزجاج ناقص، وده دليل إن الإضافة لازم تبقى من الجدول مش من الكود. مفيش تنفيذ لهذا التصحيح.

## 12-H109 — جدول المتغيرات البسيط (2026-11-04)
اتنفّذ للمراجعة. تاب المتغيرات بقى جدول: نوع من الجدول، قيمة موجودة أو خانة كتابة. اللي يتكتب ينضم للنوع. نوع جديد من `/admin/product-variables` من غير كود. الزجاج اتزرع كنوع جاهز. تسمية المقاس اتشالت من شاشة المنتج. المقاسات فضلت أرقام، وإلزام مقاس واحد ساري. مفيش سكربت جديد ومفيش commit.

## 12-H110 — تصميم المتغيرات والمكونات والصور (2026-11-04)
المستخدم وافق على جدول المتغيرات وطلب تصميمًا أوضح، وتوضيح أنواع المكونات، وصور المكون ومتغيراته.
الفرق على الشاشة: خامة تصنيع اسم وكمية وصورة. قطعة خاصة ليها جدول المتغيرات والمقاسات والصور. منتج موجود يجيب بياناته من شاشته، والصور هنا للغرفة. صور المكون: رسم 2D أو تصميم تصنيع أو صورة نهائية. السكربت `Database/ComponentImages.sql` يتشغّل مرة واحدة. مفيش commit.

## 12-H111 — تصحيح معنى المكونات (2026-11-04)
المستخدم صحّح: المكونات مش خامات تصنيع. هي قطع المنتج المركّب، زي غرفة نوم: سرير ودولاب. زر «خامة تصنيع» فهم غلط. صور المكونات متتنشّرش دلوقتي لحد ما الشاشة تتظبط على المعنى ده. مفيش تنفيذ للتصحيح.

## 12-H112 — سكربت الصور وأسعار المكونات (2026-11-04)
المستخدم سأل للتوضيح فقط. سكربت صور المكونات يتستنى لحد تصحيح الشاشة. أسعار البيع متتضافش على المكون. السعر على المنتج، سواء الغرفة أو القطعة لوحدها. تكلفة القطع مؤجلة لحساب سعر الغرفة، ومش دلوقتي. مفيش تنفيذ.

## 12-H113 — توضيح النشر (2026-11-04)
المستخدم قال إنه لسه منفّذش أي سكربت، وطلب توضيح بس. متنفّذش `ComponentImages.sql` ولا `ProductComponentLink.sql` قبل تصحيح شاشة المكونات. `RecoveryModule.sql` مش من الشغل ده. `ProductVariables.sql` بس لو جداول المتغيرات مش موجودة عنده. `ProductForm.razor` متتنشرش دلوقتي لأن فيها زر خامة التصنيع الغلط. مفيش تنفيذ.

## 12-H114 — تصحيح شاشة المكونات (2026-11-04)
اتشال زر خامة التصنيع. المكون قطعة في الغرفة: يا منتج موجود يا قطعة بتتكتب هنا، ومعاها المتغيرات والمقاسات والصور. مفيش سعر على المكون. بعد النشر يشغّل `ProductComponentLink.sql` ثم `ComponentImages.sql`. متعملش `RecoveryModule.sql`.

## 12-H115 — رأي تصميم المتغيرات والتبويب (2026-11-04)
لم يُنفَّذ. المقاس الأساسي في صف واحد. الإضافي والداخلي والخارجي مجموعة مقفولة. كارت المكون يتقفل على الاسم والكمية، والتفاصيل تتفتح. التاب النشط نصه أبيض على خلفية فاتحة؛ الاقتراح نص كحلي على خلفية ذهبية فاتحة. مستني الموافقة.

## 12-H116 — تصميم المقاسات والمكونات والتبويب (2026-11-04)
اتنفّذ. المقاس الأساسي في صف واحد. الإضافي والداخلي والخارجي مجموعة مقفولة. كارت المكون يظهر الاسم والكمية والنوع، والتفاصيل بزر. التاب النشط خلفية ذهبية فاتحة وخط كحلي. مفيش سكربت ومفيش commit.

## 12-H117 — اقتراح الجوب أوردر (2026-11-04)
لم يُنفَّذ. الجوب أوردر مستند مواصفة، مش أمر بدء المصنع. الصفحة الحالية مربوطة بالفاتورة وبتعتمد على PDF. الاقتراح: صفحة مستقلة تتولد من البند المختار، فيها المتغيرات والمقاسات والمكونات والصور، والـ PDF مرفق اختياري. أمر التنفيذ لسه مش الخطوة دي. مستني الموافقة.

## 12-H118 — وقفة ساعتين (2026-11-05)
المستخدم قال حدّث الذاكرة واستنى، وهيرجع بعد حوالي ساعتين. ممنوع بدء الجوب أوردر أو أي تعديل قبل ما يتكلم. آخر اقتراح غير منفّذ: صفحة جوب أوردر مستقلة من بند الفاتورة، والـ PDF مرفق اختياري، وأمر التشغيل مش الخطوة دي. سكربت `ComponentImages.sql` لسه مستني تشغيله عنده لو لسه ما اتعملش. `ProductComponentLink.sql` اتنفّذ قبل كده. `RecoveryModule.sql` مش من الشغل.

## 12-H119 — فهم الجوب أوردر بعد المراجعة (2026-11-05)
المستخدم وضّح ولم يطلب تنفيذ. الجوب أوردر صفحة مواصفة قبل الاتفاق: المنتج، المتغيرات، المكونات، الصور، والبديل لو موجود. بعد الإرسال للتسعير ننتظر رد المصنع أو استفساره أو النقاش. بعد الاتفاق يتولد أمر التنفيذ المعتمد كنسخة مجمدة. الشاشة الحالية فاتورة وPDF واسمها أمر تشغيل، وده غير المطلوب. مفيش تنفيذ.

## 12-H120 — أمر التنفيذ المجمد وطلب التعديل (2026-11-05)
المستخدم وافق على الفصل، وزاد: أمر التنفيذ المعتمد يعرض كل التفاصيل بشكل احترافي. فيه زر «طلب تعديل» وصلاحيته Admin فقط. خطة الإنتاج ومراحل التصنيع لسه جاية، ومش دلوقتي. مفيش تنفيذ.

## 12-H121 — بداية الجوب أوردر (2026-11-05)
اتنفّذت صفحة `/sales/invoices/{id}/job-spec` من شاشة أمر التشغيل الحالية. تعرض المنتج والمتغيرات والمكونات والصور والبديل لو موجود. من غير أسعار، ومن غير تجميد. أمر التنفيذ المعتمد وزر طلب التعديل لسه ما اتبنوش. مفيش سكربت جديد ومفيش commit.

## 12-H122 — باب الجوب أوردر غلط (2026-11-05)
المستخدم رفض فتح الجوب أوردر من شاشة أمر التشغيل في الفاتورة. الصفحة دي مش باب الجوب أوردر. الباب الصح: بعد «حفظ وإرسال للتسعير» على المنتج، عشان المصنع يرد أو يسأل أو يقترح بديل. أمر التنفيذ ييجي بعد الاتفاق، ومش من الزر اللي اتعمل. مفيش تعديل في الكود بعد التوضيح ده.

## 12-H123 — وقفة ساعتين (2026-11-05)
المستخدم قال إنه لسه ما نفّذش أي حاجة خالص، وحدّث الذاكرة واستنى. هيرجع بعد حوالي ساعتين. ممنوع نشر أو سكربت أو تعديل قبل ما يتكلم.
آخر فهم: الجوب أوردر يتفتح بعد إرسال المنتج للتسعير، مش من أمر تشغيل الفاتورة. الزر اللي اتحط على شاشة الفاتورة غلط ومش يتساب. أمر التنفيذ المعتمد ييجي بعد الاتفاق، وفيه كل التفاصيل، وطلب التعديل للأدمن فقط. `ComponentImages.sql` لسه ما اتشغلش. `ProductComponentLink.sql` اتنفّذ قبل كده. `RecoveryModule.sql` مش من الشغل.

## 12-H124 — باب الجوب أوردر اتظبط (2026-11-05)
الزر اتشال من شاشة أمر التشغيل. الصفحة بقت `/products/{id}/job-spec`. بتتفتح بعد «حفظ وإرسال للتسعير»، وزر على المنتج طول ما الحالة انتظار تسعير أو طلب تعديل. أمر التنفيذ لسه ما اتبناش. مفيش سكربت ومفيش commit.

## 12-H125 — قائمة النشر للمستخدم (2026-11-05)
لسه ما نشرش. الجديد: JobSpec وSpecFieldsEditor وSpecValueRows وSpecAnswerSummary وProductVariables وصفحات Spec والنماذج والخدمة. التعديل: ProductForm وProducts وعروض السعر وSidebarNav وProgram وProductComponent وdb24804Context. السكربت المطلوب لو الجداول مش موجودة: ProductVariables.sql. ProductComponentLink.sql اتنفّذ. ComponentImages.sql مرة واحدة للصور. RecoveryModule.sql ممنوع. ملفات الـ BOM متتنشرش.

## 12-H126 — تصحيح قائمة الملفات (2026-11-11)
المستخدم رفض قائمة كل الملفات غير المنشورة. المطلوب ملفات محادثة الجوب أوردر فقط. الجديد: JobSpec.razor. المعدّل: ProductForm.razor، وفيه كمان شغل المتغيرات القديم. InvoiceJobOrder.razor مفيش فرق صافٍ. مفيش سكربت جديد في المحادثة دي.

## 12-H127 — مراجعة الجوب أوردر لعدة منتجات (2026-11-11)
المستخدم سأل: لو العميل عليه عدة منتجات مش منتج واحد، هتعمل إيه؟ مراجعة فقط، مفيش تنفيذ.
الصفحة الحالية `/products/{id}/job-spec` بتفتح آخر منتج اتبعت. الملف القديم `/products/job-order/{PartyId}` يجمع منتجات العميل لكنه PDF وأمر تشغيل، ومش الباب المطلوب.
الاقتراح غير المنفّذ: جوب أوردر واحد للعميل لكل المنتجات المنتظرة للتسعير أو طلب التعديل، كل منتج بقسمه، من غير أسعار ومن غير تجميد. بعد الإرسال نفتح صفحة العميل لو المنتج مربوط بعميل. المنتجات المسعّرة القديمة متتخلطش. أمر التنفيذ لسه بعد الاتفاق.

## 12-H128 — الجوب أوردر القديم هيتلغى لاحقًا (2026-11-11)
المستخدم قال سيبك من الجوب أوردر القديم، لأنه هيتلغى في مرحلة لاحقة ويتستبدل بالجديد. متعملش التصميم عليه، ومتفتحش منه، ومتمسحهوش دلوقتي. الصفحة الجديدة هي البديل. مفيش تنفيذ في الرسالة دي.

## 12-H129 — مقترح الجوب أوردر لعدة منتجات (2026-11-11)
مراجعة فقط، مفيش تنفيذ. الصفحة الحالية لمنتج واحد غلط قبل النشر. المقترح: ملف واحد للعميل على `/customers/{PartyId}/job-spec` لكل المنتجات المنتظرة أو طلب التعديل، من غير أسعار ومن غير تجميد. بعد الإرسال زرار «منتج تاني لنفس العميل» والعميل متعبّى، وزرار فتح الملف. منتج بلا عميل يفضل لوحده. مفيش جدول جديد. القديم مش هيتمسح دلوقتي. أمر التنفيذ لسه بعد الاتفاق.

## 12-H130 — الجوب أوردر بقى ملف العميل (2026-11-11)
اتنفّذ من غير سكربت ومن غير مسح القديم. `JobSpec.razor` بقى `/customers/{PartyId}/job-spec` لكل المنتجات المنتظرة أو طلب التعديل، ومن غير أسعار. `/products/{id}/job-spec` يحوّل لصفحة العميل لو المنتج مربوط بعميل، ولو من غير عميل يفضل لوحده. `ProductForm.razor`: بعد الإرسال للتسعير الصفحة تفضل وفيها اختيار منتج تاني لنفس العميل أو فتح الجوب أوردر. الزر على المنتج يفتح ملف العميل. أمر التنفيذ لسه ما اتبناش.

## 12-H131 — باب الجوب أوردر: سؤال فقط (2026-11-11)
المستخدم سأل أيهما أصح: فتح الجوب أوردر من صفحة تعديل المنتج أم من قائمة المنتجات حسب العميل. مفيش تنفيذ. الرأي: القائمة حسب العميل هي الباب الأساسي لأن الملف للعميل. صفحة المنتج زر تحويل لنفس الملف بعد الإرسال، مش باب مستقل.

## 12-H132 — باب الجوب أوردر من قائمة المنتجات (2026-11-11)
المستخدم قال عدّل، وإنه نسخ آخر ملفين: JobSpec.razor وProductForm.razor. الاتنين ما اتلمسوش في الخطوة دي. التعديل في Products.razor فقط: زر «الجوب أوردر» يفتح بحث عميل ثم `/customers/{id}/job-spec`. زر «امر تشغيل عميل» القديم فضل على `/products/job-order/{id}`. صفحة المنتج فضل اختصار. الملف فيه كمان تعديل قديم: الضغط على سطر المنتج يفتح التعديل.

## 12-H133 — ProductForm يفضل آخر تعديل (2026-11-11)
المستخدم سأل يرجع آخر تعديل ProductForm ولا يسيبه. الإجابة: يسيبه. القائمة هي الباب الأساسي، وصفحة المنتج اختصار لنفس الملف وزر منتج تاني لنفس العميل. مترجعوش.

## 12-H134 — كل المنتجات وشاشة الجوب أوردر (2026-11-11)
المستخدم رفض فلتر انتظار التسعير. الملف يعرض كل منتجات العميل بكل التفاصيل، من غير أسعار. شاشة مستقلة `/job-spec` من القائمة الجانبية للبحث باسم العميل. زر قائمة المنتجات فضل. صفحة إضافة وتعديل المنتج اختصار فقط، ومفيش بحث عميل عليها. ProductForm ما اتلمسش.

## 12-H135 — تحسين صفحة الجوب أوردر (2026-11-11)
اتشال النص العامي. زر الإضافة بقى «إضافة منتج آخر» بأيقونة. الكروت وشاشة البحث اتظبطوا. رقم الفاتورة يظهر جنب المنتج لو مربوط بفاتورة بيع غير ملغية، وفقط لمن لديه صلاحية `frm_PartiesInvoices:View` أو الأدمن. فواتير مدير الحسابات المحمية تفضل مخفية عن غير المصرح. الملف المتغير: JobSpec.razor فقط.

## 12-H136 — هيدر وفلاتر صفحة العميل (2026-11-11)
صفحة `/customers/{id}/job-spec`: هيدر فيه اسم العميل وتليفونه ونسخ الرقم، وفلاتر الكل / تم التسعير / لم يتم التسعير / مرتبطة بفاتورة / بدون فاتورة. كلمة Priced والحالات الإنجليزية بتترجم. الفاتورة والمنتج يتفتحوا في صفحة جديدة. الملف: JobSpec.razor فقط.

## 12-H137 — مسار المصنع بعد الإرسال للتسعير (2026-11-11)
شرح واقتراح فقط، مفيش تنفيذ. اليوم: إشعار لكل منتج يفتح شاشة المنتج، والمصنع يدخل التكلفة والمدة فتصير الحالة تم التسعير، والبديل من تاب المنتج. الجوب أوردر عرض فقط. الاقتراح: إشعار واحد لملف العميل، والمصنع يرد من الجوب أوردر بتسعير أو بديل أو ملاحظة. أمر التنفيذ لسه بعد الاتفاق.

## 12-H138 — تجربة رد المصنع من الجوب أوردر (2026-11-11)
اتنفّذ للتجربة. الإشعار للمصنع بقى مرة في اليوم لكل عميل ويفتح `/customers/{id}/job-spec`. على المنتج المستني رد: تسعير أو بديل أو ملاحظة. البديل اتسجل من غير تكلفة لأن خدمة البديل الحالية ترفض الحفظ بغير تكلفة. صور البديل لسه من شاشة المنتج. الملاحظة في PriceHistory بنوع FactoryInquiry، مفيش جدول جديد. الملفات: JobSpec.razor وProductForm.razor.

## 12-H139 — ملف طباعة الجوب أوردر (2026-11-11)
زر الطباعة بقى ينزّل PDF بدل طباعة الشاشة. الملف من غير أسعار، وفيه المواصفات والمكونات والبدائل والملاحظات، وجملة إنه مش أمر تنفيذ. الملفات: JobSpec.razor وServices/JobSpecPdfBuilder.cs. الاستفسار لسه اقتراح: يروح لصاحب المنتج مش لكل المبيعات، ومفيش تنفيذ له في الخطوة دي.

## 12-H140 — استفسار المصنع (2026-11-11)
زر «استفسار» على كل منتج للمصنع، مع اختيار المنتج كله أو قطعة. يتسجل في PriceHistory بنوع FactoryInquiry من غير جدول. الإشعار يروح لصاحب المنتج، ولو مش معروف لمدير المبيعات، ويفتح نفس الجوب أوردر على المنتج. زر «كل الاستفسارات» للملف، و«استفسارات المنتج» للمنتج، والتبديل بينهم في نفس النافذة. التسعير والبديل فضلوا على حالات الانتظار. الملف: JobSpec.razor فقط.

## 12-H141 — صفحات الطباعة لكل منتج (2026-11-11)
شكل الغلاف فضل. كل منتج يبدأ صفحة مستقلة، ولو المواصفات أو الصور زادت يكمل في الصفحة التالية مع نفس شريط الاسم. الصور كبرت واتظبطت على 220 نقطة، صورتين في الصف، والصورة الواحدة أكبر. التوقيعات انتقلت لصفحة اعتماد في الآخر. الملف: Services/JobSpecPdfBuilder.cs فقط.

## 12-H142 — مسار إشعارات الاستفسار (2026-11-11)
استفسار المصنع يروح لصاحب المنتج، ومدير المبيعات، والمدير العام. لو صاحب المنتج مش معروف يروح لدور المبيعات. رد المبيعات أو مدير المبيعات أو المدير العام يرجع للمصنع ومدير الإنتاج. قائمة «الاستفسار عن» بقت قائمة عادية ظاهرة مش قائمة تفتح يمين. المدير العام يقدر يفتح الملف من الإشعار. الملف: JobSpec.razor فقط.

## 12-H143 — زر استفسار واحد (2026-11-11)
زر «رد» اتشال. زر واحد «استفسار» على المنتج. المصنع ومدير الإنتاج ومدير المصنع يوصلوا لصاحب المنتج ومدير المبيعات والمدير العام. المبيعات ومدير المبيعات والمدير العام يوصلوا للمصنع ومدير الإنتاج. الأدمن يتبع آخر رسالة. الملف: JobSpec.razor فقط.

## 12-H144 — قرار المبيعات على الجوب أوردر (2026-11-11)
للمبيعات: اعتماد البديل من غير نسخ أسعار ومن غير أمر تنفيذ، وطلب تعديل يوصل للمصنع ومدير الإنتاج. بعد رد المصنع بالتسعير أو بديل جديد، طلب التعديل يتقفل. اعتماد السعر لسه على شاشة المنتج. الملف: JobSpec.razor فقط.

## 12-H145 — عرض السعر يرفض بديل من غير سعر بيع (2026-09-03)
مراجعة العرض أثبتت إن اختيار الأصلي أو البديل مربوط. التنفيذ قفل ثغرة السعر فقط، من غير أمر تنفيذ ومن غير أسعار على الجوب أوردر.
`QuotationForm.razor`: اختيار بديل من غير سعر بيع ما يغيّرش السطر، والقائمة تعلّمه «من غير سعر بيع»، والحفظ يرفضه. الإضافة لسه بتبدأ على الأصلي، والمبيعات تختار البديل بإيدها لو سعره متسجل على شاشة المنتج.
`QuotationService.cs`: الحفظ يرفض البديل لو سعر بيع الباقة صفر بعد جلب الأسعار من قاعدة البيانات. سقف الخصم بقى يتبع سعر بيع المواصفة المختارة، مش سعر المنتج الأصلي. التكلفة لسه تتبع البديل، ولو فاضية تفضل صفر ومش بتمنع الحفظ.
مفيش build ومفيش commit. الملفات: QuotationForm.razor وQuotationService.cs فقط.

## 12-H146 — لون خط أزرار قائمة عروض السعر (2026-09-03)
الأزرار التلاتة المنبثقة من الزر العائم كانت خلفية بيضاء وخط فاتح، فالنص مش واضح. الخط والأيقونة بقوا كحلي على الأبيض. الملف: Components/Pages/Quotations/QuotationsList.razor فقط. مفيش build ومفيش commit.

## 12-H147 — سعر البيع من تكلفة الجوب أوردر (2026-09-03)
حفظ تسعير المصنع في `JobSpec.razor` بقى يجيب نسب الربح المفعلة ويحسب سعر البيع: التكلفة × (1 + النسبة) ثم التقريب لأقرب 100 لأعلى، زي شاشة المنتج. الباقة من غير تكلفة يتصفّر سعر بيعها. لو مفيش نسب مفعلة الحفظ يقف. البديل لسه من غير تكلفة ومن غير سعر بيع. مفيش أمر تنفيذ. الملف: JobSpec.razor فقط. مفيش build ومفيش commit.

## 12-H148 — تاريخ أسعار الجوب أوردر على شاشة المنتج (2026-09-03)
تسعير الجوب أوردر بيسجل التكلفة وسعر البيع في `PriceHistory` بأنواع شاشة المنتج: `CClass_Cost` و`CClass_Sale` ونفسها لـ Premium وElite. السطر اللي ما اتغيرش ما يتسجلش. السبب «تسعير من الجوب أوردر» ظاهر في سجل تغييرات التسعير. الملفات: JobSpec.razor وProductForm.razor. مفيش build ومفيش commit.

## 12-H149 — وقفة الصباح: الخطة وما اتكتب وما باقي (2026-09-03)
المستخدم طلب تحديث الذاكرة ومراجعة الخطة عشان الصبح نكمل على طول. مفيش كود في الرسالة دي.

### اتكتب محليًا من دورة المبيعات، ولسه مش مترجم ومش منشور
1. المنتج الأصلي بالمتغيرات والإرسال للتسعير، وملف الجوب أوردر لكل منتجات العميل من القائمة. من غير أسعار على الكروت، ومش أمر تشغيل.
2. المصنع من الجوب أوردر يسعّر التكلفة والمدة. سعر البيع بيتحدث من نسب الربح المفعلة، والتقريب لأقرب 100 لأعلى. التكلفة وسعر البيع بيتسجلوا في تاريخ أسعار شاشة المنتج بالأنواع `CClass_Cost` و`CClass_Sale` ومثلها Premium وElite، والسبب «تسعير من الجوب أوردر». لو مفيش نسب مفعلة الحفظ يقف.
3. المبيعات تعتمد البديل أو تطلب تعديل من نفس الملف. الاعتماد مواصفة فقط: من غير نسخ أسعار، ومن غير حالة تسعير، ومن غير أمر تنفيذ. الاستفسار زر واحد.
4. عرض السعر الحالي فيه اختيار الأصلي أو البديل المعتمد. إضافة الصنف تبدأ على الأصلي، والاختيار يدوي. بديل من غير سعر بيع ما يتختارش وما يتحفظش. سقف الخصم يتبع سعر المواصفة المختارة. مدة العرض للعرض ولتاريخ الفاتورة لو اتحولت، ومش بدء تصنيع.
5. لون خط الأزرار التلاتة في الزر العائم بقائمة عروض السعر بقى كحلي على أبيض.

### باقي جوه الدورة، ومش أمر تنفيذ
- اقتراح البديل من الجوب أوردر من غير تكلفة ومن غير سعر بيع. متغيرات البديل وصوره لسه من شاشة المنتج. المستخدم ما أكّدش إضافة خانات تكلفة للبديل.
- الإضافة للعرض ما بتختارش البديل المعتمد لوحدها. متعملهاش تلقائي إلا لو طلب.
- تكلفة البديل لو فاضية بتظهر صفر في العرض والتقارير، ومش بتمنع الحفظ.
- مفيش تجربة عند المستخدم، ومفيش `dotnet build`.

### مؤجّل لحد اتفاق منفصل
أمر التنفيذ المجمد، وزر تعديل الأدمن، وخطة الإنتاج، والمخازن، وصور المكونات في أمر التشغيل. القديم `CustomerJobOrder.razor` ما يتمسحش وما يتعملش عليه تصميم. `RecoveryModule.sql` ممنوع. `ProductComponentLink.sql` متنفّذ. `ComponentImages.sql` مرة واحدة لو لسه. مفيش سكربت جديد ومفيش commit.

### آخر ملفات الجولة لو لسه ما اتتنسخوش
`Components/Pages/Sales/JobSpec.razor` و`Components/Pages/ProductForm.razor` و`Components/Pages/Quotations/QuotationForm.razor` و`Services/QuotationService.cs` و`Components/Pages/Quotations/QuotationsList.razor`. الطباعة لو لسه: `Services/JobSpecPdfBuilder.cs` فقط. متعيدش قائمة كل غير المنشور.

### بداية الصباح
اقرأ 12-H149. متبدأش أمر تنفيذ. متفترضش النسخ. أول سؤال: جرّب المسار ولا نضيف تكلفة البديل في الجوب أوردر عشان سعر بيعه يتحسب بنفس النسب.

## 12-H150 — تكلفة البديل وسعر بيعه من الجوب أوردر (2026-09-03)
المستخدم وافق إن المصنع يكتب البديل بنفس فكرة التسعير. التنفيذ: خانات تكلفة الباقات في اقتراح البديل، وسعر البيع يتحسب من النسب ويتحفظ على البديل نفسه مش على المنتج. الحالة تفضل مقترح، والاعتماد لسه عند المبيعات ومن غير نسخ أسعار المنتج ومن غير تصنيع. التاريخ في شاشة المنتج بأنواع تكلفة بديل وبيع بديل، والسبب فيه اسم البديل. الكارت من غير أسعار. المتغيرات والصور لسه من شاشة المنتج. الملفات: JobSpec.razor وProductForm.razor. مفيش build ومفيش commit.

## 12-H151 — متغيرات البديل من الجوب أوردر (2026-09-03)
اقتراح البديل بقى فيه نفس خانات المتغيرات والمقاسات، بقيم مستقلة عن المنتج. الحفظ على مالك البديل بعد ما ياخد رقمه. الكارت وعرض السعر يعرضوا قيم البديل لو اتسجلت. الصور لسه من شاشة المنتج. مفيش سكربت ومفيش تصنيع. الملف: JobSpec.razor فقط. مفيش build ومفيش commit.

## 12-H152 — صور البديل من الجوب أوردر (2026-09-03)
اقتراح البديل يقبل حتى 6 صور، كل واحدة 5MB، على جدول صور البديل الحالي ومن غير سكربت. أول صورة أساسية. الكارت والطباعة يعرضوها لأنهم كانوا بيقرأوا صور البديل. مفيش تصنيع. الملف: JobSpec.razor فقط. مفيش build ومفيش commit.

## 12-H153 — أمر التنفيذ بعد الفاتورة (2026-09-03)
المستخدم أكد إن أمر التنفيذ بعد الفاتورة، وطلب تذكر خطة الإنتاج ومراحل التصنيع. الصفحة الجديدة `/sales/invoices/{id}/execution` من زر على فاتورة البيع، مش من أمر التشغيل القديم. الإنشاء للمبيعات بعد الفاتورة، والمدة تبدأ من لحظة الإنشاء. المواصفة بتتجمد. خطة الإنتاج ست مراحل وحالتها لم تبدأ، ومفيش تحريك للمراحل في الخطوة دي. طلب التعديل للأدمن فقط. المصنع يشوف الأمر بعد إنشائه. السكربت مرة واحدة: `Database/ExecutionOrder.sql`. الملفات: ExecutionOrder.razor وInvoiceDetails.razor والنماذج وملف السياق. مفيش build ومفيش commit. المخازن ما اتلمستش.

## 12-H154 — إصلاح تعارض اسم أمر التنفيذ (2026-09-03)
الصفحة كانت اسمها `ExecutionOrder` زي النموذج، فالمترجم خلط بينهم. الصفحة بقت `ExecutionOrderPage.razor` والرابط نفسه `/sales/invoices/{id}/execution`. امسح الملف القديم `ExecutionOrder.razor` لو اتتنسخ. مفيش build ومفيش commit.

## 12-H155 — فتح أمر التنفيذ وتحريك المراحل (2026-09-03)
الفتح من فاتورة البيع: القائمة الفواتير، افتح الفاتورة، زر «أمر التنفيذ» جنب الطباعة. مش من أوامر التشغيل القديمة ولا الجوب أوردر. المصنع يفتح نفس الصفحة من الإشعار بعد الإنشاء. تحريك المراحل للمصنع أو مدير الإنتاج أو الأدمن، مرحلة حالية فقط: لم تبدأ ثم بدأت ثم خلصت. المبيعات تشوف ومش تحرّك. مفيش مخازن. الملف: ExecutionOrderPage.razor. مفيش سكربت جديد ومفيش commit.

## 12-H156 — باب أمر التنفيذ والاعتماد والخطة (2026-09-03)
الباب من القائمة `/execution` بالبحث عن العميل، مش من فاتورة البيع. الزر اتشال من الفاتورة. البائع يسجّل الاعتماد بموافقة العميل، وتاريخ الاعتماد هو لحظة التسجيل، وتاريخ التنفيذ = الاعتماد + أكبر مدة. الإشعار للمصنع ومدير الإنتاج بعد الاعتماد فقط، وقبل كده مش ظاهر لهم. خطة الإنتاج يحفظها مدير الإنتاج بعد الفتح، والمصنع يحرّك المرحلة الحالية. الملفات: ExecutionOrderPage.razor وSidebarNav.razor وInvoiceDetails.razor. مفيش سكربت جديد ومفيش commit.

## 12-H157 — مفتاح أمر التنفيذ (2026-09-03)
تسجيل الدخول وقع لأن `ExecutionOrderLine` و`ExecutionStage` مفتاحهم مش باسم الكلاس، فـ EF ما عرفوش. اتضاف `[Key]` و`[Table]` على النماذج التلاتة. الملف: Models/ExecutionOrder.cs فقط. مفيش سكربت جديد ومفيش commit.

## 12-H158 — مفتاح سطر أمر التنفيذ فعليًا (2026-09-03)
النسخة اللي اتسلمت قبل كده كان فيها مفتاح الرأس بس، ومفتاح `ExecutionOrderLine.LineId` و`ExecutionStage.StageId` ما اتسجلش. اتضاف `[Key]` على الاتنين، و`HasKey` في `OnModelCreatingPartial` داخل `Models/db24804Context.B2B.cs`. مفيش سكربت ومفيش commit.

## 12-H159 — فتح العميل في أمر التنفيذ (2026-09-03)
اختيار العميل ما كانش بيغيّر الشاشة لأن الصفحة واحدة على ثلاث روابط، والتحميل كان في `OnInitializedAsync` بس. بقى في `OnParametersSetAsync` زي الجوب أوردر. التصميم اتوسع لعرض الصفحة: هيدر كحلي، كروت عملاء أكبر، وجدول فواتير أعرض. الملف: `Components/Pages/Sales/ExecutionOrderPage.razor` فقط. مفيش سكربت ومفيش commit.

## 12-H160 — عرض الفاتورة ومنتجاتها قبل الاعتماد (2026-09-03)
الاعتماد مش شرط للاطلاع. أمر التنفيذ يعرض الفاتورة وكل منتجاتها وصورها، ويفتح الجوب أوردر في تاب جديد. الاعتماد نافذة تأكيد: تاريخ التسليم في الفاتورة أو تاريخ جديد، ويُحفظ على الأمر من غير تعديل الفاتورة. الصياغة اتظبطت. الملف: `Components/Pages/Sales/ExecutionOrderPage.razor` فقط. مفيش سكربت ومفيش commit. المصنع لسه يشوف الأوامر المعتمدة فقط في القائمة.

## 12-H161 — فصل الخطة وشاشة منتجات الإنتاج (2026-09-03)
زر عرض الفاتورة يفضل لمن يملك صلاحية فاتورة البيع، ومش لطاقم المصنع لأن شاشة الفاتورة بترجّعهم لمشتريات المصنع. فروع المعرض مالهاش دور مستقل؛ الزر مش بيوسّع صلاحيتهم. خطة الإنتاج والمراحل اتشالت من أمر التنفيذ، ومفيش صرف خامات ومفيش مخازن. شاشة جديدة `/factory/production-products` لـ Admin وfactory وFactoryManager وProductionManager فقط، بلا أسعار. الملفات: ExecutionOrderPage.razor وSidebarNav.razor وFactoryProductionProducts.razor. مفيش سكربت ومفيش commit.

## 12-H162 — أوامر الإنتاج وخطة التصنيع (2026-09-03)
قائمة `/factory/production-products` بقت أوامر تنفيذ: الرقم والعميل وفاتورة أو بيع حسب الصلاحية، والضغط يفتح التفاصيل. خطة الإنتاج شاشة `/factory/production-plans` بمراحل وتواريخ وتوازي وجودة. صرف الخامات سجل على المرحلة ولا يخصم مخزون المعرض ولا ينشئ مخازن. السكربت مرة واحدة: `Database/ProductionPlan.sql` بعد ExecutionOrder.sql. مفيش commit.

## 12-H163 — شكل المراحل ولوحة التصنيع (2026-09-03)
كل مرحلة في خطة الإنتاج تعرض بداية ونهاية وعدد أيام محسوب تلقائيًا. المرحلة التابعة لا تبدأ قبل اعتماد الجودة على انتهاء السابقة. مفيش دور جودة مستقل في النظام؛ الاعتماد لمدير الإنتاج ومدير المصنع والأدمن. لوحة `/factory/production-dashboard` تعرض العميل والمرحلة الحالية والتأخير. مفيش سكربت جديد ومفيش commit.

## 12-H164 — بداية ونهاية المرحلة ظاهرة (2026-09-03)
المستخدم قال إن `/factory/production-plans/1` ما نفّذتش طلبه. السبب: الأيام كانت المدخل، والتواريخ كانت بتتعمله تاني وبتختفي في الشكل. دلوقتي تاريخ البداية وتاريخ النهاية هما المدخل، وعدد الأيام يتحسب تلقائيًا بجانبهما ولا يتكتب. المرحلة التالية لسه ممنوعة قبل اعتماد الجودة. لوحة `/factory/production-dashboard` تعرض العميل والمرحلة الحالية وبدايتها ونهايتها وأيامها والتأخير. مفيش سكربت ومفيش commit.

## 12-H165 — إعادة تصميم شاشتي الخطة والمتابعة (2026-09-03)
المستخدم رفض شكل الشاشتين. السبب: تصميم خاص بمربعات سوداء وأزرار، مش لغة شاشات الفواتير. الاتنين اتبنوا على هيدر كحلي/ذهبي وجدول MudTable زي فواتير الشراء. البداية والنهاية لسه هما المدخل، والأيام تتحسب بجانبهما وفي عمود الجدول. اعتماد الجودة لسه البوابة. الحفظ ما بيناديش RescheduleAsync. مفيش سكربت ومفيش commit.

## 12-H166 — مراجعة ربع ساعة للخطة والتنفيذ (2026-09-03)
المستخدم طلب تحديث الذاكرة، ومراجعة هادية، وملاحظات، وإيه الفاضل، ومراجعة الخطة سوا. مفيش كود جديد في الجولة دي ومفيش commit.

الساري اللي بيغلب الملفات القديمة:
- خطة الإنتاج شاشة مستقلة. التوازي بالأطول. السقف تاريخ التنفيذ. البداية والنهاية مدخل، والأيام تتحسب. المرحلة التابعة لا تبدأ قبل اعتماد انتهاء السابقة. الاعتماد لـ Admin وProductionManager وFactoryManager، ومش لدور factory ومفيش دور جودة مستقل.
- الصرف سجل اسم وكمية. التعذر إشعار لمدير الإنتاج وما يغيّرش التاريخ. مفيش مخازن جديدة ومفيش خصم مخزون المعرض.
- زر فاتورة البيع مخفي عن طاقم المصنع.
- المرحلة 5 و6 و7 ما تبدأش من غير طلب. مرحلة فروع المصنع الملغاة ما تترجعش.

اللي اتراجع في الكود:
- الحفظ في ProductionPlanPage ما بيناديش RescheduleAsync. الدالة لسه موجودة وميتة، ولو اتندت هتمسح التواريخ المدخلة.
- CanStart ينتظر Done وQualityStatus == Approved للسابق المربوط فقط. مرحلة من غير «لا تبدأ إلا بعد» تبدأ مع الحفظ. ده أهم فرق عن جملة «المرحلة التالية».
- الداشبورد يحسب التأخير على تاريخ التنفيذ، مش على نهاية المرحلة. لو فيه أكتر من مرحلة شغالة، التواريخ المعروضة لأول واحدة بس.
- اعتماد أمر التنفيذ يخزن أطول Period، لكن تاريخ التنفيذ اختيار حر ومش مربوط بالمدة. إشعار الاعتماد بيبني رابط زايد: /sales/invoices/{id}/execution/{id} لأن جرس الإشعار بيلصق RelatedId. رابط الخطة نفسه سليم.
- طلب التعذر بيتسجل وحالته Pending ومفيش شاشة تقفله.
- بعد الحفظ مفيش تعديل تواريخ ومفيش إعادة فتح.
- NEXT_PLAN.md متأخر عن الواقع، وFACTORY_BRANCH_PLAN لسه بيقول المدة مجموع. الملف الساري FACTORY_EXECUTION_PLAN مع تصحيحات المستخدم فوق.

الشكل الجديد لخطة الإنتاج والداشبورد اتكتب على ستايل فواتير الشراء، ولسه المستخدم ما أكّدش إنه مقبول.

## 12-H167 — قرارات المراجعة مع المستخدم (2026-09-03)
المستخدم راجع ثلاث نقط وطلب توضيح الرابعة.

- كل مرحلة لازم لها اعتماد جودة. وكل مرحلة لها موظف ومسؤول جودة. لسه مش متحدد: الموظف ومسؤول الجودة من المستخدمين ولا من موظفي الموارد البشرية، ومين اللي يقدر يضغط الاعتماد. مفيش دور جودة مستقل اتضاف. التوازي بالأطول لسه ساري لحد ما المستخدم يلغيه.
- «متأخر» يتحسب على تاريخ التنفيذ وعلى نهاية المرحلة. لو المرحلة عدّت نهايتها ولسه شغالة تبان متأخرة حتى لو أمر التنفيذ لسه في الموعد.
- تاريخ وميعاد التسليم في الفاتورة لازم يساوي تاريخ أمر التنفيذ، لأن المستخدم قال إن ده الاتفاق. ده بيتعارض مع 12-H160 اللي سجّل اختيار تاريخ الفاتورة أو تاريخ جديد من غير تعديل الفاتورة. الآلية لسه مش متقفلة: قفل الأمر على تاريخ الفاتورة، ولا كتابة التاريخ الجديد في الفاتورة كمان.
- سؤال تعديل التواريخ بعد الحفظ: المستخدم طلب توضيحه قبل الإجابة. الوضع الحالي إن الحفظ يقفل التواريخ.

لسه من غير كود. مفيش سكربت ومفيش commit.

## 12-H168 — قفل الخطة بعد الحفظ والناس على المرحلة (2026-09-03)
المستخدم وضّح، ومفيش كود في الجولة دي.

- بعد حفظ الخطة التواريخ تتقفل. التغيير بعدها مش تعديل مباشر: لازم سبب مكتوب، وموافقة، وإشعارات. لحد الموافقة التاريخ القديم هو الساري. مين بيوافق لسه مش متحدد.
- موظف المرحلة ومسؤول الجودة من مستخدمي النظام، وشرط إن المستخدم مربوط بموظف موجود (`User.EmployeeId`). مش اسم حر ومش أي مستخدم بلا موظف.
- تاريخ الفاتورة = تاريخ أمر التنفيذ: المستخدم أجّلها. متعملهاش دلوقتي، ومتمسحش 12-H160 لحد المناقشة.
- «متأخر» على تاريخ التنفيذ وعلى نهاية المرحلة لسه ساري من 12-H167. كل مرحلة لازم لها اعتماد جودة، ولكل مرحلة موظف ومسؤول جودة.

مفيش سكربت ومفيش commit.

## 12-H169 — مين يوافق ومين يعتمد (2026-09-03)
- تغيير تاريخ مرحلة بعد الحفظ: الطلب بسبب مكتوب، ويوافق عليه مدير الإنتاج أو الأدمن. لحد الموافقة التاريخ القديم ساري، وبعدها إشعار. مدير المصنع مش من الموافقين على التغيير.
- اعتماد انتهاء المرحلة: مسؤول الجودة المعيّن على المرحلة فقط. مش أي أدمن أو مدير. لو المسؤول مش متحدد، الاعتماد يتوقف لحد ما يتحدد.
- لسه بلا كود. تاريخ الفاتورة مقابل أمر التنفيذ مؤجّل. مفيش سكربت ومفيش commit.

## 12-H170 — تنفيذ قرارات المراجعة (2026-09-03)
اتنفّذ من غير لمس تاريخ الفاتورة، لأن المستخدم أجّله.

- كل مرحلة لها موظف ومسؤول جودة، من مستخدم نشط مربوط بموظف (`User.EmployeeId`) وحالته نشط أو بالإجازة. لا يكونان نفس الشخص. الحفظ ممنوع لو التعيين ناقص.
- اعتماد انتهاء المرحلة لمسؤول الجودة المعيّن فقط، حتى لو الأدمن فاتح الشاشة. لو مش معيّن، الاعتماد متوقف. المعيّن يفتح خطته من الإشعار حتى لو مش من أدوار المصنع. القائمة لسه لطاقم المصنع.
- بعد الحفظ التواريخ مقفولة. التغيير طلب بسبب وتاريخين جديدين. التاريخ القديم ساري لحد موافقة مدير الإنتاج أو الأدمن. مدير المصنع لا يوافق. الرفض يسيب التاريخ القديم. السقف لسه تاريخ التنفيذ، ومفيش `RescheduleAsync`.
- «متأخر» على تاريخ التنفيذ وعلى نهاية مرحلة لسه شغالة. لو فيه أكتر من مرحلة شغالة، تواريخها كلها ظاهرة.
- التعذر يتقفل من مدير الإنتاج أو الأدمن، وما يغيّرش تاريخ التنفيذ.
- رابط إشعار اعتماد أمر التنفيذ ما بقاش يتكرر: `/sales/invoices/{id}/execution` من غير id زايد. نفس الإصلاح في صفحة الإشعارات.

السكربت مرة واحدة، والمستخدم يشغّله: `Database/ProductionStagePeople.sql` بعد ProductionPlan.sql. الملفات: ProductionPlan.cs، db24804Context.ProductionPlan.cs، db24804Context.B2B.cs، ProductionPlanPage.razor، ProductionDashboard.razor، FactoryProductionProducts.razor، FactoryProductionOrder.razor، NotificationBell.razor، NotificationsPage.razor. مفيش commit. تاريخ الفاتورة = تاريخ الأمر لسه مؤجّل.

## 12-H171 — لوحة متابعة جانت (2026-09-03)
المستخدم طلب تصميم متابعة التصنيع بشكل احترافي: جانت، شارات، وواضح إن أمر العميل في مرحلة، عدّى كام، باقي كام، ولو فيه تأخير، وتوليب. الملف `Components/Pages/Production/ProductionDashboard.razor` بس. كل أمر كارت: جملة الحالة، شارات، شريط مراحل متوازي بالمسارات، خط اليوم، علامة تاريخ التنفيذ، وخطوات المراحل. التأخير لسه على نهاية المرحلة وعلى تاريخ التنفيذ. الضغط يفتح الخطة. مفيش سكربت ومفيش commit. اقتراحات لسه من غير تنفيذ: حمل الموظفين، عنق الزجاجة، شارة التعذر، فلتر مسؤول الجودة.

## 12-H172 — ترقية لوحة المتابعة (2026-09-03)
المستخدم قال إن الجانت ممتاز وفيه أفضل. الملف `ProductionDashboard.razor` فقط. كل أمر بقى كارت: حلقة الاعتماد، جملة الحالة، شارة في الموعد أو متأخر، أربعة أرقام، مسار مراحل مقروء، وجانت فيه تعبئة الأيام اللي عدّت وخط اليوم وعلامة التنفيذ. التوليب على الحلقة والمسار والشريط. مفيش سكربت ومفيش commit.

## 12-H173 — موقف الخطة بعد قبول لوحة المتابعة (2026-09-03)
المستخدم قبل لوحة متابعة التصنيع: «ممتاز جدًا». طلب تحديث الذاكرة، ومراجعة الخطوة التالية، وتوضيحها. مفيش كود في الجولة دي ومفيش commit.

المرحلة 4 من خطة المصنع شغالة على الشاشات: أوامر الإنتاج، تفاصيل الأمر، خطة مستقلة، ومتابعة جانت. الساري: البداية والنهاية مدخل والأيام تلقائية، التوازي بالأطول، السقف تاريخ التنفيذ، الصرف سجل، التعذر يوصل لمدير الإنتاج ويتقفل من غير تغيير التاريخ، التواريخ تتقفل بعد الحفظ وطلب التغيير يوافقه مدير الإنتاج أو الأدمن، الموظف ومسؤول الجودة مستخدم مربوط بموظف، الاعتماد لمسؤول الجودة المعيّن فقط، التأخير على نهاية المرحلة وعلى تاريخ التنفيذ. زر الفاتورة مخفي عن طاقم المصنع. السكربت المطلوب عند المستخدم: `Database/ProductionStagePeople.sql` بعد ProductionPlan.sql.

لسه مفتوح ومش متكتب:
- تاريخ تسليم الفاتورة يساوي تاريخ أمر التنفيذ. المستخدم أجّله في 12-H167. الكود لسه يسمح بتاريخ مختلف وما يعدّلش الفاتورة (12-H160).
- اقتراحات اللوحة من غير تنفيذ: حمل الموظفين، عنق الزجاجة، شارة التعذر المفتوح، فلتر مسؤول الجودة.
- المرحلة 5 الجزاءات، والمرحلة 6 مشتريات المصنع، والمرحلة 7 ورقة المعرض: ممنوعة لحد طلب صريح.
- `NEXT_PLAN.md` و`FACTORY_BRANCH_PLAN.md` متأخرين. الساري `FACTORY_EXECUTION_PLAN.md` مع السجلات من 12-H162.

الخطوة التالية المقترحة: نقف على تجربة المرحلة 4 عند المستخدم. لو تمام، نفتح مناقشة تاريخ الفاتورة لأنها الوحيدة المؤجّلة من المراجعة. مش نبدأ الجزاءات ولا المشتريات لوحدنا.

## 12-H174 — موظفو المراحل من فرع المصنع (2026-09-03)
المستخدم طلب إن اختيار موظفي مراحل الإنتاج يظهر حسب فرع المصنع، وقال إن كوده 3. الفلتر على `Employee.BranchId` بعد حل الفرع: كود الفرع `3` أولًا، ثم رقم الفرع 3، ثم اسم فيه «مصنع». الشاشة تعرض الاسم والكود اللي اتلقوا عشان يتأكد. موظفو المعرض ما يظهرونش في موظف المرحلة ولا مسؤول الجودة. الحفظ والبدء يرفضوا تعيينًا من خارج الفرع. الملف `ProductionPlanPage.razor` فقط. مفيش سكربت ومفيش commit. لو الاسم الظاهر مش المصنع، الكود مش 3.

## 12-H175 — موقف التصنيع الحالي والخطوة التالية (2026-09-03)
المستخدم قال إن تجربة المرحلة 4 تمام، ثم طلب فلتر موظفي الفرع، ثم طلب تحديث الذاكرة بكل اللي اتعمل وتوضيح التالي. مفيش كود جديد في الجولة دي ومفيش commit. السجل ده بيغلب 12-H163 و12-H166 و12-H169 في النقط اللي اتغيرت.

اللي اتقفل واتقبل:
- أوامر الإنتاج `/factory/production-products` رؤوس أوامر، والضغط يفتح التفاصيل. الرقم `EXE-#####`. بلا أسعار. زر الفاتورة مخفي عن factory وFactoryManager وProductionManager.
- الخطة شاشة مستقلة `/factory/production-plans/{id}` ومش على أمر التنفيذ. البداية والنهاية مدخل، والأيام تتحسب تلقائي. التوازي بالأطول. السقف تاريخ التنفيذ. الحفظ ما بيناديش RescheduleAsync، والدالة اتشالت.
- بعد الحفظ التواريخ مقفولة. التغيير طلب بسبب، والتاريخ القديم ساري لحد موافقة مدير الإنتاج أو الأدمن. مدير المصنع لا يوافق.
- كل مرحلة لها موظف ومسؤول جودة، مستخدم مربوط بموظف نشط أو بإجازة، ومش نفس الشخص. الاختيار من فرع المصنع: كود الفرع 3 أولًا، ثم رقم الفرع 3، ثم اسم فيه «مصنع». الشاشة تعرض الاسم والكود. الحفظ والبدء يرفضوا تعيينًا من خارج الفرع.
- اعتماد الانتهاء لمسؤول الجودة المعيّن فقط. المرحلة المربوطة ما تبدأش قبل اعتماده. مرحلة بلا «لا تبدأ إلا بعد» تبدأ مع الحفظ.
- الصرف سجل اسم وكمية، بلا خصم مخزون المعرض وبلا مخازن جديدة. التعذر يوصل لمدير الإنتاج ويتقفل منه أو من الأدمن، وما يغيّرش تاريخ التنفيذ.
- المتابعة `/factory/production-dashboard` لوحة جانت اتقبلت: حلقة، جملة الحالة، شارة في الموعد أو متأخر، مسار المراحل، تعبئة الأيام، خط اليوم، علامة التنفيذ، وتوليب. التأخير على نهاية مرحلة لسه شغالة وعلى تاريخ التنفيذ.
- رابط إشعار الاعتماد: `/sales/invoices/{id}/execution` من غير رقم زايد.
- السكربتات اللي المستخدم شغّلها: ExecutionOrder.sql ثم ProductionPlan.sql ثم ProductionStagePeople.sql. متعيدش تشغيلهم من الوكيل.

لسه ممنوع من غير طلب: مرحلة فروع المصنع الملغاة، الجزاءات، مشتريات المصنع، ورقة المعرض، وcommit.

المؤجّل الوحيد من المراجعة: تاريخ تسليم الفاتورة يساوي تاريخ أمر التنفيذ. 12-H160 لسه ساري في الكود: الاعتماد يقدر ياخد تاريخ الفاتورة أو تاريخ جديد من غير تعديل الفاتورة. المستخدم قال لازم يتساووا، وبعدين أجّل آلية التنفيذ. الخطوة التالية هي قفل الآلية دي، ومش الجزاءات ولا تحسينات اللوحة.

`NEXT_PLAN.md` و`FACTORY_BRANCH_PLAN.md` متأخرين. الساري: `FACTORY_EXECUTION_PLAN.md` مع السجلات من 12-H162، والتصحيحات فوق.

## 12-H176 — تاريخ أمر التنفيذ = تاريخ الفاتورة (2026-09-03)
المستخدم ساب اختيار الآلية. الأفضل: الفاتورة هي المصدر، وأمر التنفيذ ياخد تاريخ تسليمها من غير تاريخ تاني، ومن غير تعديل الفاتورة من شاشة الاعتماد. لو الفاتورة بلا تاريخ، الاعتماد يتوقف. المدة الأطول تحذير فقط، ومش بتغيّر التاريخ. الأوامر القديمة المختلفة ما اتعدلتش، والشاشة بتبيّن الفرق. الملف: `Components/Pages/Sales/ExecutionOrderPage.razor` فقط. مفيش سكربت ومفيش commit. تعديل تاريخ الفاتورة بعد الاعتماد لسه ما بيحدّثش الأمر تلقائيًا.

## 12-H177 — الإنتاج يبدأ من أمر التنفيذ، وتعديل الاستلام طلب (2026-09-03)
المستخدم ما نسخش تعديل 12-H176. طلب تفكير وتحديث ذاكرة، والبدء بعد حوالي ساعتين. مفيش كود في الجولة دي.

قاعدة جديدة بتغلب أي قراءة عكسية:
- الإنتاج ما يبدأش من الفاتورة ولا من العرض ولا من الجوب أوردر. يبدأ لما أمر التنفيذ يتعتمد. المصنع يشوف الأمر بعد الاعتماد فقط.
- سقف الخطة هو تاريخ أمر التنفيذ، مش تاريخ الفاتورة مباشرة. بداية التخطيط هي تاريخ اعتماد الأمر.
- عند الاعتماد الأول، أمر التنفيذ ينسخ تاريخ تسليم الفاتورة عشان يبقوا متساويين. مفيش تاريخ تاني في شاشة الاعتماد. ده مكتوب في ExecutionOrderPage.razor ولسه ما تنشرش.
- بعد الاعتماد، تغيير تاريخ الاستلام مش تعديل مباشر. طلب فيه التاريخ الجديد والسبب. التاريخ القديم ساري، والأمر يفضل ظاهر في الإنتاج، والخطة تكمل عليه. ممنوع تحويل الحالة إلى ChangeRequested لأن القائمة والخطة بتفلتروا Approved، والطلب بالشكل الحالي بيخفي الأمر.
- الموافقة لمدير الإنتاج أو الأدمن. الرفض ما يغيّرش حاجة. الموافقة تكتب التاريخ الجديد في أمر التنفيذ وفي تاريخ تسليم الفاتورة مع بعض. لو خطة محفوظة وفي مرحلة تنتهي بعد التاريخ الجديد، الموافقة تتوقف لحد ما تواريخ المراحل تتظبط بطلب التغيير الموجود.
- طلب التعديل الحالي نص حر للأدمن فقط، ومن غير تاريخ ومن غير إشعار، وما يستخدمش كآلية التاريخ.

عند الرجوع: ننفذ طلب التاريخ على الشاشة نفسها مع قاعدة النسخ، والمستخدم ينسخ مرة واحدة. مفيش سكربت لحد ما الجدول أو الأعمدة تتكتب. مفيش commit. الجزاءات والمشتريات لسه مش الخطوة.

## 12-H178 — تأجيل التاريخ، وخطوة المتابعة التشغيلية (2026-09-03)
المستخدم أجّل موضوع التاريخ كله لأنه لسه ما خدش قرار. 12-H176 اترجّع من `ExecutionOrderPage.razor` قبل النشر. الاعتماد لسه يقدر ياخد تاريخ الفاتورة أو تاريخ جديد، ومن غير تعديل الفاتورة. طلب تعديل تاريخ الاستلام لسه بلا تنفيذ. متعملوش لحد قرار.

الخطوة التالية اللي اتعملت بدل التاريخ: لوحة المتابعة، من غير لمس التواريخ. شريط حمل الموظفين على المراحل الشغالة، عنق الزجاجة باسم المرحلة المتأخرة في أكبر عدد أوامر، شارة التعذر المفتوح على الكارت، وفلتر مسؤول الجودة. الملف `ProductionDashboard.razor` فقط. مفيش سكربت ومفيش commit. الجزاءات والمشتريات لسه مش الخطوة.

## 12-H179 — هدف شاشتين المصنع، بلا تنفيذ (2026-09-03)
المستخدم سأل عن هدف `/factory/production-products` و`/factory/production-plans` وطلب اقتراحات فقط. لسه عنده طلبات تخص الموضوع. متعملش تطوير للشاشتين قبل ما يبعت الطلبات.

- أوامر الإنتاج: بوابة المصنع بعد اعتماد أمر التنفيذ. قائمة بلا أسعار، والضغط يفتح المنتجات والمواصفات المثبتة والجوب أوردر. مش شاشة تخطيط.
- خطة الإنتاج: شاشة مستقلة لكتابة المراحل والبداية والنهاية والموظف والجودة والصرف والتعذر. المتابعة في `/factory/production-dashboard` مش هنا.

## 12-H180 — اجتماع خطة الإنتاج، نقاش بلا تنفيذ (2026-09-03)
المستخدم وافق على اقتراحات أوامر الإنتاج وخطة الإنتاج، وطلب المناقشة قبل التنفيذ. عنده طلبات تانية لسه. متعملش الشارات ولا مسار المراحل قبل ما الاجتماع يتقفل.

المطلوب: اجتماع على خطة الإنتاج مع رؤساء الأقسام والإدارات. اختيارهم يتسجل، وموافقتهم لازمة. طلباتهم تتسجل، مثالها خامات كل أمر. مدير الإنتاج يضع أسماء المراحل. مسئول المرحلة هو اللي يحدد البداية والنهاية بعد إشعار. مفيش كود.

## 12-H181 — قواعد اجتماع الخطة (2026-09-03)
المستخدم قفل ثلاث نقط. مفيش تنفيذ لحد ما يبعت باقي الطلبات.

- المدعوون من فرع المصنع فقط، كود 3، مستخدم مربوط بموظف. مسئول المرحلة من نفس الفرع.
- مدير الإنتاج يكتب أسماء المراحل، لكن إشعار المدد ما يتبعتش قبل موافقة كل المدعوين.
- طلب الخامات يكتبه الحاضر أو مدير الإنتاج، باسم صاحبه، ومن غير خصم مخزون. ده سجل تخطيط، مش صرف المرحلة.
- الاجتماع واحد لكل أمر. مسئول المرحلة هو موظف المرحلة. هو اللي يحط البداية والنهاية بعد الإشعار. مدير الإنتاج ما يكتبش المدد. الحفظ بعد اكتمال المدد، والسقف تاريخ التنفيذ. بعد الحفظ القفل الحالي ساري.

## 12-H182 — تنفيذ الاجتماع ومقترحات الشاشتين (2026-09-03)
المستخدم قال «ابدأ تنفيذ». اتعمل الكود بلا build وبلا commit وبلا تشغيل SQL.

- `Database/ProductionPlanMeeting.sql`: اجتماع واحد لكل أمر، حضور، طلبات خامات بلا خصم، و`PlannedStart`/`PlannedEnd` nullable. المستخدم لسه ما شغّلهوش.
- صفحة الخطة: دعوة من فرع المصنع فقط، موافقة أو رفض أو حذف غير الموافق، طلبات خامات باسم صاحبها، إضافة مرحلة بالاسم والموظف والجودة بلا مدد، مسار المراحل فوق الجدول، وزر «تحديد المدد» لمسئول المرحلة بعد موافقة الكل. الحفظ يتوقف لو الموافقة ناقصة أو المدد ناقصة أو النهاية بعد تاريخ التنفيذ.
- أوامر الإنتاج: شارة بلا خطة/مسودة/محفوظة/شغالة، فلتر عميل وتاريخ تنفيذ، وزر يفتح الخطة. التفاصيل لسه مواصفات.
- لوحة المتابعة: المراحل بلا مدد ما تكسرش الجانت، وما تظهرش كشريط قبل تحديد المدد.

## 12-H183 — مراجعة الحالة وشرح الاجتماع (2026-09-03)
المستخدم طلب تحديث الذاكرة والخطة، ومراجعة اللي اتعمل واللي لسه، وشرح شاشة الاجتماع.

- اتصلح `CS0117`: تعيين `StageTip` اتشال من `ProductionDashboard.razor` لأن `DashRow` ما فيهاش الخاصية ومش مستخدمة.
- اجتماع الأمر كان بيتحمل بعد وجود خطة فقط، فالدعوة الأولى ما كانتش تظهر. التحميل بقى قبل الخطة، والمدعو يفتح الأمر حتى لو لسه من غير مراحل.
- الخطة السارية اتحدثت في `FACTORY_EXECUTION_PLAN.md`. `NEXT_PLAN.md` متأخر ومؤشر عليه.
- لسه: المستخدم يشغّل `ProductionPlanMeeting.sql` ويجرب. مفيش build ومفيش commit.
- مؤجّل: تاريخ الاستلام. ممنوع: مخازن المصنع، الجزاءات، مشتريات المصنع، ورقة المعرض.

## 12-H184 — وقفة بانتظار المستخدم (2026-09-03)
المستخدم قال «تمام جدا» على شرح الاجتماع ومراجعة الحالة، وطلب تحديث الذاكرة والانتظار حوالي ساعة. مفيش طلب جديد، ومفيش كود في الوقفة دي.

عند الرجوع: ما تعيدش شرح الاجتماع إلا لو طلب. السكربت `ProductionPlanMeeting.sql` لسه ما اتشغلش من الوكيل. مفيش commit ومفيش build. تاريخ الاستلام مؤجّل. مخازن المصنع والجزاءات ومشتريات المصنع وورقة المعرض ممنوعة لحد طلب.

## 12-H185 — تصميم أمر التنفيذ أقل ارتفاعًا (2026-09-03)
المستخدم راجع `/sales/invoices/{id}/execution`. الهيدر كان طويل لأن الأزرار عمودية. التصميم اتظبط في `ExecutionOrderPage.razor` فقط. الصلاحيات والمنطق ما اتلمسوش. زر الفاتورة لسه لمن يملك `frm_PartiesInvoices:View` أو الأدمن، ومخفي عن طاقم المصنع. الخطة ما رجعتش للشاشة.

- الهيدر صف واحد: العنوان والحالة جنب بعض، والأزرار أفقية.
- زر الاعتماد ذهبي لامع. الأزرار الثانوية بإطار ذهبي خفيف.
- التواريخ والمنتجات اتضغطت. زر الجوب أوردر على المنتج ما يطوّلش الصف.

## 12-H186 — تصميم الجوب أوردر أقل ارتفاعًا (2026-09-03)
المستخدم طلب تحسين `/customers/{id}/job-spec`. التصميم فقط في `JobSpec.razor`. المنطق والصلاحيات والأسعار ما اتلمسوش.

- الهيدر صف واحد. الأزرار أفقية ولامعة، مش أزرار Mud كبيرة تحت بعض.
- الفلاتر نزلت تحت الهيدر في شريط مستقل، عشان الهيدر ما يطولش.
- زر عرض المنتج وأزرار الاستفسار بقت أقراص صغيرة. الاستفسار والتسعير لسه بنفس الشروط.

## 12-H187 — فتح نقاش التواريخ، بلا تنفيذ (2026-09-03)
المستخدم طلب مناقشة التواريخ وقال هيدي قرار. مفيش كود. 12-H178 لسه ساري لحد القرار: الاعتماد يختار تاريخ الفاتورة أو تاريخ جديد، ومن غير تعديل الفاتورة. طلب تعديل الاستلام لسه بلا تنفيذ، و`RequestChange` الحالي نص أدمن وبيحوّل `ChangeRequested` ويخفي الأمر. مدد المراحل بعد حفظ الخطة مش جزء من القرار ده.

## 12-H188 — نقاش ساعة التاريخ، بلا قرار وبلا كود (2026-09-03)
المستخدم شرح المسار وطلب التفكير قبل القرار.

- عند تحويل العرض لفاتورة: تاريخ صلاحية العرض لا يُنسخ. تاريخ الفاتورة يُختار، وتاريخ التسليم يُحسب من تاريخ الفاتورة زائد أطول مدة تصنيع. على الفاتورة يمكن ضبط الاستحقاق يدويًا، والبند ممكن يبقى له تاريخ خاص.
- المستخدم يرى أن ساعة التصنيع تبدأ من اعتماد أمر التنفيذ، لا من تاريخ الفاتورة. النهاية المقترحة = تاريخ الاعتماد + أطول مدة تصنيع.
- السؤال المفتوح: هل يُحدَّث تاريخ استحقاق الفاتورة، ومعه شاشات التسليم، ولا لأ.
- مفيش أمر تسليم بتاريخ مستقل. التسليم يقرأ تاريخ الفاتورة للبنود الوارثة، والبند المفصول يدويًا لا يتحرك معها. أحداث التسليم المنفذة لا تُعاد كتابتها.
- لسه بلا قرار وبلا كود.

## 12-H189 — اقتراح تاريخ واحد، بلا تنفيذ (2026-09-03)
المستخدم وافق على الفهم وطلب تحسينه. رسالة التحويل: تاريخ التسليم حسب أطول مدة، والبائع يقدر يعدّله. عند اعتماد أمر التنفيذ يريد تحديث التسليم أوتوماتيك حسب أطول مدة. خايف من تاريخين، واقترح تاريخ واحد مع سجل الفاتورة، أو مبدئي ونهائي. نبّه إن التسليم على دفعات مهم. مفيش قرار نهائي ومفيش كود.

## 12-H190 — تاريخ تسليم واحد عند اعتماد أمر التنفيذ (2026-09-03)
المستخدم وافق على الاقتراح وقال نفّذ. مفيش build ومفيش commit ومفيش SQL جديد.

- رسالة تحويل العرض: تاريخ التسليم المبدئي حسب أطول مدة، والبائع يقدر يعدّله.
- اعتماد أمر التنفيذ ما بقاش يختار تاريخًا. التاريخ = تاريخ الاعتماد + أطول مدة تصنيع، ويُكتب نفسه على الأمر وعلى استحقاق الفاتورة. تاريخ البيع ما يتغيرش.
- الدفعات ذات التاريخ الخاص تتزحل بنفس فرق الأيام. الدفعة المسلّمة كاملة لا تتحرك. سجل التسليم المنفّذ ما يتكتبش.
- التغيير يتسجل في سجل الفاتورة بفعل `ExecutionApprovalDate`.
- طلب تعديل المواعيد المعتمد يحدّث أمر التنفيذ لنفس التاريخ، عشان ما يرجعش تاريخين. زر إخفاء الأمر ما استخدمش كآلية تاريخ.
- الأوامر المعتمدة قبل كده ما اتعدلتش.

## 12-H191 — بوابة توقيع العميل، نقاش بلا تنفيذ (2026-09-03)
المستخدم يفكر إن العميل يدخل ويوقّع أمر التنفيذ أو الجوب أوردر زي عرض السعر، بالإضافة للوضع الحالي. سأل عن بوابة محدودة بالفاتورة والعرض والجوب أوردر وأمر التنفيذ. مفيش قرار ومفيش كود. شروط عرض السعر المطبوعة تقول إن المدة تبدأ من توقيع أمر التشغيل وبعد سداد 70٪. الاعتماد الداخلي الحالي هو اللي بيبدأ الساعة.

## 12-H192 — رابط الصفقة مش رابط العميل، نقاش بلا تنفيذ (2026-09-03)
المستخدم وافق على صفحة عامة زي عرض السعر، وسأل إن كان رابط واحد لكل الخدمات ينفع. الاقتراح: لا. رابط واحد لكل صفقة، والصفحة تعرض عرضها وفاتورتها وجوب أوردرها وأمر تنفيذها فقط. رابط العرض القديم يفضل مشاهدة وموافقة، والتوقيع على رابط أحدث. مفيش كود.

## 12-H193 — تأجيل توقيع العميل (2026-09-03)
المستخدم سأل: ننفذ رابط الصفقة والتوقيع دلوقتي ولا بعد الباقي. الرأي: التأجيل أفضل. التوقيع يغيّر ساعة تاريخ التسليم اللي لسه ما اتخبرتش، وشرط 70٪ لسه بلا قرار. مفيش كود للبوابة.

## 12-H194 — خانة التحويل تاريخ التسليم (2026-09-03)
المستخدم رفض خانة تاريخ الفاتورة في تحويل العرض. الخانة بقت تاريخ التسليم، والقيمة الافتراضية اليوم زائد أطول مدة. البائع يعدّلها. تاريخ الفاتورة اليوم، وما يسبقهاش التسليم. الجملة اتقصرت في نموذج العرض وقائمة العروض. مفيش سكربت.

## 12-H195 — شاشة الدعوة كانت بتلخبط المدعو (2026-09-03)
الموظف فتح إشعار الاجتماع وشاف «لم تُرسل دعوة» وكلام التخطيط. الصفحة اتعدلت: المدعو يشوف «دعوة لك» وموافقة أو رفض. الخامات والشرح الطويل لمدير الإنتاج. لو جدول الاجتماع مش متقري، الرسالة تقول كده بدل «مفيش دعوة».

## 12-H196 — توضيح شاشة خطة الإنتاج (2026-09-03)
المستخدم طلب يشيل جملة «القائمة لموظفي المصنع — كود FACTORY. موظفو المعرض لا يظهرون» لأنها معروفة ضمنًا وشكلها مش ظريف، ويعيد تصميم الصفحة ويوضّح هي بتعمل إيه، وخصوصًا كتابة الخامات.

- الجملة اتشالت من إضافة المرحلة، ومن تعيين الموظف، ومن رسائل الحفظ والبدء.
- فوق الصفحة جملة «الشاشة دي بتعمل إيه؟» وسطر «دلوقتي» وخطوات: دعوة، موافقة، مدد، حفظ. المدعو لسه يشوف «دعوة لك» وموافقة أو رفض قبل التخطيط.
- الخامات بقت «خامات متوقعة»: اسم، كمية رقم، طلبها مين، وملاحظة للوحدة أو اللون. مثال مكتوب، وواضح إنها تخطيط مش خصم مخزون ومش صرف المرحلة.
- مفيش build ومفيش سكربت.

## 12-H197 — توسيع شاشة الخطة وصياغة مهنية (2026-09-03)
المستخدم قال الشاشة ضيقة، وتصميم الحقول غير مناسب، وطلب صياغة مهنية بدل العامية. سأل عن جدول مراحل يُختار منه اسم المرحلة.

- الصفحة بقت بعرض المحتوى كامل، من غير حد 1180.
- حقول الدعوة والخامات والمرحلة والمواعيد والصرف والتعذر اتنقلت لنموذج بعرض مريح، والزر في صف مستقل تحت الحقول.
- الجمل الظاهرة اتكتبت بصياغة مهنية.
- قائمة مراحل ثابتة لسه بلا تنفيذ: مفيش جدول أسماء في قاعدة البيانات، ومش هتتثبت أسماء من غير اعتماد المستخدم. مفيش سكربت ومفيش build.

## 12-H198 — أيام المرحلة والوحدة والتعليمات (2026-09-03)
المستخدم طلب إدخال عدد الأيام أو التاريخين، وتوضيح المرحلة المشروطة والمتوازية، ووحدة بجانب الكمية، وتعليمات وملاحظات لكل مرحلة. سأل إن كان مسؤول المرحلة يغيّر المواعيد بعد الحفظ.

- قبل الحفظ: تاريخ البداية مع عدد الأيام يحسب النهاية، أو التاريخان يحسبان الأيام. اليومان شاملان.
- المرحلة المشروطة لا تبدأ إلا بعد نهاية السابقة بيوم. بلا شرط تعمل بالتوازي ويجوز التداخل، والميعاد على أطول مسار.
- بعد الحفظ لا يغيّر المسؤول المواعيد مباشرة. يرسل طلبًا، والتاريخ الحالي ساري حتى موافقة مدير الإنتاج أو الأدمن.
- الخامة لها وحدة. المرحلة لها تعليمات وملاحظات.
- السكربت `Database/ProductionPlanStageExtras.sql` لازم يتشغّل مرة واحدة من المستخدم. الوكيل ما شغّلوش. مفيش build.

## 12-H199 — عينات العميل على الخطة (2026-09-03)
المستخدم يحتاج تحديد هل المرحلة تستلزم عينة، وعينتا القشرة والدهان تُرسلان للعميل معًا، والحد الأقصى للرد 5 أيام.

- المرحلة: لا تستلزم / قشرة / دهان.
- الإرسال واحد للعينتين، والمهلة 5 أيام تُحسب مرة واحدة. لا تبدأ المرحلة المرتبطة قبل الاعتماد، أو المتابعة بعد انتهاء المهلة.
- الرفض يعيد الإرسال للعينتين معًا.
- أُضيف إلى `Database/ProductionPlanStageExtras.sql`. إذا كان السكربت قد شُغّل قبل الإضافة، يُعاد تشغيله. الوكيل ما شغّلوش. مفيش build.

## 12-H200 — تسليم الصباح (2026-09-03)
المستخدم طلب تحديث الذاكرة والخطة قبل التوقف، عشان البداية صباح 2026-09-04 تكون من آخر نقطة.

- الخطة السارية اتحدثت في `FACTORY_EXECUTION_PLAN.md` قسم «بداية الصباح». `NEXT_PLAN.md` مؤشر عليه ومتأخر.
- المنفَّذ في الكود ولسه بلا build وبلا commit: تاريخ الاعتماد الواحد، تحويل العرض بتاريخ تسليم، شاشة الخطة، الأيام بالطريقتين، الوحدة والتعليمات، وعينات القشرة والدهان بإرسال واحد ومهلة 5 أيام.
- قبل التجربة: `ProductionPlanMeeting.sql` إن لم يُشغَّل، ثم إعادة `ProductionPlanStageExtras.sql`. الوكيل ما شغّلهمش.
- مفتوح: قائمة أسماء المراحل بلا أسماء معتمدة. تحويل العرض بلا تأكيد تشغيل.
- مؤجّل: بوابة التوقيع، شرط 70٪، صرف مخزن الخامات، المخازن، الجزاءات، مشتريات المصنع، ورقة المعرض.

## 12-H201 — طابور النجارة (2026-09-03)
المستخدم أكّد أن `ProductionPlanMeeting.sql` و`ProductionPlanStageExtras.sql` اشتغلا. ثم ناقش مرحلة النجارة. مفيش كود، ومفيش build، ومفيش commit. المستخدم طلب تحديث الذاكرة والانتظار.

- النجارة أول مرحلة، وخط واحد إلى أن تُحدَّد طاقة المصنع. أمر واحد في النجارة في نفس الوقت.
- يوم إنشاء الأمر ليس يوم البداية طالما الورشة مشغولة. البداية هي اليوم التالي لآخر نهاية نجارة محفوظة ولم تنتهِ.
- المثال: أمر يبدأ 1 يناير لمدة 10 أيام. الأيام شاملة الطرفين، فالنهاية 10 يناير. أمر يُنشأ يوم 2 أو 3 يناير تبدأ نجارته 11 يناير.
- الأمر الثالث يُصفّ خلف الخطط المحفوظة، لا خلف الشغّال فقط. لو الثاني محفوظ من 11 إلى 20 يناير، الثالث يبدأ 21. لو الثاني لم يُحفظ، النظام يرى الأول فقط.
- التاريخ الأوتوماتيك قدّه قد الخطط المحفوظة. لو مفيش نجارة شاغلة، البداية بكرة لا اليوم.
- النظام يحدد بداية النجارة فقط. المدة يكتبها مسؤول المرحلة بعد موافقة الاجتماع. مدير الإنتاج لا يكتب المدد. النهاية تُحسب من البداية والأيام.
- لو النهاية تتجاوز تاريخ التنفيذ: تحذير فقط. تاريخ التنفيذ وتاريخ البيع لا يتغيران.
- لو أمر محفوظ تغيّرت نهايته بعد حفظ الأمر التالي، التالي لا يتزحلق وحده. التاريخ المحفوظ ساري حتى موافقة مدير الإنتاج أو الأدمن، مع تنبيه.
- هذا بين الأوامر على النجارة فقط. داخل الأمر: المشروطة بعد السابقة بيوم، وغير المشروطة تتوازى، والميعاد على أطول مسار.
- المراحل الفرعية تحت النجارة نُوقشت ولم تُعتمد ولم تُبنَ. لا أسماء من عند الوكيل، ولا كتالوج.
- طاقة المصنع لاحقة، وليست هذا الطابور. لا وحدة طاقة بعد.
- قسم «بداية الصباح» في `FACTORY_EXECUTION_PLAN.md` متأخر في خطوة السكربتات؛ السكربتان اشتغلا. لا تُعاد تشغيلهما، ولا يُبدأ كود قبل طلب المستخدم.

## 12-H202 — متغيرات المنتج في تاب المكونات (2026-09-03)
المستخدم وافق ثم قال «ممتاز جدا جدا». مفيش سكربت جديد، ومفيش build، ومفيش commit.

- تاب المتغيرات اتشال. المتغيرات في أول تاب المكونات.
- كل نوع ظاهر. بحث في الحقل، والقيمة المطابقة تظهر. القيمة الجديدة بزر «إضافة القيمة» وتتحفظ في القائمة وعلى المنتج.
- «لا يوجد» إجابة على المنتج، وما تتضافش للقائمة. الفاضي يمنع الحفظ، والرسالة: «نسيت إضافة متغير من المتغيرات» ومعاها الاسم. الحفظ يرجع لتاب المكونات.
- الأعمدة 3، مش 4. المقاسات أرقام اختيارية.
- نفس الجدول على بديل المصنع والقطعة الخاصة. المنتج الموجود يُقرأ من شاشته.
- شاشة الإدارة بعرض الصفحة، بلا هيدر ملون. تعديل الاسم يحدّث المرتبط بنفس الاختيار. مسح القيمة المستخدمة يشيلها من القائمة الجديدة ويبقي النص. مسح النوع لو مفيش قيمة حقيقية، و«لا يوجد» لا تمنع المسح.
- المنتجات القديمة تتمنع من الحفظ حتى يكتمل كل متغير.

## 12-H203 — إصلاح بحث المتغيرات (2026-09-03)
المستخدم قال إن البحث ثم الضغط على قيمة موجودة يضيف حروف البحث. السبب: مغادرة الحقل كانت تحفظ النص الجزئي قبل الاختيار.

- الاختيار يكتب القيمة كاملة، ولا يضيف حروف البحث للقائمة.
- القيمة الجديدة لا تُحفظ إلا بزر «إضافة القيمة».
- الخروج من غير اختيار يرجّع الحقل لقيمته، ولا يحفظ حروف البحث.
- مفيش سكربت ومفيش build. القيم القصيرة اللي اتضافت قبل الإصلاح تُمسح من شاشة الإدارة لو ظهرت.

## 12-H204 — تفكير صباح 2026-09-04: الخطة والاجتماع (2026-09-03)
المستخدم طلب التفكير في الخطوة التالية لخطة الإنتاج والاجتماع، والتكملة صباح الغد. مفيش كود.

- أول خطوة لو قال ابدأ: طابور النجارة يظهر داخل الاجتماع، مش شاشة جديدة.
- النجارة مرحلة معلّمة في النظام، مش نص حر، عشان المقارنة بين الأوامر تظبط.
- تُقترح عند فتح الخطة لو مش موجودة. البداية المقترحة من الطابور: اليوم التالي لآخر نهاية نجارة محفوظة ولم تنتهِ. لو الورشة فاضية، بكرة.
- الاجتماع يعرض الجملة: النجارة مشغولة حتى التاريخ، والبداية المقترحة اليوم التالي. الموافقة لسه قبل المدد.
- مسؤول المرحلة يكتب الأيام بعد موافقة الكل. النهاية تُحسب. مدير الإنتاج لا يكتب المدد.
- لو النهاية تعدي تاريخ التنفيذ: تحذير فقط. التاريخ المحفوظ لا يتزحلق وحده.
- مش خطوة الصباح: مراحل فرعية، أسماء مراحل، طاقة المصنع، بوابة التوقيع، ومخازن المصنع.

## 12-H205 — طابور النجارة مكتوب، والرجوع للمتغيرات (2026-09-03)
المستخدم قال احفظ الشغل، وهيرجع لمتغيرات المنتجات. لسه ما نشرش تعديل الطابور.

- اتكتب في الكود: بطاقة «طابور النجارة» في خطة الإنتاج. البداية المقترحة اليوم التالي لآخر نهاية نجارة محفوظة ولم تنتهِ، أو بكرة لو الورشة فاضية. مرحلة النجارة اسمها ثابت وتُضاف مرة واحدة. بعد موافقة الاجتماع البداية مقفولة على الطابور، والمسؤول يكتب الأيام. التاريخ المحفوظ لا يتزحلق، ويظهر تنبيه لو بقى أقدم من الطابور.
- العمود `StageKind` اتضاف إلى `Database/ProductionPlanStageExtras.sql`. المستخدم لسه ما شغّلش السكربت بعد الإضافة. لازم يتشغّل مرة واحدة قبل تجربة الخطة، والإضافات لا تتكرر.
- مفيش build ومفيش commit. متعيدس افتراض إن الطابور ظاهر على السيرفر.
- الرجوع التالي وقتها: تعديل في متغيرات المنتج، مش تكملة الطابور، إلا بطلب. الطلب ده اتقفل في 12-H208: الرجوع بقى لخطة الإنتاج.

## 12-H206 — المقاسات رجعت، وصور المتغير (2026-09-03)
المستخدم أكّد إن بناء إصلاح التشخيص نجح، ثم صحّح إن شيل كل المقاسات كان غلط. بعد كده طلب تحسين أيقونة الصورة. مفيش build بعد تعديل الأيقونة، ومفيش commit.

- المقاسات الخاصة المخفية فضلت ملغية، والملاحظات فضلت. الطول والعرض والارتفاع والعمق والقطر رجعوا ظاهرين عبر `SpecVariableRules.IsBasicDimension`. بوابة «مقاس أساسي واحد على الأقل» لسه ملغية.
- أيقونة الصورة في `SpecValueRows` بقت إطار صورة وعلامة زائد ذهبية جنب الاختيار. بعد الرفع الزر يعرض آخر صورة وشارة العدد. الرفع لسه `multiple`.
- `ProductForm` بيحمّل ويحفظ صور البديل والقطعة. `JobSpec` بيعرض ويحفظ القائمة، من غير رفع ومن غير `GetVariableImagesAsync`.
- `Database/ComponentSpecExtras.sql` لسه ما اتشغّلش. شرط `_componentLinksReady` لسه يشمل `SpecNote`، فحفظ نوع المكون والربط ممكن يتقفل قبل السكربت. متعيدس فك الشرط إلا بطلب.
- متعيدس تمرير كل أسئلة المواصفات لـ `SpecFieldsEditor`؛ الخاص هيرجع ظاهر.

## 12-H207 — بحث أصناف عرض السعر (2026-09-03)
المستخدم بحث في تاب «من المخزن» بجزء واضح من الاسم ومفيش نتيجة، رغم إن المنتج مش مربوط بعميل. ولاحظ إن القائمة شكلها مخزن رقم 3. مفيش build ومفيش commit. المستخدم ما أكّدش التجربة.

- تاب «من المخزن» مش مخزن رقم 3، ومش قائمة رأس العرض. معناه صنف غير مربوط بعميل.
- السبب: التحميل كان أول 300 اسم، والبحث محلي جواهم، ومش بيرجع للقاعدة. فرق الهمزة كان يكفي لإخفاء النتيجة.
- اتكتب `SearchQuotationStockProductsAsync`: البحث بالاسم أو الوصف أو رقم المنتج على كل الأصناف غير المربوطة بعميل، في أي مخزن، مع تطبيع عربي. القائمة من غير بحث هي اللي رصيدها أكبر من صفر. الكارت يعرض توزيع الرصيد بالاسم.
- متعيدس اعتبار الإصلاح منشور قبل ما المستخدم يبني ويجرب.

## 12-H208 — وقفة والرجوع لخطة الإنتاج (2026-09-03)
المستخدم قال حدّث الذاكرة، ونرجع لخطط الإنتاج والمراحل، ونشوف الخطوة التالية. هيكمل بعد حوالي ساعتين. مفيش كود جديد للخطة في الوقفة دي.

- الخطوة التالية المقترحة: نشر وتجربة طابور النجارة المكتوب، مش ميزة جديدة. قبل التجربة: شغّل `Database/ProductionPlanStageExtras.sql` مرة واحدة عشان `StageKind`، ثم Build. الإضافات في السكربت لا تتكرر.
- متعيدس مراحل فرعية تحت النجارة، ولا كتالوج أسماء، ولا طاقة المصنع، في نفس الخطوة.
- سؤال مفتوح بلا إجابة: خطوات النجارة جوه المرحلة ولا مراحل مستقلة؟ مفيش أسماء. متحوّلوش لقرار ومتبدأش بيه.
- مؤجّل لسه: بوابة التوقيع، شرط 70٪، صرف مخزن الخامات، المخازن، الجزاءات، مشتريات المصنع، ورقة المعرض.

## 12-H209 — غرفة مخزنية تُباع ناقصة، خطة بلا كود (2026-09-03)
المستخدم طلب حلًا مهنيًا ثم سأل إزاي يتنفذ في المشروع. مفيش كود في الوقفة دي.

- الفاتورة تخصم صنف السطر فقط، ومش بتخصم مكونات الغرفة. رصيد الغرفة صف واحد، فحذف الدولاب من البنود مش بيسيّبه في المخزن.
- القاعدة: القطعة التي تُباع وحدها أو تُستبعد من البيع تكون منتجًا مربوطًا وله رصيده. القطعة التي لا تخرج وحدها تبقى وصفًا داخل الغرفة، والغرفة حينها هي رصيد المخزن.
- الغرفة الكاملة تركيبة بيع، مش رقم مخزن، لو قطعها تتباع منفصلة.
- التنفيذ لما يقول ابدأ، بالترتيب: تحذير شاشة المنتج، حركة تفكيك واحدة للرصيد الحالي، ثم عرض السعر والفاتورة يكتبان سطور القطع ويمكن حذف قطعة قبل الحفظ. خصم الفاتورة الحالي ما يتغيرش.
- ممنوع: مخزن بقايا، خصم الغرفة مع ملاحظة، ونقص يدوي من غير حركة.

## 12-H210 — وقفة ساعتين (2026-09-03)
المستخدم طلب تحديث الملفات والذاكرة والخطة، وهيكمل بعد حوالي ساعتين. مفيش كود للتفكيك ولا للفاتورة في الوقفة دي.

- بوابة المتغيرات اتكتبت في `ProductForm` فقط: حفظ المسودة والإرسال والتعديل يتوقف لو قطعة ناقصة، أو لو مفيش قطعة ولا منتج مربوط. «لا يوجد» إجابة. المقاسات الخمسة والملاحظات والصور اختيارية. مفيش قيد قاعدة بيانات، ومفيش تأكيد بناء.
- خطة الغرفة في 12-H209 سارية: تحذير الشاشة، ثم تفكيك الرصيد الحالي، ثم سطور القطع في العرض والفاتورة. الخصم الحالي ما يتغيرش. متعيدس البدء قبل الطلب.
- طابور النجارة مكتوب وغير منشور. مش خطوة الرجوع إلا لو المستخدم رجع له. سؤال الخطوات جوه المرحلة ولا مراحل مستقلة لسه بلا إجابة.
- بحث عرض السعر في 12-H207 لسه بلا تأكيد بناء.

## 12-H211 — إشعار موافقة العرض، بلا كود (2026-09-03)
المستخدم سمّى الصلاحيتين: «مهندس تصميم» في المعرض، و«مهندس تنفيذ» في المصنع. الإشعار يُضاف للوضع الحالي بلا حذف. قال نوضّح سؤال التحويل ونتناقش قبل التنفيذ. مفيش كود.

- الموافقة من رابط العميل ومن موظف المبيعات تمران على `ChangeStatusAsync` عند الحالة `Accepted`. الإشعار يتكتب هناك مرة واحدة، مش في الشاشة فقط.
- المستلمون من صلاحية «مهندس تصميم» و«مهندس تنفيذ»، بالإضافة لإشعارات الأدمن والمبيعات ومنشئ العرض الحالية. مش من دور `factory`. لو مفيش مستخدم بالصلاحية، الموافقة تتم والإشعار لا يفشلها.
- النص: مراجعة جوب أوردر العميل والبدء فيما يلزم. الرابط `/customers/{رقم العميل}/job-spec`.
- الرفض لا يُشعر. الموافقة المتكررة على عرض مقبول لا تُعاد.
- التحويل لفاتورة أصلًا مشروط بحالة «مقبول» في `ConvertToInvoiceAsync`. مسودة أو مُرسل أو مرفوض لا تتحول. التعديل المالي بعد القبول يعيد العرض مسودة ويلغي القبول. متعيدس فك البوابة إلا بقرار.
- متعيدس التنفيذ قبل ما النقاش يخلص ويقول ابدأ.
- 12-H212: التنفيذ اتكتب. السكربت `Database/JobOrderEngineers.sql` لسه ما اتشغّلش. مفيش build. المهندس يتحدد من دور المستخدم مش صلاحية شاشة: `DesignEngineer` و`ExecutionEngineer`. متعيدس اعتباره منشور قبل التشغيل والتجربة.

## 12-H212 — إشعار الموافقة واستلام المهندسين (2026-09-03)
المستخدم قال نفّذ، وزاد مدير المصنع والمدير العام ومدير المبيعات حسب الفرع. مفيش build. السكربت ما اتشغّلش.

- عند التحول إلى «مقبول» من الرابط أو الموظف: إشعار مراجعة الجوب أوردر. مهندس التصميم ومدير المبيعات والمدير العام من فرع العرض. مهندس التنفيذ ومدير المصنع والمدير العام من فرع المصنع. إشعارات الرابط العام القديمة ما اتشالش.
- فرع العرض من موظف العرض، ثم منشئه، ثم مخزن العرض. فرع المصنع كوده 3 ثم رقمه ثم اسمه.
- فتح الجوب أوردر يعيّن الخانة الفاضية فقط. الشخصان مختلفان. التحويل فوري بسبب مكتوب. العرض يعرض الاسمين للقراءة بعد القبول.
- المهندس من خانة الدور في إضافة المستخدم، مش من صلاحيات الشاشات. «مهندس تصميم» قيمته `DesignEngineer`، و«مهندس تنفيذ» قيمته `ExecutionEngineer`. الحساب له دور واحد.
- قبل التجربة: شغّل `Database/JobOrderEngineers.sql` مرة واحدة، اختر الدور، واربط الحساب بموظف وفرع، ثم Build وسجّل الدخول من جديد.

## 12-H213 — شاشات المستخدمين (2026-09-03)
المستخدم رفض الاختصار. الشاشة كانت فاضية لأن فشل استعلام الصلاحيات كان يمسح القائمة، والتصميم خرج عن الهوية.

- الهوية: كحلي `#0A1628`، ذهبي `#D4AF37`، أردوازي `#1E293B`، خلفية `#F4F6F9`. متعيدس البنفسجي `#667eea`، ومتعيدس `#0f172a` كلون واجهة، ومتعيدس جدول HTML مختصر.
- `Sales` يظهر «موظف مبيعات». الأدوار من بيانات `dbo.Users`، ومعهم `DesignEngineer` و`ExecutionEngineer`.
- 12-H214: صف البحث والتصفية في شاشة المستخدمين هو النمط المعتمد لكل الشاشات. المرجع `Users.razor` قسم `filter-panel`. المستخدمون والصلاحيات و`/admin/product-variables` اتظبطوا عليه. شاشة المتغيرات بقت قائمة أنواع على الجنب وقيم النوع المختار. الحفظ والسلوك ما اتغيروش.
- القائمة: بحث، دور، صلاحية شاشة، حالة. الموظف من `employeeID` والفرع من `DefaultBranchID`. فشل الصلاحيات لا يخبي المستخدمين.
- نموذج الإضافة يحفظ الدور والموظف والفرع، ويحدّث `HashedPassword` عند تغيير كلمة المرور. `CrmAccessFromDate` مش في النموذج ولا يُمسح.

## 12-H215 — وقفة والرجوع للتصنيع والنجارة (2026-09-03)
المستخدم قبل شاشات الإدارة ثم طلب تحديث الذاكرة والخطط، ومعرفة المنفَّذ والمتبقي، والرجوع للتصنيع والنجارة. طلب أوامر رفع النسخة بتعديلاتها إلى `https://github.com/kazayza/cocoboloweb.git`. الوكيل ما عملش commit وما دفعش. مفيش build.

### مقبول في الإدارة، ومش منشور
- `/admin/users`: صف `filter-panel` مقبول. البحث والدور وصلاحية الشاشة والحالة. فشل الصلاحيات لا يخبي القائمة. `?permission=` يصفّي من عدد المستخدمين في سجل الصلاحيات.
- `/admin/users/add` و`/edit`: صناديق الحقول، إظهار كلمة المرور، وملخص الحساب. الحفظ يكتب الموظف والفرع وكلمة المرور والهاش. متعِكتبش كلمة سر الصف 39.
- `/admin/permissions`: مقبول «ممتاز جدا جدا». الفئة تتحفظ إنجليزي وتظهر عربي. العدد يفتح المستخدمين مصفّى. الحذف ممنوع لو فيه ربط. الاسم المكرر ممنوع.
- `/admin/permissions/manage`: مقبول. الحفظ فوري. نسخ من مستخدم بعد تأكيد ويستبدل. بحث المستخدم بالاسم واسم الدخول والدور. «المربوط فقط» وزر الصف وتحديد الظاهر.
- `/admin/product-variables`: مقبول «ممتاز جدا جدا» على لوحتين: الأنواع على الجنب وقيم النوع المختار. البحث يميّز القيمة. عرض الكل / فيها قيم / فاضية. الرأس الكحلي في النسخة المقبولة دي، ومتعيدس رجوعها لجدول مكوم. «لا يوجد» على المنتج. `BEDSIZE` مخفي. الحفظ والمسح زي الخدمة.

### التصنيع والنجارة
- أمر التنفيذ، قائمة المصنع، الخطة، الاجتماع، العينات، والمتابعة موجودون في `78c030e`. السكربتات اللي اشتغلت عند المستخدم ومتعيدس تشغيلها: `ExecutionOrder.sql` ثم `ProductionPlan.sql` ثم `ProductionStagePeople.sql` ثم `ProductionPlanMeeting.sql`.
- 12-H216: المستخدم طلب التطابق مع رفعه. `ProductionPlanPage.razor` و`Models/ProductionPlan.cs` رجّعوا لنسخة GitHub، وهي من غير بطاقة الطابور ومن غير `StageKind`. النسخة اللي فيها الطابور محفوظة في `/home/user/sync-backup/` ومتعيدس كتابتها من جديد. متعيدس رجوعها للمشروع إلا لما يقول ابدأ.
- سؤال مفتوح بلا إجابة: خطوات النجارة جوه المرحلة ولا مراحل مستقلة؟ مفيش أسماء. متحوّلوش لقرار ومتبدأش بيه. طاقة المصنع لاحقة. متعيدس كتالوج مراحل.
- مؤجّل: بوابة التوقيع، شرط 70٪، صرف مخزن الخامات، مخازن المصنع، الجزاءات، مشتريات المصنع، ورقة المعرض، وتفكيك الغرفة. تفكيك الغرفة خطة 12-H209 ومش خطوة الرجوع دي.

### جانب التصنيع، ولسه بلا تجربة
- مهندسو الجوب أوردر مكتوبون. `Database/JobOrderEngineers.sql` ما اتشغّلش. الدور `DesignEngineer` و`ExecutionEngineer`، مش صلاحية شاشة. الإشعار يضاف وما يبدلش القديم.
- `Database/ComponentSpecExtras.sql` ما اتشغّلش. متعيدس فك `_componentLinksReady`.
- متعيدس تشغيل `RecoveryModule.sql`.

### GitHub
- الكود المطابق: `78c030e`. اتاخد من الرفع: فلتر مشتريات `SalesList`، ودور `SalesManager` في لوحة التسويق، وصلاحية `frmMarketingDashboard`، وتسمية «ستاندرد» في عرض السعر، وتصحيح `ExecutionOrderPage`، و`SpecAnswersPanel.razor`.
- الفرق الوحيد الباقي: عشر سكربتات `Database` هنا ومش على GitHub. المستخدم أجّلها. متعِمسحهاش ومتعيدس تشغيلها من الوكيل.
- متعملش `git push --force`.

## 12-H216 — التطابق مع الرفع (2026-09-03)
المستخدم قال حدّث عندك عشان نبقى زي بعض، وحدّث الذاكرة، ونكمل. الشجرة بقت على `78c030e` ما عدا سكربتات `Database` المحلية. طابور النجارة اتشال من الملفات عشان التطابق، ونسخته في `/home/user/sync-backup/ProductionPlanPage.razor` و`ProductionPlan.cs`. التكملة: رجوع الطابور من النسخة دي، مش كتابة جديدة، وبعدها `ProductionPlanStageExtras.sql` مرة واحدة ثم Build. سؤال الخطوات جوه المرحلة ولا مستقلة لسه مفتوح. ثم قال هيرجع بعد حوالي ساعتين. بعدها طلب تعديل حركة المخزون فقط، وقال «ممتاز جدا جدا». أصناف العملاء تختفي من القائمة لأن `Product.Customer` فاضي يعني مخزن. الأسباب زي `SalesInvoiceCancel` و`SalesInvoiceedite` تتعرض عربي حتى لو الإملاء قديم. الشاشة على نمط الحقول. `CS0029` في بحث المنتج اتصلح. زر «طباعة PDF» يصدّر الحركة المصفاة فقط. متعيدس باقي شاشات المخزون. النجارة كانت مستنية «ابدأ»، وبعد 12-H217 المستخدم طلب الدخول للتصنيع بعد تحديث الذاكرة وقواعد التصميم.

## 12-H217 — شاشة المنتج وقواعد التصميم (2026-09-03)
المستخدم قبل حركة المخزون «ممتاز جدا جدا» وقيمة المخزون «ممتاز جدا». بعد مقارنة خمسة أشكال في `/home/user/field-styles.html` اعتمد الشكل 1 ورفض الشكل 4 في `/home/user/field-style-4.html`. ثم طلب تصميم شاشة إضافة وتعديل المنتج من غير تغيير الورك فلو، وباستخدام ألوان الثيم الموجودة، وبحيث الشاشة تمشي على أي عرض وأي ثيم. بعدها طلب تحسين كروت المتغيرات وتاب التسعير، ثم تصغير زر إضافة المكون وتحسين زر الجوب أوردر، ثم تنفيذ الاقتراحات الإضافية. قبل الدخول للتصنيع طلب تحديث الذاكرة والخطط وملف قواعد التصميم.

### مقبول ومقفول
- حركة المخزون: منتجات المخازن فقط، والأسباب عربي في العرض والقيم الإنجليزية المحفوظة ما تتغيرش. PDF الحركة مقبول بعد تصحيح الهيدر.
- قيمة المخزون: أصناف العميل مخفية. تجربة حقل البحث المنفردة اترفضت ورجعت للنمط المعتمد.
- الشكل 1 معتمد. الشكل 4 مرفوض.

### شاشة المنتج — شكل فقط، والورك فلو ما اتغيرش
- الملف: `Components/Pages/ProductForm.razor`. المكوّنات المشتركة: `SpecValueRows.razor` و`SpecFieldsEditor.razor` بعلامة `ThemeFields` عشان الجوب أوردر ما يتغيرش لوحده.
- تاب البيانات الأساسية: صناديق الحقل. التواجد الإلكتروني اختياران: منشور / غير منشور. زر المجموعات من الثيم.
- تاب الإجراءات مترجم للعرض. أسماء الحالة الإنجليزية في القاعدة ما تتبدلش.
- تاب المكونات والمتغيرات: كروت بحالة ناقص / مكتمل / لا يوجد، والبحث والإضافة و«لا يوجد» والصور والمقاسات الخمسة زي ما هي.
- تاب التسعير: ستاندرد / بريميوم / إيليت في العرض. الباقة المختارة تتعلّم. الحساب ما اتغيرش.
- تاب الوسائط والإجراءات والسجل وحقول بديل المصنع وزر مدة التصنيع وزر الجوب أوردر بعد الإرسال اتظبطوا على الثيم. شارة الموقع من غير إيموجي.
- مفيش `dotnet build`. التجميع مش متأكد.

### قواعد سارية من هنا
- ملف القواعد: `/home/user/DESIGN_RULES.md`. بره ريبو `cocoboloweb`.
- الألوان من متغيرات الثيم: `--gold` و`--mud-palette-*`. الثيم بيتبدل من `ThemeSwitcher` على `body`.
- متعيدس `#667eea` وشكل 4 وشبكة `1180px` والعامية في الواجهة.
- متعيدس باقي `/inventory` و`/admin/warehouses`.
- التصنيع هو الخطوة الجاية. الطابور يرجع من `/home/user/sync-backup/` ومش كتابة جديدة. سؤال الخطوات جوه المرحلة ولا مستقلة لسه بلا إجابة.

## 12-H218 — شكل صيانة التسليمات وبوابة الفواتير (2026-09-03)
المستخدم طلب تعديل شكل `/delivery-maintenance`، وسمح باقتراح إضافي، وشدد على صلاحية رؤية فواتير البيع والشراء والمبالغ.

- الشكل: هيدر الهوية، حقول الشكل 1، كروت ملخص، وجدول يتكيف مع العرض. الألوان من متغيرات الثيم. مفيش إيموجي. الورك فلو ما اتغيرش.
- العرض: Admin، مدير الحسابات، مدير الإنتاج، مدير المصنع، مسئول التسليمات، أو `frmDeliveryMaintenance:View`. رابط القائمة يظهر لهم حتى من غير صلاحية فواتير.
- فاتورة البيع: Admin أو `frm_PartiesInvoices:View`، وطاقم التوريد لا يفتحها حتى بالصلاحية.
- فاتورة الشراء: Admin أو `frm_SupplierInvoices:View` أو طاقم التوريد، ولنوع الشراء فقط.
- مبالغ العميل ورسم التعديل: البائع والإدارة والحسابات فقط. مش للمصنع ولا لمسئول التسليمات. تكلفة الإصلاح تفضل داخلية لأدوارها.
- إشعار البائع يفتح متابعة التسليم. إشعار المصنع يفتح قائمة الصيانة من غير رقم مكسور.
- مفيش build.

## 12-H219 — تصحيح الحالة قبل التصنيع (2026-09-03)
المستخدم قال حدّث الملفات، وندخل في الجد، وركّز، وادّيني اقتراحات. مفيش كود جديد في الدور ده.

- طابور النجارة مش ناقص. `ProductionPlanPage.razor` و`ProductionPlan.cs` رجعا من `/home/user/sync-backup/` ومطابقان له بايت ببايت. متعِرجّعهم تاني ومتكتبش طابور جديد.
- `Database/ProductionPlanStageExtras.sql` فيه `StageKind` والإضافات لا تتكرر. تشغيله على السيرفر مش متأكد من هنا. الشاشة تقول لو العمود ناقص. متعِشغّلهوش إلا بطلب.
- سؤال الخطوات جوه مرحلة النجارة ولا مراحل مستقلة لسه بلا إجابة وبلا أسماء. متعِخترعش أسماء.
- صيانة التسليمات وشاشة المنتج: الشكل اتكتب، ومفيش تأكيد بصري، ومفيش build. متعِدخلهمش في تجربة التصنيع.
- ممنوع في الخطوة دي: مخازن المصنع، الجزاءات، مشتريات المصنع، ورقة المعرض، تفكيك الغرفة، بوابة التوقيع، وشرط 70٪.

## 12-H220 — مراجعة مهندس التنفيذ قبل أمر التنفيذ (مناقشة، لم تُعتمد)
المستخدم شرح المسار وطلب مناقشته واقتراحات، ومش تنفيذ. متعِعتبره قرارًا، ومتكتبش جدول ولا إشعار قبل ما يأكد.

الموجود: موافقة عرض السعر تشعر مهندسي التصميم بفرع الصفقة ومهندسي التنفيذ بفرع المصنع، بالإضافة لمدير المبيعات والمدير العام ومدير المصنع. الاستلام على جوب أوردر العميل. استفسار الجوب أوردر الحالي بين «مصنع» و«مبيعات» ومتسجل في `PriceHistory`، ومش موجه لمهندس بعينه. اعتماد أمر التنفيذ للبيع والإدارة فقط، وبيثبت التاريخ والمواصفات، ويشعر دور `factory` ومدير الإنتاج. مفيش دور «مدير التخطيط». خطة الإنتاج يكتبها الأدمن ومدير الإنتاج. مهندس التنفيذ مش من مشاهدي الخطة إلا لو اتدعى.

الفهم المقترح، ولسه بلا اعتماد: مراجعة مهندس التنفيذ، ثم مدير المصنع ومدير الإنتاج، ثم متابعة موظف المبيعات ومهندس التصميم مع العميل، ثم الاعتماد الفعلي هو الوحيد اللي يثبّت التاريخ. الاعتماد المبدئي مش اعتماد أمر. الاجتماع ما يتبعتش لوحده.

## 12-H221 — الخطة اتقفلت (2026-09-03)
المستخدم وافق على باقي الاقتراحات، وطلب إضافة دور مدير التخطيط لأنه هو الذي يدعو الاجتماع. وطلب إلغاء فكرة أن تغيير ملف PDF في شاشة المنتج يعيد التسعير، لأن النظام يطبع الجوب أوردر. التعديل الذي يمس التكلفة لازم يوصل لدور المصنع ليعدّل التكلفة. الخطة في `/home/user/NEXT_PLAN.md`. متعِبدأ الكود قبل كلمة ابدأ.

- الدور: `PlanningManager` / مدير التخطيط. مش Form Name. الدعوة له وللأدمن. مدير الإنتاج يحفظ المدد والخطة بعد موافقة الاجتماع.
- الاتنين لازم يقفلوا دورهم. التعديل يغلّب الاعتماد المبدئي. الرجوع لمهندس التنفيذ لو المقاس أو المتغير اتغير بعد إنهاء المراجعة.
- سجل مستقل على جوب أوردر العميل. بلا مبالغ. نقص المستلم ما يوقفش الخطوة.
- إشعار الاعتماد الجديد: مدير المصنع، مدير الإنتاج، مدير التخطيط، مهندس التنفيذ المعيّن. مش دور `factory`.
- `ProductForm`: أثر استبدال `PdfPath` اتلغى في 12-H222. الرفع مرفق فقط. السجلات القديمة `PDF_JobOrder_Changed` تفضل ظاهرة في التاريخ. الطباعة من `JobSpecPdfBuilder`.

## 12-H222 — بداية التنفيذ (2026-09-03)
المستخدم قال نبدأ. اتنفذت الشريحتان الأوليان فقط.

- `ProductForm.razor`: تغيير ملف PDF ما يحوّلش الحالة إلى 8، وما يسجّلش `PDF_JobOrder_Changed`، وما يبعتش إشعار إعادة تسعير. باقي الحفظ والتسعير زي ما هو.
- `SystemRoleCatalog` و`SystemRoles`: `PlanningManager` / مدير التخطيط. يظهر في شاشة المستخدم. مش صلاحية شاشة.
- مفيش SQL، ومفيش build.

## 12-H223 — سجل المراجعة ودعوة التخطيط (2026-09-03)
المستخدم قال نكمل التالي. السجل اتكتب، والدعوة اتنقلت. السكربت ما اتشغّلش، ومفيش build.

- `Database/JobOrderReview.sql`: `JobOrderReviewStates` و`JobOrderReviews`. متأجل.
- `JobOrderReviewService`: الاستفسار، الملاحظة، التعليق، إنهاء المراجعة، الاعتماد المبدئي، وطلب التعديل. الاتنين لازم يقفلوا قبل متابعة المبيعات والتصميم. التعديل يغلّب. مفيش مبالغ، ومفيش كتابة على أمر التنفيذ.
- `JobSpec.razor`: السجل والأزرار على جوب أوردر العميل. لو السكربت متشغّلش، الجوب أوردر يفضل يفتح.
- `ExecutionOrderPage.razor`: إشعار الاعتماد بقى لمدير المصنع ومدير الإنتاج ومدير التخطيط ومهندس التنفيذ المعيّن. دور `factory` اتشال من الإشعار ده.
- `ProductionPlanPage.razor`: الدعوة والحذف لمدير التخطيط والأدمن. المدد والحفظ فضلوا لمدير الإنتاج والأدمن. مدير التخطيط يشوف الخطة وما يكتبهاش.

## 12-H224 — مراجعة تصميم الجوب أوردر والتنفيذ (2026-09-03)
المستخدم طلب مراجعة الشكل، وقائمة جانبية للاستفسارات، وطباعة ملتزمة بقواعد التقارير، مع الإبقاء على الهوية المميزة.

- `JobSpec.razor`: الاستفسارات تفتح درجًا جانبيًا مثل تعديلات الفاتورة، من غير مودال في النص. البحث وحقول الاستفسار والمراجعة على الشكل 1. عرض الصفحة مش متقفّل على 1180. الهيدر الكحلي والأزرار الذهبية والكروت فضلوا.
- `JobSpecPdfBuilder`: A4 عرضي، لوجو شمال بلا إطار، عنوان «جوب أوردر» فقط، بلا اسم شركة، خط Arial، التاريخ والمستخدم ورقم الصفحة في الفوتر. بلا أسعار.
- `ExecutionOrderPage.razor`: نفس الهوية. بحث وسبب التعديل على الشكل 1. جملة الاعتماد بقت للمستلمين الفعليين، مش دور `factory`.
- كروت المنتجات في الجوب أوردر وأمر التنفيذ اتظبطت: صورة أوضح، حقائق، وشبكة مواصفات. الأزرار والحفظ ما اتغيروش.

## 12-H229 — مقترح عينة أمر التنفيذ (2026-09-03)
المستخدم طلب اقتراحًا، ومفيش كود. العينة اختيار مطلوب أو لا على طلب التنفيذ قبل الاعتماد. لو مطلوبة يُكتب وصفها. بعد اعتماد أمر التنفيذ: تسليم خلال 5 أيام، تنبيه قبل 48 ساعة، يوم خصم للمسئول لو فات الموعد، ويوم خصم لمدير الإنتاج ومدير المصنع في اليوم السادس. الجزاء في `EmployeePenalties` والسبب مكتوب. عينة القشرة والدهان في الخطة مسار تاني. متعِبدأ قبل موافقته.

## 12-H230 — عينة أمر التنفيذ اتكتبت (2026-09-03)
المستخدم قال «موافق جدا جدا جدا» و«ابدأ». الكود اتكتب. مفيش build، ومفيش تشغيل SQL.

- الاختيار على الجوب أوردر: مطلوبة أو غير مطلوبة، والوصف لو مطلوبة. الحفظ في `JobOrderEngineers`.
- عند اعتماد أمر التنفيذ تتثبت اللقطة على `ExecutionOrders`: مطلوبة، الوصف، الموعد بعد 5 أيام، ومهندس التنفيذ. لو مطلوبة ومن غير مهندس، الاعتماد يتوقف.
- العرض في أمر التنفيذ وخطة الإنتاج وتفاصيل الأمر. زر «تم تسليم العينة» للمسئول أو مدير الإنتاج أو مدير المصنع أو الأدمن. التسليم يوقف الساعة، والجزاء المكتوب ما يتمسحش.
- الساعة اليومية في `ExecutionSampleClockService`. قبل 48 ساعة إشعار للمسئول. نهاية اليوم الخامس: جزاء يوم `Approved` عليه. اليوم السادس: جزاء يوم على مدير الإنتاج ومدير المصنع. التكرار ممنوع بأعمدة الساعة.
- السكربت `Database/ExecutionSample.sql` مكتوب وما اتشغّلش. عينة القشرة والدهان ما اتلمستش. مفيش جدول جزاءات جديد.

## 12-H231 — تحديث الذاكرة والخطط (2026-09-03)
المستخدم طلب تحديث ملف الذاكرة وملفات الخطط. اتحدثوا على `12-H230`. مفيش كود جديد، ومفيش build، ومفيش تشغيل SQL.

- `PROJECT_MEMORY.md`: نقطة التوقف الحالية فوق. نقطة 2026-09-15 والقسم 5 اتأرشفوا.
- `/home/user/NEXT_PLAN.md`: الخطة السارية.
- `/home/user/FACTORY_EXECUTION_PLAN.md`: عينة الأمر اتكتبت، وجزاء المراحل لسه مؤجّل.
- `/home/user/FACTORY_BRANCH_PLAN.md`: سجل قرارات. التنفيذ الفعلي في خطة التنفيذ.
- `/home/user/ZAKI_DEV_PLAN.md`: خطة زكي مقفولة. عينة الأمر مش مسار زكي.

## 12-H232 — مراجعة شكل الجوب أوردر (2026-09-03)
المستخدم طلب مراجعة التصميم ومسار العمل. التعديل في `JobSpec.razor` فقط. مفيش build.

- تحويل المهندس بقى سطرًا واحدًا: المهندس، السبب، والأزرار.
- أيقونة شخص بجانب مهندس التصميم، وأيقونة تنفيذ بجانب مهندس التنفيذ.
- الخطوط الصغيرة اتوضحت: أكبر، وأغمق، وبولد.
- شريحة الفاتورة تعرض تاريخ الفاتورة، وتم التسليم أو لم يتم أو جزئي، وتاريخ التسليم لو خلصت. شريحتا فلتر: تم التسليم، ولم يتم التسليم.
- الصور كلها ظاهرة. المصغرة تبدّل الغلاف، والضغط يكبّر ويتنقل. الصورة الأساسية أولًا.
- اقتراحات 12-H232 اتنفذت في 12-H233.

## 12-H233 — اقتراحات الجوب أوردر (2026-09-03)
المستخدم قال نفّذ الاقتراحات. التعديل في `JobSpec.razor` فقط. مفيش build.

- زر «أمر التنفيذ» على شريحة الفاتورة، ويفتح `/sales/invoices/{id}/execution`. زر الفاتورة لمن يملك عرضها فقط. المصنع يشوف الشريحة من غير فتح فاتورة البيع.
- علامة «متأخر» لو موعد التسليم عدّى والتسليم ما اكتملش. مش تاريخ إصدار الفاتورة. شريحة فلتر «متأخر».
- شريط الفلاتر ثابت أثناء التمرير.
- سجل المراجعة مطوي، وآخر حركة ظاهرة. زر يفتح السابق.

## 12-H278 — تنفيذ تفصيل تكلفة المصنع (2026-09-03)
اتكتب في `Components/Shared/FactoryCostSheetPanel.razor` و`Services/FactoryCostSheet.cs`، وظهر في تاب التسعير والمالية بشاشة إضافة وتعديل المنتج. لسه مش متبني. مفيش سكربت جديد. السطور في `PriceHistory` بنوع `CostSheet`، ومش بتدخل تقارير `_Cost`.

- الرؤية والإضافة: الأدمن، ومدير الحسابات، والمحاسب، ودور `factory`. المبيعات ما تشوفش الشيت.
- المستخدم وافق على الأربع ملاحظات، والصورة المصغّرة في ملف الإكسل لازمة. التنفيذ اتكتب ومش متبني.
- الدرج من الجنب، عرضه حوالي 920، وبطول الشاشة. البنود فوق، ثم 1 إلى 7 بالترتيب. 2 و3 و7 خانات إدخال.
- قائمة البنود في `Database/FactoryCostItem.sql` و`Services/FactoryCostCatalog.cs`. «بند جديد» كتابة على المنتج. الإضافة والتعديل والإخفاء للقائمة المشتركة. السكربت متشغّلش. لو الجدول مش موجود، الأسماء الستة تفضل ظاهرة.
- ملف الإكسل من زر «تكاليف الأوردر» في الجوب أوردر. نفس رؤية التكلفة. صورة واحدة لكل منتج، وتفصيل وإجمالي، ومن غير سعر البيع. كمية الشيت 1. كمية عرض السعر أو الفاتورة تتضرب في الملف بس.
- متعِشغّل السكربت من هنا. متعِحط سعر بيع في الملف.
- تاب التسعير شاشة واحدة للثلاث باقات. هيدر الباقات ثابت فوق الأعمدة. إدارة البنود رجعت. تصدير المنتج من «تصدير التكلفة» في الدرج. تصدير أوردر العميل من «تكاليف الأوردر» في الجوب أوردر.
- المستخدم لقى نص الإشعار الجديد ونقل الملفات. متعِكرّر طلب النقل.
- تسعير الجوب أوردر اتكتب: زر «تسعير» يفتح درج الثلاث باقات، منتج أو مكوّنات، والمدة والملاحظة تحتهم. الخانات الثلاثة القديمة اتشالت من زر التسعير. اقتراح البديل لسه بثلاث خانات. لسه مش متبني.
- «التكلفة كما هي» اتكتب في نفس الدرج. يظهر لو فيه تكلفة محفوظة وطلب تعديل أو حالة 4 أو 8. بيحط الحالة 3، وما يغيّرش الأرقام، ويبعَت إشعار «راجع فلان طلب التعديل. التكلفة كما هي» لصاحب الطلب وللمبيعات. لو مفيش تكلفة، الزر مخفي.
- زر «أدخل تفصيل التكلفة» تحت كل باقة يفتح نافذة إدخال، مش جملة. فيها أزرار قماش ودهان ونجارة وإسفنج وخشب وإكسسوار وبند جديد، وخانات اسم البند والبيان والملاحظات والمبلغ، ثم تغليف ونقل داخلي ونقل وتسليم. المحسوب: غير المباشرة 15%، وأرباح المصنع 5%، والانحراف 2%. زر «تطبيق الإجمالي على خانة التكلفة» يقفل النافذة.
- خانة التكلفة فوق رجعت قابلة للكتابة للأدمن ومدير الحسابات والمحاسب و`factory`. قفلها قبل كده كان غلط لأن النافذة ما كانتش ظاهرة.
- الكمية 1 ثابتة. أرباح 5% من 1+2+3+4. غير المباشرة 15% من 1+2+3. الانحراف 2% من 1+2+3. نقل وتسليم مبلغ.
- الشيت الحالي بيتحفظ في `PriceHistory` وبيترجع آخر تفصيل عند فتح المنتج. الاسم والبيان والملاحظات بيتقصوا. الحفظ الجديد بيمسح تفصيل الحفظ السابق. جدول مستقل أصح لو عايز نص كامل وسجل قديم، ولسه مش متعمل.
- زر «تسعير» في الجوب أوردر بقى درج الثلاث باقات. اقتراح البديل لسه بثلاث خانات.
- متعِطلب تشغيل سكربت. متعِقفل خانة التكلفة تاني إلا لو طلب.

## 12-H277 — نقاش تفصيل تكلفة المصنع (2026-09-03)
المستخدم عايز شاشة تسعير المصنع تبني سعر الشراء الحالي، بنفس الصلاحيات ونسب البيع الحالية. لسه مش متأكد، وممنوع التنفيذ.

- لكل باقة جدول مستقل: ستاندرد، بريميوم، إيليت. المجموع يتحفظ في تكلفة الباقة الحالية.
- البنود: تكاليف مباشرة، تغليف، نقل داخلي، تكاليف صناعية غير مباشرة، أرباح، انحراف معياري، نقل وتسليم.
- التكلفة المباشرة مجموع بنود فرعية: اسم البند، بيان توضيحي، ملاحظات، ومبلغ.
- غير المباشرة 15% من المباشرة + التغليف + النقل الداخلي. الانحراف 2% من نفس الجمع من غير غير المباشرة. نقل وتسليم مبلغ مكتوب.
- الأرباح اتأكدت: 5% من 1+2+3+4. يعني المباشرة + التغليف + النقل الداخلي + غير المباشرة. مش طرح.
- الكمية اتأكدت: افتراضي وحدة واحدة فقط. المجموع هو سعر الوحدة، ومفيش ضرب ولا قسمة.
- ربح 5% خاص بالمصنع وداخل التكلفة. الإجمالي يتحفظ في التسعير والمالية، وبعدين نسب البيع الحالية بتاعة المعرض تتطبق فوقه. ده مقصود ومش غلط.
- «صناعية متغير» و«غير مباشرة» اعتبرتهم نفس البند 4 لحد التصحيح.
- الرؤية والإضافة في شاشة إضافة وتعديل المنتج، تاب التسعير والمالية، وبنفس صلاحية التكلفة هناك: الأدمن، ومدير الحسابات، والمحاسب، ودور `factory`. المبيعات ما تشوفش الشيت ولا تضيف بنود. مدير المصنع ومدير الإنتاج مش داخلين الصلاحية دي إلا لو دورهم `factory`.
- البديل وشاشة التسعير القديمة ما يتلمسوش في الخطوة دي إلا بطلب.

## 12-H276 — وقفة مؤقتة (2026-09-03)
المستخدم قال يحدّث الملفات ويستنى، وهيكمل بعد حوالي ساعتين. سلام مؤقت. مفيش طلب جديد.

- آخر كود مكتوب ومش متبني: `12-H275`. زر طلب التعديل، أيقونة سجل التغيرات، ورفض التسعير.
- أول حاجة عند الرجوع: نقاش تكلفة وتسعير المصنع. متعِبدأه قبل ما يقول التعديلات.
- متعِعد تشغيل سكربت. متعِعمل force push.

## 12-H275 — تنفيذ سجل التعديل ورفض التسعير (2026-09-03)
اتكتب ومش متبني. مفيش `dotnet build` هنا. مفيش سكربت جديد، والسجل متسجل في `PriceHistory` بأنواع `JSPiece` و`JSStruct` و`JSNoPrice`.

- زر «طلب تعديل» عند المبيعات يفتح `/products/form/{id}?tab=components&from=job`. بعد الحفظ يرجع للجوب أوردر.
- سجل كان/بقى مش ظاهر في البطاقة. أيقونة التاريخ تظهر فقط لو فيه تغيّرات، وعلى القطعة لو تغيّرها موجود. الضغط يفتح لوحة من الجنب زي الاستفسارات. قرار «لا يمكن التسعير» يفضل ظاهر على البطاقة.
- «يمس التكلفة · بانتظار المصنع» لو التعديل داخل قاعدة التكلفة والحالة لسه محتاجة رد. غير كده «لا يمس التكلفة». إشعار المصنع الحالي فضل، ولو كان فيه امتناع سابق السبب يتذكر في الإشعار.
- زر «لا يمكن التسعير» للمصنع بسبب إجباري. الحالة 6. المنتج مش «تم التسعير» ومش «لم يتم التسعير». سعر البيع الثلاثة بيصفر عشان ما يتسجلش في عرض سعر جديد. التكلفة القديمة تفضل عند المصنع. الجملة «السعر السابق لا يسري» تظهر لو كان فيه سعر قبل كده.
- تعديل يمس التكلفة بعد الرفض يرجع الحالة لطلب مراجعة التكلفة، والرفض يبقى سجل سابق.
- لسه مفتوح: نقاش تسعير المصنع نفسه. الفواتير القديمة وعروض السعر المحفوظة ما اتغيرتش. متعِطلب تشغيل سكربت.

## 12-H274 — نقاش سجل التعديل (2026-09-03)
المستخدم عايز يناقش، ومفيش موافقة تنفيذ.

- زر «طلب تعديل» الحالي عند المبيعات بيفتح ملاحظة على الجوب أوردر، ومش بيروح لشاشة المنتج.
- المطلوب المقترح: الزر يفتح `/products/form/{id}` على تاب المكونات. إشعار التكلفة الحالي يفضل عند الحفظ.
- السجل يفضل جنب القطعة، مش جنب المنتج. تغيير إضافة أو حذف قطعة أو الكمية يبان مرة على المنتج.
- «يمس التكلفة» يعني المصنع يراجع، ومش إن رقم التكلفة اتغير. تسعير المصنع نقاش منفصل ولسه مش متقفل.
- رفض التسعير: الجوب أوردر مفيهوش زر «لا يمكن التسعير» بسبب. الحالة 6 اسمها «السعر مرفوض» ومفيش كود في الشغل الحالي بيسجّل سبب امتناع المصنع. متعِستخدم الحالة 6 كأنها القرار ده قبل الاتفاق.
- القرار ده على المنتج، والسبب إجباري. مش ملاحظة، ومش اقتراح بديل. السعر القديم ما يفضلش ساري بعد الرفض. متعِنفّذ قبل الموافقة.
- متعِنفّذ قبل الموافقة. متعِغيّر شاشة تسعير المصنع في الخطوة دي.

## 12-H273 — تأكيد الرفع (2026-09-03)
المستخدم رفع `e72230f` «correct StockValue&SpecValueRows» فوق `6315e16`. الملفان اتراجعا بعد `git fetch`.

- `Components/Pages/Inventory/StockValue.razor` مطابق للنسخة المحلية: مسار `/inventory/stock-value` وخدمة `IStockService`. مش مكوّن المتغيرات.
- `Components/Shared/SpecValueRows.razor` مطابق للنسخة المحلية: العداد وحالات ناقص / لا يوجد / مكتمل.
- باقي الفرق: علامة BOM في تسعة ملفات، وسكربتات `Database` مش على جيت هب. متعِعد تشغيلها. مش غلط شغل.

## 12-H272 — مقارنة جيت هب (2026-09-03)
الريبو: `https://github.com/kazayza/cocoboloweb`. كوميت المستخدم `6315e16` «Some Fixes on workflow»، 52 ملف. النسخة المحلية `4730efc`. الاتنين فوق `78c030e`. ملفات الذاكرة والخطط فضلت بره الريبو.

- سليم ومتطابق: خطة الإنتاج، الجوب أوردر، شاشة المنتج، مراجعة الجوب أوردر، حفظ `BranchID`، الفاتورة، وعرض السعر.
- تسعة ملفات الفرق فيها علامة BOM فقط. المنطق واحد. مش غلط.
- غلط: `Components/Pages/Inventory/StockValue.razor` على جيت هب مطابق حرفيًا لـ `SpecValueRows.razor` المحلي. مفيش `@page "/inventory/stock-value"`، وبيحقن `ISpecService` بدل `IStockService`. شاشة قيمة المخزون ضاعت من رفع جيت هب. النسخة المحلية هي الصح.
- `SpecValueRows.razor` على جيت هب مش غلط منطقي. كود `@code` مطابق. الفرق شكل بس: النسخة المحلية فيها العداد وحالات ناقص / لا يوجد / مكتمل. متعِرجّعها للنسخة القديمة.
- سكربتات `Database/*.sql` الجديدة مش على جيت هب. السيرفر شغّلها قبل كده. متعِعد تشغيلها. وجودها في الريبو للتوثيق فقط.
- المستخدم قال 2026-09-03 إنه عدّل `StockValue.razor` عندهم واخده من النسخة المحلية. لسه مفيش fetch جديد يؤكد الرفع.
- بعد التصحيح ده، الشكل الأحدث لمتغيرات الثيم مش هيبقى على جيت هب إلا لو اتاخد `SpecValueRows.razor` المحلي. كود `@code` مطابق، والفرق شكل: العداد وحالات ناقص / لا يوجد / مكتمل.
- متعِعمل دمج ياخد `StockValue.razor` القديم من جيت هب.

## 12-H271 — دعوة التصميم ورفع جيت هب (2026-09-03)
المستخدم وافق ونُفّذ، ثم طلب تحديث الملفات والانتظار لحد ما يرفع المشروع.

- دعوة اجتماع خطة الإنتاج يرسلها مهندس التصميم المعيّن. لو الخانة فاضية، مهندسو التصميم في فرع الصفقة. الأدمن يقدر يرسل لو التصميم مش متاح.
- مدير التخطيط خرج من إشعار الاعتماد ومن زر الدعوة. لسه يقدر يفتح الخطة لو دوره يسمح.
- بعد الاعتماد: إشعار «دعوة اجتماع الخطة» للتصميم، والرابط `factory/production-plans/{رقم الأمر}`. مدير المصنع ومدير الإنتاج ومهندس التنفيذ يوصلهم علم والنص «الدعوة يرسلها مهندس التصميم».
- رسائل «شغّل السكربت» اتشالت من `ProductionPlanPage.razor`. متعِرجّعها على الشاشة.
- جملة «سعر البيع يتحدث تلقائيًا حسب نسب الربح المفعلة.» لسه متشالة من نموذج التسعير. جملة اقتراح البديل لسه موجودة.
- مفيش `dotnet build`، ومفيش commit، ومفيش remote على النسخة دي. الريموت فاضي. متعِعمل force push.

## 12-H270 — حذف جملة التسعير والانتظار (2026-09-03)
المستخدم قال إن جملة «سعر البيع يتحدث تلقائيًا حسب نسب الربح المفعلة.» ملهاش لازمة. اتشالت من نموذج التسعير في `JobSpec.razor`. الجملة المشابهة في اقتراح البديل لسه موجودة: «سعر البيع يتحدث تلقائيًا حسب نسب الربح، ولا يظهر على البطاقة.» متعِرجّع الجملة المحذوفة. بعد كده طلب تحديث الملفات والانتظار.

## 12-H269 — تنفيذ إشعار التصميم وطلب الرأي (2026-09-03)
اتنفذ من غير build ومن غير commit.

- `ProductForm.razor`: مع إشعار تسعير المصنع، إشعار منفصل لمهندس التصميم بعنوان «مراجعة مواصفات منتج». النص طلب مراجعة، مش تسعير.
- المستلم: المهندس المعيّن على الصفقة. لو الخانة فاضية، مهندسو التصميم في فرع الصفقة. لو مفيش فرع، محدش من الشركة كلها. منتج بلا عميل يروح لدور `DesignEngineer`.
- `JobSpec.razor`: زر «طلب رأي» لصلاحية المصنع. قائمة مهندس التنفيذ ومدير المصنع ومدير الإنتاج، الكل أو أشخاص. الإشعار «طلب رأي فني» ومش بيقفل المراجعة ومش بيغيّر التكلفة.
- استفسار المصنع يضم مهندس التصميم بنفس قاعدة المعيّن ثم الفرع. زر «استفسار للتصميم» في المراجعة ما اتغيرش.

## 12-H268 — نقاش إشعار التصميم وطلب الرأي (2026-09-03)
المستخدم رجع لشاشة المنتج والجوب أوردر. نقاش فقط.

- إشعار التسعير في `ProductForm` يروح لدور `factory` فقط. المطلوب: مهندس التصميم ياخد إشعار مراجعة، مش تسعير.
- استفسار المصنع في بطاقة الجوب أوردر يروح لصاحب المنتج ومدير المبيعات والمدير العام. المطلوب إضافة مهندس التصميم المعيّن.
- زر جديد «طلب رأي» لصلاحية المصنع: قائمة مهندس التنفيذ ومدير المصنع ومدير الإنتاج، الكل أو أشخاص. ما يقفلش المراجعة وما يغيّرش التكلفة.
- الخطة القديمة: الاستفسار لا يقفل الدور. التصميم المعيّن أولًا، ولو الخانة فاضية أصحاب الدور في الفرع.

## 12-H267 — تحديث الملفات والانتظار (2026-09-03)
المستخدم طلب تحديث الذاكرة والخطط كلها، ثم الانتظار. مفيش كود جديد في الخطوة دي.

- ممنوع تبدأ تعديل أو build أو سكربت أو commit قبل ما يتكلم.
- `12-H265` اتلغى كحالة حالية: العمود اتربط في `12-H266`. الصفوف القديمة فاضية لحد الحفظ الجاي. مفيش سكربت تعبئة.
- تقارير الدخل لسه بتنسب الفاتورة لفرع الموظف ثم المخزن، ومش بتقرأ `Transactions.BranchID`. متعِغيّرها من غير طلب.
- عرض السعر: سطران فقط، والمخزن في السطر التاني بعرض السيكشن. أيقونات الحقول `#2563eb`. التركيز والشريط الذهبي زي ما هم.
- تعديل الفاتورة: بحث البيع يظهر منتجات العميل حتى لو `IsSelected`. المرآة تبدأ بمنتجات فاتورة البيع المرتبطة. تغيير الكمية في التعديل يحدّث السعر. إنشاء الفاتورة ما اتغيرش.

## 12-H266 — حفظ BranchID (2026-09-03)
المستخدم أكد العمود `BranchID` على فرص البيع وعرض السعر والمبيعات. اتكتب في الحفظ. مفيش سكربت ومفيش build.

- المصدر: فرع الموظف، ثم `DefaultBranchId`، ثم فرع المخزن.
- التحويل للفاتورة ينقل فرع العرض. المرآة تاخد فرع فاتورة البيع، مش رقم العميل المخزون في `EmpId`.
- التعديل ما يغيّرش الفرع إلا لو الموظف اتغير، أو العمود فاضي.
- الملفات: `WorkingBranch.cs`، موديلات الفرصة والعرض والفاتورة، `db24804Context.cs`، `OpportunityService.cs`، `QuotationService.cs`، `InvoiceService.cs`، `InvoiceDto.cs`.

## 12-H265 — الفرع من الموظف (2026-09-03)
المستخدم قال الجداول متأهلة بعمود كود الفرع، وعندهم فرعين، والموظف الشغال يتسجل فرعه. راجع فرص البيع وعرض السعر والمبيعات. نقاش فقط.

- موديلات `SalesOpportunities` و`Quotations` و`Transactions` في الكود مفيهاش `BranchId`، والـ EF مش بيربط العمود. لو العمود موجود في قاعدة المستخدم، الحفظ الحالي بيسيبه فاضي.
- الفرع موجود على الموظف `Employees.BranchId`، وعلى المستخدم `DefaultBranchId`، وعلى المخزن.
- تقارير الدخل بتنسب الفاتورة لفرع الموظف ثم المخزن، مش لعمود على الفاتورة.

## 12-H264 — نقاش حفظ الفرع (2026-09-03)
المستخدم سأل: مع حفظ عرض السعر والفاتورة، المفروض الفرع يتحفظ؟ نقاش فقط. مفيش كود.

- `Quotations` و`Transactions` فيهم `WarehouseId` فقط. مفيش عمود `BranchId`.
- الفرع موجود على المخزن. القائمة بتعرض «المخزن — الفرع» لكن المحفوظ رقم المخزن.
- عرض السعر: المخزن اختياري. لو فاضي، التحويل لفاتورة بياخد أول مخزن نشط.
- الفاتورة بتحفظ المخزن، والفرع بيتقرأ من المخزن وقت العرض.

## 12-H263 — تنفيذ بحث التعديل الكامل (2026-09-03)
المستخدم قال نفّذ. الملفات: `IInvoiceService.cs` و`InvoiceService.cs` و`InvoiceForm.razor`. مفيش build.

- تعديل البيع: منتجات العميل تظهر أولاً حتى لو `IsSelected`. إنشاء الفاتورة لسه يستبعد المحجوز.
- المرآة: البحث والاستبدال يبدآن بمنتجات العميل الموجودة في فاتورة البيع `MirrorOf`، ثم المعرض.
- تغيير الكمية في التعديل فقط يحدّث السعر من آخر فاتورة من نفس النوع، ولو مفيش يرجع لسعر الباقة. الحفظ والمخزون ما اتغيروش.
- حقول بيانات الفاتورة والعميل والملاحظات على شكل الصندوق. أيقونة أزرق `#2563eb`.

## 12-H262 — فهم بحث التعديل الكامل (2026-09-03)
المستخدم بيتكلم عن `/sales/invoices/442/edit`. طلب الفهم والأولوية، مش التنفيذ.

- بحث البيع في التعديل يخفي منتجات العميل لأن `SearchProductsForPartyAsync` يستبعد `IsSelected = true`. المطلوب: تظهر أولاً في التعديل فقط. إنشاء الفاتورة يفضل كما هو.
- تغيير الكمية يحدّث السعر: بيع = آخر سعر بيع، شراء = آخر سعر شراء. الحفظ والمخزون والخصم لا يتغيرون.
- الأهم: بحث فاتورة المرآة يدور على منتجات العميل الموجودة في فاتورة البيع المرتبطة `MirrorOf`، حتى لو `IsSelected`. منتجات المعرض تبقى بعدها. نفس القاعدة في الاستبدال.
- تنسيق الحقول آخر حاجة، ومن غير تغيير أحداث أو قيم.
- متعِبدأ الكود قبل ما يقول نفّذ.

## 12-H261 — مراجعة تعديل الفاتورة بالكامل (2026-09-03)
المستخدم طلب مراجعة `/sales/invoices/{id}/edit` قبل أي تعديل. مفيش كود اتغير.

- الشاشة `InvoiceForm.razor`. الحفظ الكامل `UpdateInvoiceFullyAsync`. للأدمن ومدير الحسابات. المسددة والملغية مقفولة.
- مقفول وصح: العميل، الرقم، المدفوع، الرسوم القديمة، المعاينة والمقدم.
- مشاكل للمناقشة: شبكة المنتجات فوق الجدول، نص المرآة بيقول «لن تتأثر» وبعد الحفظ فيه تنبيه مزامنة، الرسوم الجديدة مش في الإجمالي المعروض، جملة تقريب الخصم لـ100 قديمة، فروقات التأكيد ناقصة، البند المتسلم منعه عند الحفظ فقط، فرصة البيع مش ظاهرة.
- متعِبدأ التنفيذ قبل اختيار المستخدم.

## 12-H260 — تحسين حقول عرض السعر (2026-09-03)
المستخدم طلب أيقونة بلو الثيم، والمخزن في السطر التاني لأنه كبير. اتطبق في `QuotationForm.razor`.

- أيقونة الحقول `#2563eb`. التركيز والشريط الذهبي زي ما هم.
- سطران فقط. الأول: الرقم والتاريخين والموظف ووضع التسعير. التاني: المخزن بعرض السيكشن. ممنوع تلات سطور.
- مفيش build. تعديل الفاتورة لسه متتناقشش.

## 12-H259 — تنفيذ تنبيه فرصة البيع (2026-09-03)
المستخدم وافق وبدأ. التعديل في `Components/Pages/Quotations/QuotationForm.razor`. مفيش build.

- العرض الجديد: بعد اختيار العميل ومن غير فرصة، شريط ذهبي بالنص المتفق عليه. يختفي لو اختار فرصة.
- الحفظ يكمل. بعد نجاح الإنشاء تظهر رسالة: «تم حفظ العرض. لم يُربط بفرصة بيع، ويُفضّل ربطه أو إنشاء فرصة للمتابعة.»
- حقول بيانات العرض والعميل والفرصة والملاحظات بقت على الشكل 1. أصناف العرض ما اتلمستش.
- تعديل الفاتورة بالكامل لسه متتناقشش. متعِبدأه قبل ما يطلب.

## 12-H258 — تنبيه فرصة البيع في عرض السعر (2026-09-03)
المستخدم رجع لعرض السعر وتعديل الفاتورة بالكامل للنقاش. التنبيه لسه مش منفّذ. الشكل في `quotation-opportunity-notice.html`.

- عرض جديد فقط: بعد اختيار العميل، لو مفيش فرصة، تنبيه ذهبي. عند الحفظ نفس المعنى في رسالة، والحفظ يكمل.
- الصيغة المقترحة: «لم يُربط العرض بفرصة بيع. الربط مهم لمتابعة العميل بعد التحويل إلى فاتورة. إن لم توجد فرصة، أنشئها من الزر أدناه. يمكن حفظ العرض الآن.»
- بعد الموافقة: تنبيه الحقول في عرض السعر على نمط الحقول المحفوظ، ثم نقاش تعديل الفاتورة بالكامل. متعِبدأ الفاتورة قبل ما يخلّص عرض السعر.

## 12-H257 — وقفة ساعتين (2026-09-03)
المستخدم طلب تحديث الذاكرة والخطة، وهيرجع بعد حوالي ساعتين. ممنوع بدء تعديل أو تجربة أو سكربت قبل ما يتكلم.

الشاشة المفتوحة: `/customers/{id}/job-spec`. الملف: `Components/Pages/Sales/JobSpec.razor`. مفيش build من هنا، ومفيش commit.

اللي اتنفّذ ولسه مستني نظرة المستخدم على آخر شكل للعينة:
- اسم العميل هو العنوان. زر «منتج آخر» اتشال من الهيدر.
- التصميم والتنفيذ والمبيعات والعينة أربعة كروت في صف واحد. وصف العينة المطلوبة جوه كارت العينة، مش سطر سايب، ومش صف لوحده.
- تعديل العينة جوه الكارت: لا أو نعم، وحقل وصف لو مطلوبة، ثم حفظ. متعِرجّع الفورم العريض.
- مراجعة التنفيذ مقفولة. السطر المقفول فيه الحالة وآخر حركة، و«دورك» لو عليه إجراء. الفتح يطلع الكتابة والأزرار.
- فلاتر الفاتورة ظاهرة: مرتبطة بفاتورة، بدون فاتورة، تم التسليم، لم يتم التسليم، ومتأخر. متعِتخبّيها تاني.
- المنتج المفتوح له هيدر كحلي: الحالة، وارتباط الفاتورة، والكود، والمدة، وعدد القطع، وتاريخ الإضافة. القطعة جملة، والمقاس سطر، و«لا يوجد» باهت.
- الرجوع لبحث الجوب أوردر. الطباعة ملف كامل.

قبل كده في نفس اليوم، ومتعملش له نشر مؤكد: `DTOS/SpecDtos.cs` يخفي متغير «مقاسات» و«المقاس» و«تسمية المقاس» من متغيرات القطعة. المقاس الرقمي يفضل في سطر المقاس الأساسي. متعِرجّع الإخفاء.

سكربتات المراحل والعينة والمهندسين اتشغّلت قبل الوقفة دي. متعِعد تشغيلهم. تجربة المنتجات التلاتة مش الخطوة الجاية إلا لو طلبها.

## 12-H279 — نقل العينة وصورة (2026-09-03)
اتكتب ومش متبني. الاختيار على شاشة اعتماد أمر التنفيذ، مش كارت العميل. لو مطلوبة: وصف وصورة، ومهندس التنفيذ لازم يكون متعيّن. بعد الاعتماد تتثبت على الأمر. الجوب أوردر يعرضها قراءة فقط جنب الفاتورة. المنتج من غير فاتورة ما ياخدهاش. سكربت الصورة `Database/ExecutionSampleImage.sql` متشغّلش. متعِشغّل سكربت العينة القديم. عينة القشرة والدهان ما اتلمستش.

## 12-H256 — كارت العينة في نفس الصف (2026-09-03)
المستخدم رفض توسيع كارت العينة لسطر لوحده، ورفض شكل التعديل. الكارت رجع رابع الكروت. التعديل زرارين صغيرين وحقل وصف وحفظ، من غير ما يفرد الصف. مفيش build.

## 12-H255 — العينة جوه الكارت والمراجعة تتطوى (2026-09-03)
المستخدم وافق وبدأ. وصف العينة المطلوبة بقى جوه كارت العينة، ولو فيه وصف الكارت ياخد عرض الصف. المراجعة مقفولة، والسطر المقفول فيه الحالة وآخر حركة وعلامة «دورك» لو عليه إجراء. مفيش build.

## 12-H254 — تصحيح شكل الجوب أوردر (2026-09-03)
المستخدم راجع التنفيذ. الفلاتر ومنها «مرتبطة بفاتورة» رجعت ظاهرة. حقل المراجعة بقى عرض الصفحة وستة أسطر. المهندسون أربعة كروت. المنتج المفتوح له هيدر كحلي فيه الحالة والفاتورة والكود والمدة. زر «منتج آخر» اتشال من الهيدر. مفيش build.

## 12-H253 — تنفيذ شكل الجوب أوردر (2026-09-03)
المستخدم رجع لشكل `job-spec-proposal.html` وطلب تحسين المنتج المفتوح ثم التنفيذ. التعديل في `Components/Pages/Sales/JobSpec.razor` فقط. مفيش build ومفيش سكربت.

- اسم العميل عنوان. الثلاثة والعينة سطر. المنتجات قائمة، وواحد مفتوح.
- القطعة جملة، والمقاس سطر، و«لا يوجد» باهت. الصورة بتفتح المكبر.
- الفلاتر تحت «تصفية». السجل مقفول، وآخر حركة ظاهرة. الرجوع والطباعة زي ما هما.

## 12-H252 — شكل الجوب أوردر ورقة واحدة (2026-09-03)
المستخدم قال الميكس مش كفاية، وفكر في الأفضل. الشكل في `job-spec-better.html`. ممنوع تعديل `JobSpec.razor` قبل الموافقة.

- الصفحة ورقة، مش لوحة بعمودين. اسم العميل هو العنوان.
- الثلاثة والعينة كلمات في السطر، مش كارت. المنتجات أسماء في سطر، والمنتج المفتوح يملا الصفحة.
- القطعة جملة. المقاس سطر. «لا يوجد» باهت. المراجعة تتفتح في نفس المكان، ومش ظاهرة طول الوقت.

## 12-H251 — ميكس شكل الجوب أوردر، لسه مش موافَق (2026-09-03)
المستخدم طلب ميكس الاتنين، وشرح قبل التنفيذ. الشكل في `job-spec-mix.html`. ممنوع تعديل `JobSpec.razor` قبل ما يوافق.

- من القائمة: أسماء المنتجات على الجنب، وأسماء الثلاثة والعينة ظاهرة.
- من الورقة: القطعة جملة، والمقاس سطر، و«لا يوجد» باهت، وزر الخطوة واحد.
- الفلاتر مقفولة. الرجوع والطباعة ما يتغيروش.

## 12-H250 — شكلان للجوب أوردر، والاختيار لسه مفتوح (2026-09-03)
المستخدم طلب اقتراحًا تاني عشان يختار. المقارنة في `job-spec-choice.html`. ممنوع تعديل `JobSpec.razor` قبل الاختيار.

- الشكل ١: قائمة منتجات، وواحد مفتوح، والأشخاص والخطوة ظاهرين.
- الشكل ٢ هو المرجّح: ورقة من فوق لتحت. منتج واحد مفتوح، والباقي سطر. الخطوة زر واحد. الأشخاص والعينة سطر يتفتح.

## 12-H249 — شكل الجوب أوردر للنقاش (2026-09-03)
المستخدم قصد `/customers/1064/job-spec`، مش شاشة المنتج. الشاشة الحالية كتير عليه. الاقتراح في `job-spec-proposal.html`. ممنوع تعديل `JobSpec.razor` قبل ما يوافق.

- الاسم هو العنوان. الثلاثة أشخاص والعينة سطر واحد. الخطوة الحالية سطر، والسجل مقفول.
- المنتجات قائمة، وواحد مفتوح. القطعة صف: خامات، والمقاس عمود لوحده. «لا يوجد» باهت.
- الطباعة والرجوع لـ `/job-spec` ما يتغيروش.

## 12-H248 — متغير مقاسات يتشال من القطعة (2026-09-03)
المستخدم قال في تاب المكونات فيه متغير على القطعة اسمه «مقاسات»، وده يتشال من هناك. التعديل في `SpecDtos.cs`. مفيش build.

- متغيرات القطعة تفضل اللون والخشب والقشرة والقماش والرخام والإكسسوار. «مقاسات» و«المقاس» و«تسمية المقاس» ما تظهرش هناك وما تمنعش الحفظ.
- الطول والعرض والارتفاع والعمق والقطر يفضلوا في سطر «المقاس الأساسي» لوحدهم.

## 12-H247 — السكربتان اتشغّلوا والنشر تم (2026-09-03)
المستخدم قال «تمام عملت دول» بعد طلب النشر وتشغيل `ProductionStageSchedule.sql` ثم `ProductionStageReturn.sql`. متعِعد تشغيلهم. مفيش كود جديد، ومفيش build من هنا.

- الخطوة الجاية: نتيجة شاشة متابعة المراحل. لو تمام نكمّل على اللي يظهر. لو فيه خطأ، النص هو اللي يتصلح.
- متعِرجّع طابور النجارة الإجباري، ومتديش الأدمن تعديل موعد صامت.

## 12-H246 — متابعة المراحل وتضييق تعديل الموعد (2026-09-03)
المستخدم قال ابدأ التنفيذ. الكود اتكتب. مفيش build، ومفيش تشغيل SQL.

- تعديل الموعد بعد الحفظ: مدير المصنع أو مدير الإنتاج، وبسبب مكتوب. الأدمن اتشال من `_canEditDuration`. مسؤول المرحلة يفضل يرسل طلبًا.
- شاشة جديدة `/factory/stage-follow`: المتأخر، وبانتظار الجودة، وبانتظار المديرين. اسم العميل واضح. الرابط من قائمة المصنع ومن خطة الأمر.
- الرفض يرجع المرحلة للشغل بسبب مكتوب، ويمسح اعتماد الجودة والمديرين، ولا يمسح الجزاء المكتوب. المرحلة المقفولة بالكامل ما تترجعش.
- بدل الجودة مش اعتماد مدير المصنع. الاتنين زرّان منفصلان. نفس القاعدة على خطة الأمر: الأدمن ما بقيش يعتمد الجودة ولا المديرين من هناك.
- السكربتان `ProductionStageSchedule.sql` و`ProductionStageReturn.sql` المستخدم شغّلهم في `12-H247`. متعِعد تشغيلهم.
- التخطيط والدعوة وصفوف النجارة فضلوا على خطة الأمر. طابور النجارة الإجباري ما رجعش.

## 12-H245 — تحديث الذاكرة وتحديد التكملة (2026-09-03)
المستخدم قال شكل مهام الليد تمام، وطلب تحديث ملفات الذاكرة كلها، وسأل نكمل في إيه. الملفات اتحدثت. مفيش كود جديد في الوقفة دي.

- المستخدم قال في `12-H247` إنه نشر وشغّل السكربتين. الخطوة الجاية: نتيجة تجربة متابعة المراحل، مش سكربت تاني.
- متعِرجّع طابور النجارة الإجباري. متعِدي الأدمن تعديل موعد صامت. متعِشغّل السكربتات القديمة تاني.

## 12-H244 — شكل مهام الليد تحت الإجراءات السريعة (2026-09-03)
المستخدم طلب تحسين جزء «مهام متعلقة بالعميل» فقط في `/crm/leads/{id}`. التعديل في `LeadDetailsV2.razor`. مفيش build.

- الهيدر بقى بنفس أقسام الصفحة، والعدّاد واضح.
- كل تكليف سطر لوحده: النوع، الوصف، الحالة، المكلّف، الموعد، الأولوية، والمنشئ.
- المتأخر يظهر لو الموعد عدّى والمهمة لسه مفتوحة. الأزرار زي ما هي.

## 12-H243 — تحويل الليد لفرصة كان بيكسر على مصدر الإحالة (2026-09-03)
المستخدم قال التحويل من شاشة الليدز لفرصة بيطلع `FK_Parties_ReferralSource` على `ReferralSources.ReferralSourceID`. التعديل في `LeadsCrmService.cs` و`OpportunityService.cs`. مفيش build.

- التحويل كان بيكتب `ReferralSourceId = resolvedSourceId ?? 2`. الرقم ده مصدر تواصل أو رقم ثابت، ومش لازم يكون موجود في `ReferralSources`.
- العميل الجديد بقى من غير مصدر إحالة مفروض. مصدر التواصل يتكتب في `ContactSourceId` بس لو الرقم موجود في `ContactSources`.
- نفس الرقم الثابت `2` اتشال من إنشاء عميل جديد في شاشة الفرصة.
- متعِشغّل SQL. متعِعمل build إلا بطلب.

## 12-H242 — وقفة ساعتين وتحديث الملفات (2026-09-03)
المستخدم قال حدّث الملفات واستنى، وهيتواصل بعد حوالي ساعتين. الملفات اتحدثت. مفيش كود جديد، ومفيش build، ومفيش تشغيل SQL، ومفيش commit.

- آخر شغل: `12-H241` لشكل `/execution` واسم المبيعات من الموظف المربوط. و`12-H239` لاتفاق المراحل، والسكربت لسه ما اتشغّلش.
- القاعدة المقفولة لتعديل المدة: كتالوج الأنواع أدمن ومدير مصنع. موعد الأمر بعد الحفظ مدير مصنع ومدير إنتاج وبسبب مكتوب. متعِدي الأدمن تعديلًا صامتًا، ومتظبطش العلم الواسع إلا بطلب.
- متعِبدأ حاجة جديدة قبل رجوع المستخدم.

## 12-H241 — فصل كروت أمر التنفيذ واسم المبيعات من الموظفين (2026-09-03)
المستخدم قال كروت `/execution` داخلة في بعض، وطلب اسم موظف المبيعات من جدول الموظفين عبر ربط المستخدم. التعديل في `ExecutionOrderPage.razor`. مفيش build.

- كل أمر بقى له هيدر كحلي باسم العميل، ثم منطقة المسؤولين، ثم منطقة المواعيد على خلفية مختلفة.
- اسم المبيعات من `Employees.FullName` عن طريق `Users.EmployeeId`. لو مفيش ربط: «غير مربوط بموظف». مش اسم المستخدم.
- سكربت المراحل `ProductionStageSchedule.sql` لسه ما اتشغّلش. متعِشغّله إلا بطلب.

## 12-H239 — تنفيذ الاتفاق: الاجتماع والنجارة والجزاء (2026-09-03)
المستخدم قال «تمام موافقك ابدا تنفيذ». الصفوف تشتغل مع بعض، وسلم الجزاء زي الاقتراح. الكود اتكتب. مفيش build، ومفيش تشغيل SQL، ومفيش commit.

- السكربت `Database/ProductionStageSchedule.sql` لازم يتشغّل مرة واحدة. متعِشغّله من هنا.
- الدعوة بقى لها تاريخ وساعة، وبتظهر في الإشعار.
- النجارة: نوعان فقط، نوم وسفرة وأنتريهات وصالونات. الصف منتج ونوع، وبيشتغلوا مع بعض. نهاية المرحلة هي الأطول. الأيام فاضية لحد ما الأدمن أو مدير المصنع يحددها.
- تعديل مدة النجارة يزحلق المراحل التالية في نفس الأمر فقط. أمر تاني ما يتحركش.
- لو نجارة أمر تاني في نفس الأيام: تنبيه، ثم اختيار البداية بعد الآخر أو التداخل المقصود. مفيش حجز إجباري.
- التحذير قبل نهاية اليوم الأخير بـ 48 ساعة. لو المدة أقصر، التحذير مع البداية. الجزاء: يوم، ثم بعد 48 ساعة يومان، ثم بعد 48 ساعة أربعة، وبعدين يوقف. على موظف المرحلة، في شاشة الجزاءات. لو خلّص في يوم النهاية، مفيش جزاء. طلب التعذر قبل الميعاد يوقف الجزاء.
- إنهاء المرحلة: جودة أو مدير المصنع بدلها، ثم اعتماد مدير الإنتاج واعتماد مدير المصنع ضغطة مستقلة. المرحلة اللي بعدها ما تبدأش قبل التلاتة.
- صلاحية مدد الأنواع: أدمن ومدير مصنع. تعديل موعد الأمر بعد الحفظ: مدير المصنع ومدير الإنتاج وبسبب مكتوب. الأدمن ملهوش تعديل صامت. الجملة القديمة اللي كانت بتدي الأدمن التعديل المباشر غلط، والعلم في الصفحة لسه أوسع وما اتظبطش.

## 12-H238 — إجابات المراحل، والنقاش لسه مفتوح (2026-09-03)
المستخدم كمّل النقاش. مفيش كود، ومفيش سكربت، ومفيش build.

- تعديل مدة النجارة يزحلق المراحل التالية في نفس الأمر فقط. أوامر العملاء التانية ما تتزحلقش لوحدها.
- أول جزاء: يوم من الراتب. لو التأخير زاد، فيه جزاءات مضاعفة. السلم لسه بلا أرقام.
- مدير المصنع يضغط مرتين: مرة مكان الجودة، ومرة اعتماد مدير المصنع.
- نوع النجارة فرعي جوه مرحلة النجارة، ومعاه اختيار المنتج. المثلان بس: نوم وسفرة، وأنتريهات وصالونات.
- عند تحديد الموعد: لو نجارة أمر تاني في نفس الفترة، تنبيه ثم اختيار. إما البداية بعد نهاية الأمر التاني، أو تاريخ في نفس الفترة. مش طابور إجباري. متعِرجّع الطابور القديم اللي بيحجز البداية لوحده.
- لسه مفتوح: المنتجات جوه الأمر تشتغل مع بعض ولا ورا بعض، وسلم الجزاء المضاعف، والصلاحية اللي تعدّل المدة.

## 12-H237 — نقاش الاجتماع ومراحل التصنيع، مفتوح (2026-09-03)
المستخدم طلب المراجعة والنقاش، والتطبيق بعد الاتفاق فقط. مفيش كود، ومفيش سكربت، ومفيش build.

- الدعوة لازم يبقى لها تاريخ وساعة. الدعوة الحالية بلا موعد.
- النجارة ممكن يبقى لها أنواع ومراحل فرعية. المثلان: نجارة نوم وسفرة، ونجارة أنتريهات وصالونات. مدة المراحل ثابتة مسبقًا، وتعديلها بصلاحية لسه بتتحدد.
- تعديل مدة النجارة يحدّث بداية المراحل التالية. لسه مش متقفل: جوه الأمر فقط، ولا الطابور بين الأوامر كمان.
- تحذير قبل نهاية المرحلة بـ 48 ساعة، ثم جزاء تلقائي على مسؤول المرحلة. القيمة والمسار على شاشة الجزاءات لسه بلا اتفاق.
- إنهاء المرحلة: جودة أولًا، ثم مدير الإنتاج ومدير المصنع معًا. موافقة مدير المصنع ممكن تغني عن مسؤول الجودة.
- طابور النجارة لسه متأجل. جزاء العينة مسار تاني. متعِنفّذ حاجة من النقاش قبل قفله.

## 12-H236 — وقفة قبل مراحل التصنيع (2026-09-03)
المستخدم قال «تمام حدث ملف الذاكره وبعدها بقى ندخل على مراحل التصنيع بس انتظر لما اقولك طلباتى». الملف اتحدث. مفيش كود جديد في الوقفة دي.

- الخطوة الجاية: مراحل التصنيع، بعد ما المستخدم يقول طلباته. متعِبدأ قبل كده، ومتعِخمن الطلب.
- جزاء مراحل التصنيع لسه مؤجّل من قبل، ومش جزاء عينة أمر التنفيذ. متعِرجّعه إلا لو الطلب الجديد يقوله.
- طابور النجارة متأجل. متعِرجّعه.
- آخر كود مكتوب: كروت `/execution` في `12-H235`، وإصلاح `CS8620` في `SalesLabelsAsync`. مفيش build، ومفيش commit.
- السكربتان `ExecutionSample.sql` و`JobOrderEngineers.sql` المستخدم شغّلهم. متعِعد تشغيلهم.

## 12-H235 — كروت أمر التنفيذ: العميل والمهندسين وموظف المبيعات (2026-09-03)
المستخدم طلب تعديل كروت `/execution`: اسم العميل أوضح، ومعاه مهندس التصميم ومهندس التنفيذ وموظف المبيعات اللي أنشأ الفاتورة. التعديل مكتوب في `ExecutionOrderPage.razor`. مفيش build، ومفيش commit.

- اسم العميل بقى عنوان الكارت، ورقم الفاتورة تحته. على الأمر المفتوح الاسم بقى سطر واضح تحت رقم الأمر.
- المهندسان من `JobOrderEngineers` حسب العميل. موظف المبيعات هو `CreatedBy` الفاتورة، والاسم من `Users.FullName`.
- فاتورة مدير الحسابات: الاسم «غير ظاهر» لغير المصرح له. البحث يشمل الأسماء الظاهرة.
- لو المقعد فاضي: «لم يُستلم». لو مفيش منشئ: «غير مسجّل».
- المستخدم قال إنه شغّل `ExecutionSample.sql` و`JobOrderEngineers.sql`. متعِعد تشغيلهم.
- قبلها على الجوب أوردر: الرجوع بقى `/job-spec`، واتصال الصفحة اتفصل، وسطر المهندسين وموظف المبيعات اتظبط، والعينة المحفوظة بتتعرض كحالة مش كنموذج إضافة.

## 12-H234 — وقفة ساعتين وتحديث الملفات (2026-09-03)
المستخدم قال «تمام جدا حدث ملفاتك وانتظر» وهيتواصل بعد حوالي ساعتين. الملفات اتحدثت. مفيش كود جديد، ومفيش build، ومفيش تشغيل SQL.

- آخر شغل مكتوب: عينة أمر التنفيذ `12-H230`، ومراجعة الجوب أوردر `12-H232` و`12-H233`.
- السكربت `Database/ExecutionSample.sql` مكتوب وما اتشغّلش.
- طابور النجارة متأجل. متعِرجّعه.
- متعِبدأ حاجة جديدة قبل رجوع المستخدم.

## 12-H228 — زر طلب دفعة جديدة مرجع تصميم (2026-09-03)
المستخدم طلب مراجعة الزر، ولو ماشي يتسجل. المراجعة: الزر يصلح إجراءً رئيسيًا واحدًا. دهبي متدرج، كتابة كحلية، زوايا 12، أيقونة في البداية، والأزرار جنبه شفافة على الهيدر الغامق. اللمعة اختيارية وتقف مع تقليل الحركة. الهيدر المسرحي، الكرات وشارة Premium، مش جزء من المرجع. لسه ما اتطبقش على شاشة تانية. التفاصيل في `DESIGN_RULES.md` قسم 5.

## 12-H227 — شرائح قائمة أمر التنفيذ، ثم وقفة (2026-09-03)
المستخدم وافق ثم قال نفذ. بعد المراجعة: الشرائح صغرت، والبحث أخد العرض، واتضافت «الكل» وهي الافتراضي عشان الأوامر ما تختفي. الشرائح: الكل، جارٍ، جزئي، تم التسليم، وبانتظار الاعتماد لمن يعتمد فقط. البحث بالاسم أو الهاتف أو رقم الفاتورة جوه الشريحة. الكارت سطر للهوية والحالة، وتحته خانات التاريخ. علامة «متأخر» لو تاريخ الفاتورة عدّى والأمر لسه مفتوح. القفل وكروت المنتجات ما اتلمسوش. مفيش build.

المستخدم رجع وقال المراجعة المبدئية تمام لحد دلوقتي. متعِبدأ سكربت أو بناء أو شريحة جديدة قبل ما يطلب. مفيش commit.

شاشة دفعات خارج الراتب: المحاسب يصرف. الزر كان ظاهر والخدمة رافضة. الصرف اتفتح لدور `Account` و`Accountant` على الدفعات خارج الراتب فقط، من غير اعتماد. مفيش build.

الجاهز ومن غير تشغيل:
- قفل «تم التسليم» في شاشة أمر التنفيذ. عرض ومنع، بلا صف جديد.
- علم مراجعة التكلفة من المقاس أو المتغير أو كمية المكوّن، ومن طلب التعديل المتعلّم. بلا مبلغ.
- قائمة `/execution` بالشرائح والكارت الجديد.
- سكربت `Database/JobOrderReview.sql` مكتوب وما اتشغّلش. طابور النجارة متأجل.

## 12-H226 — علم مراجعة التكلفة (2026-09-03)
المستخدم قال «تمام نفذ». العلم اتكتب. مفيش build، ومفيش سكربت، ومفيش مبلغ في الإشعار.

- تغيير مقاس أو متغير أو كمية مكوّن، بعد ما المنتج يبقى متسعر، يرفع الحالة 8 «طلب تعديل التكلفة». السبب في السجل: تعديل مواصفات، مش PDF.
- الإشعار بلا مبلغ لدور `factory` ومدير المصنع. مهندس التنفيذ يتشهر إن التكلفة مش دوره.
- طلب التعديل في مراجعة الجوب أوردر، لو متعلّم إنه يمس التكلفة، يبعت نفس العلم بعد ما المديرين يقفلوا. الملاحظة العادية ما تبعتش.
- سعر البيع ما يتكتبش من العلم. أمر التنفيذ ولقطته وتاريخه ما اتلمسوش. الجوب أوردر لسه بلا مبالغ.

## 12-H225 — فاتورة تم التسليم تقفل أمر التنفيذ (2026-09-03)
المستخدم قال «ابدأ». القفل اتكتب في `ExecutionOrderPage.razor` فقط. مفيش build، ومفيش سكربت، ومفيش صف اعتماد جديد.

- «تم التسليم» حالة تسليم، مش حالة دفع. `InvoiceStatuses` فيها مفتوحة ومدفوعة وملغية فقط. مصدر الحقيقة أحداث التسليم: المتبقي = 0 بعد المقبول والمسوّى. `IsDelivered` إسقاط، ومش الحكم الوحيد.
- التسليم الجزئي، والمتأخر، والجاري ما يقفلوش الأمر. القفل لما الفاتورة كلها «تم التسليم».
- الشاشة والقائمة تقول «معتمد ومنتهى»، حتى لو محدش داس اعتماد قبل التسليم.
- متعملش صف `ExecutionOrder` جديد، ومتشغّلش `ApproveOrder`. المسار ده يعيد حساب تاريخ التسليم، ويزحل الدفعات، ويبعت إشعار الاجتماع. على فاتورة خلصت ده ممنوع.
- التاريخ الظاهر يبقى تاريخ آخر تسليم فعلي، مش تاريخ محسوب من الاعتماد.
- المنع على شاشة أمر التنفيذ فقط: زر الاعتماد، وطلب التعديل، وأي إعادة كتابة للتاريخ أو المواصفات. القفل يشمل الأدمن. مفيش استثناء ملاحظة اتفق عليه.
- الجوب أوردر وخطة الإنتاج مستقلان. القفل ده ما يقفلهمش إلا بطلب لاحق.
- المرتجع أو إعادة التسليم من الصيانة ما يفتحوش الأمر القديم. الأمر يفضل منتهي، والمسار الجديد يفضل في الصيانة.
- مفيش سكربت، ومفيش build، ومفيش إشعار جديد في الشريحة دي.
- التنفيذ: لو فيه حدث تسليم غير ملغى والكمية المفتوحة خلصت، أو فيه حدث `CompletedInvoice`، الشاشة والقائمة تقول «معتمد ومنتهى». التاريخ المعروض آخر تسليم فعلي. زر الاعتماد وطلب التعديل مخفيان، والمسار نفسه بيرفض الكتابة حتى لو الزر اتفتح. المرتجع اللي لسه فيه حدث إكمال ما يعيدش الفتح.

## 12-H280 — دليل الجوب أوردر والتصنيع وتوزيع مكونات النجارة (2026-09-03)
المستخدم وافق على توثيق سير الجوب أوردر وأمر التنفيذ والإنتاج في `cocoboloweb/PRODUCTION_WORKFLOW_GUIDE.md`، ووافق تصميم توزيع المكونات داخل مرحلة النجارة. هذا توثيق واتفاق تصميم، وليس طلب تنفيذ الكود. لم يُشغّل SQL ولم يُبنَ المشروع ولم يحدث commit أو push.

- مرحلة النجارة تبقى واحدة وبداخلها نوعا نوم وسفرة وصالونات وأنتريهات. الافتراضي المنتج كله في نوع واحد؛ والاختيار الاختياري لمكونات المنتج يسمح بتوزيعها على النوعين، مع لقطة داخل أمر الإنتاج ومنع التكرار الافتراضي للمكون.
- مقدار/قاعدة كمية المكونات في أمر الإنتاج لم تُحسم. لا تنقل قاعدة كمية شيت التكلفة إلى التصنيع تلقائيًا.
- `ProductionCarpentryLines` يربط المنتج بنوع واحد لكل `StageId`، و`ProductionStageSchedule.sql` يعرّف قيدًا فريدًا على `(StageId, ProductId)`. دعم التقسيم يحتاج تحديث علاقة/تصميم قبل التنفيذ.
- نتيجة اختبار `/factory/stage-follow` ما زالت مطلوبة. وجود سكربتي `ProductionStageSchedule.sql` و`ProductionStageReturn.sql` تأكد في `db24804`؛ لا تعِد تشغيلهما. زر عينتي القشرة والدهان حاليًا يتطلب وجود النوعين في الخطة.
- آخر تسجيل لدينا أن `Database/JobOrderReview.sql` لم يتأكد تشغيله؛ افحص جدولي `JobOrderReviewStates` و`JobOrderReviews` قبل الاعتماد على سجل المراجعة أو إعادة السكربت.

## 12-H281 — التحقق من جداول مراجعة الجوب أوردر (2026-09-03)
المستخدم نفّذ استعلامات قراءة فقط على `db24804`. الجدولان والأعمدة والأنواع والأطوال والـnullability والـidentity والفهرس وترتيب أعمدته، ومفاتيح الـPK والـdefault constraints طابقت تعريف `Database/JobOrderReview.sql`. لا تعِد السكربت؛ الخطوة التالية اختبار مسار المراجعة حيًا على سجل تجريبي آمن.

## 12-H282 — قرار الوصول السريع وحدود التسعير (2026-09-03)
المستخدم وافق البدء بالتنفيذ على Home Quick Links وصفحة أمر التنفيذ، مع قراءة فقط للأوامر المسندة للمهندسين، وتحديد صلاحية التسعير في الجوب أوردر لـAdmin وAccountManager ودور `factory` فقط. التفاصيل التنفيذية والتجارب في 12-H283.

## 12-H283 — اختصارات الصفحة والصلاحيات (2026-09-03)
بدأ التنفيذ محليًا مع الحفاظ على التغييرات المحلية غير المنشورة السابقة. لم يُشغّل SQL، ولم يحدث commit أو push.

- `Home.razor`: أضيفت Quick Links حسب الدور للجوب أوردر وأمر التنفيذ، ولخطة الإنتاج ومتابعة التصنيع للأدوار المخولة. `SidebarNav.razor`: أضيف رابط أمر التنفيذ المرتبط لمهندسي التصميم والتنفيذ.
- `JobSpec.razor`: `_canPrice` لـAdmin وAccountManager و`factory` فقط. قُيدت به واجهة التسعير والبديل وعدم التسعير والتكلفة كما هي، وأضيف guard لمعالجات الحفظ (بما فيها `SavePricing` القديمة غير المرتبطة حاليًا بالواجهة). لا تتغير صلاحيات استفسار وملاحظات المصنع. FactoryManager وProductionManager غير مخولين للعمليات السعرية.
- `JobSpec.razor`: قُيدت قائمة البحث بسجلات تعيين المهندس فقط، مع تحقق قبل تحميل مسار العميل المباشر أو المنتج المرتبط؛ إذا لم يكن مسندًا يُرفض التحميل، ولا يعمل `ClaimOnOpenAsync` للمهندس كي لا يستلم خانة بمجرد الفتح.
- `JobOrderEngineerService.cs`: أضيفت قراءة أرقام العملاء المسندة والتحقق من الإسناد حسب مقعد التصميم/التنفيذ، من دون SQL جديد.
- `ExecutionOrderPage.razor`: أضيفت مشاهدة أوامر التنفيذ القائمة المرتبطة فقط بالعميل المسند لمهندس التصميم/التنفيذ، والتحقق نفسه على مساري العميل ورقم الفاتورة المباشر. المهندسون لا يعتمدون ولا يطلبون تعديلًا ولا يسلّمون العينة؛ صفحة التنفيذ لهم قراءة فقط.
- ملفات كان عليها تعديل من قبل في `git status`: خصوصًا `JobSpec.razor` و`ExecutionOrderPage.razor` وملفات الخطة والمنتج والعينة؛ لا تُستبدل نسخها ولا تُسقط أي تغييرات سابقة. لم يجرِ commit/push.
- اجتاز `git diff --check` وفحصًا ساكنًا لمصفوفة التسعير وحواجز الإسناد ومسارات العرض/الحفظ. أبلغ المستخدم عن `CS0136` لتكرار اسم `customerId` في `JobSpec.razor`؛ أُصلح بتسمية المتغير الأول `authorizedCustomerId`. تعذّر `dotnet build` في الوكيل لأن `dotnet` غير مثبت في Linux (`command not found`)، لذا يلزم إعادة البناء والاختبار من Windows.
- الاختبارات المتبقية: أدوار التسعير المسموحة والممنوعة؛ حسابات المهندسين مع سجل مسند/غير مسند على المسارات المباشرة وقائمة `/execution`؛ اختبار Quick Links وSidebar حسب الدور؛ وبناء `dotnet build` ثم التجربة الحية.