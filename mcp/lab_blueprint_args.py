"""Разбор и проверка аргументов чертежа для `izotope_lab_preview_blueprint`/`save_blueprint`."""

from __future__ import annotations

import re
from typing import Any

from lab_validation import LabToolError

MAX_CELL_MASS = 10**30
_ASCII_DIGITS = re.compile(r"[0-9]+")

BLUEPRINT_CATEGORIES = (
    "Ship",
    "Hull",
    "Engine",
    "Scanner",
    "Tank",
    "LifeSupport",
    "Utility",
    "Custom",
    "Star",
    "Planet",
    "Base",
)


def needs_blueprint_inheritance(args: dict[str, Any]) -> bool:
    """Нужно ли читать существующий чертёж ради category/roles при обновлении."""
    blueprint_id = args.get("blueprint_id")
    if not isinstance(blueprint_id, str) or not blueprint_id.strip():
        return False
    category = args.get("category")
    category_missing = category is None or (isinstance(category, str) and not category.strip())
    return category_missing or args.get("roles") is None


def _parse_random_mass(node: dict[str, Any], index: int) -> dict[str, Any] | None:
    raw = node.get("random_mass")
    if raw is None:
        return None
    if not isinstance(raw, dict):
        raise LabToolError(f"nodes[{index}].random_mass: нужен объект RandomSpec")
    rule = raw.get("rule")
    if not isinstance(rule, str) or rule not in ("range", "weighted", "choice"):
        raise LabToolError(
            f"nodes[{index}].random_mass.rule: допустимо range, weighted или choice"
        )

    def mass_text(value: Any, field: str) -> str:
        if isinstance(value, bool) or not isinstance(value, (str, int)):
            raise LabToolError(f"nodes[{index}].random_mass.{field}: нужно целое число или строка цифр")
        text = str(value).strip()
        if not _ASCII_DIGITS.fullmatch(text):
            raise LabToolError(f"nodes[{index}].random_mass.{field}: только ASCII-цифры")
        number = int(text)
        if number > MAX_CELL_MASS:
            raise LabToolError(f"nodes[{index}].random_mass.{field}: больше MaxCellMass = 10^30")
        return str(number)

    if rule == "range":
        min_value = mass_text(raw.get("min", 0), "min")
        max_value = mass_text(raw.get("max", 0), "max")
        step = mass_text(raw.get("step", 1), "step")
        if int(min_value) <= 0 or int(min_value) > int(max_value):
            raise LabToolError(
                f"nodes[{index}].random_mass: min больше нуля и не больше max"
            )
        if int(step) <= 0:
            raise LabToolError(f"nodes[{index}].random_mass.step: шаг больше нуля")
        return {"rule": "range", "min": min_value, "max": max_value, "step": step, "values": []}

    values_raw = raw.get("values")
    if not isinstance(values_raw, list) or not values_raw:
        raise LabToolError(
            f"nodes[{index}].random_mass: для {rule} нужен непустой массив values"
        )
    values: list[dict[str, str]] = []
    for value_index, item in enumerate(values_raw):
        if isinstance(item, dict):
            if "value" not in item:
                raise LabToolError(
                    f"nodes[{index}].random_mass.values[{value_index}]: нет value"
                )
            value = mass_text(item.get("value"), f"values[{value_index}].value")
            weight = mass_text(item.get("weight", 1), f"values[{value_index}].weight")
        else:
            value = mass_text(item, f"values[{value_index}]")
            weight = "1"
        if int(value) <= 0:
            raise LabToolError(
                f"nodes[{index}].random_mass.values[{value_index}]: значение больше нуля"
            )
        if int(weight) <= 0:
            raise LabToolError(
                f"nodes[{index}].random_mass.values[{value_index}].weight: вес больше нуля"
            )
        values.append({"value": value, "weight": weight})
    return {"rule": rule, "min": "0", "max": "0", "step": "1", "values": values}


