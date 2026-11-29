"""Select display resources for the original ability and status screens."""

import json
import re
from xml.etree import ElementTree as ET

from .quest_catalog import CLEAN, part, read_catalogs


SCOPE = "HallelujahJeff.QudZh.AbilityStatus"
CHARACTER = "QudL10n.Character."
STAT_TERMS = {"Toughness": "体质", "Willpower": "意志"}
DETAILS = CHARACTER + "CustomEffectDetails"
PREFIXES = {
    "AbilityName.": "AbilityName:", "AbilityDescription.": "AbilityDescription:",
    "EffectName.": "EffectName:", "StatBoostName.": "StatBoostName:",
}
DYNAMIC = ("AbilityCounter.Clone", "AbilityCounter.Quills", "TetheredRecoil",
           "FlamingRayDetails", "InflatableAxons", "FabricatedAbility", "RecoilerDestinationStatus")
BOOK = "QudL10n.LOC-011481"
BOOK_LABELS = {"&WActive Effects&Y - =objectName=": "Book:Title", "No active effects.": "Book:Empty"}
STASIS_NAMES = {
    ("CommandStasisEntangler", "Stasis Entangler"): "停滞缠结器",
    ("ProjectStasisField", "Project Stasis Field"): "投射停滞力场",
}
CLASSIC = CHARACTER + "AbilityManager"
CLASSIC_SUFFIXES = {
    "Exit": ("}}-exit ", " {{W|=button=}}"),
    "Use": ("-Use Ability", "=button="),
    "Bind": ("-Map key", " =button="),
    "Unbind": ("-unbind", " =button="),
    "Reorder": ("-Change Order", " =prior=/=next="),
}


def classic_layout(rows):
    for key, (source, preface) in CLASSIC_SUFFIXES.items():
        value = rows.pop(key)
        if not value.startswith(preface):
            raise ValueError(f"Classic ability binding layout changed: {key}")
        tail = value.removeprefix(preface)
        yield source, ("}}" + tail) if key == "Exit" else tail
    prefix = None
    for key, source in (("Cooldown", "}} turn cooldown]"), ("CooldownTethered", "}} turn cooldown, astrally tethered]")):
        left, right = rows.pop(key).split("=rounds=")
        if (prefix is not None and prefix != left) or not left.endswith("{{C|") or not right.startswith("}}"):
            raise ValueError(f"Classic cooldown markup changed: {key}")
        prefix = left
        yield source, right
    yield " [{{C|", prefix
    if rows.pop("Category") != "{{W|=category=}}":
        raise ValueError("Classic category markup changed.")
    for raw, value in rows.items():
        closing = "}}" if raw in {" [disabled]", " [astrally tethered]"} else ""
        yield raw + closing, value + closing


