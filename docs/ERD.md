# SouqCore — Entity Relationship Diagram (ERD) & Data Invariants

مخطط قاعدة البيانات الكامل لنظام **SouqCore** على **PostgreSQL 17** (شاملاً جميع الجداول الـ **21**).

---

## 1. المخطط المرئي الكامل (`ERD`)

```mermaid
erDiagram
    USERS ||--o| VENDOR_STORES : "owns (if Vendor)"
    USERS ||--o{ REFRESH_TOKENS : "rotates sessions"
    USERS ||--o{ MASTER_ORDERS : "places"
    USERS ||--o| CARTS : "has"
    USERS ||--o{ CUSTOMER_ADDRESSES : "saves"
    USERS ||--o{ WISHLIST_ITEMS : "bookmarks"
    USERS ||--o{ PRODUCT_REVIEWS : "authors"
    USERS ||--o{ USER_NOTIFICATIONS : "receives"

    VENDOR_STORES ||--o{ PRODUCTS : "lists"
    VENDOR_STORES ||--o{ VENDOR_ORDERS : "fulfills"
    VENDOR_STORES ||--o{ LEDGER_ENTRIES : "earns/reverses"

    PRODUCTS ||--|| INVENTORY_ITEMS : "tracks stock"
    PRODUCTS ||--o{ CART_ITEMS : "in"
    PRODUCTS ||--o{ ORDER_ITEMS : "purchased in"
    PRODUCTS ||--o{ INVENTORY_RESERVATIONS : "reserved by"
    PRODUCTS ||--o{ WISHLIST_ITEMS : "saved in"
    PRODUCTS ||--o{ PRODUCT_REVIEWS : "reviewed in"

    CARTS ||--o{ CART_ITEMS : "contains"

    MASTER_ORDERS ||--|{ VENDOR_ORDERS : "splits into"
    MASTER_ORDERS ||--o{ INVENTORY_RESERVATIONS : "locks stock"
    MASTER_ORDERS ||--o{ LEDGER_ENTRIES : "records money"

    VENDOR_ORDERS ||--|{ ORDER_ITEMS : "contains"
    VENDOR_ORDERS ||--o{ LEDGER_ENTRIES : "allocates revenue"

    USERS {
        uuid id PK
        string email UK
        string full_name
        string password_hash
        string role "Customer | Vendor | Admin"
        string google_subject UK
        string phone_number
        string preferred_language "en | ar"
        boolean notify_order_updates
        boolean notify_promotions
        boolean is_active
        timestamptz created_at_utc
    }

    REFRESH_TOKENS {
        uuid id PK
        uuid user_id FK
        string token_hash UK
        string replaced_by_token_hash
        timestamptz expires_at_utc
        timestamptz revoked_at_utc
    }

    VENDOR_STORES {
        uuid id PK
        uuid owner_user_id FK,UK
        string slug UK
        string name_en
        string name_ar
        string status "Pending | Approved | Suspended"
        decimal commission_rate "numeric(5,4)"
        boolean is_accepting_orders
        int shipping_sla_days
        int return_window_days
        string origin_city
        string support_email
        string support_phone
        string logo_url
    }

    PRODUCTS {
        uuid id PK
        uuid vendor_store_id FK
        string sku UK
        string name_en
        string name_ar
        string category
        decimal price_amount "numeric(18,2)"
        string price_currency "USD"
        string image_url
        boolean is_active
    }

    INVENTORY_ITEMS {
        uuid product_id PK,FK
        int available_quantity "CHECK >= 0"
        int reserved_quantity "CHECK >= 0"
        int low_stock_threshold
        uint xmin "Optimistic Concurrency"
        timestamptz updated_at_utc
    }

    INVENTORY_RESERVATIONS {
        uuid id PK
        uuid master_order_id FK
        uuid product_id FK
        int quantity
        string status "Active | Committed | Released | Expired"
        timestamptz expires_at_utc "now + 15 min"
    }

    CARTS {
        uuid id PK
        uuid customer_id FK,UK
        timestamptz updated_at_utc
    }

    CART_ITEMS {
        uuid id PK
        uuid cart_id FK
        uuid product_id FK
        int quantity
    }

    MASTER_ORDERS {
        uuid id PK
        string order_number UK
        uuid customer_id FK
        string status "Pending|Reserved|Paid|Completed|Cancelled|Refunded"
        decimal total_amount "numeric(18,2)"
        decimal discount_amount "numeric(18,2)"
        string coupon_code
        string currency
        string shipping_city
        string shipping_address
        string stripe_payment_intent_id "pi_* | paymob:*"
        string idempotency_key UK
        timestamptz reservation_expires_at_utc
    }

    VENDOR_ORDERS {
        uuid id PK
        string sub_order_number UK
        uuid master_order_id FK
        uuid vendor_store_id FK
        string status "Reserved|Paid|Processing|Shipped|Delivered|Cancelled|Refunded"
        decimal subtotal_amount "numeric(18,2)"
        decimal platform_fee_amount "numeric(18,2)"
        decimal vendor_net_amount "numeric(18,2)"
        string tracking_code
        string refund_request_status "None|PendingApproval|Approved|Rejected"
        string refund_reason
        string refund_review_note
        timestamptz refund_requested_at_utc
        timestamptz refund_reviewed_at_utc
        timestamptz updated_at_utc
    }

    ORDER_ITEMS {
        uuid id PK
        uuid vendor_order_id FK
        uuid product_id FK
        string sku_snapshot
        string product_name_en_snapshot
        string product_name_ar_snapshot
        int quantity
        decimal unit_price "numeric(18,2)"
    }

    LEDGER_ENTRIES {
        uuid id PK
        uuid master_order_id FK
        uuid vendor_order_id FK
        uuid vendor_store_id FK
        string entry_type "SaleCredit | PlatformFee | RefundReversal | PlatformFeeReversal"
        decimal signed_amount "numeric(18,2)"
        string currency
        string reference_id
        timestamptz created_at_utc
    }

    CUSTOMER_ADDRESSES {
        uuid id PK
        uuid user_id FK
        string label
        string recipient_name
        string phone
        string city
        string street_address
        string postal_code
        boolean is_default
    }

    WISHLIST_ITEMS {
        uuid id PK
        uuid user_id FK
        uuid product_id FK
        timestamptz created_at_utc
    }

    PRODUCT_REVIEWS {
        uuid id PK
        uuid product_id FK
        uuid customer_id FK
        string author_name
        int rating "1..5"
        string title
        string comment
        boolean is_verified_purchase
    }

    USER_NOTIFICATIONS {
        uuid id PK
        uuid user_id FK
        string title_en
        string title_ar
        string message_en
        string message_ar
        string category
        boolean is_read
    }

    COUPONS {
        uuid id PK
        string code UK
        string discount_type "Percentage | FixedUsd"
        decimal discount_value "numeric(18,2)"
        decimal minimum_order_amount "numeric(18,2)"
        int max_uses
        int times_used
        boolean is_active
        timestamptz expires_at_utc
    }

    PLATFORM_SETTINGS {
        uuid id PK
        decimal default_commission_rate "numeric(5,4)"
        decimal usd_to_egp_rate "numeric(10,4)"
        string support_email
        string announcement_en
        string announcement_ar
        boolean announcement_enabled
        boolean maintenance_mode_enabled
        boolean registration_open
        boolean reviews_enabled
        boolean promo_codes_enabled
        boolean paymob_checkout_enabled
        boolean card_sandbox_enabled
    }

    WEBHOOK_EVENTS {
        uuid id PK
        string provider "Paymob | Stripe"
        string event_id
        string event_type
        jsonb payload_json
    }

    IDEMPOTENCY_RECORDS {
        uuid id PK
        string key UK
        string request_hash
        int response_status_code
        jsonb response_body_json
    }

    OUTBOX_MESSAGES {
        uuid id PK
        string event_type
        jsonb payload_json
        int retry_count
        string last_error
        timestamptz processed_at_utc
    }
```

