# SouqCore — Clean Architecture & CQRS Guide

هذه الخريطة هي مرجعك الدائم لفهم كل مجلد في المشروع دون أي تشتت.

---

## 1. كيف تنقسم طبقات الباك-إند؟ (قاعدة السهم للداخل فقط)

```mermaid
flowchart LR
    Client["Angular 22 Web + Flutter Mobile"] --> Server["SouqCore.Server<br/>(API Endpoints + SignalR + Auth)"]
    Server --> App["SouqCore.Application<br/>(CQRS Commands / Queries + Validation)"]
    Server --> Infra["SouqCore.Infrastructure<br/>(PostgreSQL + Dapper + Redis + Stripe + Cloudinary)"]
    Infra --> App
    App --> Domain["SouqCore.Domain<br/>(Entities + Value Objects + State Machine)"]

    style Domain fill:#E5F0EC,stroke:#154234,color:#161513
    style App fill:#FDF1DF,stroke:#8A4B08,color:#161513
    style Infra fill:#FFFFFF,stroke:#161513,color:#161513
    style Server fill:#FCECE7,stroke:#D9431E,color:#161513
```

### قاعدة ذهبية واحدة تشرح كل شيء:
- **`SouqCore.Domain`** هو **الدستور** (لا يرى أي مشروع آخر ولا يعتمد على أي مكتبة خارجية).
- **`SouqCore.Application`** هو **مدير التشغيل** (يرى `Domain` فقط، وينسّق الخطوات عبر Commands وQueries وInterfaces).
- **`SouqCore.Infrastructure`** هو **منفّذ الأدوات الخارجية** (يرى `Application` و`Domain` لينفّذ الـ Interfaces عبر `EF Core / PostgreSQL`, `Dapper`, `Redis`, `Stripe`, `Cloudinary`, `Hangfire`).
- **`SouqCore.Server`** هو **بوابة الاستقبال** (يستقبل طلبات HTTP / SignalR ويسلّمها لـ `Application`، ويحتضن واجهة `Angular`).
- **`SouqCore.Tests`** هو **مختبر الجودة** (`Unit Tests` للـ Domain/Application + `Integration Tests` للـ API وسباق المخزون وStripe Webhooks).

---

## 2. رحلة طلب واحد في النظام (مثال: شراء منتج)

1. المشتري يضغط **Pay & Checkout** في `souqcore.client` (أو `souqcore_mobile`).
2. يصل الطلب إلى Endpoint في **`SouqCore.Server`** (`/api/v1/checkout`).
3. يمرّره السيرفر إلى **`CreateCheckoutCommand`** داخل **`SouqCore.Application`** (تُفحص الشروط بـ `FluentValidation` ومفتاح `Idempotency-Key`).
4. تستدعي الطبقة قواعد **`SouqCore.Domain`**: تقسيم السلة إلى `VendorOrders` + حساب العمولة بـ `Money` + التحقق من `OrderStateMachine`.
5. تنفّذ **`SouqCore.Infrastructure`** الحفظ والعمليات الخارجية: حجز المخزون 15 دقيقة بـ `Optimistic Concurrency` + `Redis Lock` + إنشاء `Stripe PaymentIntent` + كتابة `LedgerEntry` عند وصول `Webhook`.
6. يبث **`SouqCore.Server`** عبر **SignalR (`/hubs/souq`)** إشعاراً فورياً للمشتري والتاجر.
