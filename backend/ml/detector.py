"""Standalone YOLO object detection module for EcoLens."""

from pathlib import Path
from typing import Any, Dict, List, Union

import numpy as np
from PIL import Image

from decision.rules_engine import is_ignored_label
from ml.model_loader import load_model
from ml.region_classifier import classify_region
from ml.specialist import RESCAN, VERIFY_CELL, classify_focus

ImageInput = Union[str, Path, np.ndarray, Image.Image]


def detect_objects(
    image_path_or_array: ImageInput,
    confidence_threshold: float = 0.4,
) -> List[Dict[str, Any]]:
    """Run YOLO-World with local waste and object classification on an image path, PIL Image, or numpy array.

    Args:
        image_path_or_array: Path to an image file, a PIL Image, or a numpy array.
        confidence_threshold: Minimum confidence score in [0.0, 1.0].

    Returns:
        List of detection dictionaries, each containing:
            - label (str): Predicted class label.
            - confidence (float): Detection confidence score.
            - bbox (list[float]): Bounding box [x1, y1, x2, y2] in pixel coords.
    """
    if not 0.0 <= confidence_threshold <= 1.0:
        raise ValueError(
            f"confidence_threshold must be between 0.0 and 1.0, got {confidence_threshold}"
        )

    source: Any = image_path_or_array
    if isinstance(source, (str, Path)):
        image_path = Path(source)
        if not image_path.is_file():
            raise FileNotFoundError(f"Image file not found: {image_path}")
        source = str(image_path)
    elif not isinstance(source, (np.ndarray, Image.Image)):
        raise TypeError(
            "image_path_or_array must be a file path, PIL.Image.Image, or numpy.ndarray"
        )

    # A weak box can localize a close-up for CLIP, but never passes as a detection.
    result = load_model().predict(
        source=source, conf=min(0.005, confidence_threshold), verbose=False, max_det=60
    )[0]
    world = [d for d in _above_threshold(result, confidence_threshold)
             if not is_ignored_label(d["label"])]
    central = _central_box(result)
    proposals = [central] if central else []
    # Keep the extra specialist work bounded on crowded frames.
    for detection in world:
        box = detection["bbox"]
        if (len(proposals) < 3 and detection["label"] in {"battery", "bottle", "glass_jar"}
                and not any(_same_region(box, other) for other in proposals)):
            proposals.append(box)

    detections = [d for d in world if d["label"] != "battery"]
    blocked = []
    if proposals:
        frame = Image.fromarray(result.orig_img[:, :, ::-1])
        for box in proposals:
            focus = _verify_proposal(frame, box, confidence_threshold, box == central)
            if focus is RESCAN:
                blocked.append(box)
            elif focus:
                detections = [d for d in detections if not _same_region(box, d["bbox"])]
                detections.insert(0, focus)

    # Legacy detections can still contribute a distinct familiar object when
    # the open-vocabulary detector already found something elsewhere.
    if len(detections) < 3 or blocked:
        threshold = max(0.6, confidence_threshold)
        legacy = load_model("yolov8n.pt").predict(source=source, conf=threshold, verbose=False)[0]
        alternatives = _above_threshold(legacy, threshold)
        for item in alternatives:
            label = item["label"]
            item["label"] = {"cell phone": "cell_phone", "remote": "remote_control"}.get(label, label)
        familiar = [d for d in alternatives if d["label"] in {"book", "bottle", "cup"}]
        if detections or familiar or blocked:
            detections.extend(familiar)
        elif central:
            candidate = classify_region(frame, central, confidence_threshold)
            detections = [candidate] if candidate and candidate["label"] != "battery" else alternatives
        else:
            detections = alternatives

    selected = []
    for item in detections:
        box = item["bbox"]
        if not any(_same_region(box, other) for other in blocked) and not any(
            _same_region(box, other["bbox"]) for other in selected
        ):
            selected.append(item)
    return sorted(selected, key=lambda item: item["confidence"], reverse=True)


def _verify_proposal(frame, box, threshold, central):
    x1, y1, x2, y2 = box
    use_frame = central and (x2 - x1) * (y2 - y1) >= 0.35 * frame.width * frame.height
    focus = classify_focus(frame if use_frame else frame.crop(box), box, threshold)
    if focus is VERIFY_CELL:
        candidate = classify_region(frame, box, threshold)
        return candidate if candidate and candidate["label"] == "battery" else RESCAN
    return focus


def _same_region(a, b):
    """Suppress overlapping predictions of the same physical object."""
    width = max(0, min(a[2], b[2]) - max(a[0], b[0]))
    height = max(0, min(a[3], b[3]) - max(a[1], b[1]))
    overlap = width * height
    area_a = (a[2] - a[0]) * (a[3] - a[1])
    area_b = (b[2] - b[0]) * (b[3] - b[1])
    return overlap > 0 and overlap >= 0.55 * (area_a + area_b - overlap)


def _above_threshold(result, threshold):
    detections = []
    for box in result.boxes:
        confidence = box.conf.item()
        if confidence >= threshold:
            detections.append({
                "label": result.names[int(box.cls.item())],
                "confidence": round(confidence, 4),
                "bbox": [round(v, 2) for v in box.xyxy[0].tolist()],
            })
    return sorted(detections, key=lambda item: item["confidence"], reverse=True)


def _central_box(result):
    height, width = result.orig_shape
    for box in result.boxes:
        x1, y1, x2, y2 = box.xyxy[0].tolist()
        centered = x1 <= width / 2 <= x2 and y1 <= height / 2 <= y2
        if centered and (x2 - x1) * (y2 - y1) >= 0.12 * width * height:
            return [round(v, 2) for v in (x1, y1, x2, y2)]
    return None
