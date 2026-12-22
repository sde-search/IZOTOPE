"""Автономные тесты инструментов конструктора izotope_lab_* (без запуска конструктора)."""

from __future__ import annotations

import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

MCP_DIR = Path(__file__).resolve().parents[1]
if str(MCP_DIR) not in sys.path:
    sys.path.insert(0, str(MCP_DIR))

import constructor_client  # noqa: E402
import server  # noqa: E402
from constructor_client import ConstructorClient  # noqa: E402
from izotope_client import IzotopeApiError  # noqa: E402
from lab_coverage import format_api_error  # noqa: E402

OLD_TOOL_NAMES = {
    "izotope_whoami",
    "izotope_clock",
    "izotope_ship_status",
    "izotope_fuel",
    "izotope_fuel_pump",
    "izotope_events",
    "izotope_antenna_status",
    "izotope_set_antenna",
    "izotope_scan",
    "izotope_set_course",
    "izotope_set_heading",
    "izotope_send_pulse",
    "izotope_send_chat",
    "izotope_dev_tick",
    "izotope_blueprints_catalog",
    "izotope_ship_blueprint",
    "izotope_cargo",
    "izotope_mechanics",
    "izotope_construction_plan",
    "izotope_construction_status",
    "izotope_entity",
    "izotope_execute_mechanic",
}

AI_TOOL_NAMES = {
    "izotope_ai_status",
    "izotope_ai_set_program",
    "izotope_ai_control",
    "izotope_ai_clear_program",
}

LAB_TOOL_NAMES = {
    "izotope_lab_mechanics",
    "izotope_lab_materials",
    "izotope_lab_properties",
    "izotope_lab_blueprints",
    "izotope_lab_preview_blueprint",
    "izotope_lab_save_property",
    "izotope_lab_save_blueprint",
}


class FakeLabClient:
    def __init__(self) -> None:
        self.calls: list[tuple] = []
        self.mechanics_response = [
            {"key": "speed", "title": "движение", "parameters": []},
            {"key": "tank", "title": "бак", "parameters": []},
        ]
        self.materials_response = [
            {"ledgerId": 1, "name": "T0_precursor00"},
            {"ledgerId": 101, "name": "T1_compound00"},
            {"ledgerId": 216, "name": "T2_material15"},
        ]
        self.properties_response = {"properties": []}
        self.blueprints_response = []
        self.blueprint_responses: dict[str, dict] = {}
        self.blueprint_error: Exception | None = None
        self.preview_response: dict = {"propertyScores": []}
        self.preview_error: Exception | None = None
        self.save_property_response: dict = {"id": "prop_n_test", "title": "Тест"}
        self.save_blueprint_response: dict = {"blueprintId": "bp_lab_test", "saved": True}

    def mechanics(self):
        self.calls.append(("mechanics",))
        return self.mechanics_response

    def materials(self):
        self.calls.append(("materials",))
        return self.materials_response

    def properties(self):
        self.calls.append(("properties",))
        return self.properties_response

    def blueprints(self):
        self.calls.append(("blueprints",))
        return self.blueprints_response

    def blueprint(self, blueprint_id):
        self.calls.append(("blueprint", blueprint_id))
        if self.blueprint_error is not None:
            raise self.blueprint_error
        return self.blueprint_responses.get(
            blueprint_id,
            {"blueprintId": blueprint_id, "category": "Custom", "roles": []},
        )

    def preview_blueprint(self, body):
        self.calls.append(("preview_blueprint", body))
        if self.preview_error is not None:
            raise self.preview_error
        return self.preview_response

    def save_property(self, body, property_id=None):
        self.calls.append(("save_property", property_id, body))
        return self.save_property_response

    def save_blueprint(self, body):
        self.calls.append(("save_blueprint", body))
        return self.save_blueprint_response

    def called(self, name: str) -> list[tuple]:
        return [call for call in self.calls if call[0] == name]


