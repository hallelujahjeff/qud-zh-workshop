"""Merge the replayed native parameter templates into the preview strings."""

import csv
import hashlib
import json
import re
from functools import cache
from pathlib import Path
from xml.etree import ElementTree as ET

from .quest_catalog import CLEAN
from .standalone_resources import STASIS_APPEARANCE, stasis_appearance_caption


LAYOUT = Path(__file__).with_name("native_template_layout.csv")
STRATEGY = "existing_parameterized_template"
MERGED_STRINGS = "Strings.zh.xml"
BODY_SLOTS = "HallelujahJeff.QudZh.BodySlots"
BODY_SLOTS_SHA256 = "c18ffd52cf14b6197e0480473b012e58c1d5adc678760a2cd293dda6460cc1b0"
SAVE_DEBUG_CONTEXTS = {"Stat MakeSave SavingThrowDebug", "Stat RollSave SavingThrowDebug"}
SAVE_CAUSE = "QudL10n.DebugTools.SavingThrowCause"
SAVE_CAUSES = {
    "Disease": "疾病",
    "Disarm": "缴械",
    "Injected Damaging Poison": "注入的伤害性毒液",
    "Knockdown": "击倒",
    "Poison": "毒素",
    "Stun": "眩晕",
    "StunningForce Stun": "震慑力场造成的眩晕",
}
ZONE_ENTRY_TITLES = {"ZoneManager MessageLog Entering Zone (Joppa)", "ZoneManager MessageLog Entering Zone (not Joppa)"}
ZONE_ENTRY_NOTES = "ZoneManager MessageLog Entering Zone - Zone has notes"
ZONE_NAME_CONTEXTS = {"ZoneManager Zone Name, " + part for part in (
    "append context without articles", "append surface level", "append strata level",
)}
SUBSTITUTIONS = {
    **{context: ("=vscause|wrap:", "=vscause|reviewZhSaveCause|wrap:") for context in SAVE_DEBUG_CONTEXTS},
    "InventoryItemConvertor VerbedAnObject WithList": ("=all.andList=", "=all.reviewZhProducts="),
    "Physics AccelerateInternal knocked message": ("=dir.to.the.direction|", "=dir.reviewZhToward|"),
    "Inventory take from direction": ("=direction.from.the.direction=", "=direction.reviewZhFromDirection="),
    "PaxInfection FireEvent ActivatePaxInfection": (":noHere=", ":noHere:reviewZhToward="),
    "DrawABead Success Message Direction": ("=object.to.the.direction=", "=object.to.the.direction:reviewZhToward="),
    "PluckablePolyp Pluck Message": ("=subject.to.its.direction#object", "=subject.to.its.direction:reviewZhToward#object"),
    **{context: ("=zone.Name=", "=zone.ReviewZhEntryName=") for context in ZONE_ENTRY_TITLES},
    ZONE_ENTRY_NOTES: ("=notes.commaList=", "=notes.reviewZhMapNotes="),
    "FactionDeed Popup Message": ("=date.day:reviewZh:afterMonth=", "=date.reviewZhMonthDay="),
    "Quills DefenderHit Quills Broke": (".things:reviewZhQuills#", ".reviewZhQuills#"),
    "GameObject Delegate AOrStack Single": ("=object.a.name:single=", "=object.name:single="),
    "Snapjaw_Howl Frenzied Message": (".AggregatedAndList:serial|", ".reviewZhAggregatedList|"),
}
LIST_CONTEXTS = {
    "Liquid Volume - clean message (with volume)", "Liquid Volume - clean message (with object)",
    "Liquid Volume - clean message no known source", "QuickenMind SomeCooldowns Success",
    "StiltWell Threw Items Message", "ProperAndList replacer - proper names",
    "ProperAndList replacer - regular names", "ProperAndList replacer - proper names and regular names",
}
REALITY_FAILURE = "RealityStabilized FailedToContest"
REALITY_FAILURE_FIXED = {REALITY_FAILURE + " " + branch for branch in
                         ("Popup", "Popup, has face and feels pain", "- Player Witnessing, not identified")}
