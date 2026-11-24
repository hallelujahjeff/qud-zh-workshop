"""Stage the reviewed player death display and journal templates."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK


DISPLAY = "QudL10n.RightPanelLog.DeathReason.LOC-013632"
JOURNAL = "QudL10n.RightPanelLog.DamageDeath.Journal"
BLUEPRINT = "QudNativeReview Death Message"
COMPANION = "QudL10n.RightPanelLog.LOC-000868"
SPECIAL = "QudL10n.RightPanelLog.SpecialDeath"
FALLBACK = "QudL10n.RightPanelLog.DamageDeath.Fallback"
ARCHIVED_BUILTIN = "QudL10n T300-058 DeathJournal builtin:"
KINDS = dict(killed="Killed", cooked="Cooked", immolated="Burned", vaporized="Vaporized", frozen="Cold",
             electrocuted="Electric", dissolved="Acid", disintegrated="Disintegrated", plasma="Plasma",
             lased="Laser", illuminated="Light", poison="Poison", bleeding="Bleeding", asphyxiation="Asphyxiation",
             metabolic="Metabolic", drain="Drain", psionic="Psionic", mental="Mental", thorns="Thorns",
             collision="Collision", bite="Bite")
RUNTIME = {DISPLAY, JOURNAL, BLUEPRINT, COMPANION, FALLBACK}


def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")) for node in root.iter("string")}
    entries = {}
    for (scope, raw), node in source_index(merged).items():
        text = CLEAN.sub("", value(node))
        if scope.startswith(ARCHIVED_BUILTIN):
            entries[JOURNAL, scope.removeprefix(ARCHIVED_BUILTIN)] = text.replace("=day|reviewZhDateSuffix=", "=reviewZhMonthDay=")
        elif scope == DISPLAY:
            entries[scope, raw] = text
        elif scope == COMPANION and raw in ("Default", "WithCause"):
            entries[scope, raw] = text
        elif scope == SPECIAL and raw in ("Self", "Other"):
            entries[FALLBACK, raw] = (text.replace("=victim=", "=target.name|reviewZhWithoutMark=")
                                      .replace("=accidental=", "=accidental.if:意外=")
                                      .replace("=source=", "=responsible.name|reviewZhWithoutMark="))
        elif scope == BLUEPRINT:
            text = text.replace(".a.damage.source:reviewZh:", ".a.damage.source:")
            text = text.replace("|reviewZhReference=", "|reviewZhReference|reviewZhWithoutMark=")
            entries[scope, raw] = text
    if ({key for scope, key in entries if scope == JOURNAL} !=
            {f"{kind}:{flags:04b}" for kind in KINDS for flags in range(16)}
            or {key for scope, key in entries if scope == DISPLAY} !=
            {"Illusion"} | {name + suffix for name in KINDS.values() for suffix in ("", ".Origin")}
            or sum(scope == BLUEPRINT for scope, _ in entries) != 22
            or {key for scope, key in entries if scope == COMPANION} != {"Default", "WithCause"}
            or {key for scope, key in entries if scope == FALLBACK} != {"Self", "Other"}
            or existing & entries.keys()):
        raise ValueError("Unexpected reviewed death template set or an existing duplicate.")
    entries[JOURNAL, "Typed"] = "=month=月=reviewZhMonthDay=，=body="
    for (scope, key), text in sorted(entries.items()):
        ET.SubElement(root, "string", Context=scope, ID=key, Value=text + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
