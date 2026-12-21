"""Prepare the static catalogue from the repository's native asset definitions.

The site never keeps a second hand-maintained parts table. Build input is the
shipped XML, the art manifests, the measured SVGs and the documented guides.
Only the small, reproducible WebP previews are checked into the website itself.
"""
from __future__ import annotations

import json
import math
import re
import shutil
from pathlib import Path
from xml.etree import ElementTree as ET


SITE = Path(__file__).resolve().parent.parent
REPO = SITE.parent
PUBLIC = SITE / 'public'
GENERATED = PUBLIC / 'generated'
GITHUB = 'https://github.com/meow-sci/many-mods/blob/main/'
VIEWS = ('three-quarter', 'front', 'rear')

COLLECTIONS = {
    'electrics': {
        'mod': 'ooo-electrics', 'name': 'Out of Power Systems', 'shortName': 'Electrics',
        'description': 'Modular LED projectors and colored markers for any vehicle in Kitten Space Agency.',
        'native': ['RoverLights.xml'], 'prefix': 'RoverLights_',
        'categories': {
            'projectors': ('Projectors', 'Aimable warm-white lamps built around a shared optical module.'),
            'strips': ('Marker strips', 'Five colors of flat-mounted, 250 mm position markers.'),
            'buttons': ('Round markers', 'Compact round LED markers in the same five colors.'),
        },
        'hero': 'LightPod', 'feature': 'LightBar8', 'guide': '/docs/electrics/guide/',
        'releasePrefix': 'ooo-electrics-', 'requirement': 'Native asset pack · no loader required',
    },
    'rovers': {
        'mod': 'ooo-rovers', 'name': 'Out of Alignment Rovers', 'shortName': 'Rover parts',
        'description': 'Build a rover from independent wheels, motors, suspension, power systems, chassis and crew parts.',
        'native': ['OutOfOptionsRovers.xml', 'OutOfOptionsCartGear.xml'], 'prefix': 'OutOfOptions_Rover_',
        'categories': {
            'wheels': ('Wheels', 'Select a rolling envelope and tread for the terrain.'),
            'motors': ('Hub motors', 'Independent electric drive and braking modules.'),
            'suspension': ('Suspension', 'Independent corners and articulated rocker-bogie assemblies.'),
            'cores': ('Rover cores', 'Direction, control and rover avionics in reusable electronics packages.'),
            'batteries': ('Batteries', 'Three capacity packages with common hardware and cooling.'),
            'chassis': ('Chassis', 'Body and frame assemblies for building a rover around the running gear.'),
            'crew': ('Crew and instruments', 'Open seats and the camera mast.'),
            'cart-gear': ('Golf cart running gear', 'The shared front and rear corners, motor and wheel used by the spaceport carts.'),
        },
        'hero': 'CoreM', 'feature': 'BatteryL', 'guide': '/docs/rovers/guide/',
        'releasePrefix': 'ooo-rovers-ooa-', 'requirement': 'Asset pack · requires Out of Options Rovers (Core)',
    },
}

DOCS = {
    'docs/electrics/guide': ('mods/ooo-electrics/README.md', 'Electrics player guide'),
    'docs/electrics/parts': ('mods/ooo-electrics/docs/parts.md', 'Light part reference'),
    'docs/electrics/art': ('mods/ooo-electrics/docs/art.md', 'Electrical parts and design'),
    'docs/electrics/overview': ('mods/ooo-electrics/docs/overview.md', 'Electrical package reference'),
    'docs/rovers/guide': ('mods/ooo-rovers/README.md', 'Rover player guide'),
    'docs/rovers/parts': ('mods/ooo-rovers/docs/rovers/parts.md', 'Rover part reference'),
    'docs/rovers/art': ('mods/ooo-rovers/docs/rovers/art.md', 'Rover models and design'),
    'docs/rovers/making-parts': ('mods/ooo-rovers-core/docs/rovers/making-parts.md', 'Make custom rover parts'),
    'docs/rovers/overview': ('mods/ooo-rovers/docs/overview.md', 'Rover package reference'),
}


