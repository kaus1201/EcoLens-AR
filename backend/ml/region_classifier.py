"""Recheck one uncertain, central YOLO-World proposal with local CLIP."""
from functools import lru_cache

import clip
import torch
from PIL import Image
from ultralytics.utils import WEIGHTS_DIR

from decision.rules_engine import load_rules
from ml.model_loader import vocabulary


@lru_cache(maxsize=1)
@torch.inference_mode()
def load_classifier():
    model, preprocess = clip.load("ViT-B/32", device="cpu", download_root=str(WEIGHTS_DIR / "clip"))
    prompts = vocabulary()
    prompts.update({"glass bottle": "bottle", "plastic bottle": "bottle"})
    # Give the classifier alternatives to forcing an everyday object into a waste class.
    negatives = ["empty background", "blank image", "wall", "hand", "floor", "other object"]
    tokens = clip.tokenize([f"a photo of a {name}" for name in [*prompts, *negatives]])
    text = torch.nn.functional.normalize(model.encode_text(tokens), dim=-1)
    return model, preprocess, text, [*prompts.values(), *negatives]


@torch.inference_mode()
def classify_region(image: Image.Image, bbox, threshold: float):
    model, preprocess, text, labels = load_classifier()
    # Include context around the proposed object before CLIP preprocessing.
    x1, y1, x2, y2 = bbox
    dx, dy = (x2 - x1) * 0.15, (y2 - y1) * 0.15
    crop = image.crop((max(0, x1-dx), max(0, y1-dy), min(image.width, x2+dx), min(image.height, y2+dy)))
    feature = torch.nn.functional.normalize(model.encode_image(preprocess(crop).unsqueeze(0)), dim=-1)
    logits = (100 * feature @ text.T)[0]
    score, index = logits.softmax(0).max(0)
    label = labels[index.item()]
    if label not in load_rules() or score.item() <= 0.5 or score.item() < threshold or logits[index].item() < 25:
        return None
    return {"label": label, "confidence": round(score.item(), 4), "bbox": bbox}
