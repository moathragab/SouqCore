# SouqCore — Clean Architecture, CQRS & Distributed Workflows Guide

هذه الخريطة المعمارية توثّق تصميم الطبقات وتكامل الخلفية (`.NET 10`) مع واجهة الويب (`Angular 22`) وتطبيق الجوال المخصص للمشتري (`Flutter`).

---

## 1. طبقات الخلفية وقاعدة الاعتمادية للداخل فقط (`Dependency Rule`)

```mermaid
flowchart LR
    Web["Angular 22 Web<br/>(All Portals)"] --> Server["SouqCore.Server<br/>(API v1 + SignalR + Security)"]
    Mobile["Flutter Mobile<br/>(Customer Shopper App)"] --> Server
    Server --> App["SouqCore.Application<br/>(CQRS + FluentValidation)"]
    Server --> Infra["SouqCore.Infrastructure<br/>(EF Core + Dapper + Redis + Paymob/Stripe + Hangfire)"]
    Infra --> App
    App --> Domain["SouqCore.Domain<br/>(Aggregates + Value Objects + Ledger + State Machines)"]

    style Domain fill:#E5F0EC,stroke:#154234,color:#161513
    style App fill:#FDF1DF,stroke:#8A4B08,color:#161513
    style Infra fill:#FFFFFF,stroke:#161513,color:#161513
    style Server fill:#FCECE7,stroke:#D9431E,color:#161513
```

### مسؤولية كل طبقة:
1. **`SouqCore.Domain` (نواة القواعد التجارية والمالية):**
   - مستقلة 100% بلا أي حزم خارجية.
   - تضم الكيانات الجذرية (`MasterOrder`, `VendorOrder`, `VendorStore`, `Product`, `InventoryItem`, `LedgerEntry`, `Coupon`, `PlatformSetting`) وكائنات القيمة (`Money`, `Slug`, `SkuCode`) وآلات الحالة (`State Machines`).
2. **`SouqCore.Application` (تنسيق حالات الاستخدام `CQRS`):**
   - تعتمد على `Domain` فقط.
   - تمرر كل أمر واستعلام عبر `IDispatcher` مع التحقق المسبق بـ `FluentValidation` وفحص مفاتيح غرفة التحكم (`System Control Plane`) وصلاحيات الملكية.
3. **`SouqCore.Infrastructure` (التخزين والتكاملات الخارجية):**
   - تنفيذ المستودعات عبر `EF Core 10` و`PostgreSQL 17`، وفحوصات الجاهزية السريعة عبر `Dapper`، والأقفال الموزعة عبر `Redis 7`.
   - تكامل بوابتي الدفع **Paymob Egypt (Intention v1 + HMAC-SHA512)** و**Stripe (PaymentIntents + HMAC-SHA256)**، وتخزين الوسائط عبر **Cloudinary** (مع بديل محلي آمن تحت `wwwroot/uploads`)، والوظائف الخلفية عبر **Hangfire** (`ReservationExpiryJob` و`OutboxProcessorJob`).
4. **`SouqCore.Server` (بوابة الـ HTTP والاتصال اللحظي):**
   - نقاط نهاية موحدة بإصدار `/api/v1/*`، وتوثيق `OpenAPI v1` مع مخطط `Bearer JWT`، وتحديد معدل الطلبات (`Rate Limiting`)، وترويسات الأمان القياسية، ومعالجة الأخطاء الموحدة عبر `GlobalExceptionHandler` بصيغة `RFC 9457 ProblemDetails` مع رموز خطأ مترجمة ثنائياً.
   - مركز البث اللحظي عبر **SignalR (`/hubs/souqcore`)** ونقاط الفحص الصحي (`/health/live`, `/health/ready`, `/api/health`).
5. **`souqcore.client` & `souqcore_mobile` (واجهات الاستخدام المتكاملة):**
   - **واجهة الويب (`Angular 22`):** نظام تصميم `Neo-Swiss Editorial` يخدم المشتري، واستوديو التاجر (`Vendor Studio`)، ولوحة الإدارة والحوكمة (`Admin Console`)، وغرفة التحكم بالنظام (`System Control Plane`).
   - **تطبيق الجوال (`Flutter`):** تجربة مخصصة حصرياً للمشتري (`Customer-Only`) مع حظر وصول حسابات التجار والإدارة، ودعم تسجيل دخول Google الأصلي (`Android Client ID`) ونافذة دفع **Paymob** مدمجة داخل التطبيق (`In-App Modal WebView`) مع سقف ذاكرة مقيد للصور (`32 MiB`).

---

## 2. رحلة إتمام الطلب وتأكيد الدفع (Multi-Vendor Checkout & Settlement)

1. المشتري يضغط إتمام الطلب من الموقع أو تطبيق الجوال فتصل العملية إلى `POST /api/v1/orders/checkout` مرفقة بمفتاح عدم التكرار `IdempotencyKey` وبوابة الدفع المختارة (`Paymob` أو `Stripe` أو `Simulation`).
2. يتحقق `CreateCheckoutHandler` من حالة المنصة في `platform_settings` (`MaintenanceMode`, `PromoCodesEnabled`, وبوابة الدفع المفعلة) ومن صلاحية الكوبون إن وجد.
3. يحجز النظام أقفال `Redis` للمنتجات بترتيب معرّفات ثابت لمنع الجمود (`Deadlock`)، ثم يخصم المخزون المتاح ويضيفه للمحجوز داخل معاملة PostgreSQL محمية بـ `xmin` مع إنشاء سجلات `InventoryReservation` صالحة لمدة `15 دقيقة`.
4. يقسّم `MasterOrder.CreateReserved` السلة تلقائياً إلى `VendorOrders` مستقلة لكل تاجر معتمد، ويحفظ الطلب مع جلسة الدفع (مثل `Paymob Intention` المحوّلة بسعر الصرف الحي `UsdToEgpRate` من إعدادات المنصة).
5. عند إتمام الدفع ووصول إشعار البوابة (`POST /api/v1/webhooks/paymob` أو `POST /api/v1/orders/paymob/confirm` أو `POST /api/v1/webhooks/stripe`):
   - يتم التحقق التشفيري من التوقيع (`HMAC-SHA512` لـ Paymob أو `HMAC-SHA256` لـ Stripe) ومن عدم وجود خطأ أو إلغاء ومن تطابق العملة وعدم تكرار الحدث في `webhook_events`.
   - إن وصل الدفع بعد انتهاء مهلة الحجز وإلغاء الطلب، يُطلق النظام **استرداداً تلقائياً فورياً (`LatePaymentAutoRefund`)** مع تسجيل قيود التحصيل والاسترداد المتوازنة في `ledger_entries` (بصافي `0.00`) لحماية المشتري والمخزون ومطابقة كشف حساب البوابة.
   - عند النجاح، يتحول الطلب إلى `Paid`، وتُثبّت الحجوزات (`Committed`)، وتُسجّل القيود المالية في دفتر الأستاذ غير القابل للتعديل (`ledger_entries`)، وتُحفظ رسائل `outbox_messages` والإشعارات، ويُبث التحديث عبر SignalR (`/hubs/souqcore`).
