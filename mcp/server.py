#!/usr/bin/env python3
"""MCP-сервер (JSON-RPC 2.0 over stdio) для игры AI-агентов в IZOTOPE."""

from __future__ import annotations

import json
import sys
from typing import Any

from izotope_client import IzotopeApiError, IzotopeClient

PROTOCOL_VERSION = "2024-11-05"
SERVER_INFO = {"name": "izotope-mcp", "version": "0.1.0"}

TOOLS: list[dict[str, Any]] = [
    {
        "name": "izotope_whoami",
        "description": "Показать профиль текущего игрока и ID его корабля.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_ship_status",
        "description": "Получить статус корабля: текущий глиф сектора, статус полёта (inTransit), глиф цели и текущий ход.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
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
                "idempotency_key": {
                    "type": "string",
                    "description": "Опциональный ключ идемпотентности (генерируется автоматически, если не передан).",
                },
            },
            "required": ["mode"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_scan",
        "description": "Просканировать космос вокруг корабля. Работает, если антенна онлайн в режиме приёма или радара. Возвращает глифы контактов.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_set_course",
        "description": "Проложить курс корабля к целевому глифу (например, из результата izotope_scan). Нельзя менять курс, пока корабль в пути.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "glyph": {
                    "type": "string",
                    "description": "Глиф целевого сектора (включая скобки ⟨...⟩ или без них).",
                },
                "idempotency_key": {
                    "type": "string",
                    "description": "Опциональный ключ идемпотентности.",
                },
            },
            "required": ["glyph"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_dev_tick",
        "description": "[DEV-ONLY] Прокрутить игровое время на 1..24 часов. Доступно только если на сервере включён Simulation:AllowManualTick.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "count": {
                    "type": "integer",
                    "minimum": 1,
                    "maximum": 24,
                    "default": 1,
                    "description": "Количество часовых тиков (от 1 до 24).",
                }
            },
            "additionalProperties": False,
        },
    },
]


def call_tool(client: IzotopeClient, name: str, args: dict[str, Any]) -> dict[str, Any]:
    try:
        if name == "izotope_whoami":
            result = client.whoami()
        elif name == "izotope_ship_status":
            result = client.ship_status()
        elif name == "izotope_antenna_status":
            result = client.antenna_status()
        elif name == "izotope_set_antenna":
            result = client.set_antenna(str(args["mode"]), args.get("idempotency_key"))
        elif name == "izotope_scan":
            result = client.scan()
        elif name == "izotope_set_course":
            result = client.set_course(str(args["glyph"]), args.get("idempotency_key"))
        elif name == "izotope_dev_tick":
            result = client.dev_tick(int(args.get("count", 1)))
        else:
            return {
                "content": [{"type": "text", "text": f"Неизвестный инструмент: {name}"}],
                "isError": True,
            }

        return {
            "content": [{"type": "text", "text": json.dumps(result, ensure_ascii=False, indent=2)}],
            "isError": False,
        }
    except (IzotopeApiError, KeyError, ValueError) as exc:
        return {
            "content": [{"type": "text", "text": f"Ошибка: {exc}"}],
            "isError": True,
        }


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
