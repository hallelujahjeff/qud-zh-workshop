"""Audit shared localization fixes in a worktree or Git revisions without checking them out.

Run after git fetch origin:
    python tools/check_shared_fixes.py --branches origin/main origin/Diaspora
Run without arguments to check the current candidate, including uncommitted edits.
"""
import argparse
import json
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
MOD = "Mods/Coq_zh_Ehekatl"


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT)


def unmerged(targets):
    # A missing PR is invisible to a PR-only release review. Exclude patches
    # already present under another hash, but keep diagnostic output for review.
    refs = git("for-each-ref", "--format=%(refname:short)", "refs/heads/fix/",
               "refs/remotes/origin/fix/").decode().splitlines()
    pending = {}
    for ref in refs:
        candidates = set(git("rev-list", "--no-merges", ref, "--not", *targets, "--", MOD).split())
        if not candidates:
            continue
        for target in targets:
            candidates -= {line[2:] for line in git("cherry", target, ref).splitlines()
                           if line.startswith(b"- ")}
        for sha in candidates:
            pending.setdefault(sha.decode(), []).append(ref)
    for sha, refs in sorted(pending.items()):
        print("Review", sha[:9], ", ".join(refs), git("log", "-1", "--format=%s", sha).decode().strip())
    print(f"{len(pending)} fix commits outside the selected histories need review")


