# Карта зависимостей проекта TaxiPark

**Дата анализа:** 23.12.2026  
**Область:** всё решение `TaxiPark.sln`: Web, Core, Distance, Infrastructure, Bank, Tests, LoadTests.  
**Формат:** Markdown + Mermaid + таблицы.  
**Режим:** только анализ и документирование, код не изменялся.

## 0. Как читать документ

- `A → B` означает «A зависит от B».
- В разделе проектов стрелки означают ссылки проектов `ProjectReference`.
- В runtime-разделах стрелки означают сетевой или внутрипроцессный вызов.
- Сплошная стрелка — обычная зависимость; пунктирная — динамическая/отложенная зависимость или вызов через интерфейс.
- «Потребители» — классы, которые инжектят сервис или обращаются к нему.
- «Прямая БД» — класс сам инжектит `AppDbContext` и работает с EF Core напрямую.

Границы анализа:

- статический анализ `.csproj`, конструкторов, DI-регистраций, EF-модели, Razor-представлений, JS-модулей и тестов;
- runtime-сценарии восстановлены по фактическим вызовам в коде;
- профилирование, трассировка запросов и замеры производительности не выполнялись;
- автоматические тесты: 100/100 пройдены; отдельно в разделах отмечено, что не покрыто автоматически.

---

## 1. Краткое резюме

### 1.1. Состав решения

| Показатель | Значение |
|---|---:|
| Проектов в решении | 7 |
| Сервисов в `TaxiPark.Web/Services` | 22 |
| Контроллеров | 10 |
| Доменных файлов в `TaxiPark.Core/Domain` | 45 |
| Razor-представлений | 31 |
| JS-модулей в `wwwroot/js` | 14 |
| Миграций основной БД | 10 |
| Автоматических тестов | 100 |
| Проектов с независимой БД | 2 (PostgreSQL у Web, SQLite у Bank) |

### 1.2. Главные выводы

1. **Циклов на уровне проектов нет.** Направление ссылок чистое: `Core` не зависит ни от чего, `Distance` и `Infrastructure` зависят от `Core`, `Web` — от трёх проектов, `Bank` вообще не ссылается на проекты решения.
2. **Банк изолирован по проектам, но не по runtime.** `Web → Bank` идёт по HTTP, а `Bank → Web` — вебхуком. Это осознанный обратный runtime-вызов, а не проектная зависимость.
3. **`TaxiPark.Web` — композиционный корень.** Здесь одновременно находятся presentation (контроллеры, Razor, JS), application-слой (22 сервиса), SignalR и HTTP-адаптеры. Отдельного проекта `Application` нет.
4. **Центральные узлы связности:** `OrderService`, `PaymentService`, `DispatchService`, `ChargeService`, `LedgerService`, `SettingsService`, `TrackingService`.
5. **16 из 22 сервисов работают с `AppDbContext` напрямую.** Абстракции есть только для расстояний, маршрутизации, банка и SignalR-хаба.
6. **Платёжный контур — распределённая зависимость:** две БД, два приложения, 3DS, вебхук, возврат с платёжной страницы и локальные статусы `Payment`. Согласованность обеспечивается статусами и идемпотентностью, но не распределённой транзакцией.
7. **Автоматические тесты сосредоточены на низкоуровневых правилах, банке и `PaymentService`.** Нет автоматических тестов на `OrderService`, `DispatchService`, `ChargeService`, контроллеры, Razor/JS и HTTP-контур `Web ↔ Bank`.
8. **`TaxiPark.LoadTests` фактически пуст:** это консольный проект с `Console.WriteLine("Hello, World!")`, а не нагрузочный стенд.

### 1.3. Уровни карты и главные риски

| Уровень | Карта | Главный риск |
|---|---|---|
| Проекты | 7 проектов, ссылки без циклов | Нет отдельного application-слоя; бизнес-логика в Web |
| Runtime | Web, Bank, PostgreSQL, SQLite, OSRM, Nominatim, OSM, браузер | Двойная запись платежей в двух БД без распределённой транзакции |
| Сервисы | 22 сервиса, 16 с прямой БД | `OrderService` и `PaymentService` перегружены |
| Контроллеры | 10 контроллеров | 4 контроллера и хаб работают с БД напрямую |
| Домен | 21 сущность, 15 enum, 8 статических классов, `GeoPoint` | Логические ссылки без FK; двойная связь Driver↔Car |
| Frontend | 31 view, 14 JS, SignalR | Глобальные скрипты, часть клиентских модулей не используется |
| Тесты | 10 тестовых классов, 100 тестов | Нет тестов на крупные orchestration-сервисы и HTTP-контракт |

---

## 2. Уровень проектов

### 2.1. Граф ProjectReference

```mermaid
flowchart TB
    subgraph Solution["TaxiPark.sln"]
        subgraph Src["src"]
            Core["TaxiPark.Core<br/>домен и абстракции"]
            Distance["TaxiPark.Distance<br/>расчёты расстояний"]
            Infrastructure["TaxiPark.Infrastructure<br/>EF Core, Identity, миграции"]
            Web["TaxiPark.Web<br/>ASP.NET Core, Razor, SignalR, HTTP"]
            Bank["TaxiPark.Bank<br/>отдельный банк-имитатор"]
        end
        subgraph Tests["tests"]
            TestProject["TaxiPark.Tests<br/>100 тестов"]
            LoadProject["TaxiPark.LoadTests<br/>заглушка"]
        end
    end

    Distance --> Core
    Infrastructure --> Core
    Web --> Core
    Web --> Infrastructure
    Web --> Distance
    TestProject --> Core
    TestProject --> Infrastructure
    TestProject --> Distance
    TestProject --> Web
    TestProject --> Bank
    LoadProject --> Web
```

### 2.2. Матрица зависимостей

| Проект | От каких проектов зависит | Кто использует | Роль |
|---|---|---|---|
| `TaxiPark.Core` | — | Distance, Infrastructure, Web, Tests | Доменные сущности, правила, enum, абстракции, настройки по умолчанию |
| `TaxiPark.Distance` | Core | Web, Tests | Реализация `IDistanceCalculator` |
| `TaxiPark.Infrastructure` | Core | Web, Tests | `AppDbContext`, Identity, миграции, `DbInitializer`, сид |
| `TaxiPark.Web` | Core, Infrastructure, Distance | Tests, LoadTests | Основное приложение: контроллеры, сервисы, Razor, SignalR, HTTP-клиенты |
| `TaxiPark.Bank` | — | Tests | Самостоятельное ASP.NET Core-приложение банка; SQLite; API, 3DS, вебхуки |
| `TaxiPark.Tests` | Core, Infrastructure, Distance, Web, Bank | — | xUnit-тесты |
| `TaxiPark.LoadTests` | Web | — | Консольная заготовка нагрузочного теста |

### 2.3. Ключевые особенности ссылок

- `Web` **не ссылается на `Bank`**. Связь только через HTTP и JSON-контракты.
- `Bank` **не ссылается на `Core`**. У него собственная модель (`BankUser`, `BankAccount`, `BankCard`, `BankPayment`, `BankTransaction`, `BankPayout`).
- `Infrastructure` не знает о `Web`: направление зависимостей правильное.
- `Distance` не знает о `Web` и `Infrastructure`.
- Тесты ссылаются на всё, включая `Bank`; это удобно, но делает тестовый проект чувствительным к любым изменениям всех слоёв.
- `LoadTests` ссылается на `Web`, но фактически не использует его API.

### 2.4. Порядок сборки и циклы

```text
Core
 ├── Distance ──┐
 └── Infrastructure ──┐
                      ├── Web ── Tests
                      │          └── Bank (независимо)
                      └── LoadTests
```

- Компиляционных циклов нет.
- `Bank` может собираться параллельно с остальным решением.
- Нарушений направления зависимостей (например, Core → Infrastructure) нет.
- Единственная «обратная» связь появляется только в runtime: `Web → Bank` по HTTP и `Bank → Web` вебхуком.

### 2.5. Пакеты и внешние библиотеки по проектам

| Проект | NuGet / framework | Браузерные библиотеки |
|---|---|---|
| Core | нет | — |
| Distance | нет | — |
| Infrastructure | `EFCore.NamingConventions` 10.0.1, `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.16, `Microsoft.EntityFrameworkCore.Design` 10.0.16, `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4 | — |
| Web | `Microsoft.EntityFrameworkCore.Design` 10.0.16 (остальное приходит транзитивно из Infrastructure) | jQuery 3.7.1, Bootstrap 5.3.3, Leaflet 1.9.4, SignalR JS, jQuery Validation / Unobtrusive |
| Bank | `Microsoft.EntityFrameworkCore.Sqlite` 10.0.16 | локальные статические файлы |
| Tests | xUnit 2.9.3, `Microsoft.NET.Test.Sdk` 17.14.1, `xunit.runner.visualstudio` 3.1.4, coverlet 6.0.4, `Microsoft.EntityFrameworkCore.Sqlite` 10.0.16 | — |
| LoadTests | нет | — |

---

## 3. Runtime-архитектура и внешние зависимости

### 3.1. Контейнерная карта

```mermaid
flowchart LR
    Browser["Браузер<br/>Razor, JS, Leaflet, SignalR"]
    Web["TaxiPark.Web<br/>ASP.NET Core"]
    MainDb[("PostgreSQL<br/>основная БД")]
    Bank["TaxiPark.Bank<br/>ASP.NET Core"]
    BankDb[("SQLite<br/>bank-state.db")]
    OSRM["OSRM<br/>router.project-osrm.org"]
    Nominatim["Nominatim<br/>nominatim.openstreetmap.org"]
    Tiles["OSM tiles"]
    BankWebhook["Вебхук банка"]

    Browser <-->|"HTTP, /hubs/tracking"| Web
    Browser -->|"тайлы карты"| Tiles
    Browser -->|"платёжная страница и 3DS"| Bank
    Web -->|"EF Core / Npgsql"| MainDb
    Web -->|"REST API, X-Api-Key"| Bank
    Bank --> BankDb
    Bank --> BankWebhook
    BankWebhook -->|"POST /Payments/Webhook"| Web
    Web -->|"route/table"| OSRM
    Web -->|"geocode/reverse"| Nominatim
```

### 3.2. Направление runtime-связей

| От | К | Канал | Назначение | Обязательность |
|---|---|---|---|---|
| Браузер | Web | HTTP / SignalR | UI, заказы, GPS, уведомления | Обязателен для работы UI |
| Web | PostgreSQL | Npgsql | Все основные данные | Обязателен |
| Web | Bank | HTTP REST `/api/*` | Создание платежа, авторизация, захват, возврат, списание, выплата | Обязателен для оплаты и выплат |
| Браузер | Bank | HTTP `/pay/*` | Оплата картой и 3DS | Обязателен для оплаты |
| Bank | Web | HTTP POST `/Payments/Webhook` | Событие `Authorized` | Желателен; при сбое есть fallback через `/Payments/Return` |
| Web | OSRM | HTTP | Маршрут и матрица расстояний | Необязателен: есть Haversine-фолбэк |
| Web | Nominatim | HTTP | Геокодирование и обратное геокодирование | Желателен; fallback ограничен |
| Браузер | OSM tiles | HTTP | Подложка карты | Необязателен для API, но ломает карту |
| Web | Браузер | SignalR | `OfferChanged`, `OrderChanged`, `OrderStatusEvent`, `DriverPositionUpdated` | Необязателен; часть интерфейса имеет fallback |

### 3.3. Runtime-цикл

```text
Web ── HTTP ──> Bank
 ^               │
 └── webhook ────┘
```

Это не цикл зависимостей проектов, но **двунаправленная runtime-зависимость**. Она означает:

- платёжный сценарий нельзя считать полностью локальным для `Web`;
- при недоступности банка заказ не проходит авторизацию, а завершённая поездка может не получить захват;
- при недоступности вебхука платёж может остаться `Pending` на стороне `Web`, хотя банк уже авторизовал сумму; частично спасает только возврат пользователя на `/Payments/Return`;
- сбой банка и сбой Web — разные зоны отказа.

### 3.4. Внутрипроцессные фоновые зависимости

- `DispatchBackgroundService` — hosted service с `IServiceScopeFactory`; каждую секунду создаёт scope, получает `DispatchService` и запускает `RunCycleAsync()`.
- `SimulationService` — singleton с `IServiceScopeFactory`; создаёт scope для `AppDbContext` и `TrackingService`, имитирует GPS-позиции.
- `TrackingHub` — SignalR-хаб внутри Web; сервисы публикуют события через `IHubContext<TrackingHub>`.
- `AppDbContext` в фоновых сценариях не разделяется между потоками; используется scope на цикл.

---

## 4. Composition root и DI

### 4.1. Регистрации Web

| Компонент | Время жизни | Зависимости регистрации |
|---|---|---|
| `AppDbContext` | scoped | Npgsql + snake_case naming |
| Identity (`ApplicationUser`, `IdentityRole<Guid>`) | scoped | EF stores, cookie auth |
| `SettingsService`, `CityService`, `LedgerService`, `PaymentService`, `ChargeService`, `OrderService` | scoped | через DI |
| `DriverService`, `DispatchService`, `TicketService`, `PayoutService`, `DriverFinanceService` | scoped | через DI |
| `TrackingService`, `OrderPreviewService`, `GeocodingService`, `DriverRatingService`, `CustomerOrderPresentationService` | scoped | через DI |
| `IDistanceCalculator` | singleton | `DistanceCalculator` |
| `SimulationService` | singleton | `IServiceScopeFactory`, `IDistanceCalculator` |
| `IMemoryCache` | singleton | — |
| SignalR | — | `AddSignalR()` |
| `DispatchBackgroundService` | hosted | scope factory, logger |
| `IBankGateway` | typed HttpClient | `HttpBankGateway` |
| `IRoadRoutingService` | typed HttpClient | `OsrmRoadRoutingService` |
| `"Nominatim"` | named HttpClient | `GeocodingService` |

### 4.2. Регистрации Bank

| Компонент | Время жизни | Назначение |
|---|---|---|
| `IDbContextFactory<BankDbContext>` | factory | SQLite `bank-state.db` |
| `BankStore` | singleton | Операции банка через отдельный контекст на вызов |
| Cookie authentication | — | Интернет-банк |
| Razor Pages | — | `/`, `/Card`, `/History`, `/Login`, `/Logout` |
| `HttpClient` | — | Отправка вебхука |

