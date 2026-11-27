"""Collect verified location resources under mod-owned lookup keys."""

import hashlib
import json
import re
from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .quest_catalog import CLEAN, part, read_catalogs
from .status_notice_catalog import MARK


SCOPE = "HallelujahJeff.QudZh.Places"
VISIT_SCOPE = "QudL10n.WorldExploration.Visit"
REGION_DISCOVERY = {
    "Region Discovery Popup", "Region Discovery Accomplishment", "Region Discovery mural text",
    "Region Discovery gospel text", "HistoricEvent AddQuestsForRegion Step Name", "HistoricEvent AddQuestsForRegion Quest Name",
}
RELIC_DISCOVERY = "HistoricEvent AddQuestsForRelic "
RELIC_RECORDS = {"SultanShrine Relic Discovery Mural", "SultanShrine Relic Discovery Gospel"}
RELIC_RECOVERY = "QudL10n.QuestJournal.HistoricRelic"
JOURNAL_REPORTS = "QudL10n.DebugTools.Reports"
LANDMARK = "QudL10n.RightPanelLog.Landmark"
JOPPA_LANDMARK = "QudL10n.RightPanelLog.JoppaLandmark"
JOURNAL_LANDMARK_DIRECTIONS = "QudL10n.WorldExploration.JournalLandmarkDirections"
LANDMARK_MISSING = "You are nut currently in a landmark location."
LANDMARK_DIRECTIONS = "Text Replacer listDirectionsTo "
SIGNPOST = ("DynamicQuestSignpostConversation", "DynamicQuestSignpostConversation Dialog")
ARCH_NOUN_SCOPE = "QudL10n.RightPanelLog.RustedArchNoun"
RAW_STYLES = ("Chiliad Qudish Site", "Eater", "Qudish", "Qudish Site")
SETTLEMENT_STYLES = ("Goatfolk Site", "Qlippoth Site")
CONFUSION_STYLES = ("Confused", "FuriousConfused")
CONFUSION = "QudL10n.CombatDamage.Confusion"
SYLLABLES = "QudL10n.RightPanelLog.NameSyllables."
NAME_STYLE = "QudNativeReview Name Style "
SLOTS = re.compile(r"=([a-z]+)=")
JSONC_COMMENTS = re.compile(r'"(?:\\.|[^"\\])*"|//[^\r\n]*|/\*.*?\*/', re.DOTALL)
HEADER = "Ereshkigal delivers insight from the Thin World:\n\n"
TERMINAL_SCOPE = "QudL10n.DialogueFaction.Terminal"
CYBERNETICS_SCOPE = "QudL10n.Character.Cybernetics"
TERMINAL_POWER_SCOPES = {"ScriptCallToArms Power Available", "ScriptCallToArms Power Fail", "ScriptCallToArms Power Insufficient"}
PREFIXES = {
    "QudL10n.SystemUI.SavedLocation": "Fixed:",
    "QudL10n.RightPanelLog.HistoricLocationName": "Unknown:",
    "QudL10n.RightPanelLog.MapReveal": "Reveal:",
    "QudL10n.DialogueFaction.Terminal.Insight": "Insight:",
}


def reviewed_spice(native_review, receipt):
    reviewed = native_review / "reviewed-data"
    raw_name = "HistorySpice.jsonc"
    zh_name = "QudNativeTemplateReview/HistorySpice.Review.json"
    sources = []
    for name in (raw_name, zh_name):
        data = (reviewed / name).read_bytes()
        if hashlib.sha256(data).hexdigest() != receipt["data_inputs"][name]:
            raise ValueError(f"Historic word pools do not match the render audit: {name}")
        sources.append(data.decode("utf-8-sig"))
    source, localized = sources
    stock = JSONC_COMMENTS.sub(lambda match: match[0] if match[0].startswith('"') else "", source)
    return json.loads(stock)["spice"], json.loads(localized)


def ruins_terms(source, localized):
    groups = source["@siteModifiers1"] + source["@siteModifiers2"]
    for group in sorted(set(groups)):
        originals, translations = source[group], localized[group]
        if len(originals) != len(translations):
            raise ValueError(f"Historic word pool has mismatched entry counts: {group}")
        for raw, value in zip(originals, translations):
            if group == "ordinal" and re.fullmatch(r"第 -?\d+", value):
                value = f"第{value[2:]}号"
            yield "Ruins:" + part(group) + raw.lower(), value


