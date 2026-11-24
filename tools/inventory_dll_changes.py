"""Compare a verified binary release with the original 2.0.212.32 assembly."""

import argparse
from collections import Counter
import csv
import json
from pathlib import Path
from shutil import copyfile
import subprocess
import sys


REPO = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(REPO))
from install_dll import digest, read_json


def compare_harmony(rows, target_file, output):
    with target_file.open(encoding="utf-8", newline="") as source:
        targets = {row["stock_token"]: row["harmony_hooks"] for row in csv.DictReader(source, delimiter="\t")}
    changed = [row for row in rows if row["kind"] == "method" and row["change"] in ("body", "body-and-metadata")]
    with output.open("w", encoding="utf-8-sig", newline="") as stream:
        columns = ("stock_token", "declaring_type", "signature", "harmony_hooks")
        table = csv.DictWriter(stream, fieldnames=columns)
        table.writeheader()
        for row in changed:
            table.writerow({**{key: row[key] for key in columns[:-1]},
                            "harmony_hooks": targets.get(row["stock_token"], "")})
    overlap = len({row["stock_token"] for row in changed} & targets.keys())
    print(f"Direct Harmony targets: {len(targets)}, including {overlap} of {len(changed)} changed stock methods.")
    print(f"Changed stock methods without a direct hook: {len(changed) - overlap}.")
    print(output)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", type=Path)
    parser.add_argument("release", type=Path)
    parser.add_argument("--harmony-targets", type=Path, help="Join the inventory with a verified Harmony probe target TSV.")
    parser.add_argument("--output-directory", type=Path, default=REPO / "local/dll-inventory",
                        help="Keep inventories for successive checked DLL releases in separate directories.")
    args = parser.parse_args()
    research = args.game.resolve() / "LocalizationResearch/LocalizationResearch"
    release = args.release.resolve()
    sdk = research / "Tools/dotnet"
    dotnet = sdk / "dotnet.exe"
    csc, = sdk.glob("sdk/8.*/Roslyn/bincore/csc.dll")
    framework, = sdk.glob("packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0")
    template = research / "TemplateGeneration/TemplatePatch-2.0.212.32"
    tools = template / "PatchBuilder/bin/Release/net8.0"
    stock = template / "staging/stock/Assembly-CSharp.dll"
    patched = release / stock.name
    stock_receipt = research / "NativeTemplateReview/2.0.212.32/staging/runtime-build.json"
    if digest(stock) != read_json(stock_receipt)["stock_sha256"]:
        raise ValueError("The original DLL hash does not match its receipt.")
    build = read_json(release / "build.json")
    verify = read_json(release / "verification.json")
    if not verify["unity_mono"] or digest(patched) != build["patch_sha256"] or build["patch_sha256"] != verify["patch_sha256"]:
        raise ValueError("The release DLL hash does not match its verified receipt.")

    report_dir = args.output_directory.resolve()
    build_dir = report_dir / "tools"
    build_dir.mkdir(parents=True, exist_ok=True)
    program = build_dir / "DllChangeInventory.dll"
    table = report_dir / "DLL代码变更清单.csv"
    copyfile(tools / "PatchBuilder.runtimeconfig.json", program.with_suffix(".runtimeconfig.json"))
    for filename in ("Mono.Cecil.dll", "PatchBuilder.dll"):
        copyfile(tools / filename, build_dir / filename)
    subprocess.run([dotnet, csc, "/nologo", "/nostdlib+", "/utf8output", f"/out:{program}",
                    *(f"/reference:{file}" for file in sorted(framework.glob("*.dll"))),
                    f"/reference:{build_dir / 'Mono.Cecil.dll'}", Path(__file__).with_name("DllChangeInventory.cs")], check=True)
    subprocess.run([dotnet, program, stock, patched, build_dir / "PatchBuilder.dll", table], check=True)

    with table.open(encoding="utf-8", newline="") as source:
        rows = list(csv.DictReader(source))
    expected = read_json(release / "coverage.json")
    actual_methods = {row["signature"].rsplit("!", 1)[0] for row in rows
                      if row["kind"] == "method" and row["change"] in ("body", "body-and-metadata")}
    if actual_methods != set(expected["Methods"]):
        raise ValueError("Assembly method differences do not match the build's cumulative coverage receipt.")
    totals = Counter((row["kind"], row["change"]) for row in rows)
    for key in ("type", "field", "method"):
        if totals[key, "added"] != expected["Added" + key.title() + "s"]:
            raise ValueError(f"Registered and observed added {key} counts differ.")
    report = {"release": release.name, "stock_sha256": digest(stock), "patch_sha256": digest(patched),
              "catalog_sha256": build["xml_sha256"], "inventory_sha256": digest(table),
              "changes": [{"kind": kind, "change": change, "count": count}
                          for (kind, change), count in sorted(totals.items())]}
    (report_dir / "inventory.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(table)
    if args.harmony_targets:
        compare_harmony(rows, args.harmony_targets, report_dir / "Harmony直接挂钩核对.csv")


if __name__ == "__main__":
    main()