### 4.3. Что важно в DI

- В `Web` зарегистрировано 16 scoped-сервисов и 2 singleton-компонента приложения.
- `DispatchBackgroundService` и `SimulationService` не держат scoped-зависимости в конструкторе: они получают их через scope.
- 16 из 22 сервисов Web используют `AppDbContext` напрямую. Исключения: `HttpBankGateway`, `DispatchBackgroundService`, `GeocodingService`, `OsrmRoadRoutingService`, `RouteSources`, `RussianIdentityErrorDescriber`.
- Прямой доступ к `AppDbContext` есть у 4 контроллеров (`Admin`, `Driver`, `Payments`, `Ticket`) и у `TrackingHub`.

---

## 5. Сервисы Web: полная карта

### 5.1. Граф сервисных зависимостей

```mermaid
flowchart LR
    subgraph Foundation["Настройки, данные, водители"]
        Settings["SettingsService"]
        City["CityService"]
        Ledger["LedgerService"]
        Driver["DriverService"]
        DriverRating["DriverRatingService"]
        DriverFinance["DriverFinanceService"]
        Tracking["TrackingService"]
    end

    subgraph Money["Платежи и начисления"]
        Payment["PaymentService"]
        Charge["ChargeService"]
        BankGw["HttpBankGateway<br/>IBankGateway"]
    end

    subgraph Ordering["Заказы и диспетчеризация"]
        Order["OrderService"]
        Dispatch["DispatchService"]
        DispatchBg["DispatchBackgroundService"]
    end

    subgraph Support["Карта, поддержка, чтение"]
        Preview["OrderPreviewService"]
        Geocoding["GeocodingService"]
        Osrm["OsrmRoadRoutingService<br/>IRoadRoutingService"]
        Ticket["TicketService"]
        Payout["PayoutService"]
        Presentation["CustomerOrderPresentationService"]
        Simulation["SimulationService"]
    end

    Distance["IDistanceCalculator"]
    Routing["IRoadRoutingService"]
    Hub["IHubContext&lt;TrackingHub&gt;"]
    Cache["IMemoryCache"]

    Charge --> Ledger
    Charge --> Payment
    Payment --> Ledger
    Payment --> BankGw
    Order --> Payment
    Order --> Charge
    Order --> Ledger
    Order --> Settings
    Order --> City
    Order --> Distance
    Order --> Routing
    Order --> Hub
    Dispatch --> Order
    Dispatch --> Charge
    Dispatch --> Settings
    Dispatch --> City
    Dispatch --> Distance
    Dispatch --> Routing
    Dispatch --> Hub
    DispatchBg -.->|"scope"| Dispatch
    Ticket --> Charge
    Ticket --> Settings
    Payout --> Ledger
    Payout --> BankGw
    Payout --> Settings
    DriverFinance --> Ledger
    Preview --> Distance
    Preview --> Routing
    Preview --> City
    Preview --> Settings
    Presentation --> DriverRating
    Osrm --> Distance
    Osrm --> Cache
    Geocoding --> City
    Geocoding --> Cache
    Simulation --> Distance
    Simulation -.->|"scope"| Tracking
    Tracking --> Hub
    BankGw -.->|"HTTP"| BankProcess["TaxiPark.Bank"]
```

Примечания к графу:

- Сервисы `DriverService`, `DriverRatingService`, `SettingsService`, `CityService`, `LedgerService` сами по себе не зависят от других сервисов, но имеют общий `AppDbContext`.
- `RouteSources` и `RussianIdentityErrorDescriber` не включены в граф: это статический справочник констант и describer ошибок Identity.
- `IDistanceCalculator` реализован в `TaxiPark.Distance`; `IRoadRoutingService` и `IBankGateway` реализованы внутри Web.
- Сплошные стрелки, кроме помеченных как `scope`/`HTTP`, означают constructor injection.

### 5.2. Все сервисы Web

| Сервис | Назначение | Зависимости | Потребители | Прямая БД |
|---|---|---|---|---|
| `SettingsService` | Настройки, снимки политик (`OrderPolicySnapshot`, `FinePolicySnapshot`), аудит изменений | `AppDbContext`, `SystemSetting`, `SettingChange`, `SettingsDefaults`/`SettingsKeys` | AdminController, HomeController, OrderService, DispatchService, OrderPreviewService, TicketService, PayoutService | да |
| `CityService` | Проверка точки внутри границы Вольска | `AppDbContext`, граница города | OrderService, DispatchService, OrderPreviewService, GeocodingService | да |
| `LedgerService` | Двойная запись, поиск счёта, баланс водителя, идемпотентные проводки | `AppDbContext` | ChargeService, OrderService, PaymentService, PayoutService, DriverFinanceService | да |
| `PaymentService` | Checkout, авторизация, захват, void, частичный захват, прямое списание, возврат, чеки, распределение возвратов | `AppDbContext`, `IBankGateway`, `LedgerService` | OrderService, ChargeService, CustomerController, PaymentsController | да |
| `ChargeService` | Удержания из escrow, с карты, сервисные сборы, штрафы водителей, финализация и возврат | `AppDbContext`, `LedgerService`, `PaymentService` | OrderService, DispatchService, TicketService | да |
| `OrderService` | Полный жизненный цикл заказа, создание, надбавка, поездка, отмена, чаевые, рейтинг, чтение | `AppDbContext`, `IDistanceCalculator`, `IRoadRoutingService`, `SettingsService`, `CityService`, `LedgerService`, `PaymentService`, `ChargeService`, `IHubContext<TrackingHub>` | AdminController, CustomerController, DriverController, TrackingController, DispatchService | да |
| `DispatchService` | Офферы, их принятие/отказ, истечение, автоотмена, неявка, финализация удержаний | `AppDbContext`, `SettingsService`, `CityService`, `OrderService`, `ChargeService`, `IDistanceCalculator`, `IRoadRoutingService`, `IHubContext<TrackingHub>` | DriverController, DispatchBackgroundService | да |
| `DriverService` | Профиль водителя, автомобили, активный автомобиль, онлайн-статус | `AppDbContext` | AdminController, CustomerController, DriverController | да |
| `TrackingService` | Запись GPS-позиции и рассылка SignalR | `AppDbContext`, `IHubContext<TrackingHub>` | AdminController, CustomerController, DriverController, TrackingController, SimulationService (динамически) | да |
| `DriverRatingService` | Средний рейтинг и статистика водителя | `AppDbContext` | CustomerOrderPresentationService | да |
| `CustomerOrderPresentationService` | Сборка view-моделей заказа и правил повторного заказа | `AppDbContext`, `DriverRatingService` | CustomerController | да |
| `TicketService` | Создание, сообщения, решение тикетов, штраф за неявку водителя | `AppDbContext`, `SettingsService`, `ChargeService` | DriverController, SupportController, TicketController | да |
| `PayoutService` | Заявка на вывод, резерв ledger, выплата через банк, откат резерва при ошибке | `AppDbContext`, `LedgerService`, `IBankGateway`, `SettingsService` | DriverController | да |
| `DriverFinanceService` | Баланс и история операций водителя | `AppDbContext`, `LedgerService` | DriverController | да |
| `OrderPreviewService` | Расчёт маршрута, цены и снимка условий до создания заказа | `AppDbContext`, `IDistanceCalculator`, `IRoadRoutingService`, `CityService`, `SettingsService` | CustomerApiController | да |
| `GeocodingService` | Поиск адресов и reverse geocoding через Nominatim, кэш | `IHttpClientFactory`, `CityService`, `IMemoryCache`, `IConfiguration` | CustomerApiController | нет |
| `SimulationService` | Серверная имитация движения водителя для тест-панели | `IServiceScopeFactory`, `IDistanceCalculator`; динамически `AppDbContext`, `TrackingService` | AdminController | динамически |
| `DispatchBackgroundService` | Фоновый цикл диспетчера раз в секунду | `IServiceScopeFactory`, `ILogger<DispatchBackgroundService>`; динамически `DispatchService` | Хост ASP.NET Core | динамически |
| `HttpBankGateway` (`IBankGateway`) | HTTP-клиент банка: платежи, захват, void, списания, возвраты, выплаты | `HttpClient`; секреты и URL из конфигурации | PaymentService, PayoutService | нет |
| `OsrmRoadRoutingService` (`IRoadRoutingService`) | OSRM route/table, кэш, Haversine-фолбэк | `HttpClient`, `IDistanceCalculator`, `IMemoryCache`, `ILogger` | OrderService, DispatchService, OrderPreviewService, TrackingController | нет |
| `RouteSources` | Константы источников маршрута (`Osrm`, `HaversineFallback`) | нет | OrderService, DriverController | нет |
| `RussianIdentityErrorDescriber` | Русские сообщения Identity | `IdentityErrorDescriber` | Конфигурация Identity в Program | нет |

### 5.3. Кто от кого зависит по сервисам

Удобный «словарь потребителей»:

| Сервис | Кто его использует |
|---|---|
| `SettingsService` | AdminController, DispatchService, HomeController, OrderPreviewService, OrderService, PayoutService, TicketService |
| `LedgerService` | ChargeService, DriverFinanceService, OrderService, PaymentService, PayoutService |
| `PaymentService` | ChargeService, CustomerController, OrderService, PaymentsController |
| `ChargeService` | DispatchService, OrderService, TicketService |
| `OrderService` | AdminController, CustomerController, DispatchService, DriverController, TrackingController |
| `DispatchService` | DispatchBackgroundService, DriverController |
| `CityService` | DispatchService, GeocodingService, OrderPreviewService, OrderService |
| `TrackingService` | AdminController, CustomerController, DriverController, SimulationService, TrackingController |
| `DriverService` | AdminController, CustomerController, DriverController |
| `TicketService` | DriverController, SupportController, TicketController |
| `HttpBankGateway` | PaymentService, PayoutService |
| `OsrmRoadRoutingService` | OrderService, OrderPreviewService, DispatchService, TrackingController (через `IRoadRoutingService`) |
| `IDistanceCalculator` | AdminController, DispatchService, OrderPreviewService, OrderService, SimulationService, OsrmRoadRoutingService |

### 5.4. Сервисные узлы и циклы

**Циклов constructor-injection в сервисах нет.**

Ключевые цепочки:

```text
OrderService → PaymentService → LedgerService
OrderService → ChargeService → PaymentService
DispatchService → OrderService → ChargeService/PaymentService
TicketService → ChargeService → PaymentService
PayoutService → LedgerService + IBankGateway
```

Обратных стрелок, которые замкнули бы цикл, нет:

- `PaymentService` не вызывает `OrderService`;
- `OrderService` не вызывает `DispatchService`;
- `ChargeService` не вызывает `OrderService`;
- `DispatchService` не вызывает `DispatchBackgroundService`;
- `SimulationService` вызывает `TrackingService`, но `TrackingService` не вызывает `SimulationService`.

### 5.5. Критические по связности сервисы

| Сервис | Строк | Публичных методов | Зависимостей в конструкторе | Потребителей | Наблюдение |
|---|---:|---:|---:|---:|---|
| `OrderService` | 1101 | 22 | 9 | 5 | Самый крупный сервис; объединяет создание, поездку, отмену, рейтинг, чаевые, чтение и финансовые сценарии |
| `PaymentService` | 579 | 15 | 3 | 4 | Checkout, захват, void, прямое списание, возврат, чеки, распределение возвратов |
| `DispatchService` | 444 | 4 | 8 | 2 | Офферы и таймауты; тесно связан с `OrderService` и `ChargeService` |
| `ChargeService` | 369 | 7 | 3 | 3 | Удержания, финализация, возвраты, штрафы |
| `SettingsService` | 125 | 9 | 1 | 7 | Высокий fan-in; от него зависят почти все бизнес-политики |

---

## 6. Контроллеры и SignalR-хаб

### 6.1. Зависимости контроллеров

| Контроллер | Конструкторные зависимости | Действия | Прямая БД | Примечание |
|---|---|---|---|---|
| `AccountController` | `SignInManager<ApplicationUser>`, `UserManager<ApplicationUser>` | Login, Register, Logout, AccessDenied | нет | Identity UI-адаптер |
| `AdminController` | `DriverService`, `TrackingService`, `SimulationService`, `IDistanceCalculator`, `OrderService`, `SettingsService`, `UserManager<ApplicationUser>`, `AppDbContext` | Index, Orders, Tariffs, SaveTariff, Settings, SaveSettings, TestPanel, Calculate, StartSimulation, StopSimulation, SetOnline | да | Админка, настройки, симуляция |
| `CustomerApiController` | `GeocodingService`, `OrderPreviewService` | Geocode, Reverse, Preview | нет | Тонкий API для карты и предпросмотра |
| `CustomerController` | `OrderService`, `PaymentService`, `TrackingService`, `DriverService`, `CustomerOrderPresentationService`, `UserManager<ApplicationUser>`, `IConfiguration` | Index, ActiveSheet, History, Rate, Create, Details, Pay, Boost, UpdateComment, Cancel, Tip | нет | Основной клиентский сценарий |
| `DriverController` | `OrderService`, `DriverService`, `DispatchService`, `PayoutService`, `DriverFinanceService`, `TrackingService`, `TicketService`, `AppDbContext`, `UserManager<ApplicationUser>` | Index, ActiveOrder, AddCar, RemoveCar, SetActiveCar, GoOffline, ToggleOnline, AcceptOffer, DeclineOffer, EnRoute, Arrived, StartTrip, CompleteTrip, CancelOrder, RequestPayout | да | Самый нагруженный по зависимостям |
| `HomeController` | `SettingsService` | Index, Privacy, Error | нет | Контакты для водителей и стартовая страница |
| `PaymentsController` | `PaymentService`, `UserManager<ApplicationUser>`, `IConfiguration`, `AppDbContext` | Return, Webhook | да | Возврат с оплаты и идемпотентный вебхук |
| `SupportController` | `TicketService`, `UserManager<ApplicationUser>` | Index, Details, Resolve, AddMessage, IssueDriverNoShowFine | нет | Поддержка |
| `TicketController` | `AppDbContext`, `TicketService`, `UserManager<ApplicationUser>` | Index, Create, Details, AddMessage | да | Тикеты клиента/водителя |
| `TrackingController` | `TrackingService`, `OrderService`, `IRoadRoutingService`, `UserManager<ApplicationUser>` | AddPosition, RouteToPickup, GetDrivers, GetOrderDriverPosition | нет | GPS-приём, route-to-pickup, мониторинг |

