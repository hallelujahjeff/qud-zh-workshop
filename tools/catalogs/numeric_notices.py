"""Reuse archived numeric notice templates after the stock caller formats its arguments."""

from collections import defaultdict
import json
import re
from xml.etree import ElementTree as ET

from .quest_catalog import read_catalogs


SCOPE = "HallelujahJeff.QudZh.Number"
SLOT = re.compile(r"=([a-zA-Z][a-zA-Z0-9_]*)=")
NUMBERS = {"System.Int32": "int", "System.Int64": "long"}
GATE = "PANEL-0600D487-0051"
CREATION = "PANEL-06003EA6-00BF"
AMBIENT = "PANEL-06006FE2-2423"
MUTATION = "PANEL-0600A1AB-0088"
COUNCIL = "PANEL-0600BC10-08B8"
GLIMMER_DEBUG = "PANEL-0600D577-0F0C"
LICENSES = {"PANEL-06006FE2-5F8C", "PANEL-06006FE2-5FEA"}


def shape(site, paths, translations):
    """Return stock Concat argument lists, binding names and archived values by variant."""
    if site == CREATION:
        raw, value = next(iter(translations.items()))
        prefix, blueprint, suffix = raw.split('"')
        return False, [], [([prefix + '"', blueprint, '"' + suffix], {}, value)]

    formatted = [NUMBERS[binding["type"]] for binding in paths[0]["bindings"]]
    variants = []
    for path in paths:
        raw = path["id"]
        parts = []
        bindings = {}
        cursor = 0
        types = []
        tokens = list(SLOT.finditer(raw))
        if len(tokens) != len(path["bindings"]):
            raise ValueError(f"Incomplete numeric binding: {site}")
        for token, binding in zip(tokens, path["bindings"]):
            if token[1] != binding["name"] or binding["format"] != "original_default_format":
                raise ValueError(f"Unsupported numeric binding: {site}")
            if token.start() > cursor:
                parts.append(raw[cursor:token.start()])
            types.append(NUMBERS[binding["type"]])
            bindings[len(parts)] = binding["name"]
            parts.append(None)
            cursor = token.end()
        if cursor < len(raw):
            parts.append(raw[cursor:])
        if types != formatted:
            raise ValueError(f"Inconsistent numeric types: {site}")
        key = raw
        if site in LICENSES:
            key = "LicenseTier"
            bindings[1] = "level"
        elif site == AMBIENT:
            suffix = parts.pop()
            parts.extend((suffix[:-1], suffix[-1]))
            key = "AmbientNearby" if suffix == " with coherent zone." else "AmbientRemote"
            bindings[1] = "strength"
        elif site == MUTATION:
            _, unit = parts[-1][:-1].rsplit(" ", 1)
            parts[2:] = [" mutation ", unit, "!"]
            key = paths[0]["id"]
        elif site == COUNCIL:
            parts[2:] = [" ", parts[2][1:-1], "."]
            key = "AssemblyDelay"
            bindings[1] = "days"
        value = translations[key]
        if site == GLIMMER_DEBUG and raw == "TODOJASON GLIMMER==number1=":
            value = "灵能微光：=number1="
        if set(SLOT.findall(value)) != set(bindings.values()):
            raise ValueError(f"Numeric template bindings do not match: {site}")
        variants.append((parts, bindings, value))
    return site in {MUTATION, COUNCIL}, formatted, variants


def literal(value):
    return json.dumps(value, ensure_ascii=False)


def array(items, kind="string"):
    return f"new {kind}[] {{ " + ", ".join(items) + " }"


def generate(release, audit, catalog):
    panel, _ = read_catalogs(release)
    table = {(row.get("Context"), row.get("ID")): row.get("Value") or row.text for row in panel.iter("string")}
    build = json.loads((release / "build.json").read_text(encoding="utf-8-sig"))["implemented"]
    root = ET.fromstring(catalog)
    rules = []
    skipped = {}
    groups = defaultdict(list)
    with audit.open(encoding="utf-8") as source:
        for line in source:
            row = json.loads(line)
            site = row["id"]
            if site not in build or row.get("design", {}).get("strategy") != "typed_numeric_message":
                continue
            if site == GATE:
                skipped[site] = "journal-entry"
                continue
            if row["opcode"] != "call" or row["destination_parameters"][0] != "Message":
                raise ValueError(f"Unsupported numeric notice destination: {site}")
            translations = {key[1]: table[tuple(key)] for key in build[site]["keys"]}
            packed, types, variants = shape(site, row["design"]["template_paths"], translations)
            if len({len(parts) for parts, _, _ in variants}) != 1 or any(not value for _, _, value in variants):
                raise ValueError(f"Incomplete numerical notice variants: {site}")
            identity = json.dumps((row["token"], row["destination_token"], packed, types, variants), ensure_ascii=False)
            # Repeated bindings are safe only when the variants and all their translations are identical.
            groups[identity].append(row["il_offset"])
            rules.append((row, packed, types, variants, identity))

    if not rules:
        raise ValueError("No numeric notice rules were selected.")
    lines = ["namespace HallelujahJeff.QudZhWorkshopProbe", "{", "    internal static class NumericNoticeRules",
             "    {", "        internal static readonly NumericNoticeRule[] Entries =", "        {"]
    for row, packed, types, variants, identity in rules:
        site = row["id"]
        anchors = {piece for parts, _, _ in variants for piece in parts if piece is not None}
        if site == CREATION:
            # The original boot code obtains the blueprint from a local variable.
            anchors.remove(variants[0][0][1])
        args = [str(row["token"]), str(row["destination_token"]), str(row["il_offset"]),
                literal(row["caller"].removeprefix(".")), literal(site), str(packed).lower(),
                array((f"typeof({kind})" for kind in types), "System.Type"),
                array((str(offset) for offset in sorted(groups[identity])), "int"),
                array(map(literal, sorted(anchors)))]
        lines.append("            new NumericNoticeRule(" + ", ".join(args) + ", new NumericNoticeVariant[]")
        lines.append("            {")
        for index, (parts, bindings, value) in enumerate(variants):
            key = f"{SCOPE}:{site}:{index}"
            ET.SubElement(root, "string", Context=SCOPE, ID=key, Value=value)
            names = array(literal(bindings.get(i)) for i in range(len(parts)))
            lines.append(f"                new NumericNoticeVariant({literal(key)}, {array(map(literal, parts))}, {names}),")
        lines.append("            }),")
    lines.extend(["        };",
                  "        internal static readonly System.Collections.Generic.Dictionary<string, string> Excluded =",
                  "            new System.Collections.Generic.Dictionary<string, string>", "            {"])
    lines.extend(f"                [{literal(site)}] = {literal(reason)}," for site, reason in sorted(skipped.items()))
    lines.extend(["            };", "    }", "}", ""])
    ET.indent(root, space="  ")
    return "\n".join(lines).encode("utf-8"), ET.tostring(root, encoding="utf-8", xml_declaration=True), len(rules)
