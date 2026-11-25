"""Compare the Harmony loader with the archived DLL using the complete merged table."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[1]


def verify(merged, preview):
    sys.path.insert(0, str(merged))
    from verify_merge import BASE, STOCK, build, groups

    archive = Path(json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8"))["reference_release"])
    workspace = ROOT / "local"
    workspace.mkdir(exist_ok=True)
    with TemporaryDirectory(prefix="harmony-scope-", dir=workspace) as temp:
        temporary = Path(temp)
        source = temporary / "ResourceProbe.cs"
        program = (merged / "ResourceProbe.cs").read_text(encoding="utf-8-sig")
        program = "using HarmonyLib;\nusing HallelujahJeff.QudZhWorkshopProbe;\n" + program
        program = program.replace('"qud_zh_merged_probe"', "ScopedStringLoadPatch.ModId")
        program = program.replace("        StringsLoader.LoadStrings();", """
        if (mode == "merged-harmony")
        {
            var harmony = new Harmony("hallelujahjeff.qud.zh.scope.test");
            harmony.CreateClassProcessor(typeof(ScopedStringLoadPatch)).Patch();
            harmony.CreateClassProcessor(typeof(ScopedStringNodePatch)).Patch();
        }
        StringsLoader.LoadStrings();""")
        source.write_text(program, encoding="utf-8")
        compiled = temporary / "ResourceProbe.exe"
        payload = preview / "QuestDisplayPatch.cs"
        stock = STOCK / "Assembly-CSharp.dll"
        refs = [stock, *(path for path in sorted(build.MANAGED.glob("*.dll")) if path.name != stock.name)]
        build.run([build.DOTNET, build.CSC, "/nologo", "/nostdlib+", "/utf8output", f"/out:{compiled}",
                   *(f"/reference:{path}" for path in refs), payload, source])
        dump = {}
        for mode, language, assembly in (("merged-archived", "zh", archive),
                                          ("merged-harmony", "zh", STOCK),
                                          ("merged-harmony", "en", STOCK)):
            out = temporary / f"{mode}.{language}.tsv"
            subprocess.run([sys.executable, str(merged / "verify_merge.py"), "--probe", str(assembly), str(compiled),
                            mode, language, str(BASE), str(merged / "mod-data"), str(archive), str(out)], check=True)
            dump[mode, language] = groups(out)

    tables = ("context", "global", "context-order", "order")
    reference = dump["merged-archived", "zh"]
    harmony = dump["merged-harmony", "zh"]
    for table in tables:
        if reference.get(table) != harmony.get(table):
            raise ValueError(f"Harmony loader disagrees with the archived DLL in {table}.")
        if dump["merged-harmony", "en"].get(table):
            raise ValueError(f"The English loader exposed Chinese records in {table}.")
    print("Verified merged Harmony tables: " + ", ".join(f"{len(harmony.get(table, ()))} {table}" for table in tables))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--merged-resources", type=Path, default=ROOT.parent / "outputs/qud-zh-merged-2.0.212.32")
    parser.add_argument("--preview", type=Path, default=ROOT / "dist/QudZhHarmonyPreview")
    args = parser.parse_args()
    verify(args.merged_resources.resolve(), args.preview.resolve())
