"""Model loading and caching utilities for EcoLens ML inference."""

from pathlib import Path
from threading import Lock
from typing import Dict

from ultralytics import YOLO, YOLOWorld

from decision.rules_engine import load_ignore_labels, load_rules

DEFAULT_MODEL_NAME = "yolov8s-worldv2.pt"

# Background prompts compete with waste labels and are filtered by the API.
def vocabulary() -> dict[str, str]:
    labels = [*load_rules(), *sorted(load_ignore_labels())]
    return {label.replace("_", " "): label for label in labels}


MODELS_DIR = Path(__file__).resolve().parent.parent / "models"

_MODEL_CACHE: Dict[str, YOLO] = {}
_CACHE_LOCK = Lock()


def load_model(model_name: str = DEFAULT_MODEL_NAME) -> YOLO:
    """Load and cache a pretrained YOLO model.

    If a bare model filename is provided (e.g. ``yolov8n.pt``), it is stored
    under ``backend/models/`` and auto-downloaded by Ultralytics if absent.
    """
    with _CACHE_LOCK:
        if model_name in _MODEL_CACHE:
            return _MODEL_CACHE[model_name]

        candidate = Path(model_name)
        if not candidate.is_absolute() and candidate.parent == Path("."):
            MODELS_DIR.mkdir(parents=True, exist_ok=True)
            model_path = str(MODELS_DIR / candidate.name)
        else:
            model_path = str(candidate)

        if candidate.name == DEFAULT_MODEL_NAME:
            model = YOLOWorld(model_path)
            prompts = vocabulary()
            model.set_classes(list(prompts))
            model.model.names = dict(enumerate(prompts.values()))
        else:
            model = YOLO(model_path)
        _MODEL_CACHE[model_name] = model
        return model
