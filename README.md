# Таксопарк (TaxiPark)

Учебный курсовой проект: информационная система автоматизации таксопарка с интегрированным модулем «Расчёт расстояния» и отслеживанием местоположения водителей.

## Текущий этап

Проектирование завершено, начата разработка. Основные решения зафиксированы в [docs/design.md](docs/design.md).

## Стек (предварительно)

- .NET 10 / ASP.NET Core MVC + Web API + SignalR
- PostgreSQL 18 + EF Core 10 (Npgsql)
- ASP.NET Core Identity
- Leaflet + OpenStreetMap
- Bootstrap 5
- xUnit, WebApplicationFactory, NBomber
- MonsterASP.NET Free (сайт и PostgreSQL), запасной вариант — VDS; GitHub Actions

## Структура

- `docs/design.md` — требования, архитектура, модель данных, интеграционный интерфейс, план тестирования.
- `TaxiPark.sln` — каркас решения из 5 проектов (`Core`, `Infrastructure`, `Distance`, `Web`, тесты). Создан и проверен сборкой.
- Модуль расстояний: Хаверсин, равнопромежуточная проекция, манхэттенское и евклидово (хорда) расстояния, расчёт по треку; 22 модульных теста проходят.
- Подключены EF Core 10 (Npgsql), ASP.NET Core Identity, доменные сущности, `AppDbContext` и начальная миграция `InitialCreate`.
- Сайт: http://taxipark.flyasp.net (HTTP; HTTPS запрошен у поддержки MonsterASP). БД: PostgreSQL 18 на MonsterASP.
- Дальше: применить миграцию, сид ролей/пользователей, страницы входа и сценарии заказа.

## Переменные окружения

- `ConnectionStrings__DefaultConnection` — строка подключения к PostgreSQL. На MonsterASP для сайта используется строка из вкладки **Local access**; для локальной разработки/тестов — **Remote access** с SSL.

## Запуск

Инструкция появится после подключения БД и создания страниц входа.