REALITY_WITNESS = REALITY_FAILURE + " - Player Witnessing"
SHORT_CIRCUIT = "RealityStabilized ShortCircuitDevice, "
COLLISION_NOTICES = {"Physics AccelerateInternal knocked message", "Physics AccelerateInternal collide message"}
THORN_NOTICES = {"ReflectDamage Message Log", "Quill Reflected Damage - impaled", "Quills fling", "Quills fling (while engulfed)"}
STATIC_SUPPORT_CONTEXTS = {"CookingDomainAgility_UnitAgility Description"} | REALITY_FAILURE_FIXED
SUPPORT_CONTEXTS = STATIC_SUPPORT_CONTEXTS | {
    "Base Liquid - drams of liquid template no color", "Base Liquid - drams of liquid template with color",
    "Base Liquid - cardinal drams of liquid template no color", "Base Liquid - cardinal drams of liquid template with color",
    "Liquid Volume - drams of liquid template (no rules)", "Liquid Volume - drams of liquid template",
    "Liquid Volume - drams of liquid template (for sorting)", "Liquid Volume - Get compound name",
    "Physics Passing By Object With Article", "DelegatesJournal RevealedText", "GameObject Delegate AOrStack Single",
    "ProperAndList replacer - regular names", "ProperAndList replacer - proper names and regular names",
    "ProperAndList replacer - proper names", "ProperAndList replacer - item name (proper)",
    "ProperAndList replacer - pluralize name",
    "AggregatedAndList replacer - =aggregate= list item",
    "CookingDomainPhotosyntheticSkin_UnitQuickness Description",
} | ZONE_NAME_CONTEXTS | {REALITY_WITNESS}


def add_body_slots(root, native_review):
    source = (native_review / "body-slot-names.zh.json").read_bytes()
    if hashlib.sha256(source).hexdigest() != BODY_SLOTS_SHA256:
        raise ValueError("Body slot glossary does not match the reviewed source.")
    for key, text in json.loads(source).items():
        ET.SubElement(root, "string", Context=BODY_SLOTS, ID=f"{BODY_SLOTS}:{key.lower()}", Value=text)


def adapt(context, text):
    text = CLEAN.sub("", text)
    if context == STASIS_APPEARANCE:
        return stasis_appearance_caption(text)
    if context in SUBSTITUTIONS:
        original, replacement = SUBSTITUTIONS[context]
        if text.count(original) != 1:
            raise ValueError(f"Unexpected input to native template adaptation: {context}")
        text = text.replace(original, replacement)
    if context in LIST_CONTEXTS or not context and "=skills.andList=" in text:
        text = text.replace(".andList", ".reviewZhList")
    if context in {"Companion fell down a hole message log", "StairsDown FallDown"}:
        text = text.replace("#useDefinite=", "#useDefinite|reviewZhReference=")
    if context.startswith(REALITY_FAILURE) or context.startswith(SHORT_CIRCUIT):
        text = (text.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
                    .replace("=object.name=", "=object.name|reviewZhWithoutMark=")
                    .replace("=user.name=", "=user.name|reviewZhWithoutMark=")
                    .replace("=subject.name:includeAdjunctNoun=", "=subject.name:includeAdjunctNoun|reviewZhWithoutMark=")
                    .replace("迸出四溅的火花", "突然火花四溅"))
        text += "〔第2轮〕"
    if context in COLLISION_NOTICES:
        text = (text.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
                    .replace("=object.name=", "=object.name|reviewZhWithoutMark=")) + "〔第2轮〕"
    if context in THORN_NOTICES:
        text = (text.replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
                    .replace("=object.name=", "=object.name|reviewZhWithoutMark=")
                    .replace("=quillsName=", "=quillsName|reviewZhQuillName=")
                    .replace(" =amount= ", "=amount=").replace(" =damage= ", "=damage=")) + "〔第2轮〕"
    if context in ZONE_ENTRY_TITLES or context == ZONE_ENTRY_NOTES:
        text += "〔第2轮〕"
    return text


def support_entries(inputs):
    found = [(context, node) for (context, _), node in inputs.items() if context in SUPPORT_CONTEXTS]
    if len(found) != len(SUPPORT_CONTEXTS) or {context for context, _ in found} != SUPPORT_CONTEXTS:
        raise ValueError("Native template dependencies must match exactly one reviewed key per context.")
    return [ET.Element("string", dict(node.attrib, Value=adapt(context, value(node)), QudL10nScoped="true"))
            for context, node in sorted(found)]


def value(node):
    return node.get("Value", node.text or "")


