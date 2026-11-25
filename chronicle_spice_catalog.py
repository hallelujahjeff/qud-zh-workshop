"""Stage the original annal and meal expansion routes and their reviewed text."""

import csv
import json
from pathlib import Path
from xml.etree import ElementTree as ET

from quest_catalog import CLEAN
from upstream_lookup_catalog import chronicle_pronouns


SCOPE = "HallelujahJeff.QudZh.AnnalSpice"
MEAL_ORIGINAL = "You eat the meal."
MEAL_QUERY = "spice.cooking.ate.!random"
STORY_SITES = {
    "LOC-017076", "LOC-017077", "LOC-017078", "LOC-017939", "LOC-017940",
    "LOC-017942", "LOC-017949", "LOC-017950",
}
MEAL_SITES = {f"LOC-{number:06d}" for number in range(19644, 19653)}
STORY_CALL = "HistoryKit.HistoricEvent::Expand"
MEAL_CALL = "HistoryKit.HistoricStringExpander::Expand"
TERMS = Path(__file__).with_name("annal_terms.csv")
TERM_SCOPE = "QudNativeReview Annal "


def term_entries():
    expected = {"adjective": 61, "noun": 76, "coda": 14, "hard-material": 11, "building-material": 28}
    counts = dict.fromkeys(expected, 0)
    keys = set()
    nodes = []
    with TERMS.open(encoding="utf-8", newline="") as source:
        for row in csv.DictReader(source):
            group, original, display = row["Category"], row["English"], row["Chinese"]
            if group not in counts or not original or not display or (group, original) in keys:
                raise ValueError(f"Invalid historical terminology: {group}/{original}")
            counts[group] += 1
            keys.add((group, original))
            nodes.append(ET.Element("string", Context=TERM_SCOPE + group, ID=original, Value=display, QudL10nScoped="true"))
    if counts != expected:
        raise ValueError(f"Unexpected number of historical terms: {counts}")
    return nodes


def generate(release, audit, catalog, spice):
    coverage = json.loads((release / "current-coverage.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((release / "verification.json").read_text(encoding="utf-8-sig"))
    if coverage["assembly_sha256"] != receipt["patch_sha256"] or coverage["xml_sha256"] != receipt["xml_sha256"]:
        raise ValueError("The annal and meal audit must match the verified release.")
    selected = STORY_SITES | MEAL_SITES
    by_site = {row["site"]: row["loc"] for row in coverage["entries"]
               if row["loc"] in selected and row["strategy"] == "upstream_display_lookup"}
    if set(by_site.values()) != selected or len(by_site) != len(selected):
        raise ValueError("The annal and meal site inventory is incomplete.")

    root = ET.fromstring(catalog)
    root.extend(term_entries())
    meals = json.loads(spice)["spice"]["nativeTemplateReview"]["cooking"]["ate"]
    if len(meals) != 1 or not meals[0] or "=" in meals[0]:
        raise ValueError("The stock meal sentence needs one reviewed literal.")
    ET.SubElement(root, "string", Context=SCOPE, ID=MEAL_ORIGINAL, Value=CLEAN.sub("", meals[0]), QudL10nScoped="true")

    lines = ["namespace HallelujahJeff.QudZhWorkshopProbe", "{", "    internal static class SpiceDisplayRules",
             "    {", "        internal static readonly SpiceDisplayRule[] Entries =", "        {"]
    sites = set()
    with audit.open(encoding="utf-8-sig") as source:
        for line in source:
            call = json.loads(line)
            site = call["id"]
            if site not in by_site:
                continue
            loc = by_site[site]
            meal = loc in MEAL_SITES
            if site in sites or call["opcode"] != "call" or call["destination"] != (MEAL_CALL if meal else STORY_CALL):
                raise ValueError(f"Unexpected original spice expansion: {site}")
            variants = call["design"]["variants"]
            if len(variants) != 1:
                raise ValueError(f"Expected one spice input per site: {site}")
            query = "spice.elements.$element.weddingConditions.!random" if loc == "LOC-017949" else variants[0]["id"]
            template = variants[0]["zh"]
            if template != "=" + query.replace("spice.", "spice:nativeTemplateReview.", 1) + "=":
                raise ValueError(f"Unexpected reviewed spice query: {loc}")
            if not meal:
                ET.SubElement(root, "string", Context=SCOPE, ID=loc, Value=chronicle_pronouns(CLEAN.sub("", template)),
                              QudL10nScoped="true")
            args = ", ".join(json.dumps(part) for part in (call["caller"], site, loc, query))
            lines.append(f"            new SpiceDisplayRule(0x{call['token']:08X}, 0x{call['destination_token']:08X}, "
                         f"0x{call['il_offset']:04X}, {str(meal).lower()}, {args}),")
            sites.add(site)
    if sites != by_site.keys():
        raise ValueError("Some verified spice call sites were not found.")
    lines.extend(["        };", "    }", "}", ""])
    return "\n".join(lines).encode("utf-8"), ET.tostring(root, encoding="utf-8", xml_declaration=True)
