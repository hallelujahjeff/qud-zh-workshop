"""Stage the five village endings and the two original discovery modes."""

from xml.etree import ElementTree as ET

from native_template_catalog import source_index, value
from quest_catalog import CLEAN
from status_notice_catalog import MARK

ENDING = "QudL10n.LOC-007969"
DISCOVERY = "QudL10n.RightPanelLog.VillageDiscovery"
def add(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(node.get("Context") or "", node.get("ID")) for node in root.iter("string")}
    inputs = source_index(merged)
    endings = {key: node for key, node in inputs.items() if key[0] == ENDING}
    keys = {**endings, **{(DISCOVERY, raw): inputs[DISCOVERY, raw] for raw in ("Abandoned", "Inhabited")}}
    if len(endings) != 5:
        raise ValueError(f"Expected five village endings, found {len(endings)}.")
    for (context, raw), node in sorted(keys.items()):
        if (context, raw) in existing:
            raise ValueError(f"Duplicate village coda entry: {context} / {raw}")
        text = CLEAN.sub("", value(node))
        if context == ENDING:
            text = (text.replace("=event.year.number=", "=event.year|reviewZhCodaYear=")
                    .replace("reviewZhCodaWord:region", "reviewZhCodaTerm")
                    .replace("reviewZhCodaWord:crop", "reviewZhCodaTerm")
                    .replace("=subject.personTerm:reviewZhDescription=", "=subject.personTerm|reviewZhCodaTerm=")
                    .replace("仿佛是个=subject.personTerm|reviewZhCodaTerm=", "看起来像=subject.personTerm|reviewZhCodaTerm=")
                    .replace("=subject.name=", "=subject.name|reviewZhWithoutMark=")
                    .replace("=village.name=", "=village.name|reviewZhCodaPlace=")
                    .replace("并在砂砾门工匠修士的指导下教会=mayor.name=沿肥沃的道路播种",
                             "并在砂砾门工匠修士的指导下，教=mayor.name|reviewZhCodaPlace=在疫病留下的肥沃地带种植"))
        ET.SubElement(root, "string", Context=context, ID=raw, Value=text + MARK, QudL10nScoped="true")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