def merged_xml(merged, filename, tag):
    manifest = json.loads((merged / "merge-manifest.json").read_text(encoding="utf-8-sig"))
    expected = next(row for row in manifest["xml_outputs"] if row["file"] == filename)
    source = (merged / "mod-data" / filename).read_bytes()
    root = ET.fromstring(source)
    if (hashlib.sha256(source).hexdigest() != expected["sha256"]
            or root.tag != tag or root.get("Lang") != "zh"):
        raise ValueError(f"{filename} does not match the verification manifest.")
    return root


@cache
def source_index(merged):
    """Read and verify the input XML once per build. Catalog stages treat its nodes as read-only."""
    root = merged_xml(merged, MERGED_STRINGS, "strings")

    ordinary = {}
    scoped = {}
    for node in root.iter("string"):
        context, id_ = node.get("Context") or "", node.get("ID")
        if id_ is None:
            continue
        if node.get("QudL10nScoped") != "true":
            ordinary[context, id_] = node
        elif (context or node.get("QudNativeContextless") == "true") and (
                value(node) != id_ or node.get("OrderAdjust") is not None
                or node.get("QudL10nBindIdentity") == "true"):
            scoped[context, id_] = node
    return ordinary | scoped


DESCRIPTION_SCOPE = "QudNativeReview Description Short"
IMPLANT_RULES = "Cybernetics Base Item - Short Description Rules"
IMPLANT_ADJECTIVE = "Cybernetics Base Item - DisplayName Adjective"
IMPLANT_BEHAVIOR = "QudL10n.ItemEquipment.CyberneticBehavior."
IMPLANT_DYNAMIC = "QudL10n.ItemEquipment.CyberneticRules"
IMPLANT_CATEGORIES = "QudL10n Schemasoft Category Title"
IMPLANT_TIERS = "QudL10n Schemasoft Tier Title"
IMPLANT_SOCIAL = "CyberneticsSocialCoprocessor GetCyberneticsBehaviorDescriptionEvent Description"
IMPLANT_SOFTWARE = {
    "QudL10n.LOC-011575": ("{{Y|Schemasoft [{{C|=categoryTitle=, =tierTitle=}}]}}", "Schemasoft", "图纸软体", "图纸软件"),
    "QudL10n.LOC-011576": ("{{Y|Skillsoft [{{W|=skillName=}}]}}", "skillsoft", "技能软体", "技能软件"),
    "QudL10n.LOC-011577": ("{{Y|Skillsoft Plus [{{W|=skillName=}}]}}", "skillsoft", "技能软体", "强化技能软件"),
}
INSPECT_EFFECT = "Description LongDescription Effect"
INSPECT_GENDER = "Description LongDescription Gender"
INSPECT_LISTS = {
    "Description LongDescription Physical Features": "Physical Features: =features.commaList=",
    "Description LongDescription Equipped Items": "Equipped: =equipItems.commaList=",
}
ITEM_DECORATIONS = {
    "Engraved": ("engraving", "镌刻", "刻有"),
    "Painted": ("painting", "彩绘", "绘有"),
}
DESCRIPTION_PRONOUN = re.compile(
    r"(=(?:pronouns|player|subject)\.(?:subjective|they|objective|them|possessive|their|its|possessiveAdjective"
    r"|reflexive|itself|personTerm|this|indicativeProximal))(?=[=|#])", re.IGNORECASE
)


