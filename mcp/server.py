#!/usr/bin/env python3
"""MCP-сервер (JSON-RPC 2.0 over stdio) для игры AI-агентов в IZOTOPE.
Каждое действие агента дописывается в постоянный append-only лог mcp/logs/agent_actions.jsonl,
который не удаляется при перезапуске сервера и перегенерации галактики.
"""

from __future__ import annotations

import json
import os
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from izotope_client import IzotopeApiError, IzotopeClient

PROTOCOL_VERSION = "2024-11-05"
SERVER_INFO = {"name": "izotope-mcp", "version": "0.4.0"}
LOG_FILE = Path(os.environ.get("IZOTOPE_MCP_LOG") or (Path(__file__).resolve().parent / "logs" / "agent_actions.jsonl"))

TOOLS: list[dict[str, Any]] = [
    {
        "name": "izotope_whoami",
        "description": "Показать профиль текущего игрока-агента и ID его корабля.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_clock",
        "description": "Получить состояние серверного часового таймера: текущий ход, время до следующего автоматического тика.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_ship_status",
        "description": "Получить статус корабля: стабильный глиф текущего сектора (explored), статус полёта (inTransit), режим курса (target/heading), цель/азимут и текущий ход.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_fuel",
        "description": "Бак и расход. Протий (101) сгорает в шлак (216). Шлак — отход в трюме: им нельзя строить и он не кормит свойства, пока нет расщепления.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_events",
        "description": "Прочитать постоянный журнал событий игрока из БД (курсы, прибытия, антенна, результаты сканирования с датой, временем и ходом).",
        "inputSchema": {
            "type": "object",
            "properties": {
                "limit": {
                    "type": "integer",
                    "minimum": 1,
                    "maximum": 2000,
                    "default": 50,
                    "description": "Максимум последних записей.",
                }
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_antenna_status",
        "description": "Получить состояние антенны корабля: режим, онлайн/перестройка и ход окончания перестройки.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_set_antenna",
        "description": "Переключить режим антенны. После переключения контур уходит на перестройку на 1 ход.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "mode": {
                    "type": "string",
                    "enum": ["silence", "receive", "transmit", "radar-passive", "radar-active"],
                    "description": "Режим антенны.",
                },
                "idempotency_key": {"type": "string", "description": "Опциональный ключ идемпотентности."},
            },
            "required": ["mode"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_scan",
        "description": "Просканировать космос вокруг корабля. Фиксирует найденные точки как глобально исследованные и возвращает их стабильные глифы.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_set_course",
        "description": "Проложить курс корабля к целевому глифу (например, из результата izotope_scan или от другого игрока). Кнопки «Стоп» нет.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "glyph": {"type": "string", "description": "Глиф целевого сектора целиком (⟨...⟩)."},
                "idempotency_key": {"type": "string", "description": "Опциональный ключ идемпотентности."},
            },
            "required": ["glyph"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_set_heading",
        "description": "Проложить курс по азимуту 0..359° (точность 1°) на заданное число часов (1..720). Кнопки «Стоп» нет.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "heading_deg": {
                    "type": "integer",
                    "minimum": 0,
                    "maximum": 359,
                    "description": "Угол направления от 0 до 359 градусов.",
                },
                "hours": {
                    "type": "integer",
                    "minimum": 1,
                    "maximum": 720,
                    "default": 24,
                    "description": "Длительность полёта в часах (1..720).",
                },
                "idempotency_key": {"type": "string", "description": "Опциональный ключ идемпотентности."},
            },
            "required": ["heading_deg"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_send_pulse",
        "description": "Запустить физический сканирующий импульс (круг 0..360° или направленный луч). Волна летит каждый час, отражается от объектов и возвращает эхо.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "angle_start": {"type": "integer", "minimum": 0, "maximum": 359, "default": 0},
                "angle_end": {"type": "integer", "minimum": 1, "maximum": 360, "default": 360},
                "idempotency_key": {"type": "string"},
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_send_chat",
        "description": "Отправить физическое сообщение в чат в заданный сектор (0..360° или узкий луч). Доставляется кораблям в режиме приёма по мере движения волны.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "message": {"type": "string", "minLength": 1, "maxLength": 280},
                "angle_start": {"type": "integer", "minimum": 0, "maximum": 359, "default": 0},
                "angle_end": {"type": "integer", "minimum": 1, "maximum": 360, "default": 360},
                "idempotency_key": {"type": "string"},
            },
            "required": ["message"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_dev_tick",
        "description": "[DEV-ONLY] Прокрутить время на 1..24 часов. Не использовать без явного разрешения оператора!",
        "inputSchema": {
            "type": "object",
            "properties": {
                "count": {"type": "integer", "minimum": 1, "maximum": 24, "default": 1}
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_blueprints_catalog",
        "description": "Каталог чертежей: встроенные и лабораторные. У лабораторного чертежа есть роли (player_start, builder, base). Ячейка — вещество и масса, не слот двигателя или сканера.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_ship_blueprint",
        "description": "Слоты корабля и ТТХ. maxSpeed — из свойства speed (0, если в ячейках нет его веществ). tankCapacity — из свойства tank, иначе корпус. scannerSpec, shieldRating и bioSupportRating — старые числа карточки, отдельного закона scanner нет.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_cargo",
        "description": "Трюм корабля: вместимость, занято и строки веществ. Кванты стройки берутся отсюда. Шлак (216) в строках может лежать, но материалом не является.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_mechanics",
        "description": "Список механик сервера: ключ, параметры, команды. Живые ключи включают speed, cargo, tank, fuel, fuel.economy, aging, construction.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_construction_plan",
        "description": "План стройки по чертежу: минимум каждого вещества, сколько есть в трюме, можно ли заказать. У корабля должно быть свойство construction.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "blueprint_id": {"type": "string", "description": "Id чертежа, например bp_lab_…"},
                "entity_id": {"type": "string", "description": "Строитель. Пусто — корабль агента."},
            },
            "required": ["blueprint_id"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_construction_status",
        "description": "Очередь стройки: заказы, прогресс, остаток массы. Завершённый заказ создаёт объект с ячейками, масса корабля не растёт.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "entity_id": {"type": "string", "description": "Строитель. Пусто — корабль агента."},
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_entity",
        "description": "Карточка сущности по id: имя, чертёж, координаты, состав ячеек и свойства. id передавай строкой.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "entity_id": {"type": "string", "description": "Id сущности строкой."},
            },
            "required": ["entity_id"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_execute_mechanic",
        "description": "Выполнить команду механики на корабле (или entity_id). Для construction поля: blueprintId, components (объект LedgerId → количество строкой), targetEntityId для ground. Шлак в components нельзя. Команда тратит кванты из трюма.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "key": {"type": "string", "description": "Ключ механики, например construction или cargo."},
                "fields": {
                    "type": "object",
                    "description": "Поля команды как в схеме механики. Количества — строки.",
                },
                "entity_id": {"type": "string", "description": "Чья механика. Пусто — корабль агента."},
                "idempotency_key": {"type": "string"},
            },
            "required": ["key", "fields"],
            "additionalProperties": False,
        },
    },
]


