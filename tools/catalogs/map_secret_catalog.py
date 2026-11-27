"""Select the stock map-secret labels and reviewed composed place names."""

import json
from xml.etree import ElementTree as ET

from .native_template_catalog import source_index, value
from .place_catalog import SCOPE
from .quest_catalog import CLEAN


DESTINATION = "XRL.World.WorldBuilders.JoppaWorldBuilder::AddSecret"
EXISTING_FIXED = {"LOC-020557", "LOC-020559", "LOC-020560", "LOC-020561",
                  "LOC-020562", "LOC-020563", "LOC-020565", "LOC-020568"}
COMPOSED = {
    "LOC-020547": ("GoatfolkVillage", "goatfolkvillagename"),
    "LOC-020548": ("GoatfolkHaunt", "villagename"),
}
COMPOSED_IDS = {SCOPE + ":MapComposition:" + kind for kind, _ in COMPOSED.values()}
WEEP = "LOC-020566"
MAP_SECRET_REVISIONS = {
    "LOC-020549": "{{M|猿神奥博罗阔鲁}}的巢穴",
    "LOC-020550": "{{M|掘地者舒格鲁斯}}之口",
    "LOC-020551": "{{M|掘地者舒格鲁斯}}的摇篮",
    "LOC-020558": "水培园",
    "LOC-020567": "手持{{R-r-K-y-Y sequence|止煞之盾}}的咬颚兽",
}
LOCATION_NAME_REVISIONS = {
    ("", "the lair of Oboroqoru, Ape God"): "猿神奥博罗阔鲁的巢穴",
    ("", "Hydropon"): "水培园",
    ("HydroponTerrain DisplayName", "Hydropon"): "水培园",
    ("Hydropon Terrain Short Description", "It's the hydropon."): "这里就是水培园。",
}


def audited_labels(release, audit, inputs):
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if coverage["xml_sha256"] != receipt["xml_sha256"] or coverage["assembly_sha256"] != receipt["patch_sha256"]:
        raise ValueError("Map secret coverage does not match the verified DLL release.")
    rows = {row["site"]: row for row in coverage["entries"] if row["strategy"] == "upstream_display_lookup"}
    found = {}
    with audit.open(encoding="utf-8-sig") as source:
        for line in source:
            call = json.loads(line)
            if call["destination"] != DESTINATION or call["id"] not in rows:
                continue
            row = rows[call["id"]]
            location = row["loc"]
            if location in found:
                raise ValueError(f"Duplicate map secret audit site: {location}")
            if row["status"] == "unchanged_by_design":
                found[location] = None
                continue
            design = call["design"]
            context = "JoppaWorldBuilder Weep Secret" if location == WEEP else design.get("context") or ""
            variants = design["variants"]
            if len(variants) != 1:
                raise ValueError(f"Unexpected map secret lookup: {location}")
            key = variants[0]["id"]
            reviewed = inputs.get((context, key))
            if reviewed is None or CLEAN.sub("", value(reviewed)) != variants[0]["zh"]:
                raise ValueError(f"Map secret label does not match its reviewed source: {location}")
            found[location] = context, key, CLEAN.sub("", value(reviewed))
    if len(found) != 30 or sum(label is None for label in found.values()) != 7:
        raise ValueError("Expected 23 reviewed map secret labels and seven native name routes.")
    return found


def add(catalog, merged, release, audit):
    inputs = source_index(merged)
    found = audited_labels(release, audit, inputs)
    root = ET.fromstring(catalog)
    current = {(node.get("Context") or "", node.get("ID")): node for node in root.iter("string")}
    count = 0
    for location, label in found.items():
        if label is None or location in EXISTING_FIXED:
            continue
        context, id_, text = label
        if location in COMPOSED:
            name, alias = COMPOSED[location]
            context, id_ = SCOPE, SCOPE + ":MapComposition:" + name
            text = text.replace(f"={alias}=", "=name=")
            if text.count("=name=") != 1:
                raise ValueError(f"Unexpected name binding in {location}")
        revised = MAP_SECRET_REVISIONS.get(location)
        if revised is not None:
            text = revised + "〔第2轮〕"
        previous = current.get((context, id_))
        if previous is not None:
            if value(previous) != text:
                raise ValueError(f"Map secret conflicts with a staged lookup: {location}")
            continue
        attrs = {"Context": context, "ID": id_, "Value": text, "QudL10nScoped": "true"}
        if not context:
            attrs["QudNativeContextless"] = "true"
        ET.SubElement(root, "string", attrs)
        count += 1
    for (context, id_), text in LOCATION_NAME_REVISIONS.items():
        if (context, id_) in current:
            raise ValueError(f"Duplicate name for the map location: {context}/{id_}")
        attrs = {"Context": context, "ID": id_, "Value": text + "〔第2轮〕", "QudL10nScoped": "true"}
        if not context:
            attrs["QudNativeContextless"] = "true"
        ET.SubElement(root, "string", attrs)
        count += 1
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), count
