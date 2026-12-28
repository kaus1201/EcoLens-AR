"""Fetch immutable classifier files once. No remote code or pickle weights."""
import hashlib
from pathlib import Path
import tempfile

import requests

ROOT = Path(__file__).resolve().parent / "weights" / "waste-vit"
REVISION = "1aa9ba0280612b6330c67aae08963b288c75f452"
BASE = f"https://huggingface.co/watersplash/waste-classification/resolve/{REVISION}"
FILES = {
    "config.json": "2df330291a2c3f63e5756599bd7816688ec8b12846e966af9fd6fd79c5b937f9",
    "model.safetensors": "a160591b0bec52cfdc0bd322597495fb78604ac0d4aefd8f018d42e59432b43e",
}


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


if __name__ == "__main__":
    ROOT.mkdir(parents=True, exist_ok=True)
    for name, checksum in FILES.items():
        dest = ROOT / name
        if dest.exists() and digest(dest) == checksum:
            continue
        with tempfile.TemporaryDirectory(dir=ROOT) as tmp:
            path = Path(tmp) / name
            with requests.get(f"{BASE}/{name}", stream=True, timeout=120) as response:
                response.raise_for_status()
                with path.open("wb") as out:
                    for block in response.iter_content(1024 * 1024):
                        out.write(block)
            if digest(path) != checksum:
                raise ValueError(f"Checksum mismatch for {name}")
            path.replace(dest)
    print("Waste ViT files verified.")