class LabToolsTestBase(unittest.TestCase):
    def setUp(self) -> None:
        self._orig_log = server.LOG_FILE
        self._tmp = tempfile.TemporaryDirectory()
        server.LOG_FILE = Path(self._tmp.name) / "agent_actions.jsonl"
        self.game = object()
        self.lab = FakeLabClient()

    def tearDown(self) -> None:
        server.LOG_FILE = self._orig_log
        self._tmp.cleanup()

    def call(self, tool: str, args: dict) -> dict:
        return server.call_tool(self.game, tool, args, lab=self.lab)

    @staticmethod
    def text(result: dict) -> str:
        return result["content"][0]["text"]


class SchemaAndDispatchTests(LabToolsTestBase):
    def test_tools_list_has_33_tools_and_closed_schemas(self) -> None:
        tools = server.TOOLS
        names = {tool["name"] for tool in tools}
        self.assertEqual(len(tools), 33)
        self.assertTrue(OLD_TOOL_NAMES.issubset(names))
        self.assertTrue(AI_TOOL_NAMES.issubset(names))
        self.assertTrue(LAB_TOOL_NAMES.issubset(names))
        for tool in tools:
            self.assertIs(tool["inputSchema"].get("additionalProperties"), False, tool["name"])

    def test_read_tools_call_constructor_and_write_audit_log(self) -> None:
        for tool, expected in (
            ("izotope_lab_mechanics", self.lab.mechanics_response),
            ("izotope_lab_materials", self.lab.materials_response),
            ("izotope_lab_properties", self.lab.properties_response),
            ("izotope_lab_blueprints", self.lab.blueprints_response),
        ):
            result = self.call(tool, {})
            self.assertFalse(result["isError"])
            self.assertEqual(json.loads(self.text(result)), expected)
        log_lines = server.LOG_FILE.read_text(encoding="utf-8").strip().splitlines()
        self.assertEqual(len(log_lines), 4)
        entry = json.loads(log_lines[0])
        self.assertEqual(entry["tool"], "izotope_lab_mechanics")
        self.assertFalse(entry["isError"])

    def test_mechanics_description_says_stop_without_key(self) -> None:
        tool = next(t for t in server.TOOLS if t["name"] == "izotope_lab_mechanics")
        description = tool["description"].lower()
        self.assertIn("нужен код", description)
        self.assertIn("конструктор закон не создаёт", description)