def read_json(path: Path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def slug(name: str) -> str:
    return re.sub(r'[^a-z0-9]+', '-', re.sub(r'(?<=[a-z0-9])(?=[A-Z])', '-', name).lower()).strip('-')


def copy_asset(source: Path, relative: str) -> str:
    target = GENERATED / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, target)
    return '/generated/' + relative.replace('\\', '/')


def format_number(value: float) -> str:
    return f'{value:,.3f}'.rstrip('0').rstrip('.')


def quantity(value: float, unit: str) -> str:
    return f'{format_number(value)} {unit}'.strip()


def metric(label: str, value: str) -> dict:
    return {'label': label, 'value': value}


def value_of(element: ET.Element | None, attribute: str) -> float | None:
    text = element.get(attribute) if element is not None else None
    return float(text) if text is not None else None


def energy(value: float) -> str:
    return quantity(value / 3_600_000, 'kWh') if value >= 3_600_000 else quantity(value / 3600, 'Wh')


def category_of(collection: str, part_id: str) -> str:
    if collection == 'electrics':
        return 'buttons' if part_id.startswith('LightButton') else (
            'projectors' if part_id in ('LightPod', 'LightTwin', 'LightFloodS', 'LightFlood', 'LightBar8') else 'strips')
    if part_id.startswith('Cart_'):
        return 'cart-gear'
    for prefix, category in [('Wheel', 'wheels'), ('Motor', 'motors'), ('Corner', 'suspension'),
                             ('RockerBogie', 'suspension'), ('Core', 'cores'), ('Battery', 'batteries'),
                             ('Chassis', 'chassis'), ('Mast', 'crew'), ('Seat', 'crew')]:
        if part_id.startswith(prefix):
            return category
    raise ValueError(f'Uncategorized part: {part_id}')


def part_metrics(part: ET.Element, dimensions: dict, collection: str) -> list[dict]:
    metrics = []
    components = part.find('Components')
    size = dimensions.get('size')
    if size:
        metrics.append(metric('H × W × L', ' × '.join(format_number(x * 1000) for x in size) + ' mm'))
    masses = [float(m.get('Kg')) for m in part.findall('InertMasses//Mass') if m.get('Kg') is not None]
    if masses:
        metrics.append(metric('Mass', quantity(sum(masses), 'kg')))
    if components is None:
        return metrics

    def add(element: ET.Element | None, attribute: str, label: str, unit: str, factor: float = 1):
        value = value_of(element, attribute)
        if value is not None:
            metrics.append(metric(label, quantity(value * factor, unit)))

    if collection == 'electrics':
        power = sum(float(e.get('W')) for e in components.findall('PowerConsumer/Consumed') if e.get('W'))
        if power:
            metrics.append(metric('Power draw', quantity(power, 'W')))
        metrics.append(metric('Control', 'Light switch + Actuate' if components.find('KeyframeAnimationModule') is not None else 'Light switch'))
        return metrics

    wheel = components.find('OutOfOptionsWheel')
    motor = components.find('OutOfOptionsMotor')
    corner = components.find('OutOfOptionsCorner')
    rocker = components.find('OutOfOptionsRockerBogie')
    battery = components.find('OutOfOptionsBattery')
    core = components.find('OutOfOptionsCore')
    if wheel is not None:
        add(wheel, 'Radius', 'Rolling diameter', 'mm', 2000)
        add(wheel, 'Width', 'Tire width', 'mm', 1000)
        add(wheel, 'RadialStiffness', 'Radial stiffness', 'N/m')
        add(wheel, 'Grousers', 'Grousers', '')
    if motor is not None:
        add(motor, 'Diameter', 'Motor diameter', 'mm', 1000)
        add(motor, 'Length', 'Motor length', 'mm', 1000)
        add(motor, 'StallTorque', 'Stall torque', 'N·m')
        add(motor, 'PeakPower', 'Peak power', 'W')
        add(motor, 'NoLoadSpeed', 'No-load speed', 'rpm', 60 / (2 * math.pi))
        add(motor, 'BrakeTorque', 'Brake torque', 'N·m')
        add(motor, 'Efficiency', 'Efficiency', '%', 100)
    if corner is not None:
        add(corner, 'TravelUp', 'Bump travel', 'mm', 1000)
        add(corner, 'TravelDown', 'Droop travel', 'mm', 1000)
        add(corner, 'SteerMax', 'Steering limit', '°', 180 / math.pi)
        add(corner, 'WheelRateMin', 'Minimum wheel rate', 'N/m')
        add(corner, 'WheelRateMax', 'Maximum wheel rate', 'N/m')
    if rocker is not None:
        add(rocker, 'Wheelbase', 'Wheelbase', 'm')
        add(rocker, 'RockerLimit', 'Rocker travel', '°', 180 / math.pi)
        add(rocker, 'BogieLimit', 'Bogie travel', '°', 180 / math.pi)
        if rocker.get('Side'):
            metrics.append(metric('Side', rocker.get('Side').capitalize()))
    if battery is not None and battery.get('Energy'):
        metrics.append(metric('Energy capacity', energy(float(battery.get('Energy')))))
    if core is not None:
        if core.get('Battery'):
            metrics.append(metric('Internal battery', energy(float(core.get('Battery')))))
        add(core, 'Draw', 'Housekeeping draw', 'W')
    return metrics


