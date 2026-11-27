"""Build a Chinese-only increment over the audited Workshop mutation data."""

import hashlib
import json
from pathlib import Path
from xml.etree import ElementTree as ET

from .native_template_catalog import source_index
from .quest_catalog import CLEAN, read_catalogs


FILES = ("Mutations.xml", "HiddenMutations.xml")
OVERLAY = "Mutations.QudZh.zh.xml"
DISPLAY_ATTRIBUTES = {"DisplayName", "BearerDescription", "BiomeAdjective", "BiomeEpithet"}
TEMPLATES = {"description", "leveltext"}
VARIANT_SCOPE = "HallelujahJeff.QudZh.MutationVariants"
VARIANT_LABELS = {
    ("QudL10n Ray Variant Body Part", raw): "Ray:" + raw
    for raw in ("Hands", "Face", "Feet")
}
VARIANT_LABELS.update({
    ("QudL10n.Character.Variant.Stinger", raw): "Stinger:" + raw
    for raw in ("Stinger (Poisoning Venom)", "Stinger (Paralyzing Venom)", "Stinger (Confusing Venom)")
})
VARIANT_LABELS.update({
    ("QudL10n.LOC-013777", "Choose variant"): "Title",
    ("QudL10n.Character.Variant.MultiHorns", "Triple Horn"): "Triple Horn",
})


def add_variant_names(release, catalog):
    panel, native = read_catalogs(release)
    root = ET.fromstring(catalog)
    selected = set()
    for source in (panel, native):
        for row in source.iter("string"):
            key = VARIANT_LABELS.get((row.get("Context"), row.get("ID")))
            if key is None:
                continue
            value = row.get("Value") or row.text
            if key in selected or not value or CLEAN.search(value):
                raise ValueError(f"Invalid mutation variant translation: {key}")
            selected.add(key)
            ET.SubElement(root, "string", Context=VARIANT_SCOPE, ID=f"{VARIANT_SCOPE}:{key}", Value=value)
    if selected != set(VARIANT_LABELS.values()):
        raise ValueError("The verified release is missing mutation variant translations.")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True), len(selected)


def verified_xml(path, expected, root_tag="mutations"):
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != expected:
        raise ValueError(f"Mutation XML does not match its reviewed fingerprint: {path}")
    root = ET.fromstring(data)
    if root.tag != root_tag:
        raise ValueError(f"Unexpected {root_tag} XML root: {path}")
    return root


def keyed(node, tag, key):
    result = {child.get(key) if key else child.tag: child for child in node}
    if None in result or len(result) != len(node) or (tag and any(child.tag != tag for child in node)):
        raise ValueError(f"Unexpected or duplicate mutation XML node in {node.tag} {node.get('Name', '')}")
    return result


def attributes(baseline, review, allowed):
    changed = {name: value for name, value in review.attrib.items() if baseline.get(name) != value}
    if changed.keys() - allowed or baseline.attrib.keys() - review.attrib.keys():
        raise ValueError(f"Unexpected mutation attribute change in {review.get('Name')}")
    return changed


def template_content(node):
    return (node.tag, node.attrib, node.text, [(template_content(child), child.tail) for child in node])


def reviewed_mutation_argument(native_review, scope, raw):
    strings = ET.parse(native_review / "Strings.NativeTemplateReview.zh.xml")
    [node] = [item for item in strings.iter("string")
              if (item.get("Context"), item.get("ID")) == ("QudNativeReview Mutation " + scope, raw)]
    return node.get("Value") or node.text


def localize_default_stat(template, tag, name, raw, localized):
    [(parent, stat)] = [(parent, child) for parent in template.iter() for child in parent
                        if child.tag == tag and child.get("Name") == name]
    condition = ET.Element("switch", Name=name)
    case = ET.SubElement(condition, "case", Value=raw)
    if tag == "statline":
        ET.SubElement(case, "p").text = stat.get("DisplayName", name) + "：" + localized
    else:
        case.text = localized
    condition.tail, stat.tail = stat.tail, None
    index = list(parent).index(stat)
    parent.remove(stat)
    ET.SubElement(condition, "default").append(stat)
    parent.insert(index, condition)