class PreviewBlueprintTests(LabToolsTestBase):
    def test_preview_transforms_snake_case_to_api_camel_case(self) -> None:
        self.lab.preview_response = {
            "blueprintId": "bp_lab_n_1",
            "propertyScores": [],
        }
        result = self.call(
            "izotope_lab_preview_blueprint",
            {
                "name": "Корабль",
                "category": "Ship",
                "nodes": [
                    {"id": 1, "label": "Протий", "ledger_id": 101, "mass": "42"},
                    {"id": 2, "label": "Опора", "ledger_id": 1, "mass": 7},
                ],
                "property_ids": ["prop_n_speed"],
                "roles": ["player_start"],
            },
        )
        self.assertFalse(result["isError"])
        self.assertEqual(self.lab.called("save_blueprint"), [])
        preview_body = self.lab.called("preview_blueprint")[0][1]
        self.assertEqual(
            preview_body,
            {
                "blueprintId": "",
                "name": "Корабль",
                "category": "Ship",
                "nodes": [
                    {"id": 1, "label": "Протий", "ledgerId": 101, "mass": "42"},
                    {"id": 2, "label": "Опора", "ledgerId": 1, "mass": "7"},
                ],
                "properties": [{"propertyId": "prop_n_speed"}],
                "roles": ["player_start"],
            },
        )

    def test_preview_rejects_non_ascii_or_non_digit_mass_before_network(self) -> None:
        for bad_mass in ("12abc", "²", "١٢", "-5", "0"):
            with self.subTest(mass=bad_mass):
                self.lab.calls.clear()
                result = self.call(
                    "izotope_lab_preview_blueprint",
                    {
                        "nodes": [{"id": 1, "label": "x", "ledger_id": 101, "mass": bad_mass}],
                        "property_ids": [],
                    },
                )
                self.assertTrue(result["isError"], bad_mass)
                text = self.text(result)
                self.assertTrue("цифр" in text or "больше 0" in text, text)
                self.assertEqual(self.lab.calls, [])

    def test_preview_transforms_random_mass_and_random_substance(self) -> None:
        self.lab.preview_response = {"blueprintId": "bp_lab_n_2", "propertyScores": []}
        result = self.call(
            "izotope_lab_preview_blueprint",
            {
                "name": "Случайная звезда",
                "category": "Star",
                "nodes": [
                    {
                        "id": 1,
                        "label": "Корона",
                        "ledger_id": 101,
                        "mass": "0",
                        "random_mass": {"rule": "range", "min": 10, "max": "20", "step": 2},
                        "random_substance": {
                            "rule": "weighted",
                            "options": [
                                {"ledger_id": 104, "weight": 3},
                                {"ledger_id": 301, "weight": "7"},
                            ],
                        },
                    },
                    {
                        "id": 2,
                        "label": "Примеси",
                        "ledger_id": 110,
                        "mass": "5",
                        "random_substance": {
                            "rule": "choice",
                            "options": [{"ledger_id": 106}, {"ledger_id": 107, "weight": 1}],
                        },
                    },
                ],
                "property_ids": [],
            },
        )
        self.assertFalse(result["isError"], self.text(result))
        body = self.lab.called("preview_blueprint")[0][1]
        first, second = body["nodes"]
        self.assertEqual(
            first["randomMass"],
            {"rule": "range", "min": "10", "max": "20", "step": "2", "values": []},
        )
        self.assertEqual(
            first["randomSubstance"],
            {
                "rule": "weighted",
                "options": [
                    {"ledgerId": 104, "weight": "3"},
                    {"ledgerId": 301, "weight": "7"},
                ],
            },
        )
        self.assertEqual(
            second["randomSubstance"],
            {
                "rule": "choice",
                "options": [
                    {"ledgerId": 106, "weight": "1"},
                    {"ledgerId": 107, "weight": "1"},
                ],
            },
        )

    def test_preview_rejects_zero_mass_without_random_mass(self) -> None:
        result = self.call(
            "izotope_lab_preview_blueprint",
            {
                "nodes": [{"id": 1, "label": "x", "ledger_id": 101, "mass": "0"}],
                "property_ids": [],
            },
        )
        self.assertTrue(result["isError"])
        self.assertIn("random_mass", self.text(result))
        self.assertEqual(self.lab.calls, [])

    def test_preview_rejects_random_substance_duplicates_or_zero_weight(self) -> None:
        bad_cases = [
            [
                {"ledger_id": 201, "weight": 1},
                {"ledger_id": 201, "weight": 1},
            ],
            [{"ledger_id": 201, "weight": 0}],
            [],
        ]
        for options in bad_cases:
            with self.subTest(options=options):
                result = self.call(
                    "izotope_lab_preview_blueprint",
                    {
                        "nodes": [
                            {
                                "id": 1,
                                "label": "Корона",
                                "ledger_id": 101,
                                "mass": "1",
                                "random_substance": {"rule": "weighted", "options": options},
                            }
                        ],
                        "property_ids": [],
                    },
                )
                self.assertTrue(result["isError"], self.text(result))
                self.assertEqual(self.lab.calls, [])

    def test_preview_rejects_mass_above_max_cell_mass(self) -> None:
        too_big = str(10**30 + 1)
        result = self.call(
            "izotope_lab_preview_blueprint",
            {
                "nodes": [{"id": 1, "label": "x", "ledger_id": 101, "mass": too_big}],
                "property_ids": [],
            },
        )
        self.assertTrue(result["isError"])
        self.assertIn("10^30", self.text(result))
        self.assertEqual(self.lab.calls, [])

    def test_preview_accepts_max_cell_mass(self) -> None:
        result = self.call(
            "izotope_lab_preview_blueprint",
            {
                "nodes": [{"id": 1, "label": "x", "ledger_id": 101, "mass": str(10**30)}],
                "property_ids": [],
            },
        )
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.lab.called("preview_blueprint")[0][1]["nodes"][0]["mass"], str(10**30))

    def test_preview_update_inherits_category_and_roles_from_existing_blueprint(self) -> None:
        self.lab.blueprint_responses["bp_lab_old"] = {
            "blueprintId": "bp_lab_old",
            "category": "Base",
            "roles": ["builder"],
        }
        result = self.call(
            "izotope_lab_preview_blueprint",
            {
                "blueprint_id": "bp_lab_old",
                "nodes": [{"id": 1, "label": "Протий", "ledger_id": 101, "mass": "42"}],
                "property_ids": [],
            },
        )
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.lab.called("blueprint"), [("blueprint", "bp_lab_old")])
        body = self.lab.called("preview_blueprint")[0][1]
        self.assertEqual(body["category"], "Base")
        self.assertEqual(body["roles"], ["builder"])