def add_inspection_entries(root, inputs):
    marker = "〔第2轮〕"
    templates = {
        (INSPECT_EFFECT, "=effect.description="): "=effect.reviewZhInspectEffect=",
        (INSPECT_GENDER, "Gender: =gender.name="): "性别：=gender.reviewZhInspectGender=" + marker,
        (IMPLANT_RULES, "Target body parts: =slots.commaList="): "可植入部位：=slots.reviewZhImplantSlots=" + marker,
    }
    reviewed = {(scope, raw) for scope, raw in INSPECT_LISTS.items()}
    reviewed.update((IMPLANT_RULES, raw) for raw in (
        "Destroyed when uninstalled.", "License points: =cost=", "Only compatible with True Kin genotypes",
    ))
    reviewed.update({(IMPLANT_ADJECTIVE, "[{{W|Implant}}] -"), ("Last Sultan Name", "Resheph")})
    behavior = {(context, raw) for context, raw in inputs if context.startswith(IMPLANT_BEHAVIOR)}
    if len(behavior) != 77:
        raise ValueError(f"Expected 77 original implant behavior descriptions, found {len(behavior)}.")
    reviewed.update(behavior)

    for kind, (arg, label, verb) in ITEM_DECORATIONS.items():
        context = kind + " Postfix"
        original = (f"{kind}: This item is {kind.lower()} with a scene from the life of the ancient "
                    "=sultanTerm= {{magenta|=sultan=}}:\n\n=" + arg + "=")
        name = "=sultan|reviewZhFactionTerm|reviewZhGeneratedName|reviewZhWithoutMark=" if kind == "Painted" else (
            "=sultan|reviewZhFactionTerm|reviewZhWithoutMark=")
        templates[context, original] = (f"{label}：这件物品上{verb}古代=sultanTerm|reviewZhFactionTerm="
                                        "{{magenta|" + name + "}}生平中的一幕：\n\n"
                                        f"={arg}|reviewZhWithoutMark=" + marker)
        templates[f"Mod{kind} Story Marred", "<marred and unreadable>"] = "〈因磨损已无法辨认〉" + marker

    for key in sorted(reviewed):
        text = CLEAN.sub("", value(inputs[key])).rstrip()
        if key[0] == IMPLANT_ADJECTIVE:
            text = text.replace("}}] -", marker + "}}] -")
        elif key[0] != "Last Sultan Name":
            text += marker
        templates[key] = text
    for key in ("Schema", "Single", "Tree", "StasisFixed", "StasisRange"):
        templates[IMPLANT_DYNAMIC, key] = CLEAN.sub("", value(inputs[IMPLANT_DYNAMIC, key])) + marker
    for key, duration in (("ArenaFixed", "=min="), ("ArenaRange", "=min= 至 =max=")):
        templates[IMPLANT_DYNAMIC, key] = (
            "主动能力。冷却 =cooldown= 回合。\n"
            "划出最多 =exclusion= 格作为豁免区。除豁免区和你所在的一格外，"
            f"本区域的所有格子都会被停滞力场覆盖，持续 {duration} 回合。\n"
            "本地晶格的算力会增强这件义体的效果。" + marker
        )
    templates[IMPLANT_DYNAMIC, "StatError"] = "【属性配置有误：=entry=】" + marker
    social = [(raw, node) for (context, raw), node in inputs.items() if context == IMPLANT_SOCIAL]
    if len(social) != 1:
        raise ValueError(f"Expected one social coprocessor template, found {len(social)}.")
    original, node = social[0]
    templates[IMPLANT_SOCIAL, original] = CLEAN.sub("", value(node)).replace("额外向 =proselytizeLimitBonus= 个生物布道", "多向 =proselytizeLimitBonus= 个生物布道") + marker
    for scope, (raw, stock, workshop, label) in IMPLANT_SOFTWARE.items():
        display = CLEAN.sub("", value(inputs[scope, raw])).replace("蓝图软件", "图纸软件")
        templates[scope, raw] = display + marker
        for base in (stock, workshop):
            templates[scope, "{{Y|" + base + "}}"] = "{{Y|" + label + "}}" + marker
    existing = {(node.get("Context") or "", node.get("ID")) for node in root.iter("string")}
    overlap = existing.intersection(templates)
    if overlap:
        raise ValueError(f"Duplicate inspection entries: {sorted(overlap)}")
    for (context, raw), text in sorted(templates.items()):
        source = inputs.get((context, raw))
        attrs = dict(Context=context, ID=raw, Value=text, QudL10nScoped="true")
        if source is not None and source.get("OrderAdjust") is not None:
            attrs["OrderAdjust"] = source.get("OrderAdjust")
        ET.SubElement(root, "string", attrs)
    for context, expected in ((IMPLANT_CATEGORIES, 9), (IMPLANT_TIERS, 3)):
        terms = {raw.lower(): CLEAN.sub("", value(node)) for (scope, raw), node in inputs.items() if scope == context}
        if len(terms) != expected or any((context, key) in existing for key in terms):
            raise ValueError(f"Incomplete or duplicate implant terminology: {context}")
        for key, text in sorted(terms.items()):
            ET.SubElement(root, "string", Context=context, ID=key, Value=text, QudL10nScoped="true")


