"""Stage the reviewed observation and map-marker display strings."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK


OBSERVATION = "QudL10n.RightPanelLog.LOC-000184"
REVEAL = "QudL10n.RightPanelLog.LOC-011414"
CARAVAN = "QudL10n.TMP-G300-030-DROMAD-NOTE"
SPOTTED = "QudL10n.TMP-G300-030-DROMAD-SPOTTED"
CHAVVAH = "ChavvahSystem - Reveal Popup"
SHARE = "JournalMapNote ShareText"
TAB = "QudL10n Journal Tab"
RUMOR = "Gossip and Lore"
CARAVAN_TEXT = "A {{w|dromad}} caravan"
MAQQOM_TEXT = "The Palladium Reef was once called Maqqom Yd, the Place outside Itself."


def add(catalog, merged):
    root = ET.fromstring(catalog)
    current = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    source = source_index(merged)

    def write(context, key, text):
        node = current.get((context, key))
        if node is not None:
            if value(node) != text:
                raise ValueError(f"Conflicting journal display text: {context} / {key}")
            return
        ET.SubElement(root, "string", Context=context, ID=key, Value=text, QudL10nScoped="true")

    def reviewed(scope, key):
        return CLEAN.sub("", value(source[scope, key]))

    reviewed_species = reviewed("", "a {{w|dromad}} caravan").split("{{w|", 1)[1].split("}}", 1)[0]
    write(CARAVAN, CARAVAN_TEXT, reviewed(CARAVAN, CARAVAN_TEXT).replace("单峰商旅", reviewed_species))
    spotted = "You spot a {{w|dromad}} caravan."
    write(SPOTTED, spotted, reviewed(SPOTTED, spotted).replace("单峰商旅", reviewed_species) + MARK)
    write(OBSERVATION, MAQQOM_TEXT, reviewed(OBSERVATION, MAQQOM_TEXT))
    for label in ("Locations", RUMOR, "Chronology", "General Notes", "Recipes"):
        write(TAB, label, reviewed(TAB, label))
    for scope, raw in ((REVEAL, "Observation"), (CHAVVAH, "You discover =note.text|initLowerIfArticle=!"),
                       (SHARE, "The location of =note.text|lowerArticles=")):
        write(scope, raw, reviewed(scope, raw) + MARK)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