class SavePropertyTests(LabToolsTestBase):
    def test_unknown_reader_rejected_without_write(self) -> None:
        result = self.call(
            "izotope_lab_save_property",
            {"title": "Сканер", "reader": "scanner", "substances": [101]},
        )
        self.assertTrue(result["isError"])
        text = self.text(result)
        self.assertIn("нужен код", text)
        self.assertIn("конструктор закон не создаёт", text)
        self.assertIn("scanner", text)
        self.assertEqual(self.lab.called("save_property"), [])

    def test_valid_create_normalizes_reader_params_and_substances(self) -> None:
        result = self.call(
            "izotope_lab_save_property",
            {
                "title": " Скорость ",
                "reader": " Speed ",
                "description": "Описание",
                "params": {"base": 42, "flag": True},
                "substances": [101],
            },
        )
        self.assertFalse(result["isError"], self.text(result))
        saves = self.lab.called("save_property")
        self.assertEqual(len(saves), 1)
        self.assertIsNone(saves[0][1])
        body = saves[0][2]
        self.assertEqual(body["title"], "Скорость")
        self.assertEqual(body["reader"], "speed")
        self.assertEqual(body["description"], "Описание")
        self.assertEqual(body["params"], {"base": "42", "flag": "true"})
        self.assertEqual(body["substances"], [101])
        self.assertIsInstance(body["substances"][0], int)

    def test_update_with_id_and_explicit_empty_reader_sets_draft(self) -> None:
        result = self.call(
            "izotope_lab_save_property",
            {"id": "prop_n_abc", "title": "Черновик", "reader": "", "substances": [101]},
        )
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.lab.called("properties"), [])
        saves = self.lab.called("save_property")
        self.assertEqual(saves[0][1], "prop_n_abc")
        body = saves[0][2]
        self.assertEqual(body["reader"], "")
        self.assertNotIn("description", body)
        self.assertNotIn("params", body)

    def test_update_without_reader_inherits_current_reader(self) -> None:
        self.lab.properties_response = {
            "properties": [
                {
                    "id": "prop_n_abc",
                    "title": "Скорость",
                    "reader": "speed",
                    "params": {"base": "42"},
                    "substances": ["101"],
                }
            ]
        }
        result = self.call(
            "izotope_lab_save_property",
            {"id": "prop_n_abc", "title": "Скорость", "substances": [101]},
        )
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(len(self.lab.called("properties")), 1)
        saves = self.lab.called("save_property")
        self.assertEqual(saves[0][1], "prop_n_abc")
        body = saves[0][2]
        self.assertEqual(body["reader"], "speed")
        self.assertNotIn("description", body)
        self.assertNotIn("params", body)

    def test_update_with_missing_id_fails_before_put(self) -> None:
        self.lab.properties_response = {"properties": []}
        result = self.call(
            "izotope_lab_save_property",
            {"id": "prop_n_missing", "title": "Скорость", "substances": [101]},
        )
        self.assertTrue(result["isError"])
        self.assertIn("prop_n_missing", self.text(result))
        self.assertIn("не найдено", self.text(result))
        self.assertEqual(self.lab.called("save_property"), [])

    def test_create_without_id_and_reader_is_draft(self) -> None:
        result = self.call(
            "izotope_lab_save_property",
            {"title": "Черновик", "substances": [101]},
        )
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.lab.called("properties"), [])
        saves = self.lab.called("save_property")
        self.assertIsNone(saves[0][1])
        self.assertEqual(saves[0][2]["reader"], "")

    def test_unknown_substance_rejected_without_write(self) -> None:
        result = self.call(
            "izotope_lab_save_property",
            {"title": "Чужое", "reader": "speed", "substances": [999]},
        )
        self.assertTrue(result["isError"])
        self.assertIn("999", self.text(result))
        self.assertEqual(self.lab.called("save_property"), [])

    def test_duplicate_substance_rejected_without_write(self) -> None:
        result = self.call(
            "izotope_lab_save_property",
            {"title": "Дубль", "reader": "speed", "substances": [101, 101]},
        )
        self.assertTrue(result["isError"])
        self.assertIn("дважды", self.text(result))
        self.assertEqual(self.lab.called("save_property"), [])


