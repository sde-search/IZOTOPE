# Переключатели уведомлений test/prod в админке

Дата: 2026-12-17.

## Задача

В `/admin.html` дать оператору выбор, с какого сервера идут ntfy-уведомления:
только TEST, только PROD, оба или ни одного. Переключение должно действовать
без перезапуска игрового сервера.

## Решение

- Настройка окружения хранится в `/opt/izotope/<env>/notifications.json`:
  `{ "enabled": true }`. Нет файла — уведомления включены (как раньше).
- `NotificationSettingsStore` (`Izotope.Server/Services`) читает/пишет файл;
  `NtfyNotificationService` при каждой отправке проверяет его для текущего
  `IZOTOPE_ENV`. Глобальный `Notifications:Enabled=false` по-прежнему
  отключает всё.
- Админ-API:
  - `GET /api/admin/overview` — у каждого окружения блок
    `notifications: { enabled, fileExists }`;
  - `PUT /api/admin/notifications` (X-Admin-Key + Idempotency-Key), тело
    `{ "test": bool, "prod": bool }` — пишет оба файла настроек.
- UI `/admin.html`: карточка «Уведомления ntfy» со статусами TEST/PROD и
  кнопками «Только TEST», «Только PROD», «Оба сервера», «Выключить всё».

## Файлы

- `src/Izotope.Server/Services/NotificationSettings.cs`
- `src/Izotope.Server/Services/NotificationSettingsStore.cs`
- `src/Izotope.Server/Services/NtfyNotificationService.cs`
- `src/Izotope.Server/Program.cs`
- `src/Izotope.Server/Features/Admin/AdminControlService.cs`
- `src/Izotope.Server/Features/Admin/AdminEndpoint.cs`
- `src/Izotope.Server/Features/Admin/AdminNotificationRequest.cs`
- `src/Izotope.Server/wwwroot/admin.html`, `admin.js`, `admin.css`
- `docs/admin.md`, `docs/notifications.md`
- Тесты: `tests/Izotope.Core.Tests/NotificationSettingsStoreTests.cs`,
  `tests/ui/admin.test.js`

## Статус

Выполнено 2026-12-17. Добавлены `NotificationSettings`/`NotificationSettingsStore`
(файл `/opt/izotope/<env>/notifications.json`, атомарная запись, дефолт
`enabled=true`), проверка стора в `NtfyNotificationService` при каждой отправке
(глобальный `Notifications:Enabled=false` по-прежнему главнее),
`PUT /api/admin/notifications` и блок `notifications: { enabled, fileExists }`
в `GET /api/admin/overview`, карточка «Уведомления ntfy» в `/admin.html` с
режимами TEST/PROD/оба/выкл и подсветкой активной кнопки. Тесты:
`NotificationSettingsStoreTests` (5) и UI-тест `admin.test.js`; документация —
`docs/admin.md`, `docs/notifications.md`.