### 6.2. `TrackingHub`

| Метод/группа | Зависимость | Назначение |
|---|---|---|
| `TrackingHub.OnConnectedAsync` | `AppDbContext` | Добавляет staff в `staff`, водителя — в `driver-{driverId}` |
| `SubscribeToOrder(orderId)` | `AppDbContext` | Проверяет, что пользователь клиент заказа или staff, затем добавляет в `order-{orderId}` |
| `UnsubscribeFromOrder(orderId)` | — | Удаляет из группы заказа |
| `OrderGroup(orderId)` | — | `order-{orderId}` |
| `DriverGroup(driverId)` | — | `driver-{driverId}` |

### 6.3. Наблюдения по контроллерам

- `Admin`, `Driver`, `Payments`, `Ticket` инжектят `AppDbContext` и используют его в обход сервисного слоя.
- `TrackingController` инжектит `IRoadRoutingService` напрямую и вызывает маршрутизацию из контроллера.
- `CustomerController` инжектит `IConfiguration` для формирования URL возврата с оплаты.
- `PaymentsController` совмещает UI-возврат с оплаты и серверный вебхук.
- `AdminController` имеет широкий fan-out: 5 сервисов + `IDistanceCalculator` + Identity + БД.
- `DriverController` имеет 7 сервисов + Identity + БД.

---

## 7. Домен, EF-модель и база данных

### 7.1. Карта доменных связей

```mermaid
erDiagram
    APPLICATION_USER ||--o{ ORDER : "оформляет"
    APPLICATION_USER ||--o| DRIVER : "профиль"
    APPLICATION_USER ||--o{ PAYMENT : "платит"
    APPLICATION_USER ||--o{ REFUND : "возврат"
    APPLICATION_USER ||--o{ CHARGE : "плательщик"
    APPLICATION_USER ||--o{ TICKET : "создаёт"
    APPLICATION_USER ||--o{ TICKET_MESSAGE : "пишет"

    TARIFF ||--o{ ORDER : "тариф"
    DRIVER ||--o{ ORDER : "назначен"
    CAR ||--o{ ORDER : "назначен"
    DRIVER ||--o{ DRIVER_OFFER : "получает"
    ORDER ||--o{ DRIVER_OFFER : "содержит"
    DRIVER ||--o{ CAR : "владеет"
    DRIVER ||--o| CAR : "текущий автомобиль"
    ORDER ||--o| TRIP : "поездка"
    DRIVER ||--o{ TRIP : "выполняет"
    CAR ||--o{ TRIP : "используется"
    DRIVER ||--o{ DRIVER_POSITION : "позиции"
    TRIP ||--o{ DRIVER_POSITION : "трек"
    ORDER ||--o{ ORDER_STATUS_HISTORY : "история"
    ORDER ||--o{ PAYMENT : "платежи"
    ORDER ||--o{ REFUND : "возвраты"
    ORDER ||--o{ RECEIPT : "чеки"
    ORDER ||--o{ CHARGE : "удержания"
    DRIVER ||--o{ CHARGE : "штрафы/доли"
    ORDER ||--o{ TICKET : "тикеты"
    CHARGE ||--o| TICKET : "оспаривание"
    TICKET ||--o{ TICKET_MESSAGE : "сообщения"
    DRIVER ||--o{ PAYOUT_REQUEST : "выплаты"
    DRIVER ||--o{ LEDGER_ACCOUNT : "рабочий счёт"
    LEDGER_ACCOUNT ||--o{ LEDGER_ENTRY : "проводки"
    LEDGER_TRANSACTION ||--o{ LEDGER_ENTRY : "строки"
```

На диаграмме не показаны изолированные таблицы `provider_events`, `system_settings`, `setting_changes`: у них нет FK на бизнес-сущности. Логические ссылки `receipt.payment_id`, `receipt.refund_id`, `ledger_entries.order_id`, `provider_events.payment_provider_id` также не являются внешними ключами.

### 7.2. Сущности (21 класс)

| Сущность | Назначение | Связи и FK | Поведение при удалении | Особенности |
|---|---|---|---|---|
| `Order` | Центральный агрегат заказа | `TariffId → tariffs`, `AssignedDriverId → drivers`, `AssignedCarId → cars`, `CustomerUserId → asp_net_users`; коллекции Payment, Charge, Ticket, Refund, Receipt, Offer, StatusHistory; `Trip` 1:1 | Tariff/Driver/User — Restrict, Car — SetNull, дочерние коллекции — Cascade | Хранит снимки условий: тариф, ожидание, отмена, доля водителя, эквайринг |
| `Tariff` | Тариф | `Orders` | Restrict со стороны заказа | Уникальное имя |
| `Driver` | Профиль водителя | `UserId → asp_net_users` (unique), `CarId → cars` (текущий), `Cars`, `Trips`, `AssignedOrders`, `Positions` | User — Restrict, Car — SetNull | Двойная связь с автомобилем: `Driver.CarId` и `Car.DriverId` |
| `Car` | Автомобиль | `DriverId → drivers` (владелец), `Trips` | Driver — SetNull | Уникальный госномер; уникальный текущий автомобиль у водителя |
| `DriverOffer` | Оффер водителю | `OrderId → orders`, `DriverId → drivers` | Order — Cascade, Driver — Restrict | Фильтрованные уникальные индексы: один Pending-оффер на заказ и на водителя |
| `DriverPosition` | GPS-точка | `DriverId → drivers`, `TripId → trips` | Driver — Cascade, Trip — SetNull | Индексы по (driver, recorded), (trip, recorded) |
| `Trip` | Поездка | `OrderId → orders` (1:1), `DriverId`, `CarId` | Order — Cascade, Driver/Car — Restrict | Трек, старт/финиш, расстояние |
| `OrderStatusHistory` | История статусов | `OrderId → orders`, `ChangedByUserId → asp_net_users` | Order — Cascade, User — SetNull | Аудит переходов |
| `Payment` | Платёж | `OrderId → orders`, `CustomerUserId → asp_net_users` | Order — Cascade, User — Restrict | Двухфазный статус, `ProviderPaymentId`, карта, чековые суммы |
| `Refund` | Возврат | `OrderId → orders`, `CustomerUserId → asp_net_users` | Order — Cascade, User — Restrict | Ссылка на `BankRefundId` банка |
| `Receipt` | Учебный чек | `OrderId → orders`; `PaymentId`, `RefundId`, `CustomerUserId` — **логические** | Order — Cascade | Нет FK на Payment/Refund |
| `ProviderEvent` | Идемпотентный вебхук | `PaymentProviderId` — логическая ссылка на банковский платёж | — | PK = `eventId`; `Error` объявлен, но в обработчике не заполняется |
| `Charge` | Удержание/штраф/сбор | `OrderId`, `PayerUserId`, `DriverId`, `Ticket` 1:1 | Order — Cascade, Driver — SetNull, Payer — Restrict | `FundingSource` определяет escrow/card/driver balance |
| `Ticket` | Обращение | `OrderId`, `ChargeId` (1:1), `CreatedByUserId`, `ResolvedByUserId` | Order/Charge — SetNull, CreatedBy — Restrict, ResolvedBy — SetNull | Уникальный тикет на одно удержание |
| `TicketMessage` | Сообщение тикета | `TicketId`, `AuthorUserId` | Ticket — Cascade, Author — Restrict | — |
| `PayoutRequest` | Заявка на выплату | `DriverId → drivers` | Driver — Restrict | Статусы Pending/Paid/Failed; банк-провайдер ID |
| `LedgerAccount` | Счёт ledger | `DriverId` (для driver-счетов), `Entries` | Driver — Restrict | Уникальный `Code` |
| `LedgerTransaction` | Транзакция ledger | `Entries` | — | Уникальный `IdempotencyKey` при заполнении |
| `LedgerEntry` | Проводка | `TransactionId`, `AccountId`; `OrderId` — логическая ссылка | Transaction — Cascade, Account — Restrict | Debit/Credit, деньги decimal(12,2) |
| `SystemSetting` | Настройка | — | — | 28 ключей, значения строками |
| `SettingChange` | Аудит настроек | — | — | `ChangedByUserId` не FK |

### 7.3. Все enum-домены (15)

| Enum | Значения / смысл |
|---|---|
| `OrderStatus` | `AwaitingPayment`, `Searching`, `Accepted`, `DriverEnRoute`, `Arrived`, `InProgress`, `Completed`, `Cancelled` |
| `OfferStatus` | `Pending`, `Accepted`, `Declined`, `Expired`, `Revoked`, `DriverCancelled` |
| `PaymentPurpose` | `Order`, `Boost`, `WaitFee`, `Tip` |
| `PaymentStatus` | `Pending`, `Authorized`, `Captured`, `PartiallyCaptured`, `Voided`, `PartiallyRefunded`, `Refunded`, `Failed` |
| `ChargeType` | `CustomerWaitFee`, `CustomerLateCancelFee`, `CustomerServiceCharge`, `DriverLateCancelFine`, `DriverNoShowFine`, `DriverAbortFine` |
| `ChargePayer` | `Customer`, `Driver` |
| `ChargeFundingSource` | `Escrow`, `Card`, `DriverBalance` |
| `ChargeStatus` | `Frozen`, `Disputed`, `Finalized`, `Refunded` |
| `TicketType` | `FineAppeal`, `WaitFeeAppeal`, `LateCancelAppeal`, `ServiceAppeal`, `PaymentIssue`, `PayoutIssue`, `Other` |
| `TicketStatus` | `Open`, `InReview`, `WaitingInfo`, `Resolved`, `Closed` |
| `PayoutMethod` | `Sbp`, `Card` |
| `PayoutStatus` | `Pending`, `Paid`, `Failed` |
| `DistanceMethod` | `Haversine`, `Equirectangular`, `Manhattan`, `Euclidean` |
| `DriverPositionSource` | `Browser`, `Simulator` |
| `ReceiptKind` | `Sale`, `Refund` |

### 7.4. Статические правила, константы и value-типы (9 файлов)

| Тип | Роль | Ключевые зависимости |
|---|---|---|
| `FinancialRules` | Деньги: округление, ожидание, доля поездки, сервисный сбор, платная отмена, максимум надбавки, ETA | Только BCL |
| `FareCalculator` | Базовая цена + ставка за километр | Только BCL |
| `LedgerAccountCodes` | Коды `bank_clearing`, `escrow`, `charge_clearing`, `org_revenue`, `payout_clearing`, `psp_fee`; `driver:{id}` | Только BCL |
| `SettingsKeys` | 28 ключей настроек | Только BCL |
| `SettingsDefaults` | 27 значений по умолчанию; граница города дополнительно читается из embedded JSON | Данные для сида |
| `OrderStatusRules` | Активные/клиентские статусы заказа | `OrderStatus` |
| `RussianPlate` | Нормализация и валидация госномеров | BCL regex |
| `LadaModels` | Каталог моделей LADA | Только BCL |
| `GeoPoint` | Валидированная WGS84-точка | Только BCL |

Дополнительно:

- `RoleNames`: `Admin`, `Support`, `Driver`, `Customer` (`TaxiPark.Core/Security`).
- `IDistanceCalculator` и `IRoadRoutingService` в `TaxiPark.Core/Abstractions`; результат маршрута — `RoadRouteResult`, `RoadRouteTableEntry`.
- `SettingsService` читает настройки через `SettingsKeys` и отдаёт снимки `OrderPolicySnapshot` и `FinePolicySnapshot`.

### 7.5. Основные таблицы PostgreSQL

- 21 доменная таблица (`orders`, `payments`, `receipts`, `provider_events`, `driver_offers`, `ledger_*` и т.д.).
- 7 таблиц Identity: `asp_net_users`, `asp_net_roles`, `asp_net_user_roles`, `asp_net_user_claims`, `asp_net_user_logins`, `asp_net_user_tokens`, `asp_net_role_claims`.
- Служебная `__EFMigrationsHistory`.
- SQL-view `driver_statistics` создан миграцией, но сервисы его не читают: `DriverRatingService` считает статистику обычными запросами.

Ключевые ограничения и индексы:

- Check-ограничения: статус заказа, координаты, цены, рейтинг 1–5, годы автомобиля, суммы тарифа.
- Уникальные: госномер, имя тарифа, `drivers.user_id`, текущий `car_id`, `orders` активного клиента/водителя, Pending-оффер на заказ/водителя, тикет на `charge_id`, `ledger_transactions.idempotency_key`, код ledger-счёта.
- **Не являются FK:** `receipt.payment_id`, `receipt.refund_id`, `receipt.customer_user_id`, `provider_events.payment_provider_id`, `ledger_entries.order_id`, `system_settings.updated_by_user_id`, `setting_changes.changed_by_user_id`. Ссылки существуют только на уровне приложения.

### 7.6. Identity и пользовательская зависимость

`ApplicationUser` (Infrastructure) наследует `IdentityUser<Guid>`, хранится в `asp_net_users` и добавляет:

- `FullName`;
- `CreatedAtUtc`;
- `BankCardToken`;
- `BankCardMask`.

На него ссылаются `drivers.user_id`, `orders.customer_user_id`, `payments.customer_user_id`, `refunds.customer_user_id`, `charges.payer_user_id`, `tickets.created_by_user_id/resolved_by_user_id`, `ticket_messages.author_user_id`, `order_status_history.changed_by_user_id`.

`Payment.CardToken` дублирует банковский токен; `BankGateway`/`PaymentService` сохраняют его в пользователя. Карта принадлежит банку, а Web хранит только токен и маску.

### 7.7. Состояния заказа и платежа

#### Заказ

```mermaid
stateDiagram-v2
    [*] --> AwaitingPayment
    AwaitingPayment --> Searching: авторизация платежа
    AwaitingPayment --> Cancelled: таймаут оплаты / отмена клиентом
    Searching --> Accepted: оффер принят
    Searching --> Cancelled: нет водителя / отмена
    Accepted --> DriverEnRoute
    DriverEnRoute --> Arrived
    Arrived --> InProgress
    InProgress --> Completed
    Accepted --> Cancelled: отмена
    DriverEnRoute --> Cancelled: отмена
    Arrived --> Cancelled: отмена / неявка клиента
    InProgress --> Cancelled: прерывание поездки
```

