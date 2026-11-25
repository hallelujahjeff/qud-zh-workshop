"""Stage the remaining reviewed replica, ritual and reward resources."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK

PREFIX = "QudL10n.RightPanelLog."
RITUAL = {PREFIX + "LOC-001" + suffix for suffix in ("698", "699", "700", "701")}
LEAD = PREFIX + "GossipLeadIn"
BAETYL = PREFIX + "RandomAltarBaetyl"
BAETYL_FRAMES = {
    "RandomAltarBaetyl": "PETTY MORTAL! BRING ME =demand|upper=, AND I SHALL REWARD YOU WITH =reward|upper=.",
    "RandomAltarBaetyl Journal Entry": 'A baetyl demanding "=demand=" and promising "=reward=".',
}
REPLICA = {PREFIX + "EvilTwin.Miniature", PREFIX + "EvilTwin.Shadow"}
CONSUMED = PREFIX + "ConsumedDeath"
TINKERING = PREFIX + "Tinkering"
REPAIR = (
    "You're too confused to do that.", "You can't repair with hostile creatures nearby.",
    "OutOfReach", "OutOfPhase", "NotUnderstood", "CannotRepair", "InsufficientBits", "ConfirmCost",
    "Repaired", "Bits", "RepairProgress", "RepairFailed", "Broken",
)


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    inputs = source_index(merged)
    fragments = {LEAD, BAETYL, BAETYL + ".AttributePoints", BAETYL + ".MutationPoints"}
    scoped = RITUAL | REPLICA | fragments
    entries = {key: CLEAN.sub("", value(inputs[key])) for key in inputs if key[0] in scoped}
    for key in REPAIR:
        text = CLEAN.sub("", value(inputs[TINKERING, key]))
        entries[TINKERING, key] = text.replace("=item|reviewZhReference|reviewZhOwnedReference=", "=item=")
    entries[TINKERING, "EmptyBits"] = "没有工匠元件"
    swallowed = value(inputs[PREFIX + "SpecialDeath", "Consumed"]).replace("=source=", "=object.name|reviewZhWithoutMark=")
    entries[CONSUMED, "Player"] = swallowed.replace("=victim=", "你")
    entries[CONSUMED, "Dated"] = "=month==reviewZhMonthDay=，" + entries[CONSUMED, "Player"]
    entries[CONSUMED, "Companion"] = "你的同伴" + swallowed.replace("=victim=", "=subject.name|reviewZhWithoutMark=")
    for (context, raw), text in sorted(entries.items()):
        if (context, raw) in existing:
            raise ValueError(f"Duplicate remaining notice: {context} / {raw}")
        ET.SubElement(root, "string", Context=context, ID=raw,
                      Value=text if context in fragments or (context, raw) == (TINKERING, "EmptyBits") else text + MARK,
                      QudL10nScoped="true")
    for context, raw in BAETYL_FRAMES.items():
        node = existing.get((context, raw))
        text = CLEAN.sub("", value(node if node is not None else inputs[context, raw])) + MARK
        if node is None:
            ET.SubElement(root, "string", Context=context, ID=raw, Value=text, QudL10nScoped="true")
        else:
            node.set("Value", text)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
