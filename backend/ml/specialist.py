"""Verify a central YOLO proposal using a waste ViT and focused CLIP prompts."""
from collections import defaultdict
from math import sqrt
from functools import lru_cache
from pathlib import Path

from PIL import Image, ImageOps
import torch
import clip
from torchvision.transforms.functional import to_tensor
from transformers import ViTForImageClassification
from ml.region_classifier import load_classifier
from ml.model_loader import vocabulary

# Distinguish a risky conflict from a routine specialist miss (None).
RESCAN = object()
VERIFY_CELL = object()

PROMPTS = {
    "battery": "AA AAA alkaline batteries or a lithium coin cell",
    "power_bank": "portable USB power bank charger",
    "cell_phone": "smartphone mobile phone",
    "keyboard": "computer keyboard",
    "mouse": "wireless computer mouse",
    "glass_bottle": "glass wine or beer bottle",
    "glass_jar": "glass jar with a lid",
    "plastic_bottle": "plastic water or soda bottle",
    "metal_can": "aluminum beverage can or canned food tin",
    "food_wrapper": "plastic snack wrapper or chip bag",
    "cardboard": "cardboard packaging box",
}


# A single short prompt can identify the wrong part of a package (e.g. its print).
# Compete against descriptions of the whole object in several common forms.
DESCRIPTIONS = {
    "cardboard": ["flattened brown corrugated cardboard", "torn cardboard box",
                  "empty paperboard product box", "printed cardboard food packaging carton"],
    "food_wrapper": ["crumpled foil snack packet", "candy bar wrapper",
                     "empty plastic food packaging pouch", "bag of chips"],
    "battery": ["cylindrical AA battery", "loose household batteries", "coin cell battery"],
    "cell_phone": ["mobile phone with a touchscreen", "back of a smartphone with cameras"],
    "power_bank": ["portable external battery pack with USB ports"],
    "mouse": ["computer mouse with scroll wheel"],
    "glass_bottle": ["empty clear glass liquor bottle", "glass beverage bottle"],
    "plastic_bottle": ["crushed plastic PET bottle", "clear plastic drink bottle with a screw cap"],
    "glass_jar": ["empty glass food jar", "open glass jam jar"],
}


@lru_cache(maxsize=1)
@torch.inference_mode()
def specialist():
    path = Path(__file__).resolve().parents[1] / "weights" / "waste-vit"
    if not (path / "model.safetensors").is_file():
        raise FileNotFoundError("Run python setup_waste_model.py before starting EcoLens")
    net = ViTForImageClassification.from_pretrained(
        path, local_files_only=True, use_safetensors=True
    ).eval()
    model, preprocess, _, _ = load_classifier()
    prompts = {**vocabulary(), **{v: k for k, v in PROMPTS.items()}}
    for s in ("blank background", "hand", "wall", "floor", "unrelated object", "table"):
        prompts[s] = s
    original_count = len(prompts)
    for label, names in DESCRIPTIONS.items():
        prompts.update(dict.fromkeys(names, label))
    text = model.encode_text(clip.tokenize([f"a photo of a {p}" for p in prompts]))
    return net, model, preprocess, torch.nn.functional.normalize(text, dim=-1), list(prompts.values()), original_count


@torch.inference_mode()
def classify_focus(image, bbox, threshold):
    net, model, preprocess, text, labels, original_count = specialist()
    # The ViT checkpoint uses 224px bilinear resizing, mean and std 0.5.
    pixels = to_tensor(image.resize((224, 224), Image.Resampling.BILINEAR))
    probs = net((pixels.unsqueeze(0) - 0.5) * 2).logits[0].softmax(0)
    materials = defaultdict(float)
    for i, value in enumerate(probs.tolist()):
        name = net.config.id2label[i]
        materials["glass" if name.endswith("-glass") else name] += value

    # CLIP normally center-crops: also vote with the full silhouette of tall
    # bottles and wide electronics so ports, lids and screens remain visible.
    views = [preprocess(image)]
    if max(image.size) > 1.15 * min(image.size):
        views.append(preprocess(ImageOps.pad(image, (224, 224), color=(124, 116, 104))))
    features = torch.nn.functional.normalize(model.encode_image(torch.stack(views)), dim=-1)
    feature = features.mean(dim=0, keepdim=True)
    logits = (100 * feature @ text.T)[0]
    # Pool before softmax so repeated prompts cannot multiply a class vote.
    pooled = {}
    for key, value in zip(labels, logits.tolist()):
        pooled[key] = max(value, pooled.get(key, -float("inf")))
    votes = defaultdict(float, zip(pooled, torch.tensor(list(pooled.values())).softmax(0).tolist()))
    label, score = decide(materials, votes)
    # Retain the original center-view evidence. A tiny cell may be diluted
    # by padding and by competition from the extra packaging descriptions.
    center = (100 * features[0] @ text[:original_count].T).softmax(0)
    cell = sum(prob for name, prob in zip(labels, center.tolist()) if name == "battery")
    if label != "battery":
        if votes["battery"] >= 0.50:
            return VERIFY_CELL
        if materials["battery"] >= 0.88 and cell >= 0.45 and votes["battery"] >= 0.05:
            label, score = "battery", sqrt(cell * materials["battery"])
        elif battery_conflict(materials["battery"], cell, votes, label):
            return RESCAN
    if label is None or score < threshold:
        return None
    result = {"label": label, "confidence": round(score, 4), "bbox": bbox}
    if label in ("glass_bottle", "plastic_bottle"):
        result.update(label="bottle", material=label.split("_")[0])
    return result