class SaveBlueprintTests(LabToolsTestBase):
    def _args(self) -> dict:
        return {
            "name": "Тестовый чертёж",
            "category": "Custom",
            "nodes": [{"id": 1, "label": "Протий", "ledger_id": 101, "mass": "42"}],
            "property_ids": ["prop_n_speed"],
        }

    def test_preview_error_stops_before_save_and_shows_all_errors(self) -> None:
        self.lab.preview_error = IzotopeApiError(
            400,
            "В чертеже нет ячейки, содержащей вещество 101 (минимум 1%)",
            {
                "error": "В чертеже нет ячейки, содержащей вещество 101 (минимум 1%)",
                "errors": [
                    "В чертеже нет ячейки, содержащей вещество 101 (минимум 1%)",
                    "Вторая ошибка",
                ],
            },
        )
        result = self.call("izotope_lab_save_blueprint", self._args())
        self.assertTrue(result["isError"])
        text = self.text(result)
        self.assertIn("минимум 1%", text)
        self.assertIn("Вторая ошибка", text)
        self.assertEqual(text.count("В чертеже нет ячейки, содержащей вещество 101 (минимум 1%)"), 1)
        self.assertEqual(self.lab.called("save_blueprint"), [])

    def test_draft_property_with_covered_substances_is_saved(self) -> None:
        self.lab.preview_response = {
            "propertyScores": [
                {
                    "id": "prop_n_draft",
                    "title": "Черновик",
                    "draft": True,
                    "status": "draft",
                    "covered": False,
                    "satisfied": True,
                    "substances": [
                        {"ledgerId": 101, "name": "T1_compound00", "sharePermille": 1000},
                    ],
                }
            ]
        }
        result = self.call("izotope_lab_save_blueprint", self._args())
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(len(self.lab.called("save_blueprint")), 1)

    def test_draft_property_with_low_share_still_blocks(self) -> None:
        self.lab.preview_response = {
            "propertyScores": [
                {
                    "id": "prop_n_draft",
                    "title": "Черновик",
                    "draft": True,
                    "status": "draft",
                    "covered": False,
                    "satisfied": True,
                    "substances": [
                        {"ledgerId": 101, "name": "T1_compound00", "sharePermille": 9},
                    ],
                }
            ]
        }
        result = self.call("izotope_lab_save_blueprint", self._args())
        self.assertTrue(result["isError"])
        self.assertIn("9‰", self.text(result))
        self.assertEqual(self.lab.called("save_blueprint"), [])

    def test_non_draft_uncovered_property_blocks_even_with_full_share(self) -> None:
        for status in ("pending", "active"):
            with self.subTest(status=status):
                self.lab.calls.clear()
                self.lab.preview_response = {
                    "propertyScores": [
                        {
                            "id": "prop_n_live",
                            "title": "Живое",
                            "draft": False,
                            "status": status,
                            "covered": False,
                            "satisfied": True,
                            "substances": [
                                {"ledgerId": 101, "name": "T1_compound00", "sharePermille": 1000},
                            ],
                        }
                    ]
                }
                result = self.call("izotope_lab_save_blueprint", self._args())
                self.assertTrue(result["isError"])
                self.assertIn("covered=false", self.text(result))
                self.assertEqual(self.lab.called("save_blueprint"), [])

    def test_update_blueprint_without_category_or_roles_inherits_existing(self) -> None:
        self.lab.blueprint_responses["bp_lab_old"] = {
            "blueprintId": "bp_lab_old",
            "category": "Base",
            "roles": ["builder", "base"],
        }
        self.lab.preview_response = {"propertyScores": []}
        args = {
            "blueprint_id": "bp_lab_old",
            "name": "Станция",
            "nodes": [{"id": 1, "label": "Опора", "ledger_id": 1, "mass": "100"}],
            "property_ids": [],
        }
        result = self.call("izotope_lab_save_blueprint", args)
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.lab.called("blueprint"), [("blueprint", "bp_lab_old")])
        preview_body = self.lab.called("preview_blueprint")[0][1]
        save_body = self.lab.called("save_blueprint")[0][1]
        for body in (preview_body, save_body):
            self.assertEqual(body["blueprintId"], "bp_lab_old")
            self.assertEqual(body["category"], "Base")
            self.assertEqual(body["roles"], ["builder", "base"])

    def test_update_blueprint_404_falls_back_to_defaults(self) -> None:
        self.lab.blueprint_error = IzotopeApiError(404, "Лабораторный чертёж не найден", {"error": "Лабораторный чертёж не найден"})
        self.lab.preview_response = {"propertyScores": []}
        result = self.call(
            "izotope_lab_save_blueprint",
            {
                "blueprint_id": "bp_lab_new_but_preset",
                "name": "Новый",
                "nodes": [{"id": 1, "label": "Опора", "ledger_id": 1, "mass": "100"}],
                "property_ids": [],
            },
        )
        self.assertFalse(result["isError"], self.text(result))
        save_body = self.lab.called("save_blueprint")[0][1]
        self.assertEqual(save_body["category"], "Custom")
        self.assertEqual(save_body["roles"], [])

    def test_share_below_ten_permille_stops_save_and_lists_substance(self) -> None:
        self.lab.preview_response = {
            "propertyScores": [
                {
                    "id": "prop_n_speed",
                    "title": "Скорость",
                    "satisfied": False,
                    "covered": True,
                    "substances": [
                        {"ledgerId": 101, "name": "T1_compound00", "sharePermille": 9},
                    ],
                }
            ]
        }
        result = self.call("izotope_lab_save_blueprint", self._args())
        self.assertTrue(result["isError"])
        text = self.text(result)
        for fragment in ("prop_n_speed", "Скорость", "101", "T1_compound00", "9‰"):
            self.assertIn(fragment, text)
        self.assertEqual(len(self.lab.called("preview_blueprint")), 1)
        self.assertEqual(self.lab.called("save_blueprint"), [])

    def test_covered_preview_allows_save_after_preview(self) -> None:
        self.lab.preview_response = {
            "propertyScores": [
                {
                    "id": "prop_n_speed",
                    "title": "Скорость",
                    "satisfied": True,
                    "covered": True,
                    "substances": [
                        {"ledgerId": 101, "name": "T1_compound00", "sharePermille": 10},
                    ],
                }
            ]
        }
        result = self.call(
            "izotope_lab_save_blueprint",
            {**self._args(), "blueprint_id": "bp_lab_old"},
        )
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(len(self.lab.called("preview_blueprint")), 1)
        saves = self.lab.called("save_blueprint")
        self.assertEqual(len(saves), 1)
        self.assertEqual(saves[0][1]["blueprintId"], "bp_lab_old")
        self.assertEqual(saves[0][1]["properties"], [{"propertyId": "prop_n_speed"}])
        self.assertEqual(json.loads(self.text(result)), self.lab.save_blueprint_response)

    def test_save_requires_name_and_does_not_call_preview(self) -> None:
        args = self._args()
        args.pop("name")
        result = self.call("izotope_lab_save_blueprint", args)
        self.assertTrue(result["isError"])
        self.assertIn("name", self.text(result))
        self.assertEqual(self.lab.calls, [])


