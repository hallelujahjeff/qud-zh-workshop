"""Stage the reviewed sample files for Caves of Qud's Workshop uploader."""

import hashlib
import json
import shutil
from tempfile import TemporaryDirectory
import zipfile
from pathlib import Path
from xml.etree import ElementTree as ET


ROOT = Path(__file__).resolve().parent
MOD = ROOT / "mod"
DIST = ROOT / "dist"
FOLDER = "QudZhWorkshopProbe"
FILES = ("manifest.json", "Strings.EmptySlot.zh.xml", "EmptySlotPatch.cs", "Preview.png")
CONTEXT = "HallelujahJeff.QudZhWorkshopProbe"


def check_sources():
    manifest = json.loads((MOD / "manifest.json").read_text(encoding="utf-8"))
    for field in ("ID", "Version", "Title", "Author", "Description", "Tags"):
        if not isinstance(manifest.get(field), str) or not manifest[field].strip():
            raise ValueError(f"Invalid manifest field: {field}")
    preview = (MOD / "Preview.png").read_bytes()
    if manifest.get("PreviewImage") != "Preview.png" or preview[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("Expected the sample PNG preview named in the manifest.")
    root = ET.parse(MOD / "Strings.EmptySlot.zh.xml").getroot()
    expected = (CONTEXT, CONTEXT + ".EmptyEquipmentSlot")
    if root.tag != "strings" or root.get("Lang") != "zh" or len(root) != 1:
        raise ValueError("The sample must contain one simplified Chinese string.")
    node = root[0]
    if node.tag != "string" or (node.get("Context"), node.get("ID")) != expected or not node.get("Value"):
        raise ValueError("The sample XML lookup key or value does not match the C# hook.")
    for name in FILES:
        path = MOD / name
        if not path.is_file() or path.is_symlink():
            raise ValueError(f"Expected a regular source file: {name}")


def main():
    check_sources()
    target = DIST / FOLDER
    target.mkdir(parents=True, exist_ok=True)
    # Keep newly generated Workshop bindings or any extra files in their existing folder.
    extras = {path.name for path in target.iterdir()} - set(FILES)
    if extras:
        raise ValueError(f"Stage into a clean output directory. Existing entries: {sorted(extras)}")
    for name in FILES:
        output = target / name
        if output.is_symlink() or (output.exists() and not output.is_file()):
            raise ValueError(f"Expected a regular output file: {name}")
    for name in FILES:
        shutil.copyfile(MOD / name, target / name)

    archive = DIST / f"{FOLDER}.zip"
    with TemporaryDirectory(dir=DIST) as working:
        temporary = Path(working) / archive.name
        with zipfile.ZipFile(temporary, "x", zipfile.ZIP_DEFLATED) as bundle:
            for name in FILES:
                entry = zipfile.ZipInfo(f"{FOLDER}/{name}")
                bundle.writestr(entry, (target / name).read_bytes(), compress_type=zipfile.ZIP_DEFLATED)
        temporary.replace(archive)
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    print(f"Workshop staging folder: {target}")
    print(f"Archive SHA-256: {digest}")


if __name__ == "__main__":
    main()
