"""Форматирование ошибок API и проверка покрытия свойств на превью чертежа."""

from __future__ import annotations

from typing import Any

from lab_validation import LabToolError

MINIMUM_SHARE_PERMILLE = 10


def format_api_error(exc: Any) -> str:
    """Текст ошибки API без дубля первой ошибки и без `HTTP 0:` для обрыва связи."""
    status = getattr(exc, "status", None)
    payload = getattr(exc, "payload", None)
    raw = str(exc)
    message = raw
    if isinstance(status, int):
        prefix = f"HTTP {status}: "
        if raw.startswith(prefix):
            message = raw[len(prefix):]
    if status == 0:
        text = f"Ошибка: {message}"
    else:
        text = f"Ошибка: {raw}"

    if isinstance(payload, dict):
        errors = payload.get("errors")
        if isinstance(errors, list):
            primary = str(payload.get("error") or "").strip()
            seen = {message.strip()}
            if primary:
                seen.add(primary)
            lines: list[str] = []
            for item in errors:
                line = str(item).strip()
                if not line or line in seen:
                    continue
                seen.add(line)
                lines.append(line)
            if lines:
                text += "\n" + "\n".join(f"- {line}" for line in lines)
    return text


def coverage_error_text(preview: Any) -> str:
    """Возвращает текст отказа, если в превью свойство не покрыто на ≥ 1%, иначе ''."""
    if not isinstance(preview, dict):
        raise LabToolError("Превью вернуло неожиданный ответ — сохранение остановлено")
    if "propertyScores" not in preview:
        raise LabToolError(
            "В ответе превью нет propertyScores — сохранение чертежа остановлено"
        )
    scores = preview.get("propertyScores")
    if not isinstance(scores, list):
        raise LabToolError("propertyScores в ответе превью не массив — сохранение остановлено")

    issues: list[str] = []
    for score in scores:
        if not isinstance(score, dict):
            continue
        prop_id = str(score.get("id") or "?")
        prop_title = str(score.get("title") or prop_id)
        label = f"свойство «{prop_title}» ({prop_id})"
        is_draft = score.get("draft") is True

        substance_issues = 0
        substances = score.get("substances")
        if isinstance(substances, list):
            for substance in substances:
                if not isinstance(substance, dict):
                    continue
                try:
                    share = int(substance.get("sharePermille", 0))
                except (TypeError, ValueError):
                    share = 0
                if share >= MINIMUM_SHARE_PERMILLE:
                    continue
                substance_issues += 1
                ledger_id = substance.get("ledgerId", "?")
                sub_name = str(substance.get("name") or "?")
                issues.append(
                    f"{label}: вещество {sub_name} (ledgerId={ledger_id}) — "
                    f"доля {share}‰, нужно ≥ {MINIMUM_SHARE_PERMILLE}‰ (1%)"
                )
        elif score.get("satisfied") is False:
            substance_issues += 1
            issues.append(f"{label}: список веществ отсутствует, свойство не покрыто")

        if substance_issues == 0 and score.get("satisfied") is False:
            issues.append(f"{label}: свойство не удовлетворено (satisfied=false)")
        if score.get("covered") is False and not is_draft:
            issues.append(f"{label}: свойство не покрыто ни одной ячейкой (covered=false)")

    if not issues:
        return ""
    return (
        "Чертёж не сохранён: вещество свойства не покрыто на ≥ 1% "
        "(sharePermille < 10).\n" + "\n".join(f"- {line}" for line in issues)
    )
