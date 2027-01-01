"""Check the unified glossary, visible XML text, and optional stock Worlds.xml coverage."""
import argparse
import csv
import re
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MOD = ROOT / "Mods/Coq_zh_Ehekatl"


def zone_names(path):
    result = {}
    for world in ET.parse(path).getroot().findall("world"):
        for cell in world.findall("cell"):
            for zone in cell.findall("zone"):
                if zone.get("Name"):
                    key = (world.get("Name"), cell.get("Name"), zone.get("Level"),
                           zone.get("x"), zone.get("y"))
                    assert key not in result, (path, key)
                    result[key] = zone.get("Name")
    return result


def check_item_names(objects, rows):
    # A reviewed alias remains a valid input for old saves, but never a new display value.
    reviewed = {}
    generated = []
    for context, source, value in rows:
        if context.startswith("QudNativeReview Item Name "):
            blueprint = context.removeprefix("QudNativeReview Item Name ")
            aliases = reviewed.setdefault(blueprint, {})
            assert aliases.setdefault(source, value) == value, (blueprint, source)
        if context.startswith("QudL10n.ItemEquipment.GeneratedName.Blueprint."):
            generated.append((context.split("Blueprint.", 1)[1], source, value))
    for obj in objects.iter("object"):
        blueprint = obj.get("Name")
        if blueprint not in reviewed:
            continue
        targets = set(reviewed[blueprint].values())
        for part in obj.findall("part"):
            for field in ("DisplayName", "ColdName", "HeatName"):
                if field == "DisplayName" and part.get("Name") != "Render":
                    continue
                if field in part.attrib:
                    assert part.get(field) in targets, (blueprint, field, part.get(field), targets)
    for blueprint, source, value in generated:
        if blueprint in reviewed:
            aliases = reviewed[blueprint]
            assert value in aliases.values(), (blueprint, source, value)
            assert aliases.get(source, value) == value, (blueprint, source, value, aliases[source])
    print(f"Checked {len(reviewed)} reviewed blueprints across object and generated names")


def check_damage_messages(stock, strings):
    translated = ET.parse(MOD / "DamageTypes.zh.xml")
    count = 0
    for node in ET.parse(stock).getroot():
        if node.tag not in {"damage", "deathCategory"}:
            continue
        # The game assigns a single field per tag. The last assignment wins for repeated Slam tags.
        fields = {child.tag: child.text for child in node if "message" in child.tag.lower() and child.text}
        for field, source in fields.items():
            name = node.get("Name")
            value = translated.findtext(f"./{node.tag}[@Name='{name}']/{field}")
            if not value and node.tag == "deathCategory":
                value = strings.get(("QudNativeReview Death Message", source))
            assert value and re.search(r"[一-龥]", value), (name, field, source)
            for token in ("=attacker.", "=weapon.", "#totalWalls", "=amount"):
                assert token not in source or token in value, (name, field, token)
            count += 1
    assert count, stock
    print(f"Checked {count} effective damage and death message fields")


