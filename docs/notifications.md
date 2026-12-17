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

Код: `src/Izotope.Server/Services/NotificationOptions.cs`,
`INotificationService.cs`, `NtfyNotificationService.cs`;
`src/Izotope.Core/Simulation/FuelNotificationMath.cs`.
