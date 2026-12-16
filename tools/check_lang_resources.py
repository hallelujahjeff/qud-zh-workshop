"""Check the official lang-experimental localization keys against the workshop mod."""
import argparse
import collections
import re
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
MOD = ROOT / 'Mods' / 'Coq_zh_Ehekatl'


def strings(roots):
    return {(node.get('Context', ''), node.attrib['ID'])
            for root in roots if root.tag == 'strings' for node in root.iter('string')
            if node.get('Value', node.text) is not None}


def check_poi_labels(blueprints, roots, errors):
    """Explicit Interesting fields bypass the usual object display name lookup."""
    if not blueprints.is_dir():
        return
    scope = 'QudL10n.WorldExploration.PointOfInterest.'
    labels = {(node.get('Context'), node.get('ID')): node.get('Value', node.text)
              for root in roots if root.tag == 'strings' for node in root.iter('string')
              if node.get('Context', '').startswith(scope)}
    count = 0
    for path in blueprints.rglob('*.xml'):
        raw = path.read_text(encoding='utf-8-sig')
        if 'Interesting' not in raw:
            continue
        # Some render glyphs use control character references forbidden in XML 1.0.
        raw = re.sub(r'&#(?:[0-8]|1[124-9]|2[0-9]|3[01]);', '?', raw)
        for obj in ET.fromstring(raw).iter('object'):
            for part in obj.findall('part[@Name="Interesting"]'):
                count += 1
                for field in ('DisplayName', 'Explanation'):
                    value = part.get(field)
                    if value and not (labels.get((scope + field, value)) or '').strip():
                        errors.append(f"Missing POI {obj.get('Name')}.{field}: {value}")
    print(f'{count} Interesting entries checked')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('examples', type=Path, help='CoQ_Data/StreamingAssets/Base/ExampleLanguage')
    args = parser.parse_args()
    if not (args.examples / 'Strings.example.xml').is_file():
        parser.error('Expected the game ExampleLanguage folder')
    roots = [ET.parse(p).getroot() for p in MOD.glob('*.xml')]
    stock = [ET.parse(p).getroot() for p in args.examples.glob('Strings*.xml')]
    required = strings(stock)
    missing = required - strings(roots)
    errors = [f'Missing string {ctx}: {key}' for ctx, key in sorted(missing)]
    print(f'{len(required)} official string keys, {len(missing)} missing')
    check_poi_labels(args.examples.parent / 'ObjectBlueprints', roots, errors)
    for resource in ('DamageTypes', 'PropertyDescriptions', 'HiddenMutations'):
        stock = ET.parse(args.examples / f'{resource}.example.xml')
        translated = ET.parse(MOD / f'{resource}.zh.xml')
        nodes = list(stock.iter('mutation')) if resource == 'HiddenMutations' else list(stock.getroot())
        for node in nodes:
            key = node.get('Name')
            local = translated.find(f'.//{node.tag}[@Name="{key}"]')
            if local is None:
                errors.append(f'Missing {resource} entry {key}')
                continue
            for field in node:
                text = ''.join(field.itertext()).replace('▶', '').strip()
                value = local.find(field.tag)
                if text and (value is None or not ''.join(value.itertext()).strip()):
                    errors.append(f'Missing {resource} {key}.{field.tag}')
            if '▶' in ET.tostring(local, encoding='unicode'):
                errors.append(f'Example marker in {resource} {key}')
        print(f'{len(nodes)} {resource} entries checked')
    table = (MOD / 'GameMethodTable.cs').read_text(encoding='utf-8-sig')
    registered = dict(re.findall(r'\((0x06[0-9A-F]{6}), "([^"]+)"\)', table))
    used = {int(token, 0) for p in MOD.glob('*.cs') if p.name != 'GameMethodTable.cs'
            for token in re.findall(r'\b(?:0x06[\dA-Fa-f]{6}|10\d{7})\b', p.read_text(encoding='utf-8-sig'))
            if 0x06000000 <= int(token, 0) <= 0x0602FFFF}
    for token in sorted(used ^ {int(t, 16) for t in registered}):
        errors.append(f'Method table out of sync: 0x{token:08X}')
    for key, count in collections.Counter(registered.values()).items():
        if count > 1:
            errors.append(f'Ambiguous method signature: {key}')
    print(f'{len(registered)} method identities checked')
    if errors:
        raise SystemExit('\n'.join(errors))


if __name__ == '__main__':
    main()
