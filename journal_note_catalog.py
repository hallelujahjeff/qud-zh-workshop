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
CLASSIC = "QudL10n.QuestJournal.Journal"
PLACE_RENAMED = "QudL10n.RightPanelLog.LOC-006303"
PLACE_NAMED = "QudL10n.RightPanelLog.LOC-006310"
PLACE_NAME_RECORDS = "QudL10n.LOC-006305"
CLASSIC_DISPLAYS = {
    CLASSIC: ("[ {{W|Journal}} ]", "Exit", "Tabs", "Delete", " {{W|del}} - Delete ", "AddDelete", "RenameAction",
              "RenamePlace", "Enter a name for this location.", "Entry text", "Are you sure you want to delete this entry?"),
    PLACE_RENAMED: ("Renamed",),
    PLACE_NAMED: ("Named",),
}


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
    for scope, keys in CLASSIC_DISPLAYS.items():
        for key in keys:
            text = reviewed(scope, key)
            trimmed = text.rstrip()
            write(scope, key, trimmed + MARK + text[len(trimmed):])
    names = [key for scope, key in source if scope == PLACE_NAME_RECORDS]
    if len(names) != 5:
        raise ValueError(f"Expected five chronicle templates for naming a location, found {len(names)}.")
    for key in names:
        write(PLACE_NAME_RECORDS, key, reviewed(PLACE_NAME_RECORDS, key) + MARK)
    write(PLACE_NAME_RECORDS, "an unnamed place", "一处无名之地" + MARK)
    write(PLACE_NAME_RECORDS, "Outskirts", "=place=郊外" + MARK)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
