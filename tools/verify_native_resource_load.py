"""Compare the Harmony loader with the archived DLL using the complete merged table."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
from xml.etree import ElementTree as ET
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]


def contextual_values(root):
    return {(row.get("Context"), row.get("ID")): row.get("Value", row.text or "")
            for row in root.iter("string") if row.get("Context")}


def verify(merged, preview, dll_package=None):
    sys.path.insert(0, str(ROOT))
    sys.path.insert(0, str(merged))
    from standalone_resources import overlay_xml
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
        program = program.replace("        if (mode == \"reference\")",
                                  """        if (mode == "dll-upgrade")
        {
            foreach (string name in new[] { "Strings.NativeTemplateReview.zh.xml", "Strings.QudL10n.zh.xml", "Strings.RightPanelLog.zh.xml" })
                Register(Path.Combine(baseDir, name));
        }
        if (mode == "reference")""")
        program = program.replace("files.Any(file => file.Mod == modInstance)",
                                  "files.Any(file => Path.GetDirectoryName(file.Path) == resourceDir)")
        program = program.replace("        StringsLoader.LoadStrings();", """
        if (mode.EndsWith("-harmony"))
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
        cases = [("merged-archived", "zh", archive, merged / "mod-data"),
                 ("merged-harmony", "zh", STOCK, merged / "mod-data"),
                 ("merged-harmony", "en", STOCK, merged / "mod-data")]
        if (preview / "QudZhBase.Languages.xml").exists():
            cases.extend(("standalone-harmony", language, STOCK, preview) for language in ("zh", "en"))
        if dll_package:
            dll_data = temporary / "dll-data"
            dll_data.mkdir()
            dll_stock = temporary / "dll-stage"
            dll_stock.mkdir()
            with ZipFile(dll_package) as bundle:
                receipt = json.loads(bundle.read("manifest.json"))
                if receipt["workshop_requirements"]:
                    raise ValueError("The standalone DLL package declares a Workshop dependency.")
                for name, checksum in receipt["files"].items():
                    data = bundle.read("files/" + name)
                    if hashlib.sha256(data).hexdigest() != checksum:
                        raise ValueError(f"DLL package asset checksum mismatch: {name}")
                    if name.startswith(receipt["standalone_data_prefix"]):
                        (dll_data / Path(name).name).write_bytes(data)
                    elif Path(name).name == "Assembly-CSharp.dll":
                        (dll_stock / Path(name).name).write_bytes(data)
            cases.extend(("dll-standalone", language, dll_stock, dll_data) for language in ("zh", "en"))
            if all((BASE / name).is_file() for name in
                   ("Strings.NativeTemplateReview.zh.xml", "Strings.QudL10n.zh.xml", "Strings.RightPanelLog.zh.xml")):
                cases.append(("dll-upgrade", "zh", dll_stock, dll_data))
        dump = {}
        for mode, language, assembly, assets in cases:
            out = temporary / f"{mode}.{language}.tsv"
            subprocess.run([sys.executable, str(merged / "verify_merge.py"), "--probe", str(assembly), str(compiled),
                            mode, language, str(BASE), str(assets), str(archive), str(out)], check=True)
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
    for mode in ("standalone-harmony", "dll-standalone"):
        if (mode, "zh") not in dump:
            continue
        zh, en = dump[mode, "zh"], dump[mode, "en"]
        assert set(zh["root"]) >= set(reference["root"]) and en["root"] == [("languages",)], mode
        assert not any(en.get(table) for table in tables), mode
        assert zh["mutation-rules"] == en["mutation-rules"] == reference["mutation-rules"], mode
        assert "每次购买这项变异" in zh["mutation-description"][0][1], mode
        assert "You gain one extra mutation" in en["mutation-description"][0][1], mode
        if mode == "standalone-harmony":
            overrides = {(row.get("Context") or "", row.get("ID")) for row in
                         ET.parse(preview / "Strings.Quests.zh.xml").iter("string")}
            merged_strings = (merged / "mod-data/Strings.zh.xml").read_bytes()
            original = contextual_values(ET.fromstring(merged_strings))
            revised = contextual_values(ET.fromstring(overlay_xml(merged_strings, harmony_preview=True)))
            expected = {(scope, id_): value for scope, id_, value in reference["context"]}
            expected.update({key: value for key, value in revised.items() if original.get(key) != value})
            context = {(scope, id_): value for scope, id_, value in zh["context"]}
            removed = original.keys() - revised.keys() - overrides
            retained = removed & context.keys()
            assert not retained, sorted(retained)[:10]
            missing = [key for key, value in expected.items()
                       if key not in overrides and key not in removed and context.get(key) != value]
            assert not missing, missing[:10]
        else:
            assert all(zh.get(table) == reference.get(table) for table in tables), mode
            upgrade = dump.get(("dll-upgrade", "zh"))
            assert not upgrade or all(upgrade.get(table) == zh.get(table) for table in tables), "dll-upgrade"
        print(f"{mode}: {len(zh['root'])} zh roots; {len(zh['context'])} contextual strings; English and mutation rules verified")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--merged-resources", type=Path, default=ROOT.parent / "outputs/qud-zh-merged-2.0.212.32")
    parser.add_argument("--preview", type=Path, default=ROOT / "dist/QudZhHarmonyPreview")
    parser.add_argument("--standalone-dll", type=Path)
    args = parser.parse_args()
    verify(args.merged_resources.resolve(), args.preview.resolve(), args.standalone_dll)
