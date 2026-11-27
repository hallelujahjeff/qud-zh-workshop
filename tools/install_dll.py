"""Install or roll back the verified Windows DLL preview."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile


HERE = Path(__file__).resolve().parent
DLL = "CoQ_Data/Managed/Assembly-CSharp.dll"
BACKUP = ".qud-zh-dll-backup"
EMBEDDED_ZH = "CoQ_Data/StreamingAssets/Mods/QudZhStandalone/"


def digest(path):
    if not path.exists():
        return None
    with path.open("rb") as source:
        result = hashlib.sha256()
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            result.update(chunk)
    return result.hexdigest()


def path_under(root, relative):
    target = root / relative
    if not target.resolve().is_relative_to(root.resolve()) or Path(relative).is_absolute() or ".." in Path(relative).parts:
        raise ValueError(f"Path is outside its package directory: {relative}")
    return target


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def atomic_copy(source, target):
    target.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=target.parent) as temp:
        draft = Path(temp) / target.name
        shutil.copyfile(source, draft)
        os.replace(draft, target)


def ensure_game_closed():
    status = subprocess.run(
        ["powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
         "if (Get-Process -Name CoQ -ErrorAction SilentlyContinue) { exit 3 }"],
        stdout=subprocess.DEVNULL, check=False)
    if status.returncode == 3:
        raise ValueError("Exit Caves of Qud before installation or rollback.")
    status.check_returncode()


def verify_assets(root, expected):
    for relative, checksum in expected.items():
        if digest(path_under(root, relative)) != checksum:
            raise ValueError(f"Missing or mismatched file in {root}: {relative}")


def manifest():
    receipt = read_json(HERE / "manifest.json")
    if receipt["game_version"] != "2.0.212.32" or receipt["platform"] != "Windows" or DLL not in receipt["files"]:
        raise ValueError("Unexpected DLL release manifest.")
    for name in receipt["files"]:
        if name != DLL and not name.startswith(("CoQ_Data/StreamingAssets/Base/", EMBEDDED_ZH)):
            raise ValueError(f"Unexpected installation destination: {name}")
    return receipt


def status(game, receipt):
    current = digest(game / DLL)
    if current == receipt["files"][DLL]:
        prefix = receipt.get("standalone_data_prefix")
        if prefix:
            assets = [name for name in receipt["files"] if name.startswith(prefix)]
            if assets and all(not path_under(game, name).exists() for name in assets):
                return "archived DLL; standalone resources not installed"
        verify_assets(game, receipt["files"])
        return "installed"
    if current == receipt["stock_dll_sha256"]:
        return "stock"
    raise ValueError(f"Unrecognized DLL at {game / DLL}. Use a clean 2.0.212.32 installation.")


def backup_path(game, receipt):
    name = ".qud-zh-dll-standalone-backup" if receipt.get("standalone_data_prefix") else BACKUP
    return path_under(game, name)


def apply(game, workshop, receipt):
    package = HERE / "files"
    verify_assets(package, receipt["files"])
    verify_assets(game, receipt["game_requirements"])
    verify_assets(workshop, receipt["workshop_requirements"])
    if status(game, receipt) == "installed":
        print("The complete archived release is already installed.")
        return

    backup = backup_path(game, receipt)
    order = sorted(receipt["files"], key=lambda name: name == DLL)
    original = {relative: digest(path_under(game, relative)) for relative in order}
    with tempfile.TemporaryDirectory(dir=game) as temp:
        draft = Path(temp) / backup.name
        original_root = draft / "original"
        original_root.mkdir(parents=True)
        for relative, checksum in original.items():
            if checksum is not None:
                atomic_copy(path_under(game, relative), path_under(original_root, relative))
        verify_assets(original_root, original)
        (draft / "backup.json").write_text(json.dumps({"release_id": receipt["release_id"], "original": original}),
                                         encoding="utf-8")
        # The backup is recorded before the first live asset changes.
        draft.rename(backup)

    try:
        for relative in order:
            atomic_copy(path_under(package, relative), path_under(game, relative))
        verify_assets(game, receipt["files"])
    except Exception:
        restore(game, receipt)
        raise
    print(f"Installed {receipt['release_id']}. Rollback files: {backup}")


def restore(game, receipt):
    backup = backup_path(game, receipt)
    entry = read_json(backup / "backup.json")
    original = entry["original"]
    if entry["release_id"] != receipt["release_id"] or original.keys() != receipt["files"].keys():
        raise ValueError("The backup belongs to a different package.")
    original_root = backup / "original"
    verify_assets(original_root, original)
    for name, checksum in original.items():
        current = digest(path_under(game, name))
        if current not in (checksum, receipt["files"][name]):
            raise ValueError(f"File changed after installation: {name}")

    for name in sorted(original, key=lambda relative: relative != DLL):
        target = path_under(game, name)
        if original[name] is None:
            target.unlink(missing_ok=True)
        else:
            atomic_copy(path_under(original_root, name), target)
    verify_assets(game, original)
    # Move the transaction record out of the active slot without deleting the saved originals.
    with tempfile.TemporaryDirectory(prefix=".qud-zh-rollback-", dir=game) as temp:
        history = Path(temp).with_name(Path(temp).name + ".saved")
        backup.rename(history)
    print(f"Restored the pre-install files. Previous backup: {history}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("status", "install", "rollback"))
    parser.add_argument("game", type=Path, help="Windows game directory containing CoQ.exe.")
    parser.add_argument("--workshop", type=Path, help="Override the path of Workshop item 3826962344.")
    args = parser.parse_args()
    game = args.game.resolve()
    if sys.platform != "win32" or not (game / "CoQ.exe").is_file() or not (game / DLL).is_file():
        parser.error("Select the Windows Caves of Qud installation directory.")
    receipt = manifest()
    if args.action == "status":
        print(status(game, receipt))
    else:
        ensure_game_closed()
        if args.action == "install":
            workshop = args.workshop or game.parents[1] / "workshop/content/333640/3826962344"
            apply(game, workshop.resolve(), receipt)
        else:
            restore(game, receipt)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