def battery_conflict(material, center, votes, label):
    """Block ordinary disposal and fallback when a battery remains plausible."""
    # Cylindrical cells and cans can share a strong metal signal. Do not
    # route an ambiguous shape to ordinary packaging on that basis alone.
    cans = votes["metal_can"] + votes["tin_can"] + votes["soda_can"]
    if votes["battery"] >= 0.20 and cans >= 0.20 and label not in ELECTRONICS:
        return True
    if material < 0.8:
        return False
    if votes["battery"] >= 0.20 and (not label or votes[label] < 2 * votes["battery"]):
        return True
    if material >= 0.88 and center >= 0.12:
        return label not in ELECTRONICS or votes[label] < 0.48
    return False


ELECTRONICS = {"keyboard", "mouse", "cell_phone", "power_bank", "phone_charger",
               "laptop", "headphones", "usb_cable", "remote_control", "tablet"}


def decide(m, v):
    """Gate closed-set material predictions with independent object evidence."""
    best = max(v, key=v.get)
    if best in ELECTRONICS:
        if v[best] >= 0.40 and v[best] >= 1.5 * v["battery"]:
            return best, v[best]
    # The material model lacks electronics. Require object evidence as well.
    if (best == "battery" and v["battery"] >= 0.25 and m["battery"] >= 0.50) or (
        m["battery"] >= 0.95 and v["battery"] >= 0.17 and v[best] < 0.40
    ):
        return "battery", sqrt(v["battery"] * m["battery"])

    glass = v["glass_bottle"]
    plastic = v["plastic_bottle"]
    bottle = v["bottle"] + glass + plastic
    jar = v["glass_jar"]
    if jar > max(glass * 0.75, plastic, v["bottle"] * 0.5) and jar >= 0.15:
        if m["glass"] >= 0.45 or jar >= 0.60:
            return "glass_jar", sqrt(jar * m["glass"]) if m["glass"] >= 0.45 else jar
    if bottle >= 0.28 and bottle > jar:
        # Generic bottle evidence supports shape only. Require agreement
        # before inferring a material when specific text evidence conflicts.
        for kind, direct, other in (("glass", glass, plastic), ("plastic", plastic, glass)):
            material = m[kind]
            if direct >= 0.55 or (material >= 0.65 and other < 0.35):
                return kind + "_bottle", sqrt(bottle * (material + direct + v["bottle"]) / 2)
        if bottle >= 0.50:
            return "bottle", bottle
    cans = v["tin_can"] + v["soda_can"] + v["metal_can"]
    if cans >= 0.65 or (m["metal"] >= 0.75 and cans > 0.15):
        label = "soda_can" if v["soda_can"] > v["tin_can"] else "tin_can"
        return label, sqrt(cans * m["metal"]) if m["metal"] >= 0.75 else cans
    card = v["cardboard"]
    paper = m["cardboard"] + m["paper"]
    if best == "cardboard" and (card >= 0.50 or (paper > 0.8 and card > 0.22)):
        return "cardboard", sqrt(card * (card + paper) / 2)
    wrappers = v["food_wrapper"] + v["plastic_bag"]
    if wrappers >= 0.50 or (m["plastic"] >= 0.8 and wrappers >= 0.25):
        return max(("plastic_bag", "food_wrapper"), key=v.get), sqrt(wrappers * (wrappers + m["plastic"]) / 2)
    return None, 0.0
