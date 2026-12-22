#!/usr/bin/env python3
"""MCP-сервер (JSON-RPC 2.0 over stdio) для игры AI-агентов в IZOTOPE.
Каждое действие агента дописывается в постоянный append-only лог mcp/logs/agent_actions.jsonl,
который не удаляется при перезапуске сервера и перегенерации галактики.
"""

from __future__ import annotations

import json
import os
import re
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from constructor_client import ConstructorClient
from izotope_client import IzotopeApiError, IzotopeClient
from lab_blueprint_args import build_blueprint_request, needs_blueprint_inheritance
from lab_coverage import coverage_error_text, format_api_error
from lab_validation import (
    LabToolError,
    ensure_reader_known,
    ensure_substances_known,
    find_property_reader,
    validate_property_request,
)

PROTOCOL_VERSION = "2024-11-05"
SERVER_INFO = {"name": "izotope-mcp", "version": "0.5.0"}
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
        "description": "Бак и расход: fill в баке, cargoProtium в трюме, ёмкость. Протий (101) сгорает в шлак (216). Шлак — отход в трюме: им нельзя строить и он не кормит свойства, пока нет расщепления.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_fuel_pump",
        "description": "Перекачать Protium (101) между трюмом и баком без изменения счёта леджера. Нужно свойство tank на корабле.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "direction": {
                    "type": "string",
                    "enum": ["to_tank", "to_cargo"],
                    "description": "to_tank — из трюма в бак; to_cargo — из бака в трюм.",
                },
                "amount": {
                    "type": "integer",
                    "minimum": 1,
                    "description": "Количество квантов Protium (> 0).",
                },
                "idempotency_key": {"type": "string", "description": "Опциональный ключ идемпотентности."},
            },
            "required": ["direction", "amount"],
            "additionalProperties": False,
        },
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
        "description": "Карточка сущности по id: имя, чертёж, стабильный глиф сектора, состав ячеек и свойства. id передавай строкой.",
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
    # --- Автоматизация ИИ (механика ai) ---
    {
        "name": "izotope_ai_status",
        "description": "Статус программы ИИ на объекте: включена ли, текущий шаг, статус/сообщение, список автоматизируемых свойств. Сначала проверь наличие свойства ai у объекта.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "entityId": {"type": "string", "description": "Id сущности строкой. Пусто — корабль агента."},
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_ai_set_program",
        "description": "Сохранить (и при желании запустить) программу ИИ на объекте со свойством ai. Шаги: fly_to {glyph}, mine {property}, wait {hours}. 1..20 шагов, name до 80 символов. У объекта должно быть свойство с ключом из списка автоматизируемых (automatable) для шага mine.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "entityId": {"type": "string", "description": "Id сущности строкой. Пусто — корабль агента."},
                "name": {"type": "string", "maxLength": 80, "description": "Название программы (до 80 символов)."},
                "repeat": {"type": "boolean", "description": "Повторять программу по завершении."},
                "steps": {
                    "type": "array",
                    "minItems": 1,
                    "maxItems": 20,
                    "description": "Шаги программы: fly_to (glyph), mine (property), wait (hours).",
                    "items": {
                        "type": "object",
                        "properties": {
                            "type": {"type": "string", "enum": ["fly_to", "mine", "wait"]},
                            "glyph": {"type": "string", "minLength": 1, "description": "Стабильный глиф целевого сектора целиком, ⟨...⟩ (для fly_to)."},
                            "hours": {"type": "integer", "minimum": 1, "maximum": 720, "description": "Часов ожидания (для wait)."},
                            "property": {"type": "string", "description": "Ключ свойства добычи, например mining.t1 (для mine)."},
                        },
                        "required": ["type"],
                        "additionalProperties": False,
                    },
                },
                "enabled": {"type": "boolean", "description": "Запустить программу (true) или оставить на паузе (false)."},
            },
            "required": ["steps"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_ai_control",
        "description": "Управление программой ИИ: pause (пауза), resume (продолжить), restart (перезапустить с первого шага).",
        "inputSchema": {
            "type": "object",
            "properties": {
                "action": {"type": "string", "enum": ["pause", "resume", "restart"]},
                "entityId": {"type": "string", "description": "Id сущности строкой. Пусто — корабль агента."},
            },
            "required": ["action"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_ai_clear_program",
        "description": "Очистить программу ИИ на объекте (удалить шаги).",
        "inputSchema": {
            "type": "object",
            "properties": {
                "entityId": {"type": "string", "description": "Id сущности строкой. Пусто — корабль агента."},
            },
            "additionalProperties": False,
        },
    },
    # --- Инструменты конструктора (лаборатория, порт 5180) ---
    {
        "name": "izotope_lab_mechanics",
        "description": "Конструктор: список ключей механик, у которых уже есть класс IMechanic (GET /api/dev/mechanics на порту 5180). Это единственный список «закон уже есть». Нет нужного ключа — СТОП: нужен код, конструктор закон не создаёт; не сохраняй свойство с выдуманным ключом.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_lab_materials",
        "description": "Конструктор: реестр 58 веществ с LedgerId, названиями, ярусами и рецептами (GET /api/dev/materials на порту 5180). Выбирай ledgerId отсюда. Рецепты, оси и имена веществ через MCP не сохраняются.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_lab_properties",
        "description": "Конструктор: список сохранённых карточек свойств (id, title, reader, params, substances) — GET /api/dev/properties на порту 5180. id отсюда нужны для property_ids чертежа.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_lab_blueprints",
        "description": "Конструктор: список лабораторных чертежей (blueprintId, name, category, roles) — GET /api/dev/blueprints на порту 5180.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "izotope_lab_preview_blueprint",
        "description": "Конструктор: предпросмотр чертежа без записи файла (POST /api/dev/blueprints/preview на порту 5180). Показывает массу, доли веществ и покрытие свойств. Сначала превью, потом izotope_lab_save_blueprint. При blueprint_id без category/roles берёт их из существующего чертежа.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "blueprint_id": {"type": "string", "description": "Существующий lab-id (bp_lab_…) для обновления; пусто — новый."},
                "name": {"type": "string", "minLength": 1, "maxLength": 80, "description": "Название чертежа."},
                "category": {
                    "type": "string",
                    "enum": ["Ship", "Hull", "Engine", "Scanner", "Tank", "LifeSupport", "Utility", "Custom", "Star", "Planet", "Base"],
                    "description": "Категория чертежа; по умолчанию Custom (при обновлении с blueprint_id берётся из существующего, если не передана).",
                },
                "nodes": {
                    "type": "array",
                    "minItems": 1,
                    "maxItems": 48,
                    "description": "Ячейки: вещество и масса строкой цифр (UInt128).",
                    "items": {
                        "type": "object",
                        "properties": {
                            "id": {"type": "integer", "description": "Уникальный id ячейки."},
                            "label": {"type": "string", "description": "Метка ячейки."},
                            "ledger_id": {"type": "integer", "description": "LedgerId вещества из izotope_lab_materials."},
                            "mass": {"type": "string", "description": "Масса ячейки строкой цифр, например \"42\"; \"0\" допустим вместе с random_mass."},
                            "random_mass": {
                                "type": "object",
                                "description": "Случайная масса ячейки: правило range (min/max/step) или weighted/choice (values). Числа допускаются строкой или целым.",
                                "properties": {
                                    "rule": {"type": "string", "enum": ["range", "weighted", "choice"]},
                                    "min": {"type": ["string", "integer"]},
                                    "max": {"type": ["string", "integer"]},
                                    "step": {"type": ["string", "integer"]},
                                    "values": {
                                        "type": "array",
                                        "items": {
                                            "oneOf": [
                                                {"type": ["string", "integer"]},
                                                {
                                                    "type": "object",
                                                    "properties": {
                                                        "value": {"type": ["string", "integer"]},
                                                        "weight": {"type": ["string", "integer"]},
                                                    },
                                                    "required": ["value"],
                                                    "additionalProperties": False,
                                                },
                                            ]
                                        },
                                    },
                                },
                                "required": ["rule"],
                                "additionalProperties": False,
                            },
                            "random_substance": {
                                "type": "object",
                                "description": "Случайный выбор вещества ячейки по тирам (качество), независимо от random_mass: ИЛИ T2 A, ИЛИ T3 B.",
                                "properties": {
                                    "rule": {"type": "string", "enum": ["choice", "weighted"]},
                                    "options": {
                                        "type": "array",
                                        "minItems": 1,
                                        "items": {
                                            "type": "object",
                                            "properties": {
                                                "ledger_id": {"type": "integer", "description": "LedgerId вещества из izotope_lab_materials."},
                                                "weight": {"type": ["string", "integer"], "description": "Вес варианта (больше нуля), по умолчанию 1."},
                                            },
                                            "required": ["ledger_id"],
                                            "additionalProperties": False,
                                        },
                                    },
                                },
                                "required": ["rule", "options"],
                                "additionalProperties": False,
                            },
                        },
                        "required": ["id", "label", "ledger_id", "mass"],
                        "additionalProperties": False,
                    },
                },
                "property_ids": {
                    "type": "array",
                    "items": {"type": "string"},
                    "description": "id свойств из izotope_lab_properties, подключённых к чертежу.",
                },
                "roles": {
                    "type": "array",
                    "items": {"type": "string"},
                    "description": "Роли чертежа (player_start, builder, base); можно пусто (при обновлении с blueprint_id берутся из существующего, если не переданы).",
                },
            },
            "required": ["nodes", "property_ids"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_lab_save_property",
        "description": "Конструктор: сохранить свойство в Data/game_properties.json через порт 5180 (POST без id, PUT с id). При обновлении с id без reader текущий ключ сохраняется; reader=\"\" осознанно сбрасывает в черновик; без id — создание, повтор title перезапишет свойство с тем же id, для правки передавай id из izotope_lab_properties. reader обязан быть пустым (черновик без закона) или из izotope_lab_mechanics; неизвестный ключ — отказ «нужен код», файл не пишется. substances — целые LedgerId из izotope_lab_materials без дублей. Idempotency-Key генерирует Python.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "id": {"type": "string", "description": "id существующего свойства (prop_n_…) для обновления (PUT); пусто — создание (POST, id из title; повтор title перезапишет свойство с тем же id)."},
                "title": {"type": "string", "minLength": 1, "description": "Название свойства."},
                "reader": {"type": "string", "description": "Ключ механики из izotope_lab_mechanics; пусто — черновик без закона. При обновлении с id не передавай поле, чтобы сохранить текущий ключ; явный \"\" сбрасывает в черновик."},
                "description": {"type": "string", "maxLength": 1000, "description": "Описание свойства (необязательно, до 1000 символов)."},
                "params": {
                    "type": "object",
                    "description": "Параметры механики: объект имя → значение строкой (числа и булевы приводятся к строке).",
                    "additionalProperties": {"type": ["string", "number", "boolean"]},
                },
                "substances": {
                    "type": "array",
                    "minItems": 1,
                    "items": {"type": "integer"},
                    "description": "Целые LedgerId веществ из izotope_lab_materials, без дублей.",
                },
            },
            "required": ["title", "substances"],
            "additionalProperties": False,
        },
    },
    {
        "name": "izotope_lab_save_blueprint",
        "description": "Конструктор: сохранить чертёж в Data/lab_blueprints.json через порт 5180 (PUT /api/dev/blueprints; PUT заменяет тело чертежа целиком). Сначала сам вызывает превью; если вещество свойства не покрыто на ≥ 1% (sharePermille < 10) или превью вернуло ошибку — не сохраняет и возвращает, какого вещества не хватает. При обновлении с blueprint_id category/roles наследуются из существующего чертежа, если не переданы. Это не установка на корабль и не стройка. Idempotency-Key генерирует Python.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "blueprint_id": {"type": "string", "description": "Существующий lab-id (bp_lab_…) для обновления; пусто — новый."},
                "name": {"type": "string", "minLength": 1, "maxLength": 80, "description": "Название чертежа (обязательно)."},
                "category": {
                    "type": "string",
                    "enum": ["Ship", "Hull", "Engine", "Scanner", "Tank", "LifeSupport", "Utility", "Custom", "Star", "Planet", "Base"],
                    "description": "Категория чертежа; по умолчанию Custom (при обновлении с blueprint_id берётся из существующего, если не передана).",
                },
                "nodes": {
                    "type": "array",
                    "minItems": 1,
                    "maxItems": 48,
                    "description": "Ячейки: вещество и масса строкой цифр (UInt128).",
                    "items": {
                        "type": "object",
                        "properties": {
                            "id": {"type": "integer", "description": "Уникальный id ячейки."},
                            "label": {"type": "string", "description": "Метка ячейки."},
                            "ledger_id": {"type": "integer", "description": "LedgerId вещества из izotope_lab_materials."},
                            "mass": {"type": "string", "description": "Масса ячейки строкой цифр, например \"42\"; \"0\" допустим вместе с random_mass."},
                            "random_mass": {
                                "type": "object",
                                "description": "Случайная масса ячейки: правило range (min/max/step) или weighted/choice (values). Числа допускаются строкой или целым.",
                                "properties": {
                                    "rule": {"type": "string", "enum": ["range", "weighted", "choice"]},
                                    "min": {"type": ["string", "integer"]},
                                    "max": {"type": ["string", "integer"]},
                                    "step": {"type": ["string", "integer"]},
                                    "values": {
                                        "type": "array",
                                        "items": {
                                            "oneOf": [
                                                {"type": ["string", "integer"]},
                                                {
                                                    "type": "object",
                                                    "properties": {
                                                        "value": {"type": ["string", "integer"]},
                                                        "weight": {"type": ["string", "integer"]},
                                                    },
                                                    "required": ["value"],
                                                    "additionalProperties": False,
                                                },
                                            ]
                                        },
                                    },
                                },
                                "required": ["rule"],
                                "additionalProperties": False,
                            },
                            "random_substance": {
                                "type": "object",
                                "description": "Случайный выбор вещества ячейки по тирам (качество), независимо от random_mass: ИЛИ T2 A, ИЛИ T3 B.",
                                "properties": {
                                    "rule": {"type": "string", "enum": ["choice", "weighted"]},
                                    "options": {
                                        "type": "array",
                                        "minItems": 1,
                                        "items": {
                                            "type": "object",
                                            "properties": {
                                                "ledger_id": {"type": "integer", "description": "LedgerId вещества из izotope_lab_materials."},
                                                "weight": {"type": ["string", "integer"], "description": "Вес варианта (больше нуля), по умолчанию 1."},
                                            },
                                            "required": ["ledger_id"],
                                            "additionalProperties": False,
                                        },
                                    },
                                },
                                "required": ["rule", "options"],
                                "additionalProperties": False,
                            },
                        },
                        "required": ["id", "label", "ledger_id", "mass"],
                        "additionalProperties": False,
                    },
                },
                "property_ids": {
                    "type": "array",
                    "items": {"type": "string"},
                    "description": "id свойств из izotope_lab_properties, подключённых к чертежу.",
                },
                "roles": {
                    "type": "array",
                    "items": {"type": "string"},
                    "description": "Роли чертежа (player_start, builder, base); можно пусто (при обновлении с blueprint_id берутся из существующего, если не переданы).",
                },
            },
            "required": ["name", "nodes", "property_ids"],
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