---

## 2. تصنيف الجداول الـ 21 في النظام

| المجموعة | الجداول | الوظيفة الهندسية |
| :--- | :--- | :--- |
| **الهوية والجلسات** | `users`, `refresh_tokens`, `customer_addresses` | إدارة المشترين والتجار والمديرين، تدوير رموز الجلسات المشفرة بـ `SHA-256`، وعناوين الشحن المحفوظة. |
| **المتاجر والكتالوج والمخزون** | `vendor_stores`, `products`, `inventory_items`, `inventory_reservations` | إعدادات وسياسات كل استوديو مستقل، المنتجات ثنائية اللغة، والمخزون المحمي بقيود `>= 0` و`xmin` وحجوزات الـ 15 دقيقة. |
| **التجربة التسويقية** | `carts`, `cart_items`, `wishlist_items`, `product_reviews`, `coupons`, `user_notifications` | السلة الموحدة، قائمة المفضلة، المراجعات الموثقة (`Verified Buyer`)، كوبونات الخصم، والإشعارات المستمرة ثنائية اللغة. |
| **الطلبات المقسّمة والدفتر المالي** | `master_orders`, `vendor_orders`, `order_items`, `ledger_entries` | تقسيم الطلب الرئيسي لطلبات فرعية مستقلة لكل تاجر، ودفتر أستاذ مالي غير قابل للتعديل أو الحذف (`Append-Only`). |
| **الموثوقية وغرفة التحكم** | `webhook_events`, `idempotency_records`, `outbox_messages`, `platform_settings` | منع تكرار الدفع وإشعارات البوابات، ضمان توصيل الأحداث، والتحكم اللحظي بسعر الصرف ومفاتيح التشغيل والصيانة. |

---

## 3. الثوابت الهندسية الصارمة (`Database & Domain Invariants`)

1. **استحالة المخزون السالب:** `AvailableQuantity >= 0` و`ReservedQuantity >= 0` مفروضان عبر `PostgreSQL Check Constraints` مع `xmin` Optimistic Concurrency وأقفال `Redis`.
2. **دفتر أستاذ مالي غير قابل للتلاعب (`Append-Only Ledger`):** لا توجد عمليات `UPDATE` أو `DELETE` على `ledger_entries`؛ كل استرداد مالي يُسجّل بقيدين عكسيين سالبين (`RefundReversal` و`PlatformFeeReversal`).
3. **دقة التوازن المحاسبي والاسترداد التناسبي:** لكل طلب فرعي `PlatformFeeAmount + VendorNetAmount == SubtotalAmount`، وعند وجود خصم كوبون على `MasterOrder` يتم حساب مبلغ استرداد المشتري تناسبياً بدقة السنت بحيث لا يتجاوز مجموع الاستردادات الجزئية أبداً إجمالي `MasterOrder.TotalAmount` المدفوع فعلياً.
4. **منع تكرار المعالجة (`Idempotency & Deduplication`):** فهارس فريدة على `webhook_events(Provider, EventId)` و`master_orders(IdempotencyKey)` و`idempotency_records(Key)`.
