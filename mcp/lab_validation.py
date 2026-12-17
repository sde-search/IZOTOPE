"""Валидация аргументов свойства и общих значений инструментов `izotope_lab_*`.

Чистые функции без сети и без состояния. Закон механики — только класс `IMechanic`.
"""

from __future__ import annotations

from typing import Any

MAX_DESCRIPTION_LENGTH = 1000


class LabToolError(ValueError):
    """Ошибка валидации инструмента конструктора (до обращения к API)."""


def normalize_reader(value: Any) -> str:
    """Ключ механики нормализуется к нижнему регистру; пусто — черновик без закона."""
    if value is None:
        return ""
    if not isinstance(value, str):
        raise LabToolError("reader: нужна строка (ключ механики) или пусто")
    return value.strip().lower()


def mechanics_keys(mechanics: Any) -> set[str]:
    """Множество ключей из ответа GET /api/dev/mechanics (только классы IMechanic)."""
    if not isinstance(mechanics, list):
        raise LabToolError("GET /api/dev/mechanics вернул не список — чтение остановлено")
    keys: set[str] = set()
    for item in mechanics:
        if isinstance(item, dict):
            key = item.get("key")
            if isinstance(key, str) and key.strip():
                keys.add(key.strip().lower())
    return keys


def ensure_reader_known(reader: str, mechanics: Any) -> None:
    """Неизвестный ключ — отказ до POST/PUT: нужен код, конструктор закон не создаёт."""
    if not reader:
        return
    keys = mechanics_keys(mechanics)
    if reader in keys:
        return
    available = ", ".join(sorted(keys)) or "список пуст"
    raise LabToolError(
        f"Ключ механики '{reader}' не найден в GET /api/dev/mechanics: нужен код — "
        "конструктор закон не создаёт. Добавьте класс IMechanic в "
        "src/Izotope.Server/Features/Mechanics/<Имя>/ и только потом сохраняйте свойство "
        f"с этим ключом. Доступные живые ключи: {available}. "
        "Пустой reader разрешён только как черновик без закона."
    )


def materials_ids(materials: Any) -> set[int]:
    """Множество LedgerId из ответа GET /api/dev/materials (реестр 58 веществ)."""
    if not isinstance(materials, list):
        raise LabToolError("GET /api/dev/materials вернул не список — чтение остановлено")
    ids: set[int] = set()
    for item in materials:
        if not isinstance(item, dict):
            continue
        try:
            ids.add(int(item.get("ledgerId")))
        except (TypeError, ValueError):
            continue
    return ids


def ensure_substances_known(substances: list[int], materials: Any) -> None:
    """Все вещества должны быть из реестра 58; дубли уже проверены отдельно."""
    known = materials_ids(materials)
    if not known:
        raise LabToolError("Список веществ конструктора пуст — сохранение остановлено")
    unknown = [value for value in substances if value not in known]
    if unknown:
        raise LabToolError(
            "Вещества не из реестра конструктора: "
            + ", ".join(str(value) for value in unknown)
            + ". Выберите ledgerId из izotope_lab_materials."
        )


def parse_substances(value: Any) -> list[int]:
    """Массив целых LedgerId без дублей; на выходе — числа, не строки."""
    if not isinstance(value, list) or not value:
        raise LabToolError("substances: нужен непустой массив целых LedgerId из izotope_lab_materials")
    result: list[int] = []
    seen: set[int] = set()
    for item in value:
        if isinstance(item, bool) or not isinstance(item, int):
            raise LabToolError(
                f"substances: LedgerId должен быть целым числом, получено {item!r}"
            )
        if item in seen:
            raise LabToolError(f"substances: вещество {item} указано дважды")
        seen.add(item)
        result.append(item)
    return result


def normalize_params(value: Any) -> dict[str, str]:
    """Параметры механики — объект string→string; числа и булевы приводятся к строке."""
    if not isinstance(value, dict):
        raise LabToolError("params: нужен объект {имя параметра: значение}")
    result: dict[str, str] = {}
    for key, item in value.items():
        if not isinstance(key, str) or not key.strip():
            raise LabToolError("params: имя параметра должно быть непустой строкой")
        if isinstance(item, bool):
            result[key] = "true" if item else "false"
        elif isinstance(item, (int, float)):
            result[key] = str(item)
        elif isinstance(item, str):
            result[key] = item
        else:
            raise LabToolError(
                f"params['{key}']: значение должно быть строкой, числом или булевым"
            )
    return result


def validate_property_request(args: dict[str, Any]) -> tuple[str | None, dict[str, Any], bool]:
    """Проверяет форму аргументов save_property и собирает тело PropertyDraftRequest.

    Возвращает `(property_id | None, body, reader_supplied)`. Если `reader_supplied`
    ложно при заданном `id`, сервер обязан подставить текущий `reader` из свойства.
    Сетевые проверки (механики и реестр веществ) — отдельно.
    """
    title = args.get("title")
    if not isinstance(title, str) or not title.strip():
        raise LabToolError("title: укажите название свойства (непустая строка)")

    raw_id = args.get("id")
    property_id: str | None = None
    if raw_id is not None:
        if not isinstance(raw_id, str):
            raise LabToolError("id: id свойства должен быть строкой (prop_n_…), либо не передавайте его")
        if raw_id.strip():
            property_id = raw_id.strip()

    reader_supplied = args.get("reader") is not None
    reader = normalize_reader(args.get("reader")) if reader_supplied else ""
    substances = parse_substances(args.get("substances"))

    body: dict[str, Any] = {
        "title": title.strip(),
        "reader": reader,
        "substances": substances,
    }

    description = args.get("description")
    if description is not None:
        if not isinstance(description, str):
            raise LabToolError("description: нужна строка")
        if len(description) > MAX_DESCRIPTION_LENGTH:
            raise LabToolError(
                f"description: длиннее {MAX_DESCRIPTION_LENGTH} символов ({len(description)})"
            )
        body["description"] = description

    params = args.get("params")
    if params is not None:
        body["params"] = normalize_params(params)

    return property_id, body, reader_supplied


def find_property_reader(properties_payload: Any, property_id: str) -> str:
    """Находит текущее свойство по id в ответе GET /api/dev/properties и берёт его reader."""
    if not isinstance(properties_payload, dict):
        raise LabToolError("GET /api/dev/properties вернул неожиданный ответ — обновление остановлено")
    items = properties_payload.get("properties")
    if not isinstance(items, list):
        raise LabToolError(
            "GET /api/dev/properties не содержит списка properties — обновление остановлено"
        )
    for item in items:
        if isinstance(item, dict) and str(item.get("id")) == property_id:
            return normalize_reader(item.get("reader"))
    raise LabToolError(
        f"Свойство с id '{property_id}' не найдено в izotope_lab_properties — "
        "текущий ключ взять негде, PUT не отправлен. Укажи reader явно или проверь id."
    )