LAB_TOOL_NAMES = frozenset(
    tool["name"] for tool in TOOLS if str(tool["name"]).startswith("izotope_lab_")
)


AI_STEP_TYPES = ("fly_to", "mine", "wait")
AI_PROPERTY_KEY_RE = re.compile(r"^[a-z0-9_.-]{1,40}$")


def _ai_entity_id(args: dict[str, Any]) -> str | None:
    value = args.get("entityId", args.get("entity_id"))
    if value is None:
        return None
    text = str(value).strip()
    return text or None


def _is_int(value: Any) -> bool:
    return isinstance(value, int) and not isinstance(value, bool)


def build_ai_program(args: dict[str, Any]) -> tuple[dict[str, Any], bool | None]:
    """Проверяет шаги программы ИИ и собирает тело для ai_set_program."""
    name = args.get("name", "")
    if name is None:
        name = ""
    if not isinstance(name, str):
        raise ValueError("name программы должен быть строкой")
    name = name.strip()
    if len(name) > 80:
        raise ValueError("name программы: не длиннее 80 символов")

    repeat = args.get("repeat", False)
    if not isinstance(repeat, bool):
        raise ValueError("repeat должен быть true или false")

    enabled = args.get("enabled")
    if enabled is not None and not isinstance(enabled, bool):
        raise ValueError("enabled должен быть true или false")

    steps_raw = args.get("steps")
    if not isinstance(steps_raw, list) or not (1 <= len(steps_raw) <= 20):
        raise ValueError("steps: нужен массив из 1..20 шагов")

    steps: list[dict[str, Any]] = []
    for index, raw in enumerate(steps_raw, 1):
        if not isinstance(raw, dict):
            raise ValueError(f"шаг {index}: нужен объект")
        step_type = raw.get("type")
        if step_type not in AI_STEP_TYPES:
            raise ValueError(f"шаг {index}: type должен быть fly_to, mine или wait")
        if step_type == "fly_to":
            glyph = raw.get("glyph")
            if not isinstance(glyph, str) or not glyph.strip():
                raise ValueError(f"шаг {index} (fly_to): glyph должен быть непустым глифом сектора (⟨...⟩)")
            extra = set(raw) - {"type", "glyph"}
            if extra:
                raise ValueError(f"шаг {index} (fly_to): лишние поля {', '.join(sorted(extra))}")
            steps.append({"type": "fly_to", "glyph": glyph.strip()})
        elif step_type == "mine":
            prop = raw.get("property")
            if not isinstance(prop, str):
                raise ValueError(
                    f"шаг {index} (mine): property должен быть ключом свойства добычи mining.*, например mining.t1"
                )
            prop = prop.strip()
            if not prop.startswith("mining.") or len(prop) <= len("mining."):
                raise ValueError(
                    f"шаг {index} (mine): property должен начинаться с «mining.» и иметь непустой хвост, например mining.t1"
                )
            if not AI_PROPERTY_KEY_RE.match(prop):
                raise ValueError(
                    f"шаг {index} (mine): property должен быть ключом свойства добычи mining.*, например mining.t1"
                )
            extra = set(raw) - {"type", "property"}
            if extra:
                raise ValueError(f"шаг {index} (mine): лишние поля {', '.join(sorted(extra))}")
            steps.append({"type": "mine", "property": prop})
        else:
            hours = raw.get("hours")
            if not _is_int(hours) or not (1 <= hours <= 720):
                raise ValueError(f"шаг {index} (wait): hours должен быть целым числом 1..720")
            extra = set(raw) - {"type", "hours"}
            if extra:
                raise ValueError(f"шаг {index} (wait): лишние поля {', '.join(sorted(extra))}")
            steps.append({"type": "wait", "hours": hours})

    return {"name": name, "repeat": bool(repeat), "steps": steps}, enabled


