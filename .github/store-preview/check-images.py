from pathlib import Path
import hashlib
import subprocess
from PIL import Image

root = Path("store-images")
for platform in ("ios", "android"):
    if not (root / platform).is_dir():
        continue
    expected_size = (1320, 2868) if platform == "ios" else (1080, 1920)
    for language in ("da", "en"):
        hashes = set()
        for screen in ("today", "calendar", "settings"):
            path = root / platform / language / (screen + ".png")
            with Image.open(path) as image:
                assert image.size == expected_size, (path, image.size)
                if "A" in image.getbands():
                    assert image.getchannel("A").getextrema() == (255, 255), path
                image.convert("RGB").save(path)
            assert path.stat().st_size < 8_000_000
            digest = hashlib.sha256(path.read_bytes()).hexdigest()
            hashes.add(digest)
            text = subprocess.check_output(["tesseract", str(path), "stdout", "-l", "eng+dan", "--psm", "11"], text=True)
            print(f"{path} {expected_size} {digest}\n{text}", flush=True)
            (path.parent / (screen + ".ocr.txt")).write_text(text)
        assert len(hashes) == 3