ARMOR_RULES = "QudL10n.ItemEquipment.Armor"
ARMOR_BONUS_LABEL = "QudL10n Armor Bonus Label "
SENTIENT_PREFERENCES = "QudL10n.ItemEquipment.Sentient"
SENTIENT_FEELING = "QudL10n.LOC-008130"
FEELINGS = ("hates you", "dislikes you", "feels neutral towards you", "loves you", "likes you")
REGEN_TANK = "QudL10n.ItemEquipment.RegenTank"
REGEN_STATUS = "QudL10n.LOC-007837"
BANNER_DESCRIPTION = "Banner Description"
BANNER_TERMS = "QudL10n.ItemEquipment.Banner"
GENERATED_NAMES = "QudL10n.ItemEquipment.GeneratedName."
BASILISK_DESCRIPTION = "QudL10n.LOC-011712"


def add_equipment_inspection(root, inputs):
    resources = {}
    for (scope, key), node in inputs.items():
        if scope in (ARMOR_RULES, SENTIENT_PREFERENCES) or scope.startswith(ARMOR_BONUS_LABEL):
            resources[scope, key] = CLEAN.sub("", value(node))
    for feeling in FEELINGS:
        key = "\n{{R|=name==is= sentient and =pronoun= " + feeling + ".}}"
        resources[SENTIENT_FEELING, feeling] = CLEAN.sub("", value(inputs[SENTIENT_FEELING, key]))
    fallback = "\n{{R|=name==is= sentient and =pronoun= =feeling=.}}"
    resources[SENTIENT_FEELING, "Other"] = CLEAN.sub("", value(inputs[SENTIENT_FEELING, fallback]))
    counts = (
        sum(scope == ARMOR_RULES for scope, _ in resources),
        sum(scope.startswith(ARMOR_BONUS_LABEL) for scope, _ in resources),
        sum(scope == SENTIENT_PREFERENCES for scope, _ in resources),
    )
    if counts != (7, 14, 7):
        raise ValueError(f"Incomplete equipment inspection resources: {counts}")
    # The glossary supersedes the armor-specific legacy translation of MA.
    resources[ARMOR_BONUS_LABEL + "MA", "MA"] = "精神护甲"
    for (scope, key), text in sorted(resources.items()):
        nested = scope == SENTIENT_PREFERENCES and key in {"Drink", "Violence", "NamedItem"}
        ET.SubElement(root, "string", Context=scope, ID=key, QudL10nScoped="true",
                      Value=text if nested else text + "〔第2轮〕")


def add_device_details(root, inputs):
    marker = "〔第2轮〕"
    scopes = {REGEN_TANK, REGEN_STATUS, BANNER_DESCRIPTION, BASILISK_DESCRIPTION,
              "Banner Display Adjective", "Banner Display Adjective Raised", "Active Part Local Failure RegenTank"}
    generated = {"Pseudopod", "Prism", "ThermalBeam", "Basilisk",
                 "Gaslight.Gaslight Dagger", "Gaslight.Gaslight Sword", "Gaslight.Gaslight Chisel"}
    scopes.update(GENERATED_NAMES + name for name in generated)
    rows = {(scope, key): CLEAN.sub("", value(node)) for (scope, key), node in inputs.items() if scope in scopes}
    war_trance = "{{r|war trance}}"
    rows[BANNER_TERMS, war_trance] = CLEAN.sub("", value(inputs[BANNER_TERMS, war_trance]))
    for name in ("the Putus Templar", "Putus Templar", "the 普图斯圣殿骑士团"):
        rows[BANNER_TERMS, name] = "普图斯圣殿骑士团"
    rows[REGEN_TANK, "cloning draught"] = "克隆药剂"
    for (scope, key), node in inputs.items():
        if scope == "ActivePartStatus StatusSummary":
            rows[REGEN_STATUS, key] = CLEAN.sub("", value(node))
    for (scope, key), text in tuple(rows.items()):
        if scope.startswith(GENERATED_NAMES + "Gaslight.") and key.startswith("{{gaslight|gaslight}}"):
            uncharged = rows[scope, key.replace("{{gaslight|gaslight}}", "gaslight", 1)]
            charged = "{{gaslight|气灯}}" + uncharged.removeprefix("气灯")
            rows[scope, key] = rows[scope, text] = charged
            rows[scope, uncharged] = uncharged
    for (scope, key), text in sorted(rows.items()):
        if scope == BANNER_DESCRIPTION:
            text = text.replace("=effect.name=", "=effect.name|reviewZhBannerEffect=")
            text = text.replace("=factionId.factionName=", "=factionId.factionName|reviewZhBannerFaction=")
        if scope == REGEN_STATUS:
            text = text.replace("=liquidName= 不足", "=liquidName=不足")
        nested = scope in {BANNER_TERMS, REGEN_STATUS, "Active Part Local Failure RegenTank"} or (scope, key) == (REGEN_TANK, "cloning draught")
        attrs = dict(Context=scope, ID=key, QudL10nScoped="true", Value=text if nested else text + marker)
        order = inputs.get((scope, key))
        if order is not None and order.get("OrderAdjust") is not None:
            attrs["OrderAdjust"] = order.get("OrderAdjust")
        ET.SubElement(root, "string", attrs)


