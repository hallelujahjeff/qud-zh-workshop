"""Collect verified location resources under mod-owned lookup keys."""

import hashlib
import json
from xml.etree import ElementTree as ET

from quest_catalog import CLEAN, part, read_catalogs


SCOPE = "HallelujahJeff.QudZh.Places"
RAW_STYLES = ("Chiliad Qudish Site", "Eater", "Qudish", "Qudish Site")
SYLLABLES = "QudL10n.RightPanelLog.NameSyllables."
TERRAIN_STYLE = "QudNativeReview Name Style Qudish "
HEADER = "Ereshkigal delivers insight from the Thin World:\n\n"
PREFIXES = {
    "QudL10n.SystemUI.SavedLocation": "Fixed:",
    "QudL10n.RightPanelLog.HistoricLocationName": "Unknown:",
    "QudL10n.RightPanelLog.MapReveal": "Reveal:",
    "QudL10n.DialogueFaction.Terminal.Insight": "Insight:",
}


def add_places(release, catalog, native_review=None):
    panel, native = read_catalogs(release)
    root = ET.fromstring(catalog)
    seen = set()

    def add(key, row):
        value = row.get("Value") or row.text
        if key in seen or not value or CLEAN.search(value):
            raise ValueError(f"Invalid location resource: {key}")
        seen.add(key)
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{key}", Value=value)

    for row in panel.iter("string"):
        context, raw = row.attrib["Context"], row.attrib["ID"]
        if context in PREFIXES:
            add(PREFIXES[context] + raw, row)
        elif context == "QudL10n.RightPanelLog.LOC-006224" and raw == HEADER:
            add("Insight:Header", row)
        elif (context, raw) == ("QudL10n.WorldExploration.ZoneLabel", "Label"):
            add("Caption", row)
        elif context.startswith(SYLLABLES):
            name, pool = context.removeprefix(SYLLABLES).rsplit(".", 1)
            if name in RAW_STYLES:
                add("Syllable:" + part(name) + part(pool) + raw, row)
    for row in native.iter("string"):
        if (row.get("Context"), row.get("ID")) == ("QudL10n Journal Tab", "Locations"):
            add("Tab:Locations", row)
    if native_review is not None:
        review = native_review / "Strings.NativeTemplateReview.zh.xml"
        receipt = native_review / "render-audit/last-installed-audit.json"
        expected = json.loads(receipt.read_text(encoding="utf-8-sig"))["inputs"][review.name]
        data = review.read_bytes()
        if hashlib.sha256(data).hexdigest() != expected:
            raise ValueError("The native name review XML does not match its render audit.")
        for row in ET.fromstring(data).iter("string"):
            context, raw = row.get("Context", ""), row.get("ID", "")
            if context.startswith(TERRAIN_STYLE) and context.endswith(" Site") and raw.startswith("Template "):
                style = context.removeprefix("QudNativeReview Name Style ")
                if not raw.endswith(" =name=") or raw.count("=") != 2 or (row.get("Value") or "").count("=name=") != 1:
                    raise ValueError(f"Unsupported terrain name template: {style}")
                add("Terrain:" + part(style) + raw[len("Template "):-len("=name=")], row)
    required = {"Tab:Locations", "Insight:Header", "Insight:Entry", "Insight:Map", "Caption",
                "Reveal:Ruins (forgotten)", "Reveal:Named Locations",
                *("Syllable:" + part(name) + part(pool) + piece for name, pool, piece in
                  (("Chiliad Qudish Site", "prefixes", "a"), ("Eater", "prefixes", "anti"),
                   ("Qudish", "prefixes", "en"), ("Qudish Site", "prefixes", "a")))}
    if not required <= seen:
        raise ValueError("The release has incomplete location resources.")
    ET.indent(root, space="  ")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(seen)