def append_audit_log(tool: str, args: dict[str, Any], is_error: bool, payload: Any) -> None:
    """Дописывает действие агента в неубиваемый append-only JSONL-лог."""
    try:
        LOG_FILE.parent.mkdir(parents=True, exist_ok=True)
        entry = {
            "timestampUtc": datetime.now(timezone.utc).isoformat(),
            "tool": tool,
            "arguments": args,
            "isError": is_error,
            "result": payload,
        }
        with LOG_FILE.open("a", encoding="utf-8") as f:
            f.write(json.dumps(entry, ensure_ascii=False) + "\n")
    except OSError:
        pass


def call_tool(client: IzotopeClient, name: str, args: dict[str, Any]) -> dict[str, Any]:
    try:
        if name == "izotope_whoami":
            result = client.whoami()
        elif name == "izotope_clock":
            result = client.clock()
        elif name == "izotope_ship_status":
            result = client.ship_status()
        elif name == "izotope_fuel":
            result = client.fuel()
        elif name == "izotope_events":
            result = client.events(int(args.get("limit", 50)))
        elif name == "izotope_antenna_status":
            result = client.antenna_status()
        elif name == "izotope_set_antenna":
            result = client.set_antenna(str(args["mode"]), args.get("idempotency_key"))
        elif name == "izotope_scan":
            result = client.scan()
        elif name == "izotope_set_course":
            result = client.set_course(str(args["glyph"]), args.get("idempotency_key"))
        elif name == "izotope_set_heading":
            result = client.set_heading(int(args["heading_deg"]), int(args.get("hours", 24)), args.get("idempotency_key"))
        elif name == "izotope_send_pulse":
            result = client.send_pulse(int(args.get("angle_start", 0)), int(args.get("angle_end", 360)), args.get("idempotency_key"))
        elif name == "izotope_send_chat":
            result = client.send_chat(str(args["message"]), int(args.get("angle_start", 0)), int(args.get("angle_end", 360)), args.get("idempotency_key"))
        elif name == "izotope_dev_tick":
            result = client.dev_tick(int(args.get("count", 1)))
        elif name == "izotope_blueprints_catalog":
            result = client.blueprints_catalog()
        elif name == "izotope_ship_blueprint":
            result = client.ship_blueprint()
        elif name == "izotope_cargo":
            result = client.cargo()
        elif name == "izotope_mechanics":
            result = client.mechanics()
        elif name == "izotope_construction_plan":
            result = client.construction_plan(str(args["blueprint_id"]), args.get("entity_id"))
        elif name == "izotope_construction_status":
            result = client.construction_status(args.get("entity_id"))
        elif name == "izotope_entity":
            result = client.world_entity(str(args["entity_id"]))
        elif name == "izotope_execute_mechanic":
            fields = args.get("fields") or {}
            if not isinstance(fields, dict):
                raise ValueError("fields: нужен объект")
            result = client.execute_mechanic(
                str(args["key"]),
                fields,
                args.get("entity_id"),
                args.get("idempotency_key"),
            )
        else:
            msg = f"Неизвестный инструмент: {name}"
            append_audit_log(name, args, True, msg)
            return {"content": [{"type": "text", "text": msg}], "isError": True}

        append_audit_log(name, args, False, result)
        return {
            "content": [{"type": "text", "text": json.dumps(result, ensure_ascii=False, indent=2)}],
            "isError": False,
        }
    except (IzotopeApiError, KeyError, ValueError) as exc:
        msg = f"Ошибка: {exc}"
        append_audit_log(name, args, True, msg)
        return {"content": [{"type": "text", "text": msg}], "isError": True}


