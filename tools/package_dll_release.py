"""Assemble the privately distributed DLL preview from a verified local release."""

import argparse
import hashlib
import json
from pathlib import Path
import tempfile
import zipfile

from install_dll import DLL, EMBEDDED_ZH, digest, read_json, verify_assets
from catalogs.standalone_resources import load_bundle, overlay_xml


ROOT = Path(__file__).resolve().parents[1]
BASE = Path("CoQ_Data/StreamingAssets/Base")
GAME_VERSION = "2.0.212.32"
PANEL_XML = "Strings.RightPanelLog.zh.xml"
REVIEW = "QudNativeTemplateReview"
FORMAT = "dll-standalone"


def collect(game, archive, merged):
    build = read_json(archive / "build.json")
    proof = read_json(archive / "verification.json")
    for field in ("patch_sha256", "xml_sha256", "release_text"):
        if build[field] != proof[field]:
            raise ValueError(f"Build and verification receipts disagree: {field}")
    if not proof["unity_mono"] or not proof["round2_render_cases"]:
        raise ValueError("Candidate lacks a Unity Mono verification receipt.")

    native = game / "LocalizationResearch/LocalizationResearch/NativeTemplateReview" / GAME_VERSION
    baseline = read_json(native / "staging/runtime-build.json")
    if build["base_sha256"] != baseline["patch_sha256"]:
        raise ValueError("The selected release uses a different native baseline.")
    assembly = archive / Path(DLL).name
    if digest(assembly) != build["patch_sha256"] or digest(archive / PANEL_XML) != build["xml_sha256"]:
        raise ValueError("The archived DLL or string table differs from its receipt.")
    xml, extras = load_bundle(merged)
    data_root = Path(EMBEDDED_ZH)
    sources = {DLL: assembly.read_bytes()}
    mod_manifest = {
        "ID": "hallelujahjeff_qud_zh_standalone_data",
        "Version": "0.261.0",
        "Title": "卡德洞窟简体中文（DLL 版数据）",
        "Author": "Sebastian Wei、hallelujahjeff",
        "Description": "卡德洞窟 2.0.212.32 DLL 替换版内置语言资源。",
        "Tags": "Localization",
    }
    sources[EMBEDDED_ZH + "manifest.json"] = (json.dumps(mod_manifest, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    for name, data in xml.items():
        sources[(data_root / f"QudZhBase.{name}").as_posix()] = overlay_xml(data)
    for name, data in extras.items():
        target = BASE / REVIEW / name if name == "HistorySpice.Review.json" else BASE / name
        sources[target.as_posix()] = data

    required = {}
    for name, checksum in proof["existing_resources"].items():
        source = Path(name)
        if not source.is_relative_to(game):
            continue
        relative = source.relative_to(game)
        if relative.is_relative_to(BASE / REVIEW) or source.name.endswith(".zh.xml"):
            continue
        required[relative.as_posix()] = checksum
    verify_assets(game, required)
    expected = {name: hashlib.sha256(data).hexdigest() for name, data in sources.items()}
    receipt = {"game_version": GAME_VERSION, "platform": "Windows", "release_id": archive.name + "-standalone",
               "stock_dll_sha256": baseline["stock_sha256"], "files": expected,
               "standalone_data_prefix": EMBEDDED_ZH,
               "game_requirements": required, "workshop_requirements": {},
               "render_cases": proof["round2_render_cases"]}
    return sources, receipt


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("archive", type=Path)
    parser.add_argument("--merged-resources", type=Path, default=ROOT.parent / "outputs/qud-zh-merged-2.0.212.32")
    args = parser.parse_args()
    game, archive = args.game.resolve(), args.archive.resolve()
    sources, receipt = collect(game, archive, args.merged_resources.resolve())
    dist = ROOT / "dist"
    dist.mkdir(exist_ok=True)
    destination = dist / f"Qud-Zh-{FORMAT}-{GAME_VERSION}-{receipt['files'][DLL][:8]}.zip"
    with tempfile.TemporaryDirectory(dir=dist) as folder:
        draft = Path(folder) / destination.name
        with zipfile.ZipFile(draft, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as bundle:
            entries = {"install_dll.py": Path(__file__).with_name("install_dll.py"), "README.md": ROOT / "docs/dll-preview.md",
                       **{"files/" + name: source for name, source in sorted(sources.items())}}
            for name, source in entries.items():
                data = source.read_bytes() if isinstance(source, Path) else source
                bundle.writestr(zipfile.ZipInfo(name), data, compress_type=zipfile.ZIP_DEFLATED)
            data = json.dumps(receipt, ensure_ascii=False, indent=2) + "\n"
            bundle.writestr(zipfile.ZipInfo("manifest.json"), data, compress_type=zipfile.ZIP_DEFLATED)
        draft.replace(destination)
    print(destination)
    print(f"{len(sources)} runtime files; {receipt['render_cases']} verified render cases")
    print("SHA-256", digest(destination))


if __name__ == "__main__":
    main()
