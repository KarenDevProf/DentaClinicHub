# 02. Архитектура системы

> Без изменений в v2.1.

```text
         Business                     Marketplace                          Admin                Mobile (future)
         React + Vite                 Next.js / React                     React + Vite          React Native + Expo

                                              Web BFF / API gateway
                                        OIDC session · web only; mobile uses API

                                                 DentaClinicHub API
                                            ASP.NET Core · REST · permissions

         Private modules                       Availability / Booking                    Public read models
            Tenant-scoped                               Единая логика                         Marketplace

                                           SQL Server · Private Storage
                                                        Outbox / Worker
```

## Архитектурный подход
Modular Monolith + Clean Architecture + прагматичный DDD. Один backend и транзакционная база; модули выделяются в сервисы только при измеримой необходимости. Не вводить Kafka, RabbitMQ и Kubernetes на этапе MVP.

- React/Next.js не обращаются напрямую к SQL или EF Core. Web BFF обслуживает сессии, не дублирует бизнес-логику; мобильные приложения вызывают API с access token.

- Публичные read models изолированы от tenant-specific медицинских данных. Admin не получает автоматического доступа к медицинским картам.

- Единый Availability/Booking Engine для регистратуры, Marketplace и мобильных приложений. Поиск может быть eventual consistent; бронь строго транзакционная.

- Domain — инварианты, Application — use cases, Infrastructure — SQL, storage и интеграции. Версионированные REST contracts и события без циклических зависимостей.