def check(ref):
    present = set(git("ls-tree", "--name-only", f"{ref}:{MOD}").decode().splitlines()) if ref else {
        p.name for p in (ROOT / MOD).iterdir()}

    def read(name):
        path = f"{MOD}/{name}"
        return git("show", f"{ref}:{path}") if ref else (ROOT / path).read_bytes()

    code = read("QuestDisplayPatch.cs").decode("utf-8-sig").replace("\r\n", "\n")
    strings = {}
    files = ["QudZhBase.Strings.zh.xml", "Strings.Quests.zh.xml", "Strings.ScanStatus.zh.xml"]
    manifest = json.loads(read("manifest.json"))
    version = "213" if manifest["ID"].endswith("_diaspora") else "212"
    native = f"Strings.Code{version}.zh.xml"
    if native in present:
        files.append(native)
    for file in files:
        for node in ET.fromstring(read(file)).iter("string"):
            strings[node.get("Context"), node.get("ID")] = node.get("Value", node.text) or ""

    problems = []

    def require(label, condition):
        if not condition:
            problems.append(label)

    def section(name):
        return code.partition("internal static class " + name + "\n")[2].partition("\n    }")[0]

    def translated(scope, key):
        value = strings.get((scope, key), "").strip()
        return value and value != key

    require("optional pet pack load order", "FreeholdGames_DLC_PetsPack1" in manifest.get("LoadAfter", []))
    for kind in ("Books", "Mutations", "Objects", "Strings"):
        path = f"QudZhPets.{kind}.xml"
        require(path, path in present)
        if path in present:
            entries = ET.fromstring(read(path))
            require(path + " content", len(entries) > 0)
            if kind == "Objects":
                require("optional pet objects", all(x.get("Load") == "MergeIfExists" for x in entries.iter("object")))
    if version == "212":
        require("optional pet mutation", "ErosTeleportaion" in section("PetMutationTranslationPatch"))
    ritual = "WaterRitualJournalPatch.cs"
    require("journal history", ritual in present and "GetDisplayText" in read(ritual).decode())
    for key in ("learned from", "shared with"):
        require(key, strings.get(("QudL10n.Journal.WaterRitual", key), "").count("=faction=") == 1)
    cs = f"CodeText{version}Patch.cs"
    handlers = read(cs).decode() if cs in present else ""
    scope = f"HallelujahJeff.QudZh.Code{version}"
    for key in ("Journal.NoObservations", "Journal.NoGeneralNotes", "Defibrillator.ConfirmOther",
                "DeathFromAbove.TooClose", "DeathFromAbove.Overburdened", "Coda.Despises"):
        require(key, key in (code if key.startswith("Coda.") else handlers) and translated(scope, scope + ":" + key))
    require("mayor farewell", "Farewell" in section("CodaMayorProfaneArchivePatch"))
    for file in ("ActivatedAbilities.QudZh.zh.xml", "QudZhBase.ActivatedAbilities.xml"):
        gases = [x for x in ET.fromstring(read(file)).iter("ability")
                 if x.get("Command", "").startswith("GasGenerationCommand")]
        require(file + " gas names", len(gases) >= 9 and all(x.find(".//stat[@Name='GasName']") is None for x in gases))
    objects = ET.fromstring(read("QudZhBase.Objects.xml"))
    for name in ("Polyhedral Rings", "Silver Rondure", "Dream Rondure", "Blood-stained neck-ring"):
        slot = "手臂" if name == "Blood-stained neck-ring" else "面部"
        obj = objects.find(f"object[@Name='{name}']")
        require(name, obj is not None and any("装备部位：" + slot in part.get("Short", "") for part in obj))
    for prefix in ("QudNativeReview Item Name ", "QudL10n.ItemEquipment.LoadoutName.",
                   "QudL10n.ItemEquipment.GeneratedName.Blueprint."):
        values = [v for (ctx, _), v in strings.items() if ctx == prefix + "Polyhedral Rings"]
        require(prefix + "rings", values and all("多面体}}环饰" in v for v in values))
    require("saved rings", strings.get(("QudL10n.Results.SavedRun.Name", "polyhedral rings")) == "多面体环饰")
    role = "QudL10n Social Role Display"
    require("social roles", f'ClassicInterfaceText.Find("{role}", raw)' in section("SocialRoleDisplayPatch")
            and translated(role, "denizen of the Yd Freehold") and translated(role, "worshipper of Oboroqoru"))
    historic = section("HistoricObjectNamePatch")
    require("saved sultan surfaces", "SultanHistoryText.SultanName" in historic
            and 'SetArgument("sultan", name,' in historic
            and all(translated("QudL10n.HistoricalText.SultanSurface", k) for k in ("Marble", "Carved", "Sarcophagus")))
    require("saved shrines", 'SetArgument("sultanName", name,' in historic
            and all(translated("QudL10n.LOC-011637", "shrine to =sultanName=" + s) for s in ("", ", =cognomen=")))
    require("statue snapshots", "SnapshotDetail(statue.BaseBlueprint, body)" in code
            and "PronounSlot.Replace(reviewed" in code)
    require("title punctuation", "Adding[0]" in section("FullWidthClauseSpacingPatch"))
    poi = "QudL10n.WorldExploration.PointOfInterest."
    for field, key in (("DisplayName", "medical bay"), ("Explanation", "locked"),
                       ("Reference", "[Wall]"), ("Reference", "[dromad merchant]"),
                       ("Reference", "=creatureRegionAdjective=商人")):
        require("POI " + key, field in section("InterestingLabelPatch") and translated(poi + field, key))
    for key in ("Move in what direction?", "Attack in what direction?", "Walk"):
        require(key, key in section("PlayerTurnLabels") and translated("QudL10n.WorldExploration.Navigation", key))
    status = "HallelujahJeff.QudZh.AbilityStatus"
    for cmd, name in (("CommandTelekinesis", "Telekinesis"), ("CommandToggleTelekineticThrowing", "Telekinetic Throwing")):
        require(name, translated(status, f"{status}:AbilityName:{len(cmd)}:{cmd}{name}"))
    for key in ("CardiacArrest.Save", "CyberneticRejection.Regen", "Camouflage.DV"):
        require(key, key in section("LegacyEffectDetailsPatch") and translated(status, status + ":LegacyEffectDetails:" + key))
    for field, key in (("ChargeTag", "biocapacitor"), ("StatusName", "Biocapacitor")):
        require(field, translated("QudL10n.ItemEquipment.Device." + field, key))
    for suffix, key, answer in (("", "I do.", "听过。"), ("2", "I do not.", "没听过。")):
        ctx = "Conversation Tam.AboutTheDromad.AboutTheDromad2Choice" + suffix + ".Text"
        require("Tam " + key, strings.get((ctx, key), "").strip() == answer)
    melee = [v for (ctx, key), v in strings.items()
             if ctx == "QudL10n.RightPanelLog.MeleeHit" and ".verbose.armed." in key]
    require("armed melee spacing", len(melee) >= 8 and all("=weapon= " in v for v in melee))
    require("damage glyph spacing", strings.get(("MeleeWeapon Simplified Last Part", " =glyph:Damage==damage="), "").startswith(" "))
    print(ref or ROOT.name, ", ".join(problems) if problems else "shared checks passed")
    return bool(problems)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("refs", nargs="*")
    parser.add_argument("--branches", action="store_true", help="List unmerged fix commits for manual review")
    args = parser.parse_args()
    if args.branches:
        if not args.refs:
            parser.error("--branches needs the target revisions")
        unmerged(args.refs)
    results = [check(ref) for ref in args.refs or [None]]
    raise SystemExit(int(any(results)))