def farm_terms(source, localized):
    groups = {
        "Suffix": ("commonPhrases", ("farm", "pigfarm", "starapplefarm", "shire")),
        "Prefix": ("instancesOf", ("farmyPrefixes", "pigfarmyPrefixes", "starapplefarmyPrefixes")),
    }
    terms = {}
    for kind, (group, pools) in groups.items():
        for pool in pools:
            en, zh = source[group][pool], localized[group][pool]
            if len(en) != len(zh):
                raise ValueError(f"Farm pool has different numbers of reviewed entries: {pool}")
            for raw, display in zip(en, zh):
                if raw.startswith("=^:") and display == raw.replace("=^:", f"=spice:nativeTemplateReview.{group}."):
                    if raw[3:].split(".", 1)[0] not in pools:
                        raise ValueError(f"Unreviewed nested farm pool: {pool}/{raw}")
                    continue
                if "=" in raw or "=" in display:
                    raise ValueError(f"Unsupported farm word template: {pool}/{raw}")
                key = f"Farm:{kind}:{raw.lower()}"
                if terms.setdefault(key, display) != display:
                    raise ValueError(f"Ambiguous farm word: {key}")
    if len(terms) != 28:
        raise ValueError("The reviewed farm word list is incomplete.")
    yield from sorted(terms.items())
    yield "Farm:Name", "=prefix==suffix="
    yield "Farm:Possessive", "=prefix=的=suffix="


def add_places(release, catalog, native_review=None):
    panel, native = read_catalogs(release)
    root = ET.fromstring(catalog)
    seen = set()

    def add(key, value, revised=False):
        if key in seen or not value or CLEAN.search(value):
            raise ValueError(f"Invalid location resource: {key}")
        seen.add(key)
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{key}", Value=value + MARK if revised else value)

    for row in panel.iter("string"):
        context, raw = row.attrib["Context"], row.attrib["ID"]
        value = row.get("Value") or row.text
        if context in PREFIXES:
            add(PREFIXES[context] + raw, value)
        elif context == "QudL10n.RightPanelLog.LOC-006224" and raw == HEADER:
            add("Insight:Header", value)
        elif (context, raw) == ("QudL10n.WorldExploration.ZoneLabel", "Label"):
            add("Caption", value)
        elif (context, raw) == (CONFUSION, "Name"):
            add("ConfusionName", CLEAN.sub("", value), revised=True)
        elif context.startswith(CONFUSION + "."):
            name, pool = context.removeprefix(CONFUSION + ".").rsplit(".", 1)
            if name in CONFUSION_STYLES:
                add("Syllable:" + part(name) + part(pool) + raw, CLEAN.sub("", value))
        elif context.startswith(SYLLABLES):
            name, pool = context.removeprefix(SYLLABLES).rsplit(".", 1)
            if name in RAW_STYLES or (native_review is not None and name in SETTLEMENT_STYLES):
                add("Syllable:" + part(name) + part(pool) + raw, value)
    for row in native.iter("string"):
        if (row.get("Context"), row.get("ID")) == ("QudL10n Journal Tab", "Locations"):
            add("Tab:Locations", row.get("Value") or row.text)
    if native_review is not None:
        review = native_review / "Strings.NativeTemplateReview.zh.xml"
        receipt = json.loads((native_review / "render-audit/last-installed-audit.json").read_text(encoding="utf-8-sig"))
        expected = receipt["inputs"][review.name]
        data = review.read_bytes()
        if hashlib.sha256(data).hexdigest() != expected:
            raise ValueError("The native name review XML does not match its render audit.")
        for row in ET.fromstring(data).iter("string"):
            context, raw = row.get("Context", ""), row.get("ID", "")
            value = row.get("Value") or row.text
            style = context.removeprefix(NAME_STYLE)
            if not context.startswith(NAME_STYLE):
                continue
            if style.startswith("Qudish ") and style.endswith(" Site") and raw.startswith("Template "):
                if not raw.endswith(" =name=") or raw.count("=") != 2 or value.count("=name=") != 1:
                    raise ValueError(f"Unsupported terrain name template: {style}")
                add("Terrain:" + part(style) + raw[len("Template "):-len("=name=")], value)
            elif style in SETTLEMENT_STYLES and raw.startswith("Template "):
                template = raw.removeprefix("Template ")
                slots = SLOTS.findall(template)
                if len(slots) != 2 or sorted(SLOTS.findall(value)) != sorted(slots) or SLOTS.sub("", template):
                    raise ValueError(f"Unsupported settlement template: {style}/{template}")
                add("Settlement:" + part(style) + template, value)
            elif style in SETTLEMENT_STYLES and raw.startswith("Value "):
                add("SettlementValue:" + part(style) + raw.removeprefix("Value "), value)
        stock, localized = reviewed_spice(native_review, receipt)
        for key, value in (*ruins_terms(stock, localized), *farm_terms(stock, localized)):
            add(key, value)
    required = {"Tab:Locations", "Insight:Header", "Insight:Entry", "Insight:Map", "Caption",
                "Reveal:Ruins (forgotten)", "Reveal:Named Locations",
                *("Syllable:" + part(name) + part(pool) + piece for name, pool, piece in
                  (("Chiliad Qudish Site", "prefixes", "a"), ("Eater", "prefixes", "anti"),
                   ("Qudish", "prefixes", "en"), ("Qudish Site", "prefixes", "a")))}
    if not required <= seen:
        raise ValueError("The release has incomplete location resources.")
    ET.indent(root, space="  ")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(seen)