def check(stock):
    terms = {}
    ids = set()
    with (ROOT / "archive/术语表.csv").open(encoding="utf-8-sig", newline="") as stream:
        for row in list(csv.reader(stream))[1:]:
            key, category, source, target, scope, notes = row
            assert key and key not in ids and source and target, row
            ids.add(key)
            for alias in source.split(" / "):
                name = alias.casefold()
                assert name not in terms or terms[name] == target, row
                terms[name] = target

    code = "\n".join(p.read_text(encoding="utf-8-sig") for p in MOD.rglob("*.cs"))
    registered = set()
    for attr in re.findall(r'\[Variable(?:Replacer|PostProcessor)\(new\[\]\s*\{([^}]+)', code):
        registered.update(re.findall(r'"(reviewZh\w+)"', attr))
    rows = []
    jacobo = 0
    strings = {}
    fallback = {}
    files = [*MOD.rglob("*.xml"), *(ROOT / "archive").rglob("*.xml")]
    # Names used as lookup keys may deliberately retain legacy translations.
    obsolete = re.compile("示巴·哈加迪亚斯|谢巴·哈加迪亚斯|谢姆|雅各布|手轨|伤害工匠|凯塞金德|拜塞斯达·苏萨|卢丽哈特|义肢机器体|北舍瓦")
    for path in files:
        root = ET.parse(path).getroot()
        if MOD not in path.parents:
            continue
        for node in root.iter():
            values = [node.text or "", node.tail or ""]
            values.extend(v for k, v in node.items() if k not in {"ID", "Context", "Blueprint", "Key"})
            for value in values:
                match = obsolete.search(re.sub(r"\{\{[^{}|]+\||\}\}", "", value))
                assert not match, (path, node.tag, match.group())
            if node.tag != "string":
                continue
            source = node.get("ID", "")
            context = node.get("Context", "")
            value = node.get("Value", node.text or "").strip()
            rows.append((context, source, value))
            # Check all copies, including scoped overrides in different load orders.
            used = set(re.findall(r"[.|](reviewZh\w+)", value))
            assert not used - registered, (path, context, used - registered)
            assert not re.search(r"=\w+\.make(?:And|Or)List=", value), (path, context)
            if context.startswith("QudL10n.DialogueFaction.Response"):
                assert source.count("=subject=") == 1 and source != "=subject=", source
                assert "=subject." in value, value
            strings[context, source] = value
            if context == "QudL10n.Zone.BaseName":
                assert value == terms[source.casefold()], source
                fallback[source] = value
            if source.startswith("Jacobo, do you have advice for entering Bethesda Susa?"):
                jacobo += 1
                assert terms["jacobo"] in value, context

    # Keep fallback messages aligned with the native templates even if a translation changes.
    responses = {source: value for (context, source), value in strings.items()
                 if context.startswith("QudL10n.DialogueFaction.Response")}
    for source in ("=subject= doesn't seem to understand you.", "=subject= don't seem to understand you."):
        assert responses[source] == strings["Confused Effect Conversation", "=subject.Does:don't= seem to understand you."]
    assert responses["=subject= mind is in disarray."] == strings[
        "Confused Effect Conversation Telepathy", "=subject.The.name's:withTitles= mind is in disarray."]
    assert jacobo >= 10, jacobo
    assert strings["Conversation Sparafucile.SilentGreeting.FarewellSpara.Text",
                   "Live and drink, harm-artisan."] == "生生不息，饮水不断，杀伐之匠。"
    assert strings["Confused Effect Conversation", "=subject.Does:don't= seem to understand you."]
    assert strings["Confused Effect Conversation Telepathy", "=subject.The.name's:withTitles= mind is in disarray."]
    objects = ET.parse(MOD / "QudZhBase.Objects.xml")
    type_scope = "QudL10n.RightPanelLog.DamageType"
    suffix = strings[type_scope, "damage"]
    assert strings[type_scope, "crushing damage"] == terms["crushing damage"]
    for (context, key), value in strings.items():
        if context == "QudL10n Elemental Damage Type":
            assert strings[type_scope, key + " damage"] == value + suffix, key
    damage_scope = "QudL10n.RightPanelLog.DamageSources"
    for cause in ("tiny spines", "digestive enzymes"):
        assert strings[damage_scope + ".Raw", f"from %t {cause}!"] == "=owner=" + terms[cause]
    for shape in ("Positive", "Zero", "Fragment"):
        assert strings[damage_scope, shape].count("=cause=") == 1
    check_item_names(objects, rows)
    rail = objects.find(".//object[@Name='Hand Rail']/part[@Name='Render']")
    assert rail.get("DisplayName") == "{{W|手持}}光轨枪"
    assert any("闪 2" in v and "闪 1" in v for v in strings.values())
    assert strings["QudL10n.DialogueFaction.LibraryDonation.LibrarianName", "Sheba Hagadias"] == terms["sheba hagadias"]
    popup = strings["LibrarianGiveBook Popup", "=subject.The.name:noConfusion:baseOnly|strip= "
                    "=subject.verb:provide= some insightful commentary on =listed.makeAndList=."]
    assert "|strip|reviewZhLookup:QudL10n.DialogueFaction.LibraryDonation.LibrarianName=" in popup
    assert "=listed.reviewZhBooks=" in popup
    for kind in ("Text", "Mural", "Gospel"):
        assert any(context == "LibrarianGiveBook " + kind and "|reviewZhQuoteTitle=" in value
                   for (context, _), value in strings.items()), kind
    for part in ("ProgrammableRecoiler", "RandomRuinRecoiler"):
        fragment = strings[part + " Location-Based Name Fragment", "=zoneID.recoiler.name="]
        assert fragment == "=zoneID.recoiler.name|reviewZhRecoilerDestination=", part
        assert strings[part + " GetDisplayName", "=locationNameCache= recoiler"] == "=locationNameCache=" + terms["recoiler"]
    zones = zone_names(MOD / "QudZhBase.Worlds.xml")
    assert fallback["waterlogged tunnel"] == "积水隧道"
    if stock:
        damage = stock.with_name("DamageTypes.xml")
        if damage.is_file():
            check_damage_messages(damage, strings)
        original = zone_names(stock)
        missing = original.keys() - zones.keys()
        assert not missing, sorted(missing)
        for key, name in original.items():
            if name.startswith("subterranean "):
                assert name in fallback, name
            if name in fallback:
                assert zones[key] == fallback[name], (key, name, zones[key])
        print(f"Covered {len(original)} named stock zones")
    print(f"{len(ids)} terms, {len(files)} XML files, {len(fallback)} zone aliases")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--worlds", type=Path, help="Original game's StreamingAssets/Base/Worlds.xml")
    check(parser.parse_args().worlds)
    if __package__:
        from .check_local_fixes import check as check_local_fixes
    else:
        from check_local_fixes import check as check_local_fixes
    if check_local_fixes():
        raise SystemExit(1)
