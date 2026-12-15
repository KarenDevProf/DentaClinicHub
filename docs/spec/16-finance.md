# 16. Финансы, счета и платежи

> **Дополнено в v2.1** ([v2.1](v2.1-changes.md) §2.1, §2.6, §4): фискальные чеки (`IFiscalReceiptProvider`, `FiscalReceipt`), только AMD, оплата в клинике в MVP-1, комиссии врачей, предоплата, скидки.

Invoice, InvoiceItem, Payment, PaymentAllocation, Refund, Expense, PaymentMethod, PriceList. Поддержать счета за выполненные процедуры, ручные счета, скидки, частичную оплату, несколько платежей, задолженности, возвраты, кассовые операции, доходы/расходы и экспорт. Вознаграждения врачей — расширение.

## Бизнес-правила
- Invoice statuses: Draft, Issued, PartiallyPaid, Paid, Cancelled; корректировки/возвраты моделировать отдельно. Выставленный счёт хранит snapshot услуги, цены, валюты, скидок; последующее изменение прайса не меняет историю.
- Decimal с явной precision, currency code и правилами округления; не double/float. Сумма распределённых платежей не превышает допустимый баланс; сумма возвратов не превышает подтверждённый платёж. Проведённые платежи не редактируются и не удаляются бесследно.
- InvoiceItem имеет уникальную связь с исходной процедурой в рамках принятого billing flow; повторный event не создаёт дубль. Обработка payment/refund конкурентно безопасна.
- Idempotency-Key: Tenant/operation/account scope, key, payload fingerprint, unique constraint, результат операции; атомарно с изменением данных. Повтор того же payload возвращает исходный результат; другой payload с тем же ключом — конфликт. Не раскрывать чужие результаты.

## Marketplace payments (post-MVP)
MVP: Pay at Clinic, без платёжного шлюза. Позже IPaymentProvider, IPaymentWebhookHandler, IPaymentRefundService, BookingDeposit, PaymentAttempt, Refund. Hosted payment pages; не хранить PAN/CVV. Проверять подпись webhook, merchant, reference, сумму, валюту и replay. Redirect не подтверждает оплату. Duplicate callbacks обрабатываются идемпотентно. Если успешный платёж приходит после истечения hold, не бронировать конфликтующий слот; reconciliation/refund по согласованной политике.

Merchant of record, settlement, комиссии и возвраты требуют договорной, бухгалтерской и юридической проверки. Финансовая отчётность различает выставленные счета, фактические платежи, возвраты и задолженность.