def _parse_random_substance(node: dict[str, Any], index: int) -> dict[str, Any] | None:
    raw = node.get("random_substance")
    if raw is None:
        return None
    if not isinstance(raw, dict):
        raise LabToolError(
            f"nodes[{index}].random_substance: нужен объект {{rule, options:[{{ledger_id, weight}}]}}"
        )
    rule = raw.get("rule", "choice")
    if not isinstance(rule, str) or rule not in ("choice", "weighted"):
        raise LabToolError(
            f"nodes[{index}].random_substance.rule: допустимо choice или weighted"
        )
    options_raw = raw.get("options")
    if not isinstance(options_raw, list) or not options_raw:
        raise LabToolError(
            f"nodes[{index}].random_substance.options: нужен непустой массив вариантов"
        )
    options: list[dict[str, Any]] = []
    seen_ledgers: set[int] = set()
    for option_index, item in enumerate(options_raw):
        if not isinstance(item, dict):
            raise LabToolError(
                f"nodes[{index}].random_substance.options[{option_index}]: нужен объект"
            )
        ledger = item.get("ledger_id")
        if isinstance(ledger, bool) or not isinstance(ledger, int) or ledger <= 0:
            raise LabToolError(
                f"nodes[{index}].random_substance.options[{option_index}].ledger_id: "
                "нужен целый положительный LedgerId"
            )
        if ledger in seen_ledgers:
            raise LabToolError(
                f"nodes[{index}].random_substance.options[{option_index}]: "
                f"вещество {ledger} повторяется"
            )
        seen_ledgers.add(ledger)
        weight_raw = item.get("weight", 1)
        if isinstance(weight_raw, bool) or not isinstance(weight_raw, (str, int)):
            raise LabToolError(
                f"nodes[{index}].random_substance.options[{option_index}].weight: "
                "нужно целое число или строка цифр"
            )
        weight_text = str(weight_raw).strip()
        if not _ASCII_DIGITS.fullmatch(weight_text) or int(weight_text) <= 0:
            raise LabToolError(
                f"nodes[{index}].random_substance.options[{option_index}].weight: "
                "вес больше нуля (строка цифр)"
            )
        options.append({"ledgerId": ledger, "weight": str(int(weight_text))})
    return {"rule": rule, "options": options}


def _parse_nodes(value: Any) -> list[dict[str, Any]]:
    if not isinstance(value, list) or not value:
        raise LabToolError("nodes: нужен непустой массив ячеек {id, label, ledger_id, mass}")
    nodes: list[dict[str, Any]] = []
    seen_ids: set[int] = set()
    for index, node in enumerate(value):
        if not isinstance(node, dict):
            raise LabToolError(f"nodes[{index}]: нужен объект {{id, label, ledger_id, mass}}")
        node_id = node.get("id")
        if isinstance(node_id, bool) or not isinstance(node_id, int):
            raise LabToolError(f"nodes[{index}].id: нужен целый id ячейки")
        if node_id in seen_ids:
            raise LabToolError(f"nodes[{index}].id: id ячейки {node_id} повторяется")
        seen_ids.add(node_id)

        label = node.get("label")
        if not isinstance(label, str) or not label.strip():
            raise LabToolError(f"nodes[{index}].label: нужна непустая строка метки")

        ledger_id = node.get("ledger_id")
        if isinstance(ledger_id, bool) or not isinstance(ledger_id, int):
            raise LabToolError(f"nodes[{index}].ledger_id: нужен целый LedgerId вещества")

        random_mass = _parse_random_mass(node, index)
        random_substance = _parse_random_substance(node, index)

        mass = node.get("mass")
        if isinstance(mass, bool):
            raise LabToolError(f"nodes[{index}].mass: масса — строка цифр (UInt128)")
        if isinstance(mass, int):
            mass = str(mass)
        if not isinstance(mass, str) or not mass.strip():
            raise LabToolError(f"nodes[{index}].mass: масса — непустая строка цифр (UInt128)")
        mass = mass.strip()
        if not _ASCII_DIGITS.fullmatch(mass):
            raise LabToolError(
                f"nodes[{index}].mass: масса должна состоять только из ASCII-цифр 0-9"
            )
        mass_value = int(mass)
        if mass_value < 0:
            raise LabToolError(f"nodes[{index}].mass: отрицательная масса недопустима")
        if mass_value == 0 and random_mass is None:
            raise LabToolError(
                f"nodes[{index}].mass: масса ячейки должна быть больше 0 (или укажите random_mass)"
            )
        if mass_value < 1 and random_substance is None and random_mass is None:
            raise LabToolError(f"nodes[{index}].mass: масса ячейки должна быть больше 0")
        if mass_value > MAX_CELL_MASS:
            raise LabToolError(
                f"nodes[{index}].mass: масса {mass_value} больше потолка MaxCellMass = 10^30"
            )

        parsed_node: dict[str, Any] = {
            "id": node_id,
            "label": label.strip(),
            "ledgerId": ledger_id,
            "mass": str(mass_value),
        }
        if random_mass is not None:
            parsed_node["randomMass"] = random_mass
        if random_substance is not None:
            parsed_node["randomSubstance"] = random_substance
        nodes.append(parsed_node)
    return nodes


