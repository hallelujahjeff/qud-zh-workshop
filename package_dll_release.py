"""Assemble the privately distributed DLL preview from a verified local release."""

import argparse
import json
from pathlib import Path
import tempfile
import zipfile

from install_dll import DLL, digest, read_json, verify_assets


ROOT = Path(__file__).resolve().parent
BASE = Path("CoQ_Data/StreamingAssets/Base")
GAME_VERSION = "2.0.212.32"
PANEL_XML = "Strings.RightPanelLog.zh.xml"
NATIVE_XML = "Strings.NativeTemplateReview.zh.xml"
REVIEW = "QudNativeTemplateReview"
FORMAT = "dll-preview"


def collect(game, archive):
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
    steam = game.parents[1] / "workshop/content/333640/3826962344"
    sources = {DLL: archive / Path(DLL).name, (BASE / PANEL_XML).as_posix(): archive / PANEL_XML}
    expected = {DLL: build["patch_sha256"], (BASE / PANEL_XML).as_posix(): build["xml_sha256"]}

    def append(relative, source, checksum):
        if digest(source) != checksum:
            raise ValueError(f"Runtime resource has no matching hash: {source}")
        name = relative.as_posix()
        sources[name] = source
        expected[name] = checksum

    for name, row in build["release_text"].items():
        prefix = BASE / REVIEW if name == "Skills.xml.review" else BASE
        append(prefix / name, archive / name, row["xml_sha256"])

    # Use the baseline receipts for earlier overlays and include their exact source fingerprints.
    for name, checksum in read_json(native / "installed-data.json").items():
        relative = BASE / REVIEW / name
        append(relative, game / relative, checksum)
        marker = (BASE / REVIEW / (name + ".sha256"))
        raw = steam / name.removesuffix(".review")
        if (game / marker).read_text(encoding="ascii").strip() != digest(raw):
            raise ValueError(f"The installed Workshop version differs for {raw.name}.")
        append(marker, game / marker, digest(game / marker))
    skills_hash = digest(steam / "Skills.xml")
    skills_marker = archive / "Skills.xml.review.sha256"
    if skills_marker.read_text(encoding="ascii").strip() != skills_hash:
        raise ValueError("Workshop Skills.xml does not match the archived fingerprint.")
    append(BASE / REVIEW / skills_marker.name, skills_marker, digest(skills_marker))
    for name, checksum_file in ((NATIVE_XML, "installed.sha256"), (REVIEW + "/HistorySpice.Review.json", "installed-spice.sha256")):
        append(BASE / name, game / BASE / name, (native / checksum_file).read_text(encoding="ascii").strip())
    markov_hash = (native / "installed-markov.sha256").read_text(encoding="ascii").strip()
    markov, = (file for file in (game / BASE).glob("qudl10n.markov.zh.*.json") if digest(file) == markov_hash)
    append(BASE / markov.name, markov, markov_hash)

    # Keep dependencies external and record their exact inputs from the automated receipt.
    required = {"game": {}, "workshop": {"Skills.xml": skills_hash}}
    for name, checksum in proof["existing_resources"].items():
        source = Path(name)
        if source.is_relative_to(game):
            relative = source.relative_to(game).as_posix()
            if relative in sources:
                if expected[relative] != checksum:
                    raise ValueError(f"Baseline and release receipts disagree: {relative}")
            else:
                required["game"][relative] = checksum
        elif source.is_relative_to(steam):
            required["workshop"][source.relative_to(steam).as_posix()] = checksum
        else:
            raise ValueError(f"Unrecognized runtime input: {source}")
    for name in read_json(native / "installed-data.json"):
        raw = name.removesuffix(".review")
        required["workshop"][raw] = digest(steam / raw)
    verify_assets(game, required["game"])
    verify_assets(steam, required["workshop"])
    for relative, source in sources.items():
        if digest(source) != expected[relative]:
            raise ValueError(f"Release payload does not match the verified hash: {relative}")
    receipt = {"game_version": GAME_VERSION, "platform": "Windows", "release_id": archive.name,
               "stock_dll_sha256": baseline["stock_sha256"], "files": expected,
               "game_requirements": required["game"], "workshop_requirements": required["workshop"],
               "render_cases": proof["round2_render_cases"]}
    return sources, receipt


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("archive", type=Path)
    args = parser.parse_args()
    game, archive = args.game.resolve(), args.archive.resolve()
    sources, receipt = collect(game, archive)
    dist = ROOT / "dist"
    dist.mkdir(exist_ok=True)
    destination = dist / f"Qud-Zh-{FORMAT}-{GAME_VERSION}-{receipt['files'][(BASE / PANEL_XML).as_posix()][:8]}.zip"
    with tempfile.TemporaryDirectory(dir=dist) as folder:
        draft = Path(folder) / destination.name
        with zipfile.ZipFile(draft, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as bundle:
            entries = {"install_dll.py": ROOT / "install_dll.py", "README.md": ROOT / "docs/dll-preview.md",
                       **{"files/" + name: source for name, source in sorted(sources.items())}}
            for name, source in entries.items():
                bundle.writestr(zipfile.ZipInfo(name), source.read_bytes(), compress_type=zipfile.ZIP_DEFLATED)
            data = json.dumps(receipt, ensure_ascii=False, indent=2) + "\n"
            bundle.writestr(zipfile.ZipInfo("manifest.json"), data, compress_type=zipfile.ZIP_DEFLATED)
        draft.replace(destination)
    print(destination)
    print(f"{len(sources)} runtime files; {receipt['render_cases']} verified render cases")
    print("SHA-256", digest(destination))


if __name__ == "__main__":
    main()