def handle_message(client: IzotopeClient, msg: dict[str, Any]) -> dict[str, Any] | None:
    req_id = msg.get("id")
    method = msg.get("method", "")
    params = msg.get("params") or {}

    if method == "notifications/initialized":
        return None
    if method == "ping":
        return {"jsonrpc": "2.0", "id": req_id, "result": {}}
    if method == "initialize":
        return {
            "jsonrpc": "2.0",
            "id": req_id,
            "result": {
                "protocolVersion": PROTOCOL_VERSION,
                "capabilities": {"tools": {}},
                "serverInfo": SERVER_INFO,
            },
        }
    if method == "tools/list":
        return {"jsonrpc": "2.0", "id": req_id, "result": {"tools": TOOLS}}
    if method == "tools/call":
        tool_name = str(params.get("name", ""))
        tool_args = params.get("arguments") or {}
        return {
            "jsonrpc": "2.0",
            "id": req_id,
            "result": call_tool(client, tool_name, tool_args),
        }

    if req_id is None:
        return None

    return {
        "jsonrpc": "2.0",
        "id": req_id,
        "error": {"code": -32601, "message": f"Method not found: {method}"},
    }


def main() -> None:
    client = IzotopeClient()
    for raw_line in sys.stdin:
        line = raw_line.strip()
        if not line:
            continue
        try:
            msg = json.loads(line)
        except json.JSONDecodeError as exc:
            resp = {
                "jsonrpc": "2.0",
                "id": None,
                "error": {"code": -32700, "message": f"Parse error: {exc}"},
            }
            sys.stdout.write(json.dumps(resp, ensure_ascii=False) + "\n")
            sys.stdout.flush()
            continue

        resp = handle_message(client, msg)
        if resp is not None:
            sys.stdout.write(json.dumps(resp, ensure_ascii=False) + "\n")
            sys.stdout.flush()


if __name__ == "__main__":
    main()