def _existing_blueprint_for_update(lab: Any, args: dict[str, Any]) -> Any:
    """Читает существующий чертёж, если при обновлении не хватает category/roles."""
    if not needs_blueprint_inheritance(args):
        return None
    blueprint_id = str(args.get("blueprint_id")).strip()
    try:
        return lab.blueprint(blueprint_id)
    except IzotopeApiError as exc:
        if exc.status == 404:
            return None
        raise


def call_lab_tool(lab: Any, name: str, args: dict[str, Any]) -> Any:
    """Обработка инструментов конструктора (порт 5180). Ничего не пишет без проверок."""
    if name == "izotope_lab_mechanics":
        return lab.mechanics()
    if name == "izotope_lab_materials":
        return lab.materials()
    if name == "izotope_lab_properties":
        return lab.properties()
    if name == "izotope_lab_blueprints":
        return lab.blueprints()
    if name == "izotope_lab_preview_blueprint":
        existing = _existing_blueprint_for_update(lab, args)
        body = build_blueprint_request(args, require_name=False, existing=existing)
        return lab.preview_blueprint(body)
    if name == "izotope_lab_save_property":
        property_id, body, reader_supplied = validate_property_request(args)
        if property_id and not reader_supplied:
            body["reader"] = find_property_reader(lab.properties(), property_id)
        mechanics = lab.mechanics()
        ensure_reader_known(body["reader"], mechanics)
        materials = lab.materials()
        ensure_substances_known(body["substances"], materials)
        return lab.save_property(body, property_id=property_id)
    if name == "izotope_lab_save_blueprint":
        existing = _existing_blueprint_for_update(lab, args)
        body = build_blueprint_request(args, require_name=True, existing=existing)
        preview = lab.preview_blueprint(body)
        refusal = coverage_error_text(preview)
        if refusal:
            raise LabToolError(refusal)
        return lab.save_blueprint(body)
    raise ValueError(f"Неизвестный инструмент: {name}")


