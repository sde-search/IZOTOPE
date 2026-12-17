# Уведомления игры в ntfy

**Статус 2026-12-17.** Сервер игры отправляет события в ntfy-топик `izotope`:
`https://ntfy.sh/izotope` (POST `text/plain`, UTF-8). Сетевые ошибки не ломают игру.

## События

| Событие | Когда |
|---|---|
| 🚀 Корабль отправлен в путь | успешный `POST /api/glyphs/course`, `/api/glyphs/heading`, `/api/navigation/course` |
| ⛽ Топливо: осталось N% | при полёте каждый раз, когда списание пересекает очередные 10% ёмкости бака (`FuelNotificationMath.ConsumedBucket`, шаг = `max(1, tank/10)`) |
| 🛑 Корабль остановился | топливо исчерпано (переход в дрейф) или завершён полёт по азимуту |
| 🏁 Корабль достиг цели | прибытие в целевой сектор по глифу/координатам |

## Настройки

В `appsettings.json`:

```json
"Notifications": { "Enabled": true, "Url": "https://ntfy.sh", "Topic": "izotope" }
```

Переменные окружения (имеют приоритет): `IZOTOPE_NTFY_URL` (базовый URL,
по умолчанию `https://ntfy.sh`), `IZOTOPE_NTFY_TOPIC` (по умолчанию `izotope`).
Итоговый адрес: `<Url>/<Topic>`. `Enabled=false` отключает отправку.

### Переключатели в админке (`[Добавлено 2026-12-17]`)

Админка (`/admin.html`, карточка «Уведомления ntfy») включает/выключает
уведомления отдельно для `test` и `prod` кнопками «Только TEST», «Только PROD»,
«Оба сервера», «Выключить всё». Переключение действует **без перезапуска**
игрового сервера: `NtfyNotificationService` при каждой отправке читает
`notifications.json` текущего `IZOTOPE_ENV`.

- Файл: `/opt/izotope/<env>/notifications.json`, содержимое `{ "enabled": true }`.
  Нет файла или он битый — уведомления **включены** (прежнее поведение).
- API: `PUT /api/admin/notifications` (X-Admin-Key + Idempotency-Key),
  тело `{ "test": bool, "prod": bool }`; `GET /api/admin/overview` отдаёт
  `notifications: { enabled, fileExists }` для каждого окружения.
- Глобальный `Notifications:Enabled=false` (конфиг/`appsettings.json`) отключает
  отправку целиком независимо от файла окружения.
- Подробности: `docs/admin.md`.

Код: `src/Izotope.Server/Services/NotificationOptions.cs`,
`NotificationSettings.cs`, `NotificationSettingsStore.cs`,
`INotificationService.cs`, `NtfyNotificationService.cs`;
`src/Izotope.Core/Simulation/FuelNotificationMath.cs`.