def generate(release, catalog, stock_data):
    panel, native = read_catalogs(release)
    verified = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != verified["xml_sha256"]:
        raise ValueError("Character display coverage does not match the verified translation archive.")
    root = ET.fromstring(catalog)
    seen = set()
    counts = {}

    def add(group, key, value, revised=False):
        if not value or CLEAN.search(value) or key in seen:
            raise ValueError(f"Invalid or duplicate ability/status resource: {key}")
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{key}", Value=value + ("〔第2轮〕" if revised else ""))
        seen.add(key)
        counts[group] = counts.get(group, 0) + 1

    details = {}
    for row in panel.iter("string"):
        context, raw = row.get("Context", ""), row.attrib["ID"]
        if not context.startswith(CHARACTER):
            continue
        suffix = context.removeprefix(CHARACTER)
        value = row.get("Value") or row.text
        if context == DETAILS:
            if raw in details:
                raise ValueError(f"Duplicate effect detail: {raw}")
            details[raw] = value
            continue
        if context == CHARACTER + "SavedShieldDetails" and raw == "ProjectileReflection":
            add("ComplexEffect", "Reflection", value)
            continue
        if context == CHARACTER + "EffectDetails" and raw == "[effect details]":
            add("ComplexEffect", "EffectDetailsFallback", value)
            continue
        if context == CHARACTER + "PropertyAdjustment":
            add("PropertyAdjustment", "PropertyAdjust:" + raw, value)
            continue
        if context in {CHARACTER + "AbilityStatValue", CHARACTER + "AbilityStatChange"}:
            group = "StatValue" if context.endswith("StatValue") else "StatChange"
            # The shared attribute-save template also renders Shield Slam's Strength value.
            if not (group == "StatValue" and raw == "StrengthSave"):
                add(group, group + ":" + raw, value)
            continue
        if suffix.startswith("PropertyAdjustment."):
            add("PropertyAdjustment", "Property:" + part(suffix.removeprefix("PropertyAdjustment.")) + raw, value)
            continue
        if suffix.startswith("StatisticTemplate."):
            add("StatisticTemplate", "Statistic:" + part(suffix.removeprefix("StatisticTemplate.")) + raw, value)
            continue
        if suffix in DYNAMIC:
            text = value.replace("反冲", "回溯") if suffix == "TetheredRecoil" else value
            add("Dynamic", suffix + ":" + raw, text, revised=suffix in {"TetheredRecoil", "RecoilerDestinationStatus"})
            continue
        for prefix, group in PREFIXES.items():
            if suffix.startswith(prefix):
                identity = suffix.removeprefix(prefix)
                if not identity:
                    raise ValueError(f"Missing ability or effect identity: {context}")
                stasis_name = STASIS_NAMES.get((identity, raw)) if group == "AbilityName:" else None
                stat_boost = STAT_TERMS.get(identity) if group == "StatBoostName:" else None
                force_knife = group == "AbilityDescription:" and identity == "CommandFabricateForceKnife" and "力场匕首" in value
                if force_knife:
                    value = value.replace("力场匕首", "力场刀")
                add(group[:-1], group + part(identity) + raw, stasis_name or (stat_boost + "强化" if stat_boost else value),
                    revised=stasis_name is not None or stat_boost is not None or force_knife)
                break

    for raw, value in (
        ("Move speed multiplier", "移动速度倍率"), ("springing effect", "弹跳效果"),
        ("Range", "范围"), ("wings", "双翼"), ("SkillSource", "=name=技能"),
    ):
        add("StatChange", "StatChange:" + raw, value)

    for identity, raw, localized in (
        ("Intelligence", "intelligence", "智力"), ("Intelligence", "Intelligence", "智力"),
        ("Toughness", "坚韧", STAT_TERMS["Toughness"]), ("Willpower", "意志力", STAT_TERMS["Willpower"]),
    ):
        key = "Statistic:" + part(identity) + raw
        if key not in seen:
            add("Statistic", key, localized)

    for kind, color, source, value in (
        ("LongbladeEffect_EnGarde", "G", "En garde!", "备战姿态"),
        ("LongbladeStance_Aggressive", "R", "aggressive stance", "进攻架势"),
        ("LongbladeStance_Defensive", "G", "defensive stance", "防御架势"),
        ("LongbladeStance_Dueling", "W", "dueling stance", "决斗架势"),
    ):
        identity = "XRL.World.Effects." + kind
        add("EffectName", "EffectName:" + part(identity) + "{{" + color + "|" + source + "}}",
            "{{" + color + "|" + value + "}}", revised=True)

    used = set()
    for loc, item in coverage["outside_round2"].items():
        for context, raw in item.get("keys", ()):
            if context != DETAILS:
                continue
            match = re.fullmatch(r"(XRL\.World\.Effects\.\w+)::GetDetails", item["caller"])
            if not match or raw not in details:
                raise ValueError(f"No verified effect type and details pair for {loc}")
            used.add(raw)
            en_garde = loc == "LOC-007014" and raw == "Lunge and Swipe have no cooldown."
            add("EffectDetails", "EffectDetails:" + part(match[1]) + raw,
                "突刺和挥击无需冷却。" if en_garde else details[raw], revised=en_garde)
    if used != details.keys():
        raise ValueError("Unmapped direct effect details in the archive.")

    classic_rows = {}
    for row in panel.iter("string"):
        context, raw = row.get("Context"), row.attrib["ID"]
        if context == CLASSIC:
            if raw in classic_rows:
                raise ValueError(f"Duplicate classic ability text: {raw}")
            classic_rows[raw] = row.get("Value") or row.text
        elif context == "QudL10n.RightPanelLog.LOC-006383" and raw == "FullReason":
            add("Classic", "ClassicReason", row.get("Value") or row.text)
    for raw, value in classic_layout(classic_rows):
        add("Classic", "Classic:" + raw, value)

    attributes = {}
    for row in native.iter("string"):
        context = row.get("Context")
        if context == BOOK:
            raw, value = row.attrib["ID"], row.get("Value") or row.text
            if raw in BOOK_LABELS:
                value = value.replace("=objectName|reviewZhReference|reviewZhWithoutMark=", "=objectName=")
                add("Book", BOOK_LABELS[raw], value)
        elif context == "activated ability classes":
            value = row.get("Value") or row.text
            if not value or CLEAN.search(value):
                raise ValueError(f"Invalid ability category: {row.get('ID')}")
            ET.SubElement(root, "string", Context="activated ability classes", ID=row.attrib["ID"], Value=value)
            counts["AbilityClass"] = counts.get("AbilityClass", 0) + 1
        elif context == "QudL10n Statistic Key Display":
            key = row.attrib["ID"]
            text = row.get("Value") or row.text
            attributes[key] = text.replace("心灵护甲", "精神护甲") if key == "MA" else text
            add("StatAttribute", "StatAttribute:" + key, attributes[key])

    implant_stats = {"Strength", "Agility", "Toughness", "Willpower", "Ego", "AV", "DV", "MoveSpeed", "Hitpoints",
                     "AcidResistance", "ColdResistance", "ElectricResistance", "HeatResistance"}
    stock_stats = {row.get("Name"): row for row in ET.parse(stock_data / "Statistics.xml").getroot().findall("statistic")}
    for name in sorted(implant_stats):
        stat = stock_stats[name]
        forms = {stat.findtext(field) or name for field in ("displayName", "displayTitle")}
        for raw in sorted(forms):
            key = "Statistic:" + part(name) + raw
            if key not in seen:
                add("StatisticTemplate", key, attributes[name])
    if counts.get("Book") != len(BOOK_LABELS) or not set(group[:-1] for group in PREFIXES.values()) <= counts.keys():
        raise ValueError("The verified ability or status resources are incomplete.")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), counts
