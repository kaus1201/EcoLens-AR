"""Export the Unity offline catalog from the backend's disposal rules."""

import json
from pathlib import Path

from decision.rules_engine import load_rules


def build_catalog():
    results = []
    for label, rule in sorted(load_rules().items()):
        condition = rule["default_condition"]
        results.append({
            "object": {"label": label},
            "condition": condition,
            "available_conditions": rule["available_conditions"],
            "recommendation": {
                **rule["conditions"][condition],
                "choices": rule["conditions"],
            },
        })
    return {"success": True, "results": results}


if __name__ == "__main__":
    project = Path(__file__).resolve().parents[1]
    target = project / "unity1/Assets/EcoLens/Resources/WasteCatalog.json"
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(
        json.dumps(build_catalog(), ensure_ascii=False, separators=(",", ":")),
        encoding="utf-8",
    )