- `OrderService.CancelByDriverAsync` до прибытия может вернуть заказ в `Searching` и помечать оффер `DriverCancelled`, то есть это не всегда финальная отмена заказа.
- Принятие оффера выполняется в транзакции; уникальные фильтры не дают двум водителям принять один заказ.
- Переходы статусов реализованы в сервисах, а не в доменных методах `Order`; в БД есть только check-ограничение на допустимые значения.

#### Платёж Web

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Authorized: 3DS + вебхук/Return
    Pending --> Captured: прямое списание
    Pending --> Voided: заказ не применён / отмена
    Pending --> Failed: ошибка банка
    Authorized --> Captured: полный захват
    Authorized --> PartiallyCaptured: частичный захват
    Authorized --> Voided: отмена/освобождение
    PartiallyCaptured --> PartiallyRefunded: возврат части
    Captured --> PartiallyRefunded: возврат части
    Captured --> Refunded: полный возврат
    PartiallyRefunded --> Refunded: остаток возврата
    PartiallyCaptured --> Refunded: возврат захваченного
    Voided --> [*]
    Failed --> [*]
```

Фактические ограничения:

- `Authorized` означает наличие банковской авторизации, но не списание.
- `Captured` означает, что банк списал сумму и Web сделал проводку `bank_clearing → escrow`.
- `Voided` не создаёт `Refund`; освобождается холд.
- `PartiallyCaptured` используется для платной отмены/ожидания/части поездки; остаток холда освобождается.
- `ProviderEvent` и `Payment` не связаны FK; идемпотентность опирается на `eventId` и проверку статуса платежа.
- `ProviderEvent.ProcessedAtUtc` заполняется после успешной обработки; при ошибке (кроме гонки `DbUpdateException`) транзакция не сохраняет событие.

#### Банковский платёж

```text
Pending → Requires3DS → Authorized → Captured / PartiallyCaptured / Voided
```

- Старый статус `Paid` в SQLite-БД банка при старте переводится в `Captured`.
- Банк не использует `PaymentStatus` Web; это отдельный строковый контракт.
- Банковские статусы `Authorized`/`Captured`/`PartiallyCaptured`/`Voided` приходят в Web через JSON или проверяются по API.

### 7.8. Ledger: счета и денежные потоки

| Счёт | Назначение |
|---|---|
| `bank_clearing` | Банковский клиринг |
| `escrow` | Захваченные средства клиента до расчёта |
| `charge_clearing` | Замороженные удержания/штрафы |
| `org_revenue` | Выручка организации |
| `payout_clearing` | Выплаты в обработке |
| `psp_fee` | Комиссия эквайринга |
| `driver:{driverId}` | Рабочий баланс водителя |

Основные проводки:

| Событие | Дебет | Кредит | Примечание |
|---|---|---|---|
| Авторизация | — | — | Проводки нет, деньги не списаны |
| Захват заказа | `bank_clearing` | `escrow` | Идемпотентность `payment:{id}:capture` |
| Завершение заказа | `escrow` | `driver:{id}`, `org_revenue`, `psp_fee` | Доли из снимка заказа |
| Платная отмена/ожидание из escrow | `escrow` | `charge_clearing` | После частичного захвата |
| Удержание с карты (чаевые/ожидание) | `bank_clearing` | `charge_clearing` | Через `PaymentService.ChargeCardAsync` |
| Финализация удержания | `charge_clearing` | `driver:{id}`, `org_revenue` | `ChargeService.FinalizeChargeAsync` |
| Штраф водителя | `driver:{id}` | `charge_clearing` | Заморозка/финализация |
| Возврат клиенту | источник возврата | `bank_clearing` | `PaymentService.RefundToCardAsync` |
| Резерв выплаты | `driver:{id}` | `payout_clearing` | `PayoutService.RequestAsync` |
| Успешная выплата | `payout_clearing` | `bank_clearing` | Банк зачисляет счёт по email |
| Ошибка выплаты | `payout_clearing` | `driver:{id}` | Резерв возвращается |

`LedgerService.PostAsync` проверяет сбалансированность, сохраняет `LedgerTransaction` и `LedgerEntry`; уникальный `IdempotencyKey` защищает от повторной проводки. При удалении `LedgerTransaction` строки удаляются каскадно; удаление счёта запрещено, пока есть строки.

### 7.9. Банковский ограниченный контекст

Банк — отдельное приложение и отдельная модель:

- сущности: `BankUser`, `BankAccount`, `BankCard`, `BankPayment`, `BankTransaction`, `BankPayout`;
- инфраструктура: `BankDbContext`, `BankStore`, `BankSeeder`, `BankSchemaUpgrader`;
- страницы: `IndexModel`, `CardModel`, `HistoryModel`, `LoginModel`, `LogoutModel`;
- API: `/api/payments`, `/api/payments/{id}`, `/api/payments/{id}/capture`, `/api/payments/{id}/void`, `/api/charges`, `/api/refunds`, `/api/payouts`, `/api/payouts/{id}`;
- UI: `/pay/{id}`, `/pay/{id}/3ds`, cookie-аутентификация;
- БД: SQLite `bank-state.db`; при старте — `EnsureCreated`/проверка таблицы `BankUsers`, `BankSchemaUpgrader.Ensure`, `BankSeeder.Seed`.

Зависимости внутри Bank:

```text
Program (endpoints, middleware, cookie auth, HttpClient)
   ├── BankStore ── IDbContextFactory<BankDbContext> ── BankDbContext ── SQLite
   ├── Razor Pages (Index/Card/History/Login/Logout) ── BankStore
   ├── BankSchemaUpgrader ── BankDbContext
   └── BankSeeder ── BankDbContext