class FormatErrorTests(unittest.TestCase):
    def test_connection_error_has_no_http_zero(self) -> None:
        exc = IzotopeApiError(0, "Не удалось подключиться к конструктору http://127.0.0.1:5180: refused")
        text = format_api_error(exc)
        self.assertEqual(
            text,
            "Ошибка: Не удалось подключиться к конструктору http://127.0.0.1:5180: refused",
        )
        self.assertNotIn("HTTP 0", text)

    def test_first_error_not_duplicated_and_rest_kept(self) -> None:
        exc = IzotopeApiError(
            400,
            "Ошибка A",
            {"error": "Ошибка A", "errors": ["Ошибка A", "Ошибка B", "Ошибка C"]},
        )
        text = format_api_error(exc)
        self.assertEqual(text.count("Ошибка A"), 1)
        self.assertIn("- Ошибка B", text)
        self.assertIn("- Ошибка C", text)


class ConstructorClientTests(unittest.TestCase):
    class _FakeResponse:
        def __init__(self, payload: dict) -> None:
            self._body = json.dumps(payload).encode("utf-8")

        def read(self) -> bytes:
            return self._body

        def __enter__(self):
            return self

        def __exit__(self, exc_type, exc, tb):
            return False

    def test_default_url_is_constructor_port_5180(self) -> None:
        with mock.patch.dict(os.environ, {}, clear=True):
            client = ConstructorClient()
        self.assertEqual(client.base_url, "http://127.0.0.1:5180")

    def test_env_overrides_constructor_url_and_put_generates_idempotency_key(self) -> None:
        with mock.patch.dict(
            os.environ,
            {"IZOTOPE_CONSTRUCTORS_URL": "http://localhost:5180/"},
            clear=True,
        ):
            client = ConstructorClient()
        self.assertEqual(client.base_url, "http://localhost:5180")
        with mock.patch.object(
            constructor_client.urllib.request,
            "urlopen",
            return_value=self._FakeResponse({"ok": True}),
        ) as urlopen:
            result = client.save_property(
                {"title": "T", "reader": "", "substances": [101]},
                property_id="prop_n_1",
            )
        self.assertEqual(result, {"ok": True})
        request = urlopen.call_args.args[0]
        self.assertEqual(request.get_method(), "PUT")
        self.assertEqual(request.full_url, "http://localhost:5180/api/dev/properties/prop_n_1")
        headers = {key.lower(): value for key, value in request.headers.items()}
        self.assertTrue(headers.get("idempotency-key"))
        self.assertEqual(request.get_header("Content-type"), "application/json")

    def test_preview_and_post_property_generate_distinct_keys(self) -> None:
        client = ConstructorClient("http://127.0.0.1:5180")
        keys: list[str] = []

        def fake_urlopen(request, timeout=0):
            headers = {key.lower(): value for key, value in request.headers.items()}
            keys.append(headers.get("idempotency-key", ""))
            return self._FakeResponse({"propertyScores": []})

        with mock.patch.object(constructor_client.urllib.request, "urlopen", side_effect=fake_urlopen):
            client.preview_blueprint({"name": "x"})
            client.save_blueprint({"name": "x"})
            client.save_property({"title": "x"})
        self.assertEqual(len(keys), 3)
        self.assertTrue(all(keys))
        self.assertEqual(len(set(keys)), 3)

    def test_game_client_port_unchanged(self) -> None:
        from izotope_client import IzotopeClient

        with mock.patch.dict(os.environ, {}, clear=True):
            game = IzotopeClient()
        self.assertEqual(game.base_url, "http://127.0.0.1:7777")


if __name__ == "__main__":
    unittest.main()