def blueprint_catalog(collection: str, art: Path) -> list[dict]:
    sheets = read_json(art / 'blueprints.json')['sheets']
    entries = []
    known = set()
    for sheet in sheets:
        path = art / 'blueprints' / (sheet['id'] + '.svg')
        if not path.is_file():
            raise FileNotFoundError(f'Missing measured drawing {path}; regenerate the art blueprints.')
        known.add(path.name)
        parts = set()
        for row in sheet.get('rows', []):
            parts.add(row['id'])
            source = row.get('source', '')
            if source.endswith('.blend') and source != 'Library.blend':
                parts.add(Path(source).stem)
        entries.append({'id': sheet['id'], 'number': sheet.get('number', ''), 'title': sheet['title'],
                        'subtitle': sheet.get('subtitle', ''), 'parts': sorted(parts),
                        'url': copy_asset(path, f'blueprints/{collection}/{path.name}')})
    for svg in sorted((art / 'blueprints').glob('*.svg')):
        if svg.name not in known:
            entries.append({'id': svg.stem, 'number': '', 'title': svg.stem.replace('-', ' ').capitalize(),
                            'subtitle': 'Preserved design study', 'parts': [],
                            'url': copy_asset(svg, f'blueprints/{collection}/{svg.name}')})
    return entries


def render_links(collection: str, part_id: str, views: tuple[str, ...]) -> list[dict]:
    links = []
    for view in views:
        path = PUBLIC / 'parts' / collection / part_id / (view + '.webp')
        if not path.is_file():
            raise FileNotFoundError(f'Missing preview {path}. Run pnpm assets:render --mod {collection} --part {part_id}.')
        links.append({'view': view, 'url': '/' + path.relative_to(PUBLIC).as_posix()})
    return links


