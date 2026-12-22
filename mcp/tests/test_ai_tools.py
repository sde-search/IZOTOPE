"""Автономные тесты клиента и MCP-инструментов автоматизации ИИ (механика ai)."""

from __future__ import annotations

import json
import sys
import tempfile
import unittest
from pathlib import Path

MCP_DIR = Path(__file__).resolve().parents[1]
if str(MCP_DIR) not in sys.path:
    sys.path.insert(0, str(MCP_DIR))

import server  # noqa: E402
from izotope_client import IzotopeClient  # noqa: E402


class RecordingClient(IzotopeClient):
    """Клиент, перехватывающий сырые HTTP-вызовы (без сети)."""

    def __init__(self) -> None:
        super().__init__(base_url="http://example.test", api_key="izo_test")
        self.calls: list[dict] = []

    def _raw_request(self, method, path, body=None, auth=True, idempotency_key=None):
        self.calls.append(
            {
                "method": method,
                "path": path,
                "body": body,
                "auth": auth,
                "idempotency_key": idempotency_key,
            }
        )
        return {"ok": True}


class ClientAiMethodsTests(unittest.TestCase):
    def setUp(self) -> None:
        self.client = RecordingClient()

    def test_ai_status_builds_query_only_when_entity_given(self) -> None:
        self.client.ai_status()
        self.client.ai_status("33720")
        first, second = self.client.calls
        self.assertEqual(first["method"], "GET")
        self.assertEqual(first["path"], "/api/mechanics/ai/status")
        self.assertIsNone(first["idempotency_key"])
        self.assertEqual(second["path"], "/api/mechanics/ai/status?entityId=33720")
        self.assertIsNone(second["idempotency_key"])

    def test_ai_set_program_sends_body_and_idempotency_key(self) -> None:
        program = {
            "name": "Бур",
            "repeat": True,
            "steps": [
                {"type": "fly_to", "glyph": "⟨g-target⟩"},
                {"type": "mine", "property": "mining.t1"},
            ],
        }
        self.client.ai_set_program(program)
        call = self.client.calls[-1]
        self.assertEqual(call["method"], "PUT")
        self.assertEqual(call["path"], "/api/mechanics/ai/program")
        self.assertEqual(call["body"], {"program": program})
        self.assertTrue(call["idempotency_key"])

        self.client.ai_set_program(program, entity_id="42", enabled=False)
        call = self.client.calls[-1]
        self.assertEqual(
            call["body"],
            {"program": program, "entityId": "42", "enabled": False},
        )
        self.assertTrue(call["idempotency_key"])
        self.assertNotEqual(
            self.client.calls[0]["idempotency_key"],
            self.client.calls[1]["idempotency_key"],
        )

    def test_ai_control_validates_action_and_sends_mode(self) -> None:
        for action in ("pause", "resume", "restart"):
            self.client.ai_control(action, "77")
            call = self.client.calls[-1]
            self.assertEqual(call["method"], "POST")
            self.assertEqual(call["path"], "/api/mechanics/ai/control")
            self.assertEqual(call["body"], {"action": action, "entityId": "77"})
            self.assertTrue(call["idempotency_key"])

        before = len(self.client.calls)
        with self.assertRaises(ValueError) as ctx:
            self.client.ai_control("explode")
        self.assertIn("pause", str(ctx.exception))
        self.assertEqual(len(self.client.calls), before)

    def test_ai_clear_program_uses_delete_with_query(self) -> None:
        self.client.ai_clear_program()
        self.client.ai_clear_program("33720")
        first, second = self.client.calls
        self.assertEqual(first["method"], "DELETE")
        self.assertEqual(first["path"], "/api/mechanics/ai/program")
        self.assertTrue(first["idempotency_key"])
        self.assertEqual(second["path"], "/api/mechanics/ai/program?entityId=33720")
        self.assertTrue(second["idempotency_key"])


class FakeGameClient:
    def __init__(self) -> None:
        self.calls: list[tuple] = []

    def ai_status(self, entity_id=None):
        self.calls.append(("ai_status", entity_id))
        return {"hasAiProperty": True, "status": "idle"}

    def ai_set_program(self, program, entity_id=None, enabled=None):
        self.calls.append(("ai_set_program", entity_id, enabled, program))
        return {"hasAiProperty": True, "program": program, "enabled": enabled}

    def ai_control(self, action, entity_id=None):
        self.calls.append(("ai_control", action, entity_id))
        return {"status": action}

    def ai_clear_program(self, entity_id=None):
        self.calls.append(("ai_clear_program", entity_id))
        return {"entityId": entity_id, "cleared": True}


