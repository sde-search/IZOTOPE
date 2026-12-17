"""HTTP-клиент к dev-эндпоинтам конструктора IZOTOPE (порт 5180) без внешних зависимостей.

Игровой IzotopeClient сюда не переиспользуется: у него другой порт и ключ игрока.
Запись идёт в файлы `src/Izotope.Server/Data/` через `Izotope.Constructors`.
`Idempotency-Key` (uuid4) всегда генерируется здесь, модель его не передаёт.
"""

from __future__ import annotations

import json
import os
import urllib.error
import urllib.parse
import urllib.request
import uuid
from typing import Any

from izotope_client import IzotopeApiError


class ConstructorClient:
    """Клиент лаборатории: механики, материалы, свойства и чертежи."""

    def __init__(
        self,
        base_url: str | None = None,
        timeout: float = 15.0,
    ) -> None:
        self.base_url = (
            base_url
            or os.environ.get("IZOTOPE_CONSTRUCTORS_URL")
            or "http://127.0.0.1:5180"
        ).rstrip("/")
        self.timeout = timeout

    def _raw_request(
        self,
        method: str,
        path: str,
        body: dict[str, Any] | None = None,
        idempotency_key: str | None = None,
    ) -> Any:
        url = f"{self.base_url}{path}"
        headers: dict[str, str] = {"Accept": "application/json"}
        data_bytes: bytes | None = None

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
            raise IzotopeApiError(
                0,
                f"Не удалось подключиться к конструктору {self.base_url}: {exc.reason}",
            ) from exc

    def _request(
        self,
        method: str,
        path: str,
        body: dict[str, Any] | None = None,
        idempotent: bool = False,
    ) -> Any:
        idem = str(uuid.uuid4()) if idempotent else None
        return self._raw_request(method, path, body=body, idempotency_key=idem)

    def mechanics(self) -> Any:
        """GET /api/dev/mechanics — ключи, у которых уже есть класс IMechanic."""
        return self._request("GET", "/api/dev/mechanics")

    def materials(self) -> Any:
        """GET /api/dev/materials — реестр 58 веществ."""
        return self._request("GET", "/api/dev/materials")

    def properties(self) -> Any:
        """GET /api/dev/properties — сохранённые карточки свойств."""
        return self._request("GET", "/api/dev/properties")

    def blueprints(self) -> Any:
        """GET /api/dev/blueprints — список лабораторных чертежей."""
        return self._request("GET", "/api/dev/blueprints")

    def blueprint(self, blueprint_id: str) -> Any:
        """GET /api/dev/blueprints/{id} — один лабораторный чертёж."""
        quoted = urllib.parse.quote(str(blueprint_id), safe="")
        return self._request("GET", f"/api/dev/blueprints/{quoted}")

    def preview_blueprint(self, body: dict[str, Any]) -> Any:
        """POST /api/dev/blueprints/preview — расчёт без записи файла."""
        return self._request(
            "POST",
            "/api/dev/blueprints/preview",
            body=body,
            idempotent=True,
        )

    def save_blueprint(self, body: dict[str, Any]) -> Any:
        """PUT /api/dev/blueprints — запись в Data/lab_blueprints.json (и БД)."""
        return self._request(
            "PUT",
            "/api/dev/blueprints",
            body=body,
            idempotent=True,
        )

    def save_property(self, body: dict[str, Any], property_id: str | None = None) -> Any:
        """POST/PUT /api/dev/properties — запись в Data/game_properties.json."""
        if property_id:
            quoted = urllib.parse.quote(str(property_id), safe="")
            return self._request(
                "PUT",
                f"/api/dev/properties/{quoted}",
                body=body,
                idempotent=True,
            )
        return self._request(
            "POST",
            "/api/dev/properties",
            body=body,
            idempotent=True,
        )