def add_visit_records(catalog, merged):
    root = ET.fromstring(catalog)
    sources = source_index(merged)
    existing = {(node.get("Context"), node.get("ID")): node for node in root.iter("string")}
    region = {(context, key): CLEAN.sub("", value(node)) for (context, key), node in sources.items() if context in REGION_DISCOVERY}
    if len(region) != len(REGION_DISCOVERY):
        raise ValueError("Expected six reviewed region discovery and quest templates.")
    for (context, key), text in region.items():
        target = existing.get((context, key))
        if target is None:
            target = ET.SubElement(root, "string", Context=context, ID=key, QudL10nScoped="true")
        target.set("Value", text + MARK)
    for number in range(1031, 1116, 6):
        loc = f"LOC-{number:06d}"
        if number < 1049:
            context = "QudL10n." + loc
            keys = {raw: node for (scope, raw), node in sources.items() if scope == context}
            journal, = (raw for raw in keys if raw.startswith("You journeyed to "))
            line = {1031: "captured by bandits", 1037: "There xe mandated", 1043: "befriended the Mechanimists"}[number]
            gospel, = (raw for raw in keys if line in raw)
            mural, = keys.keys() - {journal, gospel}
            frames = tuple(value(keys[key]) for key in (journal, mural, gospel))
        else:
            context = "QudL10n.RightPanelLog." + loc
            frames = tuple(value(sources[context, key]) for key in ("Accomplishment", "Mural", "Statement"))
        for key, text in zip(("Text", "Mural", "Gospel"), frames, strict=True):
            text = CLEAN.sub("", text).replace("=historyYear=", "=historyYear=年")
            if key == "Gospel" and number == 1031:
                text = text.replace("在囚禁中度过了", "=historyName=在囚禁中度过了")
            if key == "Gospel" and number == 1037:
                text = text.replace("，并下令当地", "。阿斯福德尔下令当地").replace(
                    "奉行=mythicPractice|reviewZhDeferredHistory=。", "奉行「=mythicPractice|reviewZhDeferredHistory=」的做法。")
            if key == "Gospel" and number == 1049:
                text = text.replace("后来杀了狒狒首领", "这名旅人后来杀了狒狒首领")
            ET.SubElement(root, "string", Context=VISIT_SCOPE, ID=f"{number}.{key}", Value=text + MARK, QudL10nScoped="true")
    for (context, key), node in sources.items():
        if context in {ARCH_NOUN_SCOPE, "Calendar Month", "Calendar TimeOfDay"}:
            ET.SubElement(root, "string", Context=context, ID=key, Value=CLEAN.sub("", value(node)), QudL10nScoped="true")
    add_landmark_displays(root, sources)
    add_relic_and_report_displays(root, sources, existing)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def add_relic_and_report_displays(root, sources, existing):
    keys = [(context, key) for context, key in sources if context.startswith(RELIC_DISCOVERY)
            or context in RELIC_RECORDS
            or (context, key) == (RELIC_RECOVERY, "Recovered")]
    if len(keys) != 8:
        raise ValueError("Expected five relic quest fields and three recovery records.")
    keys.extend((JOURNAL_REPORTS, key) for key in ("Journal", "Gospel", "{{W|[MISSING MURAL]}}", "{{W|[MISSING GOSPEL]}}"))
    for context, key in keys:
        frame = CLEAN.sub("", value(sources[context, key]))
        if context.startswith(RELIC_DISCOVERY):
            frame = frame.replace("=relic|strip=", "=relic|reviewZhWithoutMark|reviewZhReference|strip=")
        elif context in RELIC_RECORDS:
            frame = frame.replace("=relic=", "=relic|reviewZhReference=")
        target = existing.get((context, key))
        if target is None:
            target = ET.SubElement(root, "string", Context=context, ID=key, QudL10nScoped="true")
        target.set("Value", frame + MARK)