class AiToolsTests(unittest.TestCase):
    def setUp(self) -> None:
        self._orig_log = server.LOG_FILE
        self._tmp = tempfile.TemporaryDirectory()
        server.LOG_FILE = Path(self._tmp.name) / "agent_actions.jsonl"
        self.game = FakeGameClient()

    def tearDown(self) -> None:
        server.LOG_FILE = self._orig_log
        self._tmp.cleanup()

    def call(self, tool: str, args: dict) -> dict:
        return server.call_tool(self.game, tool, args, lab=object())

    @staticmethod
    def text(result: dict) -> str:
        return result["content"][0]["text"]

    def test_schemas_present_and_closed(self) -> None:
        by_name = {tool["name"]: tool for tool in server.TOOLS}
        expected = {
            "izotope_ai_status",
            "izotope_ai_set_program",
            "izotope_ai_control",
            "izotope_ai_clear_program",
        }
        self.assertTrue(expected.issubset(by_name))
        for name in expected:
            self.assertIs(by_name[name]["inputSchema"].get("additionalProperties"), False, name)
        step_schema = by_name["izotope_ai_set_program"]["inputSchema"]["properties"]["steps"]["items"]
        self.assertIs(step_schema.get("additionalProperties"), False)
        self.assertEqual(set(step_schema["properties"]), {"type", "glyph", "hours", "property"})
        self.assertEqual(step_schema["properties"]["glyph"]["type"], "string")
        action_schema = by_name["izotope_ai_control"]["inputSchema"]["properties"]["action"]
        self.assertEqual(action_schema["enum"], ["pause", "resume", "restart"])

    def test_object_glyph_contract_is_described_for_course_and_fly_to(self) -> None:
        by_name = {tool["name"]: tool for tool in server.TOOLS}
        course = by_name["izotope_set_course"]
        self.assertIn("объектный", course["description"])
        self.assertIn("фиксирует точку", course["description"])
        self.assertIn("объектный", course["inputSchema"]["properties"]["glyph"]["description"])
        program = by_name["izotope_ai_set_program"]
        self.assertIn("объектный", program["description"])
        self.assertIn("без автоследования", program["description"])
        step_glyph = program["inputSchema"]["properties"]["steps"]["items"]["properties"]["glyph"]
        self.assertIn("объектный", step_glyph["description"])
        self.assertIn("фиксирует точку", step_glyph["description"])

    def test_ai_status_passes_entity(self) -> None:
        result = self.call("izotope_ai_status", {})
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.game.calls[-1], ("ai_status", None))

        result = self.call("izotope_ai_status", {"entityId": "33720"})
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.game.calls[-1], ("ai_status", "33720"))

    def test_ai_set_program_builds_default_and_full_program(self) -> None:
        steps = [
            {"type": "fly_to", "glyph": "⟨g-target⟩"},
            {"type": "mine", "property": "mining.t1"},
            {"type": "wait", "hours": 24},
        ]
        result = self.call("izotope_ai_set_program", {"steps": steps})
        self.assertFalse(result["isError"], self.text(result))
        _, entity_id, enabled, program = self.game.calls[-1]
        self.assertIsNone(entity_id)
        self.assertIsNone(enabled)
        self.assertEqual(program, {"name": "", "repeat": False, "steps": steps})

        trimmed = self.call("izotope_ai_set_program", {"steps": [{"type": "fly_to", "glyph": "  ⟨g-trim⟩  "}]})
        self.assertFalse(trimmed["isError"], self.text(trimmed))
        _, _, _, trimmed_program = self.game.calls[-1]
        self.assertEqual(trimmed_program["steps"], [{"type": "fly_to", "glyph": "⟨g-trim⟩"}])

        result = self.call(
            "izotope_ai_set_program",
            {
                "entityId": "42",
                "name": "Буровой бот",
                "repeat": True,
                "steps": steps,
                "enabled": True,
            },
        )
        self.assertFalse(result["isError"], self.text(result))
        _, entity_id, enabled, program = self.game.calls[-1]
        self.assertEqual(entity_id, "42")
        self.assertIs(enabled, True)
        self.assertEqual(
            program,
            {"name": "Буровой бот", "repeat": True, "steps": steps},
        )

    def test_ai_set_program_rejects_invalid_steps_before_client_call(self) -> None:
        bad_cases = [
            {"steps": []},
            {"steps": [{"type": "wait", "hours": 1}] * 21},
            {"steps": [{"type": "dance"}]},
            {"steps": [{"type": "fly_to"}]},
            {"steps": [{"type": "fly_to", "glyph": ""}]},
            {"steps": [{"type": "fly_to", "glyph": "   "}]},
            {"steps": [{"type": "fly_to", "glyph": 123}]},
            {"steps": [{"type": "fly_to", "x": 1, "y": 2}]},
            {"steps": [{"type": "fly_to", "glyph": "⟨g⟩", "x": 1}]},
            {"steps": [{"type": "fly_to", "glyph": "⟨g⟩", "hours": 3}]},
            {"steps": [{"type": "wait", "hours": 0}]},
            {"steps": [{"type": "wait", "hours": 721}]},
            {"steps": [{"type": "wait"}]},
            {"steps": [{"type": "mine"}]},
            {"steps": [{"type": "mine", "property": "Плохой ключ"}]},
            {"steps": [{"type": "mine", "property": "speed"}]},
            {"steps": [{"type": "mine", "property": "mining."}]},
            {"steps": [{"type": "mine", "property": "mining.t1", "glyph": "⟨g⟩"}]},
            {"steps": "mine"},
            {"steps": [{"type": "wait", "hours": 1}], "repeat": "yes"},
            {"steps": [{"type": "wait", "hours": 1}], "enabled": "yes"},
            {"steps": [{"type": "wait", "hours": 1}], "name": "x" * 81},
        ]
        for args in bad_cases:
            with self.subTest(args=args):
                self.game.calls.clear()
                result = self.call("izotope_ai_set_program", args)
                self.assertTrue(result["isError"], self.text(result))
                self.assertEqual(self.game.calls, [])

    def test_ai_control_and_clear_pass_arguments(self) -> None:
        result = self.call("izotope_ai_control", {"action": "pause", "entityId": "42"})
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.game.calls[-1], ("ai_control", "pause", "42"))

        result = self.call("izotope_ai_control", {"action": "resume"})
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.game.calls[-1], ("ai_control", "resume", None))

        result = self.call("izotope_ai_clear_program", {"entityId": "42"})
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.game.calls[-1], ("ai_clear_program", "42"))
        self.assertEqual(json.loads(self.text(result)), {"entityId": "42", "cleared": True})

        result = self.call("izotope_ai_clear_program", {})
        self.assertFalse(result["isError"], self.text(result))
        self.assertEqual(self.game.calls[-1], ("ai_clear_program", None))


if __name__ == "__main__":
    unittest.main()