def generate_collection(collection: str, config: dict) -> dict:
    mod = REPO / 'mods' / config['mod']
    art = mod / 'art'
    dimensions = read_json(art / 'dims.json')['parts']
    showcase = read_json(art / 'showcase.json')['parts']
    showcase_by_id = {row['id']: row for row in showcase}
    blueprints = blueprint_catalog(collection, art)
    parts = []
    for filename in config['native']:
        path = mod / 'assets' / filename
        root = ET.parse(path).getroot()
        templates = {row.get('Id'): row for row in root.findall('SubPart')}
        for native in root.findall('Part'):
            part_id = native.get('Id').removeprefix(config['prefix'])
            category = category_of(collection, part_id)
            size = dimensions.get(part_id, {})
            if size.get('mirrorOf'):
                size = dimensions[size['mirrorOf']] | size
            placements = native.findall('SubParts/SubPart')
            meshes = []
            for placement in placements:
                template = templates.get(placement.get('Ref'))
                if template is not None:
                    meshes.extend(row.get('Ref') for row in template.findall('Components/PartModel/Mesh') if row.get('Ref'))
            connectors = [{'key': row.get('Key'), 'kind': 'Surface' if 'ToSurface' in (row.findtext('Flags') or '') else 'Node'}
                          for row in native.findall('Connectors/Connector')]
            parts.append({'id': part_id, 'nativeId': native.get('Id'), 'slug': slug(part_id),
                          'name': native.get('DisplayName') or part_id,
                          'label': showcase_by_id.get(part_id, {}).get('label', native.get('DisplayName')),
                          'collection': collection, 'category': category, 'categoryName': config['categories'][category][0],
                          'description': config['categories'][category][1],
                          'metrics': part_metrics(native, size, collection),
                          'images': render_links(collection, part_id, VIEWS) if placements else [],
                          'blueprints': [sheet['id'] for sheet in blueprints if part_id in sheet['parts']],
                          'connectors': connectors, 'subparts': len(placements), 'renderPlacements': len(meshes),
                          'uniqueMeshes': len(set(meshes)), 'source': GITHUB + path.relative_to(REPO).as_posix()})
    if len({part['slug'] for part in parts}) != len(parts):
        raise ValueError(f'Duplicate part slugs in {collection}')
    part_ids = {part['id'] for part in parts}
    shared = [{'id': row['id'], 'name': row['label'], 'images': render_links(collection, row['id'], ('three-quarter',)),
               'blueprints': [sheet['id'] for sheet in blueprints if row['id'] in sheet['parts']]}
              for row in showcase if row['id'] not in part_ids]
    result = {key: value for key, value in config.items() if key not in ('native', 'prefix', 'categories')}
    result.update({'id': collection, 'parts': parts, 'blueprints': blueprints, 'shared': shared,
                   'categories': [{'id': key, 'name': value[0], 'description': value[1],
                                   'count': sum(part['category'] == key for part in parts)} for key, value in config['categories'].items()]})
    return result


def generate_docs():
    routes = {(REPO / source).resolve(): '/' + route + '/' for route, (source, _) in DOCS.items()}
    docs_root = SITE / 'src/content/docs'
    for route, (source, title) in DOCS.items():
        path = REPO / source
        contents = path.read_text(encoding='utf-8-sig')
        contents = re.sub(r'\A---\s*\n.*?\n---\s*\n', '', contents, flags=re.S)
        contents = re.sub(r'\A\s*# [^\n]+\n+', '', contents, count=1)

        def rewrite_link(match: re.Match) -> str:
            bang, text, href = match.groups()
            if re.match(r'^(https?://|mailto:|#|/)', href):
                return match.group(0)
            link, sep, anchor = href.partition('#')
            target = (path.parent / link.strip('<>')).resolve()
            if target in routes:
                url = routes[target] + (sep + anchor if sep else '')
            elif bang and target.is_file() and target.is_relative_to(REPO):
                url = copy_asset(target, 'docs-media/' + target.relative_to(REPO).as_posix())
            elif target.is_relative_to(REPO):
                url = GITHUB + target.relative_to(REPO).as_posix() + (sep + anchor if sep else '')
            else:
                return match.group(0)
            return f'{bang}[{text}]({url})'

        contents = re.sub(r'(!?)\[([^\]\n]+)\]\(([^)\n]+)\)', rewrite_link, contents)
        destination = docs_root / (route + '.md')
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.write_text('---\ntitle: ' + json.dumps(title) + '\n---\n\n' + contents, encoding='utf-8')


def main():
    brand = REPO / 'branding/meowsci'
    assets = {
        'infinity': copy_asset(brand / 'out-of-options/infinity/svg-outlined/ooo-infinity-mono-cream-outlined.svg', 'brand/infinity.svg'),
        'infinityDark': copy_asset(brand / 'out-of-options/infinity/svg-outlined/ooo-infinity-mono-charcoal-outlined.svg', 'brand/infinity-dark.svg'),
        'oopsPlacard': copy_asset(brand / 'out-of-power-systems/placard.svg', 'brand/oops-placard.svg'),
    }
    collections = [generate_collection(key, config) for key, config in COLLECTIONS.items()]
    generate_docs()
    out = SITE / 'src/generated/catalog.json'
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps({'brand': assets, 'collections': collections}, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print('Prepared ' + ', '.join(f"{len(c['parts'])} {c['id']}" for c in collections) + ' parts, measured drawings and source guides.')


if __name__ == '__main__':
    main()
