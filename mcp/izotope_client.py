"""HTTP-клиент к Izotope.Server без внешних зависимостей."""

from __future__ import annotations

import json
import os
import urllib.error
import urllib.parse
import urllib.request
import uuid
from pathlib import Path
from typing import Any


class IzotopeApiError(RuntimeError):
    """Ошибка ответа HTTP API сервера IZOTOPE."""

    def __init__(self, status: int, message: str, payload: Any = None) -> None:
        super().__init__(f"HTTP {status}: {message}")
        self.status = status
        self.payload = payload


class IzotopeClient:
    """Обёртка над игровыми эндпоинтами IZOTOPE (только глифы и действия игрока)."""

    def __init__(
        self,
        base_url: str | None = None,
        api_key: str | None = None,
        timeout: float = 15.0,
    ) -> None:
        self.base_url = (base_url or os.environ.get("IZOTOPE_BASE_URL") or "http://127.0.0.1:7777").rstrip("/")
        self._explicit_key = api_key or os.environ.get("IZOTOPE_API_KEY") or ""
        self._cached_key = self._explicit_key.strip()
        self.timeout = timeout

    def _resolve_api_key(self, force_refresh: bool = False) -> str:
        if self._cached_key and not force_refresh:
            return self._cached_key

        if self._explicit_key:
            self._cached_key = self._explicit_key.strip()
            return self._cached_key

        repo_root = Path(__file__).resolve().parent.parent

        # 1. Постоянный ключ AI-агента (отдельный игрок и корабль)
        agent_key_file = repo_root / ".agent_api_key"
        if agent_key_file.is_file():
            key = agent_key_file.read_text(encoding="utf-8").strip()
            if key:
                self._cached_key = key
                return self._cached_key

        # 2. Фолбэк на dev-key с сервера (если включён Auth:AutoLogin)
        try:
            data = self._raw_request("GET", "/api/auth/dev-key", auth=False)
            if isinstance(data, dict) and data.get("apiKey"):
                self._cached_key = str(data["apiKey"]).strip()
                return self._cached_key
        except IzotopeApiError:
            pass

        # 3. Фолбэк на ../.api_key
        key_file = repo_root / ".api_key"
        if key_file.is_file():
            key = key_file.read_text(encoding="utf-8").strip()
            if key:
                self._cached_key = key
                return self._cached_key

        raise IzotopeApiError(
            401,
            "API-ключ не найден. Задайте IZOTOPE_API_KEY или проверьте наличие .agent_api_key.",
        )

    def _raw_request(
        self,
        method: str,
        path: str,
        body: dict[str, Any] | None = None,
        auth: bool = True,
        idempotency_key: str | None = None,
    ) -> Any:
        url = f"{self.base_url}{path}"
        headers: dict[str, str] = {"Accept": "application/json"}
        data_bytes: bytes | None = None

        if auth:
            headers["Authorization"] = f"Bearer {self._resolve_api_key()}"
        if idempotency_key:
            headers["Idempotency-Key"] = idempotency_key
        if body is not None:
            headers["Content-Type"] = "application/json"
            data_bytes = json.dumps(body, ensure_ascii=False).encode("utf-8")

        req = urllib.request.Request(url, data=data_bytes, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=self.timeout) as resp:
                raw = resp.read().decode("utf-8")
                return json.loads(raw) if raw else {}
        except urllib.error.HTTPError as exc:
            raw = exc.read().decode("utf-8", errors="replace")
            try:
                payload = json.loads(raw) if raw else {}
            except json.JSONDecodeError:
                payload = {"raw": raw}
            msg = payload.get("error") if isinstance(payload, dict) else raw
            raise IzotopeApiError(exc.code, str(msg or exc.reason), payload) from exc
        except urllib.error.URLError as exc:
            raise IzotopeApiError(0, f"Не удалось подключиться к {self.base_url}: {exc.reason}") from exc

    def request(
        self,
        method: str,
        path: str,
        body: dict[str, Any] | None = None,
        idempotent: bool = False,
        idempotency_key: str | None = None,
    ) -> Any:
        idem = idempotency_key or (str(uuid.uuid4()) if idempotent else None)
        try:
            return self._raw_request(method, path, body=body, auth=True, idempotency_key=idem)
        except IzotopeApiError as exc:
            if exc.status == 401 and not self._explicit_key:
                self._resolve_api_key(force_refresh=True)
                return self._raw_request(method, path, body=body, auth=True, idempotency_key=idem)
            raise

    def whoami(self) -> Any:
        return self.request("GET", "/api/auth/me")

    def ship_status(self) -> Any:
        return self.request("GET", "/api/glyphs/self")

    def antenna_status(self) -> Any:
        return self.request("GET", "/api/antenna/status")

    def set_antenna(self, mode: str, idempotency_key: str | None = None) -> Any:
        return self.request(
            "POST",
            "/api/antenna/mode",
            body={"mode": mode},
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def scan(self) -> Any:
        return self.request("GET", "/api/scan")

    def set_course(self, glyph: str, idempotency_key: str | None = None) -> Any:
        """POST /api/glyphs/course — курс к фиксированной точке по координатному или объектному глифу."""
        return self.request(
            "POST",
            "/api/glyphs/course",
            body={"glyph": glyph},
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def set_heading(self, heading_deg: int, hours: int = 24, idempotency_key: str | None = None) -> Any:
        return self.request(
            "POST",
            "/api/glyphs/heading",
            body={"headingDeg": int(heading_deg), "hours": int(hours)},
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def events(self, limit: int = 100) -> Any:
        query = urllib.parse.urlencode({"limit": max(1, min(2000, int(limit)))})
        return self.request("GET", f"/api/events?{query}")

    def clock(self) -> Any:
        return self._raw_request("GET", "/api/turns/clock", auth=False)

    def fuel(self) -> Any:
        return self.request("GET", "/api/ship/fuel")

    def fuel_pump(self, direction: str, amount: int, idempotency_key: str | None = None) -> Any:
        """POST /api/mechanics/tank/execute — перекачка Protium между трюмом и баком."""
        if direction not in ("to_tank", "to_cargo"):
            raise ValueError(f"Неизвестное направление перекачки: {direction!r} (ожидается to_tank или to_cargo)")
        if not isinstance(amount, int) or isinstance(amount, bool) or amount <= 0:
            raise ValueError("amount: нужно положительное целое")
        return self.execute_mechanic(
            "tank",
            {"direction": direction, "amount": str(amount)},
            idempotency_key=idempotency_key,
        )

    def send_pulse(self, angle_start: int = 0, angle_end: int = 360, idempotency_key: str | None = None) -> Any:
        return self.request(
            "POST",
            "/api/scan/pulse",
            body={"angleStart": int(angle_start), "angleEnd": int(angle_end)},
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def send_chat(self, message: str, angle_start: int = 0, angle_end: int = 360, idempotency_key: str | None = None) -> Any:
        return self.request(
            "POST",
            "/api/scan/chat",
            body={"angleStart": int(angle_start), "angleEnd": int(angle_end), "message": message},
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def dev_tick(self, count: int = 1) -> Any:
        safe_count = max(1, min(24, int(count)))
        query = urllib.parse.urlencode({"count": safe_count})
        return self.request("POST", f"/api/admin/tick?{query}")

    # --- Blueprint API (чертежи и ТТХ корабля) ---

    def blueprints_catalog(self) -> Any:
        """GET /api/blueprints — каталог всех чертежей (корабли, модули, звёзды, планеты)."""
        return self._raw_request("GET", "/api/blueprints", auth=False)

    def ship_blueprint(self) -> Any:
        """GET /api/ship/blueprint — слоты корабля и ТТХ. maxSpeed берётся из свойства speed, если оно есть."""
        return self.request("GET", "/api/ship/blueprint")

    def cargo(self) -> Any:
        """GET /api/ship/cargo — трюм: вместимость, занято, строки веществ."""
        return self.request("GET", "/api/ship/cargo")

    def mechanics(self) -> Any:
        """GET /api/mechanics — ключи, параметры и команды живых механик."""
        return self._raw_request("GET", "/api/mechanics", auth=False)

    def construction_plan(self, blueprint_id: str, entity_id: str | None = None) -> Any:
        """GET /api/mechanics/construction/plan — минимум ячеек и хватает ли веществ в трюме."""
        query: dict[str, str] = {"blueprintId": blueprint_id}
        if entity_id:
            query["entityId"] = entity_id
        return self.request("GET", "/api/mechanics/construction/plan?" + urllib.parse.urlencode(query))

    def construction_status(self, entity_id: str | None = None) -> Any:
        """GET /api/mechanics/construction/status — очередь заказов строителя."""
        path = "/api/mechanics/construction/status"
        if entity_id:
            path += "?" + urllib.parse.urlencode({"entityId": entity_id})
        return self.request("GET", path)

    def world_entity(self, entity_id: str) -> Any:
        """GET /api/world/entity/{id} — чертёж, свойства и состав сущности. id строкой."""
        return self._raw_request("GET", f"/api/world/entity/{urllib.parse.quote(str(entity_id), safe='')}", auth=False)

    # --- Автоматизация ИИ (механика ai) ---

    def ai_status(self, entity_id: str | None = None) -> Any:
        """GET /api/mechanics/ai/status — статус программы ИИ и автоматизируемые свойства."""
        path = "/api/mechanics/ai/status"
        if entity_id:
            path += "?" + urllib.parse.urlencode({"entityId": str(entity_id)})
        return self.request("GET", path)

    def ai_set_program(
        self,
        program: dict[str, Any],
        entity_id: str | None = None,
        enabled: bool | None = None,
        idempotency_key: str | None = None,
    ) -> Any:
        """PUT /api/mechanics/ai/program — сохранить (и при желании запустить) программу ИИ.
        fly_to по объектному глифу фиксирует точку на момент сохранения."""
        body: dict[str, Any] = {"program": program}
        if entity_id:
            body["entityId"] = str(entity_id)
        if enabled is not None:
            body["enabled"] = bool(enabled)
        return self.request(
            "PUT",
            "/api/mechanics/ai/program",
            body=body,
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def ai_control(
        self,
        action: str,
        entity_id: str | None = None,
        idempotency_key: str | None = None,
    ) -> Any:
        """POST /api/mechanics/ai/control — pause/resume/restart программы ИИ."""
        if action not in ("pause", "resume", "restart"):
            raise ValueError(f"Неизвестное действие ИИ: {action!r} (ожидается pause, resume или restart)")
        body: dict[str, Any] = {"action": action}
        if entity_id:
            body["entityId"] = str(entity_id)
        return self.request(
            "POST",
            "/api/mechanics/ai/control",
            body=body,
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def ai_clear_program(self, entity_id: str | None = None, idempotency_key: str | None = None) -> Any:
        """DELETE /api/mechanics/ai/program — очистить программу ИИ."""
        path = "/api/mechanics/ai/program"
        if entity_id:
            path += "?" + urllib.parse.urlencode({"entityId": str(entity_id)})
        return self.request(
            "DELETE",
            path,
            idempotent=True,
            idempotency_key=idempotency_key,
        )

    def execute_mechanic(
        self,
        key: str,
        fields: dict[str, Any],
        entity_id: str | None = None,
        idempotency_key: str | None = None,
    ) -> Any:
        """POST /api/mechanics/{key}/execute — команда механики. У строителя должен быть этот ключ."""
        body: dict[str, Any] = {"fields": fields}
        if entity_id:
            body["entityId"] = entity_id
        return self.request(
            "POST",
            f"/api/mechanics/{urllib.parse.quote(key, safe='')}/execute",
            body=body,
            idempotent=True,
            idempotency_key=idempotency_key,
        )