def _parse_property_ids(value: Any) -> list[dict[str, str]]:
    if value is None:
        return []
    if not isinstance(value, list):
        raise LabToolError("property_ids: нужен массив id свойств из izotope_lab_properties")
    result: list[dict[str, str]] = []
    seen: set[str] = set()
    for index, item in enumerate(value):
        if not isinstance(item, str) or not item.strip():
            raise LabToolError(f"property_ids[{index}]: id свойства должен быть непустой строкой")
        prop_id = item.strip()
        if prop_id in seen:
            raise LabToolError(f"property_ids[{index}]: свойство '{prop_id}' указано дважды")
        seen.add(prop_id)
        result.append({"propertyId": prop_id})
    return result


def _parse_roles(value: Any) -> list[str]:
    if value is None:
        return []
    if not isinstance(value, list):
        raise LabToolError("roles: нужен массив строк ролей (player_start, builder, base)")
    roles: list[str] = []
    for index, item in enumerate(value):
        if not isinstance(item, str) or not item.strip():
            raise LabToolError(f"roles[{index}]: роль должна быть непустой строкой")
        roles.append(item.strip())
    return roles


def _category_of(args: dict[str, Any], existing: Any) -> str:
    category = args.get("category")
    if category is None or (isinstance(category, str) and not category.strip()):
        inherited = existing.get("category") if isinstance(existing, dict) else None
        if isinstance(inherited, str) and inherited.strip():
            category = inherited.strip()
        else:
            category = "Custom"
    if not isinstance(category, str):
        raise LabToolError("category: нужна строка категории чертежа")
    category = category.strip()
    if category not in BLUEPRINT_CATEGORIES:
        raise LabToolError(
            f"category: неизвестная категория '{category}'. Допустимо: "
            + ", ".join(BLUEPRINT_CATEGORIES)
        )
    return category


def _roles_of(args: dict[str, Any], existing: Any) -> list[str]:
    if args.get("roles") is not None:
        return _parse_roles(args.get("roles"))
    if isinstance(existing, dict) and isinstance(existing.get("roles"), list):
        return _parse_roles(existing.get("roles"))
    return []


def build_blueprint_request(
    args: dict[str, Any],
    require_name: bool = False,
    existing: Any = None,
) -> dict[str, Any]:
    """Преобразует аргументы инструмента preview/save в тело LabBlueprintRequest (camelCase).

    При обновлении существующего чертежа `existing` даёт недостающие category/roles.
    """
    name = args.get("name")
    if name is None:
        name = ""
    if not isinstance(name, str):
        raise LabToolError("name: название чертежа должно быть строкой")
    name = name.strip()
    if require_name and not name:
        raise LabToolError("name: для сохранения чертежа нужно название (1..80 символов)")

    blueprint_id = args.get("blueprint_id")
    if blueprint_id is None:
        blueprint_id = ""
    if not isinstance(blueprint_id, str):
        raise LabToolError("blueprint_id: id чертежа должен быть строкой (bp_lab_…)")

    return {
        "blueprintId": blueprint_id.strip(),
        "name": name,
        "category": _category_of(args, existing),
        "nodes": _parse_nodes(args.get("nodes")),
        "properties": _parse_property_ids(args.get("property_ids")),
        "roles": _roles_of(args, existing),
    }