def generate(native_review, stock_data, language_fixture=None):
    snapshot = json.loads((native_review / "inventory-summary.json").read_text(encoding="utf-8-sig"))
    receipt = json.loads((native_review / "installed-data.json").read_text(encoding="utf-8-sig"))
    workshop = language_fixture or Path(snapshot["translation_mod"])
    overlay = ET.Element("mutations", Lang="zh", Encoding="utf-8")
    counts = {"description": 0, "leveltext": 0, "mutation": 0, "category": 0}
    output_categories = {}
    for name in FILES:
        base = verified_xml(workshop / name, snapshot["translation_input_sha256"][name])
        review = verified_xml(native_review / "reviewed-data" / name, receipt[name + ".review"])
        stock = ET.parse(stock_data / name).getroot()
        base_groups = keyed(base, "category", "Name")
        review_groups = keyed(review, "category", "Name")
        stock_groups = keyed(stock, "category", "Name")
        if not (base.attrib == review.attrib and base_groups.keys() == review_groups.keys() == stock_groups.keys()):
            raise ValueError(f"Mutation groups differ from the supported stock data: {name}")
        for category, group in review_groups.items():
            old_group = base_groups[category]
            group_attrs = attributes(old_group, group, {"DisplayName"})
            old_entries = keyed(old_group, "mutation", "Name")
            entries = keyed(group, "mutation", "Name")
            if not old_entries.keys() == entries.keys() == keyed(stock_groups[category], "mutation", "Name").keys():
                raise ValueError(f"Mutation IDs differ from the supported stock data: {name}/{category}")
            pending = []
            for mutation, entry in entries.items():
                old_entry = old_entries[mutation]
                edits = attributes(old_entry, entry, DISPLAY_ATTRIBUTES)
                old_templates = keyed(old_entry, None, None)
                templates = keyed(entry, None, None)
                if templates.keys() - TEMPLATES or old_templates.keys() - templates.keys():
                    raise ValueError(f"Unexpected mutation template structure: {mutation}")
                if mutation == "Beak":
                    localize_default_stat(templates["description"], "stat", "BeakName", "beak",
                                          reviewed_mutation_argument(native_review, "Beak BeakName", "beak"))
                elif mutation == "Sunder Mind":
                    localize_default_stat(templates["leveltext"], "statline", "Range", "sight",
                                          reviewed_mutation_argument(native_review, "SunderMind Range", "sight"))
                elif mutation == "Horns":
                    for tag, variable in (("description", "=horns.name="), ("leveltext", "=horns.Name=")):
                        [node] = [item for item in templates[tag].iter("gametext") if variable in (item.text or "")]
                        node.text = node.text.replace(variable, variable[:-1] + "|reviewZhHornsName=")
                changed = [child for tag, child in templates.items() if tag not in old_templates
                           or template_content(child) != template_content(old_templates[tag])]
                if edits or changed:
                    row = ET.Element("mutation", Name=mutation, **edits)
                    row.extend(changed)
                    pending.append(row)
                    counts["mutation"] += 1
                    for child in changed:
                        counts[child.tag] += 1
            if group_attrs or pending:
                if category not in output_categories:
                    output_categories[category] = ET.SubElement(overlay, "category", Name=category)
                output_categories[category].attrib.update(group_attrs)
                output_categories[category].extend(pending)
                counts["category"] += bool(group_attrs)
    if not counts["mutation"]:
        raise ValueError("No reviewed mutation changes were found.")
    # Do not reindent the rich template nodes. Their mixed text and child tails are game inputs.
    return ET.tostring(overlay, encoding="utf-8", xml_declaration=True), counts


MUTATION_UI = "QudL10n.Character.Mutations"
MUTATION_RANK = "QudL10n.Character.MutationRank"
MUTATION_JOURNAL = "QudL10n.LOC-006358"
MUTATION_GOSPEL = "QudL10n.RightPanelLog.LOC-006360"
MUTATION_GAIN = "QudL10n.RightPanelLog.LOC-006355"
MUTATION_EXHAUSTED = "QudL10n.RightPanelLog.LOC-006364"
MUTATION_WORKFLOW_SCOPES = {MUTATION_UI, MUTATION_RANK, MUTATION_JOURNAL, MUTATION_GOSPEL,
                            MUTATION_GAIN, MUTATION_EXHAUSTED}


def add_mutation_workflow(catalog, merged):
    root = ET.fromstring(catalog)
    existing = {(row.get("Context"), row.get("ID")) for row in root.iter("string")}
    counts = dict.fromkeys(MUTATION_WORKFLOW_SCOPES, 0)
    for (scope, key), resource in source_index(merged).items():
        if scope not in counts:
            continue
        if scope == MUTATION_JOURNAL and not key.startswith(("Your genome ", "<spice.commonPhrases.oneStarryNight.")):
            continue
        if scope == MUTATION_EXHAUSTED and key != "Statement":
            continue
        text = CLEAN.sub("", resource.get("Value") or resource.text or "")
        if scope == MUTATION_JOURNAL and key.startswith("Your genome "):
            text = "你的基因组失稳，获得了「=mutationName=」这项=mutationTerm=。"
        if scope == MUTATION_GOSPEL and key.startswith("While wandering "):
            text = ("=placeZh=时，=historyName=撞见一个由=bearers=组成的部族。"
                    "族人看重其=quality|reviewZhDeferredHistory=，便接纳其为同族，还传授了族中的秘密。")
        if scope == MUTATION_RANK and key.startswith("Category"):
            text = text.replace("=category=等级", "=category=的等级")
        label = text.rstrip()
        if not label or text.count("{{") != text.count("}}") or (scope, key) in existing:
            raise ValueError(f"Invalid or duplicate mutation display resource: {scope}/{key}")
        ET.SubElement(root, "string", Context=scope, ID=key,
                      Value=label + "〔第2轮〕" + text[len(label):], QudL10nScoped="true")
        counts[scope] += 1
    if counts != {MUTATION_UI: 8, MUTATION_RANK: 20, MUTATION_JOURNAL: 2, MUTATION_GOSPEL: 3,
                  MUTATION_GAIN: 1, MUTATION_EXHAUSTED: 1}:
        raise ValueError(f"Incomplete mutation workflow resources: {counts}")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)
