"""Автономные тесты перекачки Protium трюм↔бак (issue #18)."""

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
        return {"applied": 1}


class FakeGameClient:
    def __init__(self) -> None:
        self.calls: list[tuple] = []

    def fuel_pump(self, direction, amount, idempotency_key=None):
        self.calls.append(("fuel_pump", direction, amount, idempotency_key))
        return {"mechanic": "tank", "applied": 1}


class FuelPumpClientTests(unittest.TestCase):
    def setUp(self) -> None:
        self.client = RecordingClient()

    def test_fuel_pump_sends_tank_execute_with_string_amount(self) -> None:
        self.client.fuel_pump("to_tank", 50)
        call = self.client.calls[-1]
        self.assertEqual(call["method"], "POST")
        self.assertEqual(call["path"], "/api/mechanics/tank/execute")
        self.assertEqual(call["body"], {"fields": {"direction": "to_tank", "amount": "50"}})
        self.assertTrue(call["idempotency_key"])
        self.assertTrue(call["auth"])

        self.client.fuel_pump("to_cargo", 7, idempotency_key="fixed-key")
        call = self.client.calls[-1]
        self.assertEqual(call["body"], {"fields": {"direction": "to_cargo", "amount": "7"}})
        self.assertEqual(call["idempotency_key"], "fixed-key")

    def test_fuel_pump_rejects_invalid_arguments_before_http(self) -> None:
        for direction, amount in (
            ("sideways", 1),
            ("to_tank", 0),
            ("to_tank", -5),
            ("to_tank", True),
            ("to_cargo", "10"),
        ):
            with self.subTest(direction=direction, amount=amount):
                before = len(self.client.calls)
                with self.assertRaises(ValueError):
                    self.client.fuel_pump(direction, amount)
                self.assertEqual(len(self.client.calls), before)


class FuelPumpToolTests(unittest.TestCase):
    def setUp(self) -> None:
        self._orig_log = server.LOG_FILE
        self._tmp = tempfile.TemporaryDirectory()
        server.LOG_FILE = Path(self._tmp.name) / "agent_actions.jsonl"
        self.game = FakeGameClient()

    def tearDown(self) -> None:
        server.LOG_FILE = self._orig_log
        self._tmp.cleanup()

    def test_schema_is_closed_and_has_direction_enum(self) -> None:
        tool = next(t for t in server.TOOLS if t["name"] == "izotope_fuel_pump")
        schema = tool["inputSchema"]
        self.assertIs(schema.get("additionalProperties"), False)
        self.assertEqual(schema["required"], ["direction", "amount"])
        self.assertEqual(schema["properties"]["direction"]["enum"], ["to_tank", "to_cargo"])
        self.assertEqual(schema["properties"]["amount"]["minimum"], 1)

    def test_tool_dispatches_to_client(self) -> None:
        result = server.call_tool(
            self.game,
            "izotope_fuel_pump",
            {"direction": "to_tank", "amount": 50, "idempotency_key": "k"},
            lab=object(),
        )
        self.assertFalse(result["isError"], result["content"][0]["text"])
        self.assertEqual(self.game.calls[-1], ("fuel_pump", "to_tank", 50, "k"))
        self.assertEqual(json.loads(result["content"][0]["text"]), {"mechanic": "tank", "applied": 1})


if __name__ == "__main__":
    unittest.main()
