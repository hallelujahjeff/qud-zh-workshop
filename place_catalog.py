"""Collect verified location resources under mod-owned lookup keys."""

import hashlib
import json
import re
from xml.etree import ElementTree as ET

from quest_catalog import CLEAN, part, read_catalogs


SCOPE = "HallelujahJeff.QudZh.Places"
RAW_STYLES = ("Chiliad Qudish Site", "Eater", "Qudish", "Qudish Site")
SETTLEMENT_STYLES = ("Goatfolk Site", "Qlippoth Site")
SYLLABLES = "QudL10n.RightPanelLog.NameSyllables."
NAME_STYLE = "QudNativeReview Name Style "
SLOTS = re.compile(r"=([a-z]+)=")
JSONC_COMMENTS = re.compile(r'"(?:\\.|[^"\\])*"|//[^\r\n]*|/\*.*?\*/', re.DOTALL)
HEADER = "Ereshkigal delivers insight from the Thin World:\n\n"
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

    def add(key, value):
        if key in seen or not value or CLEAN.search(value):
            raise ValueError(f"Invalid location resource: {key}")
        seen.add(key)
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{key}", Value=value)

    for row in panel.iter("string"):
        context, raw = row.attrib["Context"], row.attrib["ID"]
        value = row.get("Value") or row.text
        if context in PREFIXES:
            add(PREFIXES[context] + raw, value)
        elif context == "QudL10n.RightPanelLog.LOC-006224" and raw == HEADER:
            add("Insight:Header", value)
        elif (context, raw) == ("QudL10n.WorldExploration.ZoneLabel", "Label"):
            add("Caption", value)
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