def add_reviewed_descriptions(catalog, merged):
    root = ET.fromstring(catalog)
    inputs = source_index(merged)
    resources = {key: CLEAN.sub("", value(node)) for (context, key), node in inputs.items()
                 if context == DESCRIPTION_SCOPE}
    if len(resources) != 322 or any(node.get("Context") == DESCRIPTION_SCOPE for node in root.iter("string")):
        raise ValueError("Unexpected reviewed description set.")
    for key, text in sorted(resources.items()):
        text = DESCRIPTION_PRONOUN.sub(r"\1:reviewZhDescription", text)
        ET.SubElement(root, "string", Context=DESCRIPTION_SCOPE, ID=key, Value=text + "〔第2轮〕", QudL10nScoped="true")
    add_inspection_entries(root, inputs)
    add_equipment_inspection(root, inputs)
    add_device_details(root, inputs)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def generate(merged, release, audit, native_review, catalog):
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != receipt["xml_sha256"] or coverage["assembly_sha256"] != receipt["patch_sha256"]:
        raise ValueError("Native parameter coverage does not match the verified DLL release.")
    release_sites = {row["site"]: row for row in coverage["entries"] if row["strategy"] == STRATEGY}
    with audit.open(encoding="utf-8-sig") as source:
        designs = {row["id"]: row["design"] for line in source if (row := json.loads(line))["id"] in release_sites}
    inputs = source_index(merged)
    root = ET.fromstring(catalog)
    add_body_slots(root, native_review)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    appended = set()
    seen_sites = set()

    with LAYOUT.open(encoding="utf-8", newline="") as source:
        for row in csv.DictReader(source):
            site = row["Site"]
            saved = release_sites.get(site)
            design = designs.get(site)
            if (site in seen_sites or saved is None or saved["loc"] != row["LOC"]
                    or design is None or design["strategy"] != STRATEGY):
                raise ValueError(f"Invalid native parameter layout row: {row['LOC']} / {site}")
            seen_sites.add(site)
            key = design.get("context") or "", design.get("id")
            node = inputs.get(key)
            if node is None or hashlib.sha256(value(node).encode()).hexdigest() != row["ReviewedValueSHA256"]:
                raise ValueError(f"Native template changed or is missing: {row['LOC']} / {key}")
            if key in appended:
                continue
            text = adapt(key[0], value(node))
            if key == ("", "=subject.An= =subject.verb#ArriveVerb= =subject.to.the.direction=."):
                text = text.replace("=subject.name=", "=subject.name|reviewZhReference|reviewZhWithoutMark=")
                text = text.replace("reviewZhAction:appear", "reviewZhAction:move") + "〔第2轮〕"
            if key[0] == "Elec Gen DrinkCharge Unretained":
                text = ("=subject.name|reviewZhReference|reviewZhWithoutMark=从=object.name|reviewZhReference|reviewZhWithoutMark="
                        "吸取了电能，却一点也没存住。〔第2轮〕")
            if key in existing:
                root.remove(existing[key])
            attrs = dict(node.attrib, Value=text, QudL10nScoped="true")
            if not key[0]:
                attrs["QudNativeContextless"] = "true"
            ET.SubElement(root, "string", attrs)
            appended.add(key)
    root.extend(support_entries(inputs))
    for cause, text in SAVE_CAUSES.items():
        ET.SubElement(root, "string", Context=SAVE_CAUSE, ID=cause, Value=text, QudL10nScoped="true")

    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(seen_sites), len(appended)
