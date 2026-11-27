"""Stage reviewed Chinese dialogue at verified stock conversation paths."""

from base64 import b64decode
from xml.etree import ElementTree as ET

from .quest_catalog import CLEAN, part, read_catalogs


SCOPE = "HallelujahJeff.QudZh.Conversation"


def add_conversations(release, catalog):
    panel, _ = read_catalogs(release)
    entries = [row for row in panel.iter("string") if row.get("Context", "").startswith("Conversation ")]
    if not entries:
        return catalog, 0

    stock = set()
    with (release / "原版对话核验.en.tsv").open(encoding="utf-8-sig") as audit:
        for line in audit:
            path, _, source, output = (b64decode(field, validate=True).decode("utf-8")
                                       for field in line.rstrip("\r\n").split("\t"))
            if source != output:
                raise ValueError(f"English conversation audit changed stock text: {path}")
            stock.add(("Conversation " + path, source))

    root = ET.fromstring(catalog)
    seen = set()
    for row in entries:
        context, raw = row.attrib["Context"], row.attrib["ID"]
        value = row.get("Value") or row.text
        if (context, raw) not in stock or (context, raw) in seen or not value or CLEAN.search(value):
            raise ValueError(f"Missing stock evidence or invalid translation: {context}")
        seen.add((context, raw))
        ET.SubElement(root, "string", Context=SCOPE, ID=f"{SCOPE}:{part(context)}{raw}", Value=value)
    ET.indent(root, space="  ")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(seen)