def add_landmark_displays(root, sources):
    existing = {(node.get("Context"), node.get("ID")): node for node in root.iter("string")}
    frames = {(scope, key): CLEAN.sub("", value(node)) for (scope, key), node in sources.items()
              if scope in {LANDMARK, JOPPA_LANDMARK, *SIGNPOST} or scope.startswith(LANDMARK_DIRECTIONS)}
    if len(frames) != 21:
        raise ValueError(f"Expected 21 reviewed landmark and signpost frames, found {len(frames)}.")
    frames[LANDMARK, LANDMARK_MISSING] = CLEAN.sub("", value(sources["QudL10n.DebugTools.Reports", LANDMARK_MISSING]))
    frames.update({(JOURNAL_LANDMARK_DIRECTIONS, key): text for key, text in (
        ("Near", "=landmark=附近=depth="),
        ("Single", "=landmark==first==depth="),
        ("Both", "=landmark==first=、=second==depth="),
        ("West", "以西 =distance= 帕拉桑"),
        ("East", "以东 =distance= 帕拉桑"),
        ("North", "以北 =distance= 帕拉桑"),
        ("South", "以南 =distance= 帕拉桑"),
        ("Depth", "，地下 =distance= 层"),
    )})
    for (scope, key), text in sorted(frames.items()):
        if scope in (*SIGNPOST, JOURNAL_LANDMARK_DIRECTIONS) or (scope == LANDMARK and key in {"Wish", LANDMARK_MISSING}):
            text += MARK
        if (scope, key) in existing:
            existing[scope, key].set("Value", text)
        else:
            ET.SubElement(root, "string", Context=scope, ID=key, Value=text, QudL10nScoped="true")


def add_terminal_displays(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context"), node.get("ID")) for node in root.iter("string")}
    sources = source_index(merged)
    keys = {key for key in sources if key[0] in TERMINAL_POWER_SCOPES or key[0] == TERMINAL_SCOPE}
    if len(keys) != 27 or keys & existing:
        raise ValueError("Expected 24 Grit Gate screen entries and three power entries.")
    for scope, raw in sorted(keys):
        text = CLEAN.sub("", value(sources[scope, raw]))
        if raw == "[{{R|!!! ERROR: CHROMELING BROADCAST BEACON IS OFFLINE !!!}}]":
            device = sources["QudL10n.ItemEquipment.GeneratedName.Blueprint.GritGateChromeBeacon", "chromeling signal relay"]
            text = text.replace("铬灵广播信标", CLEAN.sub("", value(device)))
        if raw.startswith("{{y|Scanning"):
            # The stock page leaves its outer color open to the end of the report.
            text += "}}"
        if not text.strip() or text.count("{{") != text.count("}}"):
            raise ValueError(f"Empty Grit Gate text or unbalanced color markup: {scope} / {raw[:60]}")
        ET.SubElement(root, "string", Context=scope, ID=raw, Value=text + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def add_cybernetics_displays(catalog, merged):
    root = ET.fromstring(catalog)
    source = source_index(merged)
    entries = {raw: CLEAN.sub("", value(node)) for (scope, raw), node in source.items() if scope == CYBERNETICS_SCOPE}
    if len(entries) != 52 or any(node.get("Context") == CYBERNETICS_SCOPE for node in root.iter("string")):
        raise ValueError("Expected the 52 reviewed cybernetics terminal strings.")
    for raw, text in sorted(entries.items()):
        if raw in {"Slot", "Replace", "UninstallChoice"}:
            text = text.replace("=slot=", "=slot|reviewZhBodySlot=")
        if not text.strip() or text.count("{{") != text.count("}}"):
            raise ValueError(f"Empty cybernetics text or unbalanced color markup: {raw[:50]}")
        ET.SubElement(root, "string", Context=CYBERNETICS_SCOPE, ID=raw, Value=text + MARK, QudL10nScoped="true")
    visage = "QudL10n.Character.HolographicVisage"
    reputation = ("QudL10n.LOC-007786", "=amount.signed= reputation with =faction.factionName=")
    for key in ((visage, "none"), (visage, "Choose a model faction for your holographic glamour."),
                ("QudL10n.RightPanelLog.LOC-003284", "Visage"), reputation):
        text = CLEAN.sub("", value(source[key]))
        if key == reputation:
            text = text.replace(" =faction.factionName= ", "=faction=").replace(" =amount.signed=", "=amount.signed=")
        ET.SubElement(root, "string", Context=key[0], ID=key[1], Value=text + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
