# SouqCore — Entity Relationship Diagram (ERD) & Data Rules

مخطط قاعدة البيانات الكامل لنظام **SouqCore** على **PostgreSQL 17**.

---

## 1. المخطط المرئي (`ERD`)

```mermaid
erDiagram
    USERS ||--o| VENDOR_STORES : "owns (if Vendor)"
    USERS ||--o{ REFRESH_TOKENS : "rotates sessions"
    USERS ||--o{ MASTER_ORDERS : "places"
    USERS ||--o| CARTS : "has"

    VENDOR_STORES ||--o{ PRODUCTS : "lists"
    VENDOR_STORES ||--o{ VENDOR_ORDERS : "fulfills"
    VENDOR_STORES ||--o{ LEDGER_ENTRIES : "earns/reverses"

    PRODUCTS ||--|| INVENTORY_ITEMS : "tracks stock"
    PRODUCTS ||--o{ CART_ITEMS : "in"
    PRODUCTS ||--o{ ORDER_ITEMS : "purchased in"
    PRODUCTS ||--o{ INVENTORY_RESERVATIONS : "reserved by"

    CARTS ||--o{ CART_ITEMS : "contains"

    MASTER_ORDERS ||--|{ VENDOR_ORDERS : "splits into"
    MASTER_ORDERS ||--o{ INVENTORY_RESERVATIONS : "locks stock"
    MASTER_ORDERS ||--o{ LEDGER_ENTRIES : "records money"

    VENDOR_ORDERS ||--|{ ORDER_ITEMS : "contains"
    VENDOR_ORDERS ||--o{ LEDGER_ENTRIES : "allocates 90/10"

    USERS {
        uuid id PK
        string email UK
        string full_name
        string password_hash
        string role "Customer | Vendor | Admin"
        string google_subject
        boolean is_active
        timestamptz created_at_utc
    }

    VENDOR_STORES {
        uuid id PK
        uuid owner_user_id FK
        string slug UK
        string name_en
        string name_ar
        string status "Pending | Approved | Suspended"
        decimal commission_rate "default 0.10"
        timestamptz created_at_utc
    }

    PRODUCTS {
        uuid id PK
        uuid vendor_store_id FK
        string sku UK
        string name_en
        string name_ar
        string category
        string description_en
        string description_ar
        decimal price_amount "numeric(18,2)"
        string currency "USD"
        string image_url
        boolean is_active
        timestamptz created_at_utc
    }

    INVENTORY_ITEMS {
        uuid product_id PK,FK
        int available_qty
        int reserved_qty
        int low_stock_threshold
        uint xmin "PostgreSQL optimistic concurrency"
        timestamptz updated_at_utc
    }

    INVENTORY_RESERVATIONS {
        uuid id PK
        uuid master_order_id FK
        uuid product_id FK
        int quantity
        string status "Active | Committed | Released | Expired"
        timestamptz expires_at_utc "now + 15 min"
        timestamptz created_at_utc
    }

    MASTER_ORDERS {
        uuid id PK
        string order_number UK
        uuid customer_id FK
        string status "Pending|Reserved|Paid|Completed|Cancelled|Refunded"
        decimal total_amount "numeric(18,2)"
        string currency
        string shipping_city
        string shipping_address
        string stripe_payment_intent_id
        string idempotency_key UK
        timestamptz created_at_utc
    }

    VENDOR_ORDERS {
        uuid id PK
        string sub_order_number UK
        uuid master_order_id FK
        uuid vendor_store_id FK
        string status "Reserved|Paid|Processing|Shipped|Delivered|Cancelled|Refunded"
        decimal subtotal_amount "numeric(18,2)"
        decimal platform_fee_amount "10%"
        decimal vendor_net_amount "90%"
        timestamptz updated_at_utc
    }

    ORDER_ITEMS {
        uuid id PK
        uuid vendor_order_id FK
        uuid product_id FK
        string product_name_snapshot
        int quantity
        decimal unit_price "numeric(18,2)"
    }

    LEDGER_ENTRIES {
        uuid id PK
        uuid master_order_id FK
        uuid vendor_order_id FK
        uuid vendor_store_id FK
        string entry_type "SALE_CREDIT | PLATFORM_FEE | REFUND_REVERSAL | PLATFORM_FEE_REVERSAL"
        decimal amount "signed numeric(18,2)"
        string currency
        string reference_id
        timestamptz created_at_utc "immutable append-only"
    }

    WEBHOOK_EVENTS {
        uuid id PK
        string provider "Stripe"
        string event_id UK "prevents duplicate processing"
        string event_type
        jsonb payload
        timestamptz processed_at_utc
    }

    IDEMPOTENCY_RECORDS {
        uuid id PK
        string key UK
        string request_hash
        int response_status
        jsonb response_body
        timestamptz expires_at_utc
    }

    OUTBOX_MESSAGES {
        uuid id PK
        string event_type
        jsonb payload
        timestamptz occurred_at_utc
        timestamptz processed_at_utc
        int retry_count
    }
```

---

## 2. شرح مبسّط لكل مجموعة جداول (لماذا أنشأناها؟)

| المجموعة | الجداول | الوظيفة ببساطة |
| :--- | :--- | :--- |
| **الهوية والمتاجر** | `USERS`, `VENDOR_STORES` | المستخدمون (مشتري/تاجر/مدير) وبيانات المتاجر المعتمدة مع نسبة عمولة المنصة (`10%`). |
| **الكتالوج والمخزون** | `PRODUCTS`, `INVENTORY_ITEMS`, `INVENTORY_RESERVATIONS` | المنتجات، الكمية المتاحة مقابل المحجوزة، وحجز الـ `15 دقيقة` الذي يمنع السباق على آخر قطعة عبر `xmin`. |
| **السلة والطلبات المقسّمة** | `CARTS`, `CART_ITEMS`, `MASTER_ORDERS`, `VENDOR_ORDERS`, `ORDER_ITEMS` | سلة واحدة تُقسّم عند الدفع إلى `MasterOrder` واحد + `VendorOrder` مستقل لكل تاجر ليشحن ويتابع كل تاجر طلبه وحده. |
| **المال ومنع التكرار** | `LEDGER_ENTRIES`, `WEBHOOK_EVENTS`, `IDEMPOTENCY_RECORDS` | دفتر أستاذ مالي لا يُحذف ولا يُعدّل (الاسترجاع يضيف قيداً عكسياً فقط)، ومنع خصم أو معالجة نفس الطلب أو إشعار `Stripe` مرتين. |
| **الموثوقية اللحظية** | `OUTBOX_MESSAGES` | ضمان إرسال الإشعارات وتحديثات `SignalR` وعدم ضياع أي حدث حتى لو انقطع الاتصال لحظياً. |

---

## 3. القواعد الهندسية الصارمة (`Invariants`)
1. **عدم سالبية المخزون:** `available_qty >= 0` و`reserved_qty >= 0` محميّة بـ Check Constraints في PostgreSQL + `xmin` Optimistic Concurrency.
2. **التدقيق المالي (`Append-Only Ledger`):** لا يوجد `UPDATE` أو `DELETE` على `LEDGER_ENTRIES` أبداً؛ كل استرجاع يُنشئ سطراً جديداً بقيمة سالبة `REFUND_REVERSAL`.
3. **تطابق النسب:** لكل طلب فرعي مدفوع: `platform_fee_amount + vendor_net_amount == subtotal_amount`.
4. **منع تكرار الدفع:** `WEBHOOK_EVENTS(provider, event_id)` و`MASTER_ORDERS(idempotency_key)` عليهما Unique Index.