def call_tool(
    client: IzotopeClient,
    name: str,
    args: dict[str, Any],
    lab: Any | None = None,
) -> dict[str, Any]:
    try:
        if name in LAB_TOOL_NAMES:
            lab_client = lab if lab is not None else ConstructorClient()
            result = call_lab_tool(lab_client, name, args)
        elif name == "izotope_whoami":
            result = client.whoami()
        elif name == "izotope_clock":
            result = client.clock()
        elif name == "izotope_ship_status":
            result = client.ship_status()
        elif name == "izotope_fuel":
            result = client.fuel()
        elif name == "izotope_fuel_pump":
            result = client.fuel_pump(
                str(args["direction"]),
                args["amount"],
                args.get("idempotency_key"),
            )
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
        elif name == "izotope_ai_status":
            result = client.ai_status(_ai_entity_id(args))
        elif name == "izotope_ai_set_program":
            program, enabled = build_ai_program(args)
            result = client.ai_set_program(program, _ai_entity_id(args), enabled)
        elif name == "izotope_ai_control":
            result = client.ai_control(str(args["action"]), _ai_entity_id(args))
        elif name == "izotope_ai_clear_program":
            result = client.ai_clear_program(_ai_entity_id(args))
        else:
            msg = f"Неизвестный инструмент: {name}"
            append_audit_log(name, args, True, msg)
            return {"content": [{"type": "text", "text": msg}], "isError": True}

        append_audit_log(name, args, False, result)
        return {
            "content": [{"type": "text", "text": json.dumps(result, ensure_ascii=False, indent=2)}],
            "isError": False,
        }
    except LabToolError as exc:
        msg = f"Ошибка: {exc}"
        append_audit_log(name, args, True, msg)
        return {"content": [{"type": "text", "text": msg}], "isError": True}
    except IzotopeApiError as exc:
        msg = format_api_error(exc)
        append_audit_log(name, args, True, msg)
        return {"content": [{"type": "text", "text": msg}], "isError": True}
    except (KeyError, ValueError) as exc:
        msg = f"Ошибка: {exc}"
        append_audit_log(name, args, True, msg)
        return {"content": [{"type": "text", "text": msg}], "isError": True}


def handle_message(
    client: IzotopeClient,
    msg: dict[str, Any],
    lab: Any | None = None,
) -> dict[str, Any] | None:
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
            "result": call_tool(client, tool_name, tool_args, lab=lab),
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
    lab_client = ConstructorClient()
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

        resp = handle_message(client, msg, lab=lab_client)
        if resp is not None:
            sys.stdout.write(json.dumps(resp, ensure_ascii=False) + "\n")
            sys.stdout.flush()


if __name__ == "__main__":
    main()
