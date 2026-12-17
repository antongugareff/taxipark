# Таксопарк (TaxiPark)

Учебный курсовой проект: информационная система автоматизации таксопарка с интегрированным модулем «Расчёт расстояния» и отслеживанием местоположения водителей.

## Текущий этап

Проектирование. Основные решения зафиксированы в [docs/design.md](docs/design.md).

## Стек (предварительно)

- .NET 10 / ASP.NET Core MVC + Web API + SignalR
- PostgreSQL 18 + EF Core 10 (Npgsql)
- ASP.NET Core Identity
- Leaflet + OpenStreetMap
- Bootstrap 5
- xUnit, WebApplicationFactory, NBomber
- Docker Compose + Caddy, GitHub Actions

## Структура

- `docs/design.md` — требования, архитектура, модель данных, интеграционный интерфейс, план тестирования.
- `TaxiPark.sln` — каркас решения из 5 проектов (`Core`, `Infrastructure`, `Distance`, `Web`, тесты). Создан и проверен сборкой.
- Дальше: подключение PostgreSQL/EF Core, Identity, доменные сущности и сценарии заказа.

## Запуск

Инструкция появится после создания каркаса решения и развёртывания.