```

`BankStore` — единственная точка доступа к банковской БД. Он создаёт отдельный `BankDbContext` на операцию; `Program` и Razor Pages не работают с `BankDbContext` напрямую. Это хорошая граница внутри самого банка, хотя `Program` содержит значительную часть бизнес-логики платёжных сценариев.

#### Сущности банка (6)

| Сущность | Назначение | Связи | Особенности |
|---|---|---|---|
| `BankUser` | Пользователь интернет-банка | `Account` 1:1 | Email уникален; пароль хранится хешем |
| `BankAccount` | Счёт | `BankUserId`, `Cards`, `Transactions` | Уникальный номер; баланс decimal |
| `BankCard` | Карта | `AccountId → BankAccount` | PK — токен; хеш номера уникален; маска/срок/владелец |
| `BankPayment` | Платёж в банке | Логически связан с `OrderId` Web | Статусы `Pending`, `Requires3DS`, `Authorized`, `Captured`, `PartiallyCaptured`, `Voided`; legacy `Paid` |
| `BankTransaction` | Операция по счёту | `AccountId` | Тип, направление, сумма, остаток, reference, card token |
| `BankPayout` | Выплата | `DriverId`, `BankAccountId`, `DriverEmail` | Статус `Paid`; method/destination сохраняются |

Вспомогательные классы: `BankCardHelper` (нормализация/хеш номера), `BankDisplay` (человекочитаемые типы операций), `BankOperationException`.

#### `BankStore` — операции

| Группа | Методы | Зависимость |
|---|---|---|
| Чтение | `FindPayment`, `FindPayout`, `GetUserByEmail`, `GetUserById`, `GetAccountForUser`, `GetAccountById`, `GetOtherAccounts`, `GetOperations`, `FindOperationByReference` | `IDbContextFactory<BankDbContext>` |
| Платежи | `AddPayment`, `Start3ds`, `AuthorizePayment`, `CapturePayment`, `VoidPayment` | тот же factory; каждый вызов создаёт контекст |
| Карта/операции | `AddCharge`, `AddRefund`, `Deposit`, `Withdraw`, `Transfer` | тот же factory |
| Выплаты | `AddPayout` | тот же factory; читает пользователя по email и зачисляет на его счёт |

#### Razor Pages банка

| PageModel | Зависимость | Назначение |
|---|---|---|
| `IndexModel` | `BankStore` | Главная, баланс, история, пополнение/списание/перевод |
| `CardModel` | `BankStore` | Информация о карте |
| `HistoryModel` | `BankStore` | Полная история операций |
| `LoginModel` | `BankStore` | Вход в интернет-банк |
| `LogoutModel` | — | Выход |

### 7.10. Что важно для целостности

1. **Нет FK для части логических связей** (`Receipt`, `ProviderEvent`, `LedgerEntry.OrderId`). Возможны «висячие» ссылки и усложнённые join-запросы.
2. **Модель «текущего автомобиля» двойная:** `Driver.CarId` (текущий) и `Car.DriverId` (владелец) оба необязательны. Это два источника истины; возможны расхождения после смены автомобиля.
3. **Статусы и переходы Payment/Order/Offer** не описаны доменными методами; большая часть правил находится в сервисах. Это повышает риск обхода инвариантов новым кодом.
4. **Нет явных констрейнтов на состояние `Payment`** в БД; строковые статусы конвертируются EF, но check-ограничение отсутствует.
5. **Банк и Web хранят разные проекции одного платежа**. Согласованность — eventual consistency; распределённой транзакции нет. Идемпотентность защищает от дублей, но не от потери события или падения между вызовами.

### 7.11. Инфраструктурные и вспомогательные классы

| Класс | Проект | Зависимости | Назначение |
|---|---|---|---|
| `ApplicationUser` | Infrastructure | `IdentityUser<Guid>` | Пользователь Identity; ФИО, телефон, карта-токен/маска |
| `AppDbContext` | Infrastructure | `IdentityDbContext`, все доменные типы | 21 доменный `DbSet`, 7 таблиц Identity, конфигурация FK/индексов |
| `DbInitializer` | Infrastructure | `AppDbContext`, `RoleManager`, `UserManager`, `SettingsDefaults`, `RoleNames`, embedded `volsk-boundary.json` | Идемпотентный сид ролей, пользователей, машин, тарифов, водителей, настроек, ledger-счетов и границы города |
| `DesignTimeDbContextFactory` | Infrastructure | `ConnectionStrings__DefaultConnection`, Npgsql | Создание контекста для `dotnet ef` |
| `DistanceCalculator` | Distance | Core `GeoPoint`, `DistanceMethod`, `IDistanceCalculator` | 4 метода расстояния и трек |
| `RoleNames` | Core/Security | — | `Admin`, `Support`, `Driver`, `Customer` |
| `IDistanceCalculator` | Core/Abstractions | Core | Контракт расчёта расстояний |
| `IRoadRoutingService` | Core/Abstractions | Core | Контракт route/table; реализуется OSRM-сервисом Web |
| `RoadRouteResult`, `RoadRouteTableEntry` | Core/Abstractions | Core | Результаты маршрутизации и fallback-признак |

`DbInitializer` создаёт демо-аккаунты `admin@`, `support@`, `customer@`, `driver1@`, `driver2@`; пароль берётся из `Seed__DemoPassword` или равен `TaxiPark2026!`. Это одновременно удобный сид и эксплуатационный риск при production-развёртывании.

---

## 8. Frontend: Razor, JavaScript, SignalR

### 8.1. Layouts и общие partial

| Файл | Использование | Зависимости |
|---|---|---|
| `_ViewStart.cshtml` | Все страницы по умолчанию | Назначает `_Layout` |
| `_ViewImports.cshtml` | Все Razor-страницы | Таг-хелперы, namespace проекта |
| `_Layout.cshtml` | Базовый layout | jQuery, Bootstrap, Leaflet, SignalR, `site.js`, `customer-app.js`, `client-validation.js` |
| `_MapLayout.cshtml` | `Customer/Create`, `Customer/Index`, `Driver/ActiveOrder` | jQuery, Bootstrap, Leaflet, SignalR, `site.js`, `customer-app.js` |
| `_ValidationScriptsPartial.cshtml` | Account Login/Register, Ticket/Create | jQuery Validation, Unobtrusive |
| `_DriverGeoOverlay.cshtml` | Driver/Index, Driver/ActiveOrder | UI-предупреждение о геолокации; ожидает `window.driverGeoConfig` |
| `_ActiveOrderSheet.cshtml` | Customer/Index | Принимает `CustomerDashboardViewModel`; таймеры и активные действия |
| `_ActiveOrderCard.cshtml` | Driver/Index | Принимает `Order`; карточка и ссылки водителя |
| `_MapPicker.cshtml` | **Не используется** | Нет найденных подключений в представлениях |

### 8.2. Все Razor-представления (31)

| Представление | Модель | Контроллер/действия | Скрипты и внешние связи |
|---|---|---|---|
| `Account/AccessDenied` | — | AccountController.AccessDenied | — |
| `Account/Login` | `LoginViewModel` | AccountController.Login | jQuery Validation, `password-toggle.js` |
| `Account/Register` | `RegisterViewModel` | AccountController.Register | jQuery Validation, `register.js`, `password-toggle.js` |
| `Admin/Index` | — | AdminController.Index | — |
| `Admin/Orders` | `List<Order>` | AdminController.Orders | — |
| `Admin/Settings` | `AdminSettingsViewModel` | AdminController.Settings/SaveSettings | `data-client-validate` |
| `Admin/Tariffs` | `List<Tariff>` | AdminController.Tariffs/SaveTariff | — |
| `Admin/TestPanel` | `TestPanelViewModel` | AdminController.TestPanel/Calculate/StartSimulation/StopSimulation | `test-panel-map.js`, SignalR |
| `Customer/_ActiveOrderSheet` | `CustomerDashboardViewModel` | подключается из `Customer/Index` | Таймеры `customer-app.js`, ссылки на `Customer/ActiveSheet` |
| `Customer/Create` | `CreateOrderViewModel` | CustomerController.Create | `customer-order-create.js`, Leaflet, `/api/customer/*` |
| `Customer/Details` | `Order` | CustomerController.Details/Pay/Boost/UpdateComment/Cancel/Tip/Rate | `customer-map.js`, SignalR, Leaflet |
| `Customer/History` | `CustomerHistoryViewModel` | CustomerController.History/Rate | `rating-form` в `customer-app.js` |
| `Customer/Index` | `CustomerDashboardViewModel` | CustomerController.Index | `customer-order-map.js`, SignalR, partial `_ActiveOrderSheet` |
| `Driver/_ActiveOrderCard` | `Order` | подключается из `Driver/Index` | Таймеры, ссылки на действия водителя |
| `Driver/ActiveOrder` | `DriverActiveOrderViewModel` | DriverController.ActiveOrder/EnRoute/Arrived/StartTrip/CompleteTrip/CancelOrder | `driver-geo.js`, `driver-active-map.js`, SignalR, Leaflet |
| `Driver/Index` | `DriverDashboardViewModel` | DriverController.Index/AddCar/RemoveCar/SetActiveCar/GoOffline/ToggleOnline/AcceptOffer/DeclineOffer/RequestPayout | `driver-geo.js`, `driver-dashboard.js`, `driver-profile.js`, SignalR, partial `_ActiveOrderCard`, `_DriverGeoOverlay` |
| `Home/Index` | — | HomeController.Index | Контакты из `SettingsService` |
| `Home/Privacy` | — | HomeController.Privacy | — |
| `Shared/_DriverGeoOverlay` | — | Partial | Геолокационный overlay |
| `Shared/Error` | `ErrorViewModel` | HomeController.Error | — |
| `Shared/_Layout` | — | Layout | Глобальные скрипты, навигация |
| `Shared/_MapLayout` | — | Layout | Глобальные скрипты, без `client-validation.js` |
| `Shared/_MapPicker` | — | Partial | **Не используется** |
| `Shared/_ValidationScriptsPartial` | — | Partial | jQuery Validation, Unobtrusive |
| `Support/Details` | `Ticket` | SupportController.Details/AddMessage/Resolve/IssueDriverNoShowFine | Формы тикета; модели Support |
| `Support/Index` | `List<Ticket>` | SupportController.Index | — |
| `Ticket/Create` | `TicketCreateViewModel` | TicketController.Create | jQuery Validation |
| `Ticket/Details` | `Ticket` | TicketController.Details/AddMessage | Формы сообщений |
| `Ticket/Index` | `List<Ticket>` | TicketController.Index | — |
| `_ViewImports` | — | — | Импорт tag-хелперов/namespace |
| `_ViewStart` | — | — | Назначает layout |

### 8.3. Все JS-модули (14)

| Модуль | Подключение | Внешние вызовы | Зависимости/особенности |
|---|---|---|---|
| `site.js` | оба layout | — | Общий небольшой модуль |
| `customer-app.js` | оба layout | — | Рейтинги, таймеры поиска/ожидания, автоперезагрузка; экспортирует `window.customerApp.initTimers` |
| `client-validation.js` | только `_Layout` | — | Валидация форм `data-client-validate`; ключевые точки — ставки, модели LADA, JSON |
| `password-toggle.js` | Account Login/Register | — | Показ/скрытие паролей |
| `register.js` | Account Register | — | Индикатор пароля, маска телефона |
| `customer-map.js` | Customer/Details | SignalR `/hubs/tracking`; `SubscribeToOrder`; `DriverPositionUpdated`, `OrderChanged` | Читает `window.customerMap` |
| `customer-order-map.js` | Customer/Index | SignalR; `DriverPositionUpdated`, `OrderStatusEvent`, `OrderChanged`; `fetch('/Customer/ActiveSheet')` | Читает `window.customerOrderMap`, использует `customerApp.initTimers`, очередь тостов |
| `customer-order-create.js` | Customer/Create | `/api/customer/orders/preview` | Leaflet, draggable sheet, карта, валидация preview |
| `driver-geo.js` | Driver/Index, Driver/ActiveOrder | `/api/tracking/positions`, `goOfflineUrl` | Геолокация, `window.driverGeoConfig`, событие `driver-position` |
| `driver-dashboard.js` | Driver/Index | SignalR `OfferChanged`, `OrderChanged` | Таймеры, автоперезагрузка |
| `driver-active-map.js` | Driver/ActiveOrder | SignalR `OrderChanged`; `/api/tracking/orders/{id}/route-to-pickup` | Читает `window.driverActiveOrderMap`, событие `driver-position` |
| `driver-profile.js` | Driver/Index | — | Нормализация госномера |
| `test-panel-map.js` | Admin/TestPanel | SignalR `DriverPositionUpdated` | Читает `window.testPanelPositions` |
| `map-picker.js` | **Не используется** | — | Дубль механизма выбора точек; не подключён ни к одному view |

### 8.4. Карта SignalR

```mermaid
flowchart LR
    Hub["TrackingHub<br/>/hubs/tracking"]
    Staff["Группа staff"]
    DriverGroup["Группа driver-{driverId}"]
    OrderGroup["Группа order-{orderId}"]

    Tracking["TrackingService"] -->|"DriverPositionUpdated"| Staff
    Tracking -->|"DriverPositionUpdated"| OrderGroup
    Dispatch["DispatchService"] -->|"OfferChanged"| DriverGroup
    Dispatch -->|"OrderStatusEvent"| OrderGroup
    Dispatch -->|"OrderChanged"| OrderGroup
    Dispatch -->|"OrderChanged"| Staff
    Dispatch -->|"OrderChanged"| DriverGroup
    Order["OrderService"] -->|"OrderChanged"| OrderGroup
    Order -->|"OrderChanged"| Staff
    Order -->|"OrderChanged"| DriverGroup
    Hub -->|"OnConnectedAsync"| Staff
    Hub -->|"role Driver"| DriverGroup
    Hub -->|"SubscribeToOrder проверяет owner/staff"| OrderGroup
```

| Событие | Кому | Кто отправляет | Кто слушает |
|---|---|---|---|
| `DriverPositionUpdated` | staff, группа заказа | `TrackingService` | `customer-map.js`, `customer-order-map.js`, `test-panel-map.js` |
| `OfferChanged` | группа водителя | `DispatchService` | `driver-dashboard.js` |
| `OrderStatusEvent` | группа заказа | `DispatchService` | `customer-order-map.js` |
| `OrderChanged` | группа заказа, staff, группа назначенного водителя | `OrderService`, `DispatchService` | `customer-map.js`, `customer-order-map.js`, `driver-active-map.js`, `driver-dashboard.js` |
| `SubscribeToOrder` / `Unsubscribe` | один клиент | JS-клиенты | `TrackingHub` |

Особенности:

- `TrackingHub` требует авторизацию (`[Authorize]`).
- Клиент заказа может подписаться только на свой заказ; staff может на любой.
- Водитель попадает в `driver-{driverId}` при подключении по `UserId`.
- `OrderChanged` заставляет часть клиентов перезагрузить страницу — это осознанный fallback/простой механизм обновления, но повышает нагрузку.
- `customer-map.js` при недоступности SignalR только пишет в консоль; fallback на периодическое обновление здесь отсутствует.
- `customer-order-map.js` имеет fetch-обновление активной заявки и очередь тостов; это частичный fallback.
- `driver-dashboard.js` дополнительно использует таймеры/перезагрузку.

### 8.5. Зависимости статических библиотек

| Библиотека | Где | Зависимость |
|---|---|---|
| jQuery 3.7.1 | `wwwroot/lib/jquery` | Нужна Bootstrap/Validation и части скриптов |
| Bootstrap 5.3.3 | `wwwroot/lib/bootstrap` | UI, collapse/tab/modal |
| Leaflet 1.9.4 | `wwwroot/lib/leaflet` | Карты |
| SignalR JS | `wwwroot/lib/signalr` | Hub-клиенты |
| jQuery Validation + Unobtrusive | `wwwroot/lib/jquery-validation*` | Валидация Account и Ticket/Create |
| OSM tiles | внешний URL | Подложка карт |

Сборщика JS/CSS и npm-пакета для фронтенда нет: ассеты лежат локально в `wwwroot`. Это уменьшает зависимость от CDN, но не даёт версионирования/минификации JS-модулей приложения.

---

## 9. Runtime-сценарии

### 9.1. Создание заказа → 3DS/авторизация → поиск → поездка → захват → расчёт

```mermaid
sequenceDiagram
    autonumber
    participant C as Клиент
    participant CC as CustomerController
    participant OS as OrderService
    participant PS as PaymentService
    participant BG as HttpBankGateway
    participant B as TaxiPark.Bank
    participant PB as PaymentsController
    participant DB as PostgreSQL
    participant DBG as DispatchBackgroundService
    participant DS as DispatchService
    participant D as Водитель
    participant DR as DriverController
    participant L as LedgerService
    participant H as TrackingHub

    C->>CC: POST /Customer/Create
    CC->>OS: CreateOrderAsync(command)
    OS->>DB: Order AwaitingPayment + снимок условий
    CC->>PS: CreateCheckoutAsync(order, TotalPrice)
    PS->>BG: CreatePaymentAsync
    BG->>B: POST /api/payments
    B-->>BG: paymentId, payUrl
    BG-->>PS: BankPaymentInfo
    PS->>DB: Payment Pending
    PS-->>CC: CheckoutInfo
    CC-->>C: redirect /pay/{id}

    C->>B: ввод карты
    B-->>C: 3DS
    C->>B: подтверждение
    B->>PB: POST /Payments/Webhook (eventId, Authorized)
    PB->>PS: CompletePaymentByProviderIdAsync
    PS->>BG: GetPaymentAsync
    BG->>B: GET /api/payments/{id}
    B-->>BG: Authorized + card token
    PS->>DB: Payment Authorized, Order Searching
    PB->>DB: provider_events
    B-->>C: redirect /Payments/Return

    C->>PB: GET /Payments/Return
    alt локальный Payment ещё Pending
        PB->>PS: CompletePaymentAsync
    end

    DBG->>DS: RunCycleAsync()
    DS->>DB: Searching, нет Pending-оффера
    DS->>DS: выбор водителя и создание DriverOffer
    DS->>H: OfferChanged / OrderStatusEvent
    H-->>D: оффер
    D->>DR: AcceptOffer
    DR->>DS: AcceptOfferAsync
    DS->>DB: transaction: Order Accepted, прочие офферы Revoked
    DS->>H: OfferChanged / OrderChanged

    D->>DR: CompleteTrip
    DR->>OS: CompleteTripAsync
    OS->>OS: FinalPrice = TotalPrice, Status = Completed
    OS->>PS: CaptureOrderPaymentsAsync
    PS->>BG: CapturePaymentAsync
    BG->>B: POST /api/payments/{id}/capture
    B-->>BG: Captured
    PS->>L: bank_clearing → escrow
    PS->>DB: Payment Captured + Receipt
    OS->>L: escrow → driver + org_revenue + psp_fee
    OS->>DB: Order Completed
    OS->>H: OrderChanged
```

Ключевые детали:

- `OrderService.CreateOrderAsync` создаёт заказ в `AwaitingPayment` и не создаёт платёж. Платёж создаёт `CustomerController` через `PaymentService.CreateCheckoutAsync`.
- `CreateCheckoutAsync` создаёт локальный `Payment` в `Pending`, затем вызывает банк. Если создание в банке упало, локальный платёж помечается `Failed`.
- 3DS выполняет банк. После него банк отправляет вебхук; если вебхук не дошёл, `PaymentsController.Return` может догнать локальный статус, но только если платёж ещё `Pending`.
- `PaymentService.CompletePaymentAsync` не создаёт ledger-проводку при авторизации; он только меняет статус платежа и запускает поиск.
- `Authorized` — это статус Web, а не факт списания.
- `OrderService.CompleteTripAsync` выставляет `Completed` до вызова `CaptureOrderPaymentsAsync`; `PaymentService` внутри вызывает `SaveChangesAsync`, поэтому при последующей ошибке settlement возможна частично сохранённая картина: заказ/платёж уже завершены, а распределение escrow ещё не записано.
- Захват делает `PaymentService`; расчёт по заказу — `OrderService.SettleCompletedOrderAsync`. Это две отдельные проводки и два участка сохранения.
- При ошибке захвата банк может не списать, а заказ останется в промежуточном состоянии; отдельного retry/outbox для capture нет.
- После завершения поездки `OrderService` отправляет `OrderChanged` в группу заказа, staff и группу водителя.

### 9.2. Диспетчеризация, офферы, таймауты, автоотмена

`DispatchBackgroundService` каждую секунду создаёт scope и вызывает `DispatchService.RunCycleAsync()`.

```mermaid
sequenceDiagram
    autonumber
    participant DBG as DispatchBackgroundService
    participant DS as DispatchService
    participant DB as PostgreSQL
    participant OS as OrderService
    participant CS as ChargeService
    participant H as TrackingHub
    participant DR as DriverController
    participant D as Водитель

    DBG->>DS: RunCycleAsync()
    DS->>DB: ExpireOffers(now)
    DS->>OS: CancelByCustomerAsync для просроченных платежей
    DS->>OS: CancelNoDriverAsync для просроченного поиска
    DS->>OS: CancelCustomerNoShowAsync для Arrived с истёкшим ожиданием
    DS->>CS: FinalizeDueChargesAsync(now)
    DS->>DB: Searching-заказы без Pending-оффера
    DS->>DS: TryCreateOfferAsync: позиции, город, дистанция
    alt кандидаты найдены
        DS->>DB: DriverOffer Pending + ExpiresAtUtc
        DS->>H: OfferChanged / OrderStatusEvent
        H-->>D: оффер
        D->>DR: AcceptOffer
        DR->>DS: AcceptOfferAsync
        DS->>DB: transaction, Order Accepted, другие офферы Revoked
        DS->>H: OfferChanged / OrderChanged
    else кандидатов нет
        DS->>DB: WaitForDriverUntilUtc
        DS->>H: OrderChanged
    end
```

Логика `TryCreateOfferAsync`:

- берёт только `IsOnline && IsActive` и водителей с активным автомобилем;
- исключает водителей, уже занятых активным заказом;
- исключает водителей с Pending-оффером;
- исключает водителей, которым уже предлагали этот заказ в текущем `OfferRound`;
- требует свежую позицию не старше `OfferPositionMaxAgeSeconds`;
- проверяет позицию внутри границы Вольска;
- строит матрицу расстояний через `IRoadRoutingService.GetTableAsync` и выбирает ближайшего;
- создаёт один Pending-оффер (это дополнительно защищено уникальными фильтрами БД).

Таймауты и параметры:

| Параметр | По умолчанию | Кто читает | Эффект |
|---|---:|---|---|
| `OfferSeconds` | 60 | `DispatchService` | Срок ответа на оффер; при истечении — `Expired` |
| `OfferPositionMaxAgeSeconds` | 60 | `DispatchService` | Старость GPS-позиции для кандидата |
| `NoDriverWaitMinutes` | 5 | `DispatchService` | `WaitForDriverUntilUtc`, если кандидатов нет |
| `AutoCancelMinutes` | 15 | `OrderService`/`DispatchService` | Дедлайн поиска |
| `PaymentTimeoutMinutes` | 15 | `OrderService` | Дедлайн оплаты |
| `FreezeHours` | 12 | `ChargeService`/`DispatchService` | Заморозка удержаний и штрафов |
| `TicketHours` | 12 | `TicketService` | Окно оспаривания удержания |

Дополнительно:

- `DispatchService.ExpireOffersAsync` рассылает `OfferChanged` водителю и `OrderStatusEvent` в группу заказа.
- `AcceptOfferAsync` выполняет транзакцию с проверкой Pending/срок/онлайн/активности/отсутствия активного заказа.
- `CancelExpiredPaymentsAsync` вызывает `OrderService.CancelByCustomerAsync`; для `AwaitingPayment` это освобождает холд через `PaymentService.VoidOrderPaymentsAsync`.
- `CancelExpiredSearchAsync` вызывает `OrderService.CancelNoDriverAsync`; освобождение холда идёт через `VoidOrderPaymentsAsync`.
- `CancelCustomerNoShowsAsync` при истечении `WaitPaidUntilUtc` вызывает `OrderService.CancelCustomerNoShowAsync`; при наличии платного ожидания — частичный захват и удержание, иначе — void.
- `FinalizeDueChargesAsync` финализирует замороженные удержания после `FreezeUntilUtc`.

### 9.3. Ожидание, отмена, чаевые, штрафы

| Событие/условие | Что с платежом заказа | Удержание/списание | Ledger | Банк |
|---|---|---|---|---|
| Отмена до оплаты (`AwaitingPayment`) | Pending/Authorized отменяется через void | Нет | Нет | `VoidPayment` / прекращение checkout |
| Отмена в поиске | Authorized / Pending отменяется через void | Нет | Нет | `VoidPayment` |
| Отмена клиентом `Accepted`/`DriverEnRoute` | Если путь > порога — частичный захват `lateFee`; иначе void | `CustomerLateCancelFee` из escrow, доля водителя из снимка заказа | `charge_clearing`; «escrow → charge_clearing» | Capture/Void |
| Отмена клиентом `Arrived` | Частичный захват `waitFee`; иначе void | `CustomerWaitFee` из escrow, доля 100% водителю | `charge_clearing`; escrow → charge_clearing | Capture/Void |
| Клиент не вышел (no-show) | То же, что `Arrived`; при `waitFee=0` — void | `CustomerWaitFee`, 100% водителю | То же | Capture/Void |
| Отмена клиентом `InProgress` | Частичный захват стоимости фактической поездки | `CustomerServiceCharge`, доля из снимка заказа | escrow → driver/org_revenue | Capture/Void |
| Начало поездки после платного ожидания | Платёж заказа не захватывается | `CustomerWaitFee` с карты, 100% водителю | bank_clearing → charge_clearing | Прямое списание |
| Чаевые после `Completed` | Платёж заказа уже `Captured` | `PaymentPurpose.Tip` с карты, 100% водителю | bank_clearing → driver | Прямое списание |
| Отмена водителем до прибытия | Заказ возвращается в `Searching`, холд клиента сохраняется | Штраф водителю `DriverLateCancelFine` | driver → charge_clearing | — |
| Отмена водителем после прибытия/старта | Void клиентского платежа | Штраф `DriverLateCancelFine` или `DriverAbortFine` | driver → charge_clearing | VoidPayment |
| Спор по удержанию | Возврат по решению поддержки | `ChargeService.RefundChargeAsync`: возврат на карту и распределение по `Payment` | Источник → bank_clearing | RefundCard |
| Штраф водителя | Не влияет на платёж клиента | `Charge` с `FundingSource=DriverBalance` | driver → charge_clearing | — |

Дополнительно:

- `StartTripAsync` считает `waitFee` и создаёт платёж `PaymentPurpose.WaitFee` через `ChargeService.CreateCustomerChargeFromCardAsync`; это прямое списание, а не захват авторизации заказа.
- `AddTipAsync` создаёт `PaymentPurpose.Tip` через `PaymentService.ChargeCardAsync` и сразу начисляет сумму водителю; отдельного `Charge` для чаевых нет.
- `OrderService.CancelByCustomerAsync` для `InProgress` вызывает `CaptureOrderPaymentsAsync(service)` и затем `CreateServiceChargeAsync`.
- При отмене клиентом после принятия и положительном `lateFee` удержание создаётся из escrow, а остаток холда освобождается.
- До истечения `FreezeUntilUtc` удержание/штраф остаётся `Frozen`; по истечении фоновый `FinalizeDueChargesAsync` переводит его в `Finalized` (если нет тикета/спора).
- Оспаривание через тикет переводит `Frozen`/`Disputed` в `Disputed`, а `ResolveAsync` либо возвращает удержание (`RefundChargeAsync`), либо финализирует.
- `ChargeService.RefundChargeAsync` для клиентского удержания возвращает деньги на карту и при необходимости вызывает `AllocateRefundAsync`/`AllocatePaymentRefundAsync`; для escrow-удержания это может уменьшить распределённый возврат по уже частично захваченному платежу.
- Нет автоматического возврата всей суммы заказа из escrow: полный сценарий отмены до захвата — это `Void`, а не `Refund`.

### 9.4. Карта, GPS, OSRM, Nominatim

```mermaid
flowchart LR
    DriverBrowser["Браузер водителя"]
    CustomerBrowser["Браузер клиента"]
    TrackingController["TrackingController"]
    TrackingService["TrackingService"]
    Hub["TrackingHub"]
    Preview["OrderPreviewService"]
    Order["OrderService"]
    Dispatch["DispatchService"]
    Routing["IRoadRoutingService<br/>OsrmRoadRoutingService"]
    Distance["IDistanceCalculator<br/>Haversine fallback"]
    Geocoding["GeocodingService"]
    City["CityService"]
    OSRM["OSRM"]
    Nominatim["Nominatim"]
    DB[("PostgreSQL")]

    DriverBrowser -->|"GPS: POST /api/tracking/positions"| TrackingController
    TrackingController --> TrackingService
    TrackingService --> DB
    TrackingService -->|"DriverPositionUpdated"| Hub
    CustomerBrowser -->|"preview / geocode / reverse"| Preview
    CustomerBrowser -->|"Leaflet tiles"| OSM["OSM tiles"]
    Preview --> Routing
    Preview --> Distance
    Preview --> City
    Order --> Routing
    Order --> Distance
    Dispatch --> Routing
    Dispatch --> Distance
    Routing -->|"route/table"| OSRM
    Routing -.->|"при ошибке"| Distance
    Geocoding -->|"search/reverse"| Nominatim
    Geocoding --> City
```

Поток GPS:

1. `driver-geo.js` получает геопозицию браузера и отправляет `POST /api/tracking/positions`.
2. `TrackingController.AddPosition` проверяет роль водителя и вызывает `TrackingService.AddPositionAsync`.
3. `TrackingService` сохраняет `DriverPosition`, где `Source=Browser`, и отправляет `DriverPositionUpdated` в `staff` и, если есть активный заказ, в `order-{orderId}`.
4. `SimulationService` обходит браузерный GPS, но пишет через тот же `TrackingService`; его позиции имеют `Source=Simulator`.
5. На карте клиента водитель появляется только после подписки на группу заказа по SignalR.

Поток маршрута:

- `OrderPreviewService` считает предпросмотр до создания заказа.
- `OrderService.CreateOrderAsync` сохраняет `RouteGeometryJson` и `RouteSource`.
- `DispatchService` использует матрицу расстояний от OSRM для выбора ближайшего водителя.
- `TrackingController.RouteToPickup` напрямую вызывает `IRoadRoutingService` и отдаёт маршрут водителю.
- `OsrmRoadRoutingService` кэширует результаты в `IMemoryCache`, таймаут — 5 секунд, при ошибке возвращает Haversine-маршрут с `IsFallback=true`.
- `RouteSource` сохраняется как `Osrm` или `HaversineFallback`; fallback виден в UI водителя.

Поток адресов:

- `GeocodingService` использует именованный `HttpClient` Nominatim, кэширует поиск на 5 минут и reverse — на 30 минут.
- Результаты фильтруются по границе Вольска через `CityService`.
- При не-success ответе возвращается пустой результат/null; при сетевом исключении явного catch/фолбэка нет — исключение может дойти до `CustomerApiController` и превратиться в 500.
- Браузерные карты рендерят OSM-тайлы напрямую; при недоступности тайлов Leaflet-карта остаётся без подложки, но остальные API работают.

### 9.5. Уведомления SignalR

```mermaid
sequenceDiagram
    autonumber
    participant S as OrderService / DispatchService / TrackingService
    participant H as TrackingHub
    participant G as Группы staff / driver / order
    participant B as Браузер

    B->>H: connect + JWT/cookie auth
    H->>G: staff / driver-{id}
    B->>H: SubscribeToOrder(orderId)
    H->>G: order-{id} после проверки owner или staff
    S->>H: SendAsync(event)
    H->>G: рассылка
    G-->>B: OrderChanged / OrderStatusEvent / OfferChanged / DriverPositionUpdated
    B-->>B: reload или fetch /Customer/ActiveSheet
```

- `OrderService.NotifyOrderAsync` отправляет `OrderChanged` в группу заказа, staff и группу водителя; payload содержит `orderId`, `status`, `assignedDriverId`, `boostAmount`, `totalPrice`, `statusEvent`, `statusEventDurationMs`.
- `DispatchService` отправляет `OfferChanged` водителю, `OrderStatusEvent` в группу заказа и `OrderChanged` по изменившимся заказам.
- `TrackingService` отправляет `DriverPositionUpdated` staff и группе активного заказа.
- `TrackingHub.OnConnectedAsync` добавляет staff и водителя в соответствующие группы; `SubscribeToOrder` проверяет, что пользователь — клиент заказа или staff.
- Клиенты используют `withAutomaticReconnect()`. Однако подписка на группу заказа выполняется только в `.then` после первичного `start()`; обработчиков `onreconnected`/повторного `SubscribeToOrder` нет. После reconnect подписка на `order-{id}` может быть потеряна до перезагрузки страницы.
- Сигнальные сообщения не являются гарантированной доставкой: нет outbox/очереди; клиенты частично компенсируют это перезагрузкой и fetch-запросами.
- `driver-dashboard.js` при недоступности SignalR продолжает работать на таймерах/перезагрузках; `customer-map.js` полноценного polling-fallback не имеет.

### 9.6. Выплаты водителю

```mermaid
sequenceDiagram
    autonumber
    participant D as Водитель
    participant DC as DriverController
    participant PS as PayoutService
    participant SET as SettingsService
    participant L as LedgerService
    participant DB as PostgreSQL
    participant BG as HttpBankGateway
    participant B as TaxiPark.Bank
    participant BDB as SQLite банка

    D->>DC: POST RequestPayout
    DC->>PS: RequestAsync(userId, amount, method, destination)
    PS->>SET: PayoutMin, PayoutMax, PayoutIntervalMinutes
    PS->>L: GetDriverBalanceAsync
    PS->>DB: PayoutRequest Pending
    PS->>L: driver → payout_clearing
    PS->>BG: PayoutAsync(...)
    BG->>B: POST /api/payouts
    B->>BDB: credit account, BankPayout Paid
    B-->>BG: Paid
    BG-->>PS: BankPayoutInfo
    PS->>L: payout_clearing → bank_clearing
    PS->>DB: PayoutRequest Paid
    alt ошибка банка/ledger
        PS->>DB: PayoutRequest Failed
        PS->>L: payout_clearing → driver
    end
```

- Выплата инициируется только вручную из `DriverController`; фонового расписания автовыплат нет.
- `PayoutService.RequestAsync` проверяет минимум/максимум/интервал, баланс водителя, создаёт `PayoutRequest` и резерв.
- Банк зачисляет сумму на счёт водителя по email; `PayoutMethod` и `Destination` сохраняются, но фактическая банковская логика разных методов (СБП/карта) не реализована — оба варианта приводят к зачислению на счёт.
- Ошибка после успешного банковского зачисления и до локального сохранения может привести к тому, что Web вернёт резерв и пометит `Failed`, хотя банк уже зачислил деньги: распределённой транзакции нет.
- `BankStore.FindOperationByReference` существует, но API/`PayoutService` его не используют; идемпотентность выплат по `reference` не enforced.
- `PayoutService.GetForDriverAsync` используется `DriverController` для истории водителя; `PayoutService.GetAllAsync` не имеет потребителей, административного экрана выплат в зависимостях контроллеров не видно.

---

## 10. Внешние зависимости и конфигурация

### 10.1. Внешние системы

| Система | Тип | Критичность | Таймаут/поведение при сбое |
|---|---|---|---|
| PostgreSQL | основная БД | высокая: без неё приложение не стартует и не работает | Нет фолбэка; ошибки EF/Npgsql |
| `TaxiPark.Bank` | внутренний отдельный сервис | высокая для оплаты, 3DS, возвратов, выплат | Ошибка HTTP -> исключение; платёж/заказ могут остаться в промежуточном состоянии |
| SQLite банка | БД банка | высокая для банка | Локальная БД; при отсутствии файла создаётся/сидируется |
| OSRM public | маршрутизация | средняя | `HttpClient` timeout 5 с; Haversine fallback |
| Nominatim | геокодирование | средняя | HTTP timeout 10 с; non-success -> пустой список/null; сетевые исключения не перехватываются |
| OSM tiles | подложка карты | низкая для API, заметная для UX | Карта без подложки; Leaflet-контролы и данные могут работать |
| CDN Bootstrap (страницы банка) | оформление банка | низкая | Страницы банка теряют часть стилей; функциональность остаётся |
| `router.project-osrm.org` / Nominatim | публичные сервисы | средняя | Зависимость от доступности и лимитов внешнего провайдера |
| Browser geolocation | GPS | высокая для водителя | Требует HTTPS, разрешения; `driver-geo.js` показывает предупреждения |
| Bank webhook | обратный HTTP-вызов | высокая для авторизации без Return | Вебхук отправляется один раз, ошибка проглатывается; fallback — `/Payments/Return` |

### 10.2. Конфигурационные ключи

| Где | Ключ/переменная | Назначение |
|---|---|---|
| Web | `ConnectionStrings__DefaultConnection` | PostgreSQL |
| Web | `Bank__BaseUrl` | URL банка |
| Web | `Bank__ApiKey` | Общий ключ REST API |
| Web | `Bank__WebhookSecret` | Проверка заголовка вебхука |
| Web | `App__PublicBaseUrl` | Публичный URL для Return/Webhook |
| Web | `Routing__BaseUrl`, `Routing__TimeoutSeconds`, `Routing__UserAgent` | OSRM |
| Web | `Geocoding__BaseUrl`, `Geocoding__UserAgent` | Nominatim |
| Web | `ASPNETCORE_ENVIRONMENT` | окружение |
| Bank | `Bank__PublicBaseUrl` | Публичный URL для `payUrl` |
| Bank | `Bank__DataFile` | Путь к SQLite-файлу |
| Bank | `Bank__ApiKey`, `Bank__WebhookSecret` | Должны совпадать с Web |
| Bank | `Seed__DemoPassword` | Пароль демо-пользователей (`TaxiPark2026!` по умолчанию) |
| Web | `Seed__DemoPassword` | Тот же пароль для демо-пользователей основного приложения |
| Оба | `ASPNETCORE_ENVIRONMENT=Production` | HTTPS-cookie политика и окружение |

### 10.3. Замечания по безопасности и надёжности конфигурации

- В `appsettings.json` лежат дефолтные `taxipark-bank-key` и `taxipark-bank-webhook`; если окружение не переопределяет их, банк доступен с известным ключом.
- `BankSeeder` и `DbInitializer` используют один и тот же дефолтный пароль, если `Seed__DemoPassword` не задан.
- `src/TaxiPark.Web/appsettings.Development.json` не отслеживается Git, но локально содержит рабочую строку подключения; файл нужно хранить вне публикации и не переносить в CI.
- `PaymentsController.Webhook` проверяет секрет только если `Bank:WebhookSecret` непустой. При пустом значении проверка отключается.
- Вебхук не подписывает тело HMAC и не проверяет timestamp; для учебного проекта это допустимо, для продакшена — нет.
- `Payment.Provider` и URL банка жёстко описывают один банк-имитатор; мультипровайдерность не предусмотрена.
- `PaymentsController.Webhook` помечен `[AllowAnonymous]`; защита — секрет. API банка — `X-Api-Key`.

---

## 11. Тесты и их зависимости

### 11.1. Состав тестов

| Тестовый класс | Кол-во | Основные зависимости | Что проверяет |
|---|---:|---|---|
| `AddressFormattingTests` | 5 | `TaxiPark.Web.Helpers` | Сокращение адресов, почтовый индекс |
| `BankStoreTests` | 8 | BankDbContext, BankStore, BankSeeder, временная SQLite-БД | Сид, авторизация/захват/void, частичный захват, списания, возвраты, переводы, выплаты, ошибочное списание |
| `CarValidationTests` | 11 | Core `RussianPlate`, `LadaModels` | Госномера и каталог LADA |
| `CustomerOrderRulesTests` | 6 | Core `SettingsDefaults`/`SettingsKeys`, `CustomerOrderPresentationService` | Таймаут оффера, правило повторного заказа |
| `DistanceCalculatorTests` | 15 | Core `GeoPoint`/`DistanceMethod`, `DistanceCalculator` | 4 метода расстояния, трек, валидация координат, диапазон Вольск–Саратов |
| `FareCalculatorTests` | 7 | Core `FareCalculator` | Базовая ставка, километры, округление, некорректные входы |
| `FinancialRulesTests` | 11 | Core `FinancialRules` | Ожидание, доля поездки, платная отмена, ETA, надбавка |
| `PaymentAuthorizationTests` | 4 | Web `PaymentService`, `LedgerService`; Infrastructure `AppDbContext`; Core; in-memory SQLite; fake `IBankGateway` | Авторизация без ledger, захват, частичный захват, void, чеки |
| `RegistrationValidationTests` | 30 | Web `Helpers`, `Models`, `RussianIdentityErrorDescriber` | ФИО, телефон, email, пароль/ошибки Identity |
| `RoadRoutingServiceTests` | 3 | Web `OsrmRoadRoutingService`, `DistanceCalculator`, `IMemoryCache`, fake HTTP handler | OSRM route/table и Haversine-фолбэк |
| **Итого** | **100** | | |

### 11.2. Границы тестирования

Покрывается автоматически:

- правила денег, расстояний, тарифов, валидации;
- банковское хранилище (SQLite) — авторизация, захват, void, списания, возвраты, выплаты;
- `PaymentService` с fake-банком — статусы, ledger-захват, чеки;
- OSRM-клиент без реального OSRM.

**Не покрыто автоматически:**

- `OrderService`, `DispatchService`, `ChargeService`, `TicketService`, `PayoutService`, `DriverService`, `SettingsService`;
- контроллеры, Razor, JS, SignalR;
- HTTP-контур `HttpBankGateway → Bank` и `Bank → PaymentsController.Webhook`;
- 3DS-страница и браузерный редирект;
- transaction/partial-failure сценарии захвата, выплаты и возврата;
- EF-миграции и работа с PostgreSQL (тесты используют SQLite/in-memory);
- фоновый диспетчер и конкурентные сценарии принятия оффера;
- нагрузочные сценарии.

### 11.3. Ограничения тестовой инфраструктуры

- `PaymentAuthorizationTests` использует SQLite in-memory и fake `IBankGateway`. Он проверяет сервис, но не JSON-контракт и не реальные HTTP-ошибки банка.
- В `PaymentService` порядок платежей для захвата сделан клиентским из-за ограничений SQLite с `DateTimeOffset`; это показывает расхождение тестовой и production-СУБД.
- `BankStoreTests` использует реальный SQLite-провайдер и сид, но не проверяет HTTP API банка.
- `TaxiPark.LoadTests` не содержит нагрузочных тестов: это заглушка `Console.WriteLine("Hello, World!")` с ссылкой на `Web`.
- Проект тестов ссылается на все приложения, поэтому изменение любого слоя может ломать сборку тестов; это удобно, но повышает связность.

### 11.4. Что подтверждено вручную

В рамках проверки варианта B отдельно проверялись:

- 3DS-редирект и возврат в приложение;
- авторизация без списания и запуск поиска;
- отмена и void без списания;
- захват при завершении поездки и создание чека;
- повторный вебхук с тем же `eventId`;
- отображение чека в деталях заказа.

Эти проверки не заменяют автоматический E2E-контур и в репозитории как тесты не зафиксированы.

---

## 12. Деплой и окружения

### 12.1. Два приложения из одного репозитория

| Приложение | Проект | Состояние | Порт по умолчанию | Зависимость |
|---|---|---|---|---|
| TaxiPark Web | `src/TaxiPark.Web` | PostgreSQL | 5240 (dev) | DB, Bank, OSRM, Nominatim |
| TaxiPark Bank | `src/TaxiPark.Bank` | SQLite `bank-state.db` | 5099 (dev) | файл SQLite, Webhook receiver |

- Приложения разворачиваются отдельными сайтами; общего процесса и общей БД нет.
- Банк может работать без Web для страниц входа/истории, но оплата и вебхук требуют Web.
- Web не может проводить платежи и выплаты без Bank.
- Общие секреты (`Bank:ApiKey`, `Bank:WebhookSecret`) должны совпадать.
- `App:PublicBaseUrl` должен быть доступен из банка для вебхука и из браузера для Return.

### 12.2. Старт приложений

Web:

1. `UseNpgsql` подключает PostgreSQL.
2. `db.Database.MigrateAsync()` применяет неприменённые миграции.
3. `DbInitializer.InitializeAsync` создаёт роли, демо-пользователей, тарифы, настройки, ledger-счета.
4. Регистрируются Identity, SignalR, hosted dispatcher, HTTP-клиенты.

Bank:

1. `EnsureCreated`/проверка `BankUsers`; при отсутствии таблицы БД пересоздаётся.
2. `BankSchemaUpgrader.Ensure` добавляет новые поля и переводит legacy `Paid` → `Captured`.
3. `BankSeeder.Seed` создаёт демо-счета и карты.
4. Поднимаются Razor Pages, API, middleware API-key.

### 12.3. Совместимость версий

Текущий контракт B **не является полностью обратно совместимым**:

- новый Bank при 3DS отправляет `Authorized`, а старый Web ожидает `Paid`;
- новый Web вызывает `/capture` и `/void`, которых у старого Bank нет;
- новые поля `authorized_amount`, `captured_amount`, `voided_at_utc`, `provider_events`, `receipts` появились в основной БД;
- `BankPayment` получил новые поля в SQLite.

Поэтому Web и Bank нужно выкатывать согласованно, в одном окне. Нельзя рассчитывать на безопасный rolling deploy одной стороны.

### 12.4. Миграции и резервные копии

- Основная БД: последние изменения — `PaymentAuthorizationAndProviderEvents` и `SimulatedReceipts`; они уже применяются к production через штатный механизм. Перед миграцией B нужно делать резервную копию основной БД.
- Банк: `BankSchemaUpgrader` обновляет существующую SQLite-схему, поэтому перед запуском новой версии нужна копия `bank-state.db`.
- `docs/deploy.md` в текущем виде утверждает, что банк «пересоздаст старую SQLite-схему». Фактический код использует `BankSchemaUpgrader`, то есть обновляет существующую схему. Документ нужно синхронизировать с кодом.

### 12.5. Инфраструктура и автоматизация

- CI/CD-конфигурации в репозитории нет.
- Dockerfile/контейнеризации нет.
- Health-check endpoints в коде не обнаружены.
- Нагрузочный проект не подключён к CI и не содержит сценариев.
- Секреты и адреса задаются переменными окружения на хостинге; `appsettings.Development.json` в Git не входит.
- Для браузерной геолокации обязателен HTTPS.
- SQLite-файл банка должен лежать на постоянном диске; при деплое проверять `Bank__DataFile`.

---

## 13. Анализ связности, циклов и рисков

### 13.1. Что сделано хорошо

1. **Чистый граф проектов.** `Core` не тянет инфраструктуру; `Distance` и `Infrastructure` направлены к `Core`; `Web` — композиционный корень; `Bank` изолирован.
2. **Банк изолирован и как проект, и как БД.** `Web` не знает типов банка; связь через HTTP и JSON.
3. **Внешние зависимости частично абстрагированы:** `IDistanceCalculator`, `IRoadRoutingService`, `IBankGateway`.
4. **Доменные правила вынесены в статические классы:** `FinancialRules`, `FareCalculator`, `SettingsDefaults`, `OrderStatusRules`.
5. **Ledger с двойной записью и идемпотентными проводками.** `IdempotencyKey` и балансовая проверка дают хорошую основу для финансовых сценариев.
6. **Идемпотентность вебхуков** через `provider_events` и статусы платежа.
7. **Фильтрованные уникальные индексы** защищают активные заказы и Pending-офферы.
8. **SignalR-группы проверяют принадлежность заказа** и различают staff/клиента.
9. **Хорошая база тестов** для правил, банка и `PaymentService`; 100/100 проходят.
10. **B-контур спроектирован как песочный PSP** с явными фазами `Pending → Authorized → Captured/PartiallyCaptured/Voided`.

### 13.2. Циклы

- На уровне проектов циклов нет.
- Constructor-injection циклов между сервисами нет.
- `OrderService → PaymentService` и `PaymentService → Ledger` не замыкаются обратно.
- `DispatchService → OrderService` не образует цикла, потому что `OrderService` не зависит от `DispatchService`.
- `SimulationService → TrackingService` — динамическая, но не циклическая.
- `Web ↔ Bank` — runtime-цикл, не проектный.
- Отдельно стоит контролировать **циклы состояний**: `Payment`/`Order`/`Offer` меняются сервисами, но в обратную сторону не вызываются; риск не в цикле зависимостей, а в рассинхронизации состояний между БД.

### 13.3. Главные узлы связности

| Узел | Почему важен | Риск |
|---|---|---|
| `OrderService` | 1101 строк, 22 публичных метода, 9 зависимостей, 5 потребителей | God service; любое изменение заказа затрагивает платежи, отмену, маршрут, настройки и SignalR |
| `PaymentService` | 579 строк, 15 публичных методов, 3 зависимости, 4 потребителя | Смешаны checkout, capture, void, direct charge, refund, receipt, provider query |
| `DispatchService` | 444 строки, 8 зависимостей, фоновый цикл | Смешаны офферы, истечения, автоотмены, неявки, финализация удержаний |
| `ChargeService` | 369 строк, 7 методов | Смешаны escrow/card/водительские удержания, финализация, возвраты, штрафы |
| `SettingsService` | 7 потребителей | Любое изменение формата настроек влияет на OrderService/Dispatch/Payout/Ticket и читателей |
| `LedgerService` | 5 потребителей | Финансовая инвариантность зависит от корректности вызовов и order id |
| `TrackingService` | 5 потребителей | GPS-поток, SignalR, БД и карта связаны через один сервис |
| `AppDbContext` | 16 из 22 сервисов + 4 контроллера + Hub | Нет изоляции application-слоя от EF; тесты и рефакторинг усложняются |

### 13.4. Платёжная подсистема: отдельный анализ

Платёжный контур — самая распределённая часть проекта. Он объединяет:

```text
OrderService
  └── PaymentService ── HttpBankGateway ── Bank ── BankStore ── BankDbContext/SQLite
        ├── LedgerService ── AppDbContext/PostgreSQL
        ├── Receipt/ProviderEvent
        └── ChargeService
```

**Сильные стороны:**

- явная семантика `Authorized`, `Captured`, `PartiallyCaptured`, `Voided`;
- отсутствие ledger-проводки при авторизации;
- 3DS и вебхук с `eventId`;
- fallback через `/Payments/Return`;
- идемпотентность доставки вебхука;
- захват при завершении и частичный захват при отмене;
- чеки и комиссия эквайринга.

**Риски:**

1. **Нет распределённой транзакции.** Банк (SQLite) и Web (PostgreSQL) могут разойтись; баланс банка и `Payment.Status` — разные состояния.
2. **Нет outbox/retry/reconciliation.** Если вебхук потерян, а Return не открыт, локальный платёж может остаться `Pending` при банковском `Authorized`. Если capture упал после банковского списания, заказ/платёж могут разойтись. Отдельного фонового сверщика нет.
3. **Заказ и платёж сохраняются не одной транзакцией.** `CompleteTripAsync` меняет статус заказа до вызова `CaptureOrderPaymentsAsync`; `PaymentService` сам вызывает `SaveChangesAsync`. Частичная сохранённая картина возможна при ошибке settlement.
4. **Прямые списания, возвраты и выплаты банка не идемпотентны по `reference`.** `BankStore.FindOperationByReference` не используется. При таймауте/повторе возможны повторные списания/зачисления; особенно опасен сценарий «банк выплатил, Web считает выплату Failed».
5. **Холд не резервирует деньги от прямых списаний.** `AuthorizePayment` учитывает другие авторизации, но `AddCharge`/`Withdraw` проверяют только баланс. Прямое списание ожидания/чаевых может израсходовать сумму, предназначенную для capture.
6. **`ProviderEvent.Error` не заполняется;** часть ошибок обработки не сохраняется в событии.
7. **Вебхук-секрет необязателен при пустой настройке; нет HMAC/timestamp.**
8. **Нет автореконсиляции статусов банка** и нет перевода `Pending → Authorized` по таймеру.
9. **Вебхук не является outbox-событием:** банк генерирует новый `eventId` при каждой отправке и не хранит событие для повторной доставки. Неизвестный `paymentId` не считается ошибкой: `PaymentsController` сохраняет событие как обработанное, не возвращая ошибку банку.

### 13.5. Данные и инварианты

- Логические ссылки без FK (`Receipt`, `ProviderEvent`, `LedgerEntry.OrderId`, `SystemSetting.UpdatedByUserId`, `SettingChange.ChangedByUserId`) допускают «сирот» и требуют ручных join-проверок.
- Двойная связь `Driver.CarId` / `Car.DriverId` — два источника истины для текущего автомобиля.
- Переходы `Order`, `Payment`, `Offer`, `Charge` реализованы в сервисах; в БД нет полного набора check-ограничений на состояния.
- `Payment.ProviderPaymentId` не имеет уникального индекса; дубликат банковского ID теоретически возможен.
- `Receipt` не имеет уникального ограничения на `PaymentId/RefundId`; уникальность обеспечивается только кодом.
- `PayoutRequest` не защищён от одновременных заявок на уровне БД: интервал проверяется сервисом.
- `BankStore` читает и меняет баланс в отдельных контекстах без явной оптимистической блокировки; при конкурентных операциях возможны гонки/блокировки SQLite.
- `driver_statistics` view не используется приложением, но поддерживается миграциями; это мёртвый объект, если не считать внешних запросов.

### 13.6. Тестируемость

- Автотесты не покрывают `OrderService`, `DispatchService`, `ChargeService`, `PayoutService`, `TicketService`, контроллеры и HTTP-контур.
- Нет тестов на отмену с partial capture, стороны начисления, повторный capture/void, гонку офферов.
- Нет тестов на `ProviderEvent`/webhook и 3DS.
- `LoadTests` не реализован.
- Тесты на SQLite не гарантируют поведение PostgreSQL (в частности, `DateTimeOffset` и фильтрованные индексы).
- Fake-банк в `PaymentAuthorizationTests` не проверяет JSON-контракт и коды ошибок реального банка.

### 13.7. Безопасность и эксплуатация

- Дефолтные ключи/пароль и необязательная проверка webhook-секрета.
- Подписанный HMAC вебхук и timestamp отсутствуют.
- Банк использует bootstrap с публичного CDN; страницы банка зависят от внешнего CSS/JS, хотя API — нет.
- Локальный `appsettings.Development.json` содержит рабочую строку подключения; файл в `.gitignore`, но его нужно хранить аккуратно.
- Нет health-check/metrics, нет алертов о платежных расхождениях.
- Нет CI; сборка/тесты/деплой ручные.

### 13.8. Мёртвый код и расхождения документации

- `TaxiPark.LoadTests` — заглушка.
- `_MapPicker.cshtml` и `map-picker.js` не подключены.
- `BankOptions` объявлен, но не используется.
- `PaymentService.HasSavedCardAsync` и `GetCardMaskAsync` не имеют потребителей.
- `PayoutService.GetAllAsync` не имеет потребителей; `GetForDriverAsync` используется DriverController.
- `OrderService.GetDriverBalanceAsync` и `DriverFinanceService.GetBalanceAsync` не имеют потребителей; баланс водителя уже отдаёт `PayoutService.GetDriverBalanceAsync`.
- `BankStore.FindOperationByReference` не используется.
- `driver_statistics` view не читается ни одним сервисом.
- `docs/deploy.md` описывает пересоздание SQLite-схемы банка, тогда как текущий код использует `BankSchemaUpgrader` (обновление).
- `docs/design.md` содержит большой объём описания, но не является автоматически синхронизируемой картой; при изменении состава сервисов его легко забыть обновить.

### 13.9. Сводная оценка рисков

| Приоритет | Риск | Влияние | Что делать |
|---|---|---|---|
| Высокий | Рассинхронизация Web/Bank и отсутствие reconciliation | Потеря денег/зависшие заказы | Outbox/reconciliation, статусные команды, retry |
| Высокий | Неидемпотентные прямые списания/возвраты/выплаты | Двойные операции | Idempotency по `reference` в BankStore/API |
| Высокий | Дефолтные секреты/необязательный webhook-secret | Несанкционированные операции | Обязательные env-секреты, HMAC, ротация |
| Средний | `OrderService` перегружен | Дорогие изменения, регрессии | Разбиение по use case |
| Средний | `PaymentService`/`ChargeService` перегружены | Сложность финансовых изменений | Разделить checkout/capture/refund/receipt/charge |
| Средний | Прямой `AppDbContext` в контроллерах и хабе | Обход правил, сложные тесты | Query/application services |
| Средний | Driver↔Car | Несогласованные автомобили | Один источник истины/история назначений |
| Средний | Логические FK | Сироты/ошибки целостности | Добавить FK или официально зафиксировать |
| Средний | Нет тестов orchestration/HTTP | Регрессии B | Integration/contract/E2E |
| Средний | SignalR reconnect без resubscribe | Пропущенные обновления | `onreconnected` + повторная подписка |
| Средний | Nominatim без catch | 500 на карте | Обработка сетевых ошибок |
| Низкий | LoadTests-заглушка | Нет данных о масштабировании | Реальный сценарий нагрузки |
| Низкий | Мёртвый код/устаревшие docs | Затраты на поддержку | Удалить/синхронизировать |

### 13.10. Итоговая оценка

Архитектура — **рабочий учебный монолит с хорошими границами вокруг Bank и Core**, но с высокой концентрацией бизнес-логики в `TaxiPark.Web` и в двух-трёх крупных сервисах. Платёжный контур B существенно улучшил семантику и тестируемость, но добавил распределённую согласованность между двумя приложениями и двумя БД. Самые важные направления — не «распилить всё на микросервисы», а укрепить финансовую надёжность (идемпотентность, outbox/reconciliation), уменьшить размер `OrderService`/`PaymentService` и убрать прямой доступ к БД из presentation-слоя.

---

## 14. Направления рефакторинга

### 14.1. Приоритет 0 — защитные меры

1. Вынести все секреты в переменные окружения/секрет-хранилище; сделать `Bank__ApiKey`/`Bank__WebhookSecret` обязательными; убрать дефолтные значения из production-инструкций и сменить их.
2. Сделать проверку вебхука обязательной; добавить HMAC тела и timestamp (или хотя бы HMAC + nonce); вернуть 401 при отсутствующей настройке.
3. Добавить в `BankStore` идемпотентность `AddCharge`, `AddRefund`, `AddPayout` по `reference`; использовать уже существующий `FindOperationByReference`.
4. Добавить периодический reconciliation: для `Payment.Pending` запрашивать банк по `ProviderPaymentId`; для `Payment.Authorized` проверять, что capture/void не потерян; для упавших выплат — сверять `PayoutRequest` с банком.
5. Добавить outbox/журнал команд платежа (capture/void/refund/payout) и повторяемый воркер; события вебхука хранить до обработки, а не после.
6. Зафиксировать `ProviderEvent.Error` для ошибок обработки и не «проглатывать» сбои без лога.

### 14.2. Приоритет 1 — разгрузить сервисы без смены слоёв

Это минимальный по риску рефакторинг внутри текущего Web.

**`OrderService` разделить на:**

- `OrderCreationService` — создание, проверка тарифа/города, расчёт маршрута и снимок политик;
- `OrderLifecycleService` — `MarkEnRoute`, `MarkArrived`, `StartTrip`, `CompleteTrip`;
- `OrderCancellationService` — `CancelByCustomer`, `CancelByDriver`, `CancelNoDriver`, `CancelCustomerNoShow`, расчёт late fee/wait fee и вызовы `Void`/partial capture;
- `OrderCustomerService` — `RateAsync`, `SaveCommentAsync`, `AddTipAsync`;
- `OrderQueryService` — чтения и проекции для контроллеров/экранов.

**`PaymentService` разделить на:**

- `PaymentCheckoutService` — создание платежа/3DS;
- `PaymentAuthorizationService` — обработка вебхука/Return, переход в `Authorized`;
- `PaymentCaptureService` — полный/частичный захват, void;
- `PaymentRefundService` — возвраты и распределение;
- `ReceiptService` — чеки;
- `PaymentQueryService` — поиск платежей.

**`ChargeService`:**

- отделить `ChargeFinalizationService`/`ChargeRefundService` или как минимум вынести `FinalizeDueCharges` и `RefundCharge` в отдельные use-case-классы;
- не смешивать создание удержания с его финансовым закрытием.

**`DispatchService`:**

- `OfferService` — выбор водителя, создание/принятие/отказ/истечение;
- `DispatchTimeoutService` — просроченные платежи, поиск, no-show, финализация удержаний;
- `DispatchBackgroundService` оставить только циклом вызова.

**Правило:** не добавлять интерфейс на каждый новый класс, если нет второго потребителя; иначе получим «интерфейсы ради интерфейсов». Начинать с разделения по фактическим сценариям и тестам.

### 14.3. Приоритет 2 — убрать БД из presentation-слоя

- `AdminController`, `DriverController`, `PaymentsController`, `TicketController` не должны инжектить `AppDbContext`.
- `TrackingHub` должен получать данные о принадлежности заказа через сервис/query-класс, а не через `AppDbContext`.
- Для сложных экранов ввести read-модели/query-сервисы, не смешивая их с write-сценариями.
- Это уменьшит количество cross-layer импортов `TaxiPark.Infrastructure` в Web и упростит тесты контроллеров.

### 14.4. Приоритет 3 — контракты и границы

- Вынести `IBankGateway` и DTO банка (`BankPaymentInfo`, `BankChargeInfo`, ...) из `TaxiPark.Web/Services` в `Core/Abstractions` или отдельный проект `TaxiPark.Contracts`.
- Ввести версию контракта банка и контрактные тесты (JSON-схема/интеграционный тест), а не дублировать DTO в двух местах.
- Если проект будет расти, выделить `TaxiPark.Application` (use cases/интерфейсы) и оставить Web только presentation/composition. Это более крупный шаг; он оправдан только после стабилизации Payment/Order сценариев.
- Банк оставить отдельным ограниченным контекстом; не объединять его с Core ради «общих DTO», если это потянет за собой общую БД.

### 14.5. Приоритет 4 — данные и инварианты

1. Выбрать одну модель автомобиля:
   - либо `Driver.CarId` — единственный текущий автомобиль, а `Car.DriverId` только владелец;
   - либо отдельная таблица `driver_car_assignments` с историей.
   Текущая двойная связь — источник ошибок.
2. Добавить FK для `Receipt.PaymentId`, `Receipt.RefundId`, `LedgerEntry.OrderId` — либо осознанно задокументировать отказ от FK и добавить проверки/очистку.
3. Добавить check-ограничения на `Payment.Status`, `Charge.Status`, `PayoutRequest.Status` и/или доменные методы переходов.
4. Добавить уникальность `Receipt(PaymentId, Kind)`, `Receipt(RefundId, Kind)`, `Payment.ProviderPaymentId`.
5. Защитить `PayoutService.RequestAsync` от гонок (уникальный/периодический ключ или транзакция).
6. Проверить, нужна ли view `driver_statistics`; если нет — удалить; если да — перевести `DriverRatingService` на неё или удалить дублирующий расчёт.

### 14.6. Приоритет 5 — тесты и наблюдаемость

- Добавить интеграционные тесты на PostgreSQL (Testcontainers или отдельная тестовая схема) для `OrderService`, `DispatchService`, `ChargeService`, `PayoutService`.
- Добавить контрактные тесты `HttpBankGateway → Bank API`: 3DS, webhook, capture, void, charge, refund, payout, коды ошибок.
- Добавить тесты на частичные сбои (таймаут банка, ошибка ledger, повтор вебхука, повтор выплаты).
- Добавить E2E-сценарий оплаты/завершения/отмены; можно на Playwright.
- Реализовать `TaxiPark.LoadTests`: генерация заказов, поиск, принятие офферов, статусы, финансы; иначе проект вводит в заблуждение.
- Добавить метрики/логи: количество `Pending/Authorized`, ошибки вебхуков, расхождения банка, время захвата, ошибки выплат.
- Добавить health checks для Web, Bank, PostgreSQL/SQLite.

### 14.7. Приоритет 6 — фронтенд

- Перейти от глобальных скриптов к постепенной загрузке по странице; уменьшить полезную нагрузку `_Layout`.
- Добавить повторную подписку `SubscribeToOrder` после SignalR reconnect.
- Для `customer-map.js` добавить fallback-периодическое обновление или явный индикатор «нет связи».
- Убрать неиспользуемые `_MapPicker`/`map-picker.js` или подключить их осознанно.
- Добавить минимальные JS-тесты/линтер; сейчас проверяется только браузером вручную.

### 14.8. Чего не делать сейчас

- Не дробить проект на микросервисы и не вводить message broker ради карты зависимостей: текущий монолит с отдельным банком уже соответствует масштабу курсового проекта.
- Не заменять EF на репозитории «по слоям» без реальной потребности; это увеличит число абстракций, не решая главные риски.
- Не пытаться внедрить полноценный DDD-агрегат для всех сущностей одновременно; сначала стабилизировать Payment/Order/Charge.
- Не подключать реальный эквайринг без отдельного проектирования PCI/фискализации/chargeback.
- Не включать автовыплаты без идемпотентности и reconciliation: они усилят существующие финансовые риски.

