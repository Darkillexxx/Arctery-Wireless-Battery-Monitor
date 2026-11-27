# Converts SVG icons into assets/icons.dat — one compressed file embedded into the exe.
#
#   npm install @material-symbols/svg-400 @phosphor-icons/core @fluentui/svg-icons @mdi/svg lucide-static @tabler/icons
#   pip install svgelements
#   python tools/gen_icons.py path/to/node_modules
#
# Every path is converted to absolute M/L/C/Z commands on a 24×24 grid (arcs and quadratic curves become cubic
# Bézier curves). A record is "id<TAB>kind data", kind S = stroked outline, F = filled (non-zero), E = filled (even-odd).
# The gallery groups come from tools/icons.txt; all other icon ids found in the sources are added too.
import io, os, re, sys, zlib
from svgelements import SVG, Path, Shape, Move, Line, CubicBezier, QuadraticBezier, Arc, Close

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
NM = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, 'node_modules')

PACKS = {   # prefix: (file pattern, stroked)
    'lucide':    ('lucide-static/icons/{}.svg', True),
    'tabler':    ('@tabler/icons/icons/outline/{}.svg', True),
    'tablerf':   ('@tabler/icons/icons/filled/{}.svg', False),
    'material':  ('@material-symbols/svg-400/rounded/{}.svg', False),
    'materialf': ('@material-symbols/svg-400/rounded/{}-fill.svg', False),
    'phosphor':  ('@phosphor-icons/core/assets/regular/{}.svg', False),
    'phosphorf': ('@phosphor-icons/core/assets/fill/{}-fill.svg', False),
    'fluentui':  ('@fluentui/svg-icons/icons/{}_24_regular.svg', False),
    'fluentuif': ('@fluentui/svg-icons/icons/{}_24_filled.svg', False),
    'mdi':       ('@mdi/svg/svg/{}.svg', False),
}

def num(v):
    s = ('%.2f' % v).rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s

def pt(p):
    return num(p.x) + ' ' + num(p.y)

def convert(file, stroked):
    src = io.open(file, encoding='utf-8').read()
    # force a 24×24 viewport so every pack lands on the same grid
    head, rest = src.split('>', 1)
    head = re.sub(r'\s(width|height)="[^"]*"', '', head)
    head = head.replace('<svg', '<svg width="24" height="24"', 1)
    svg = SVG.parse(io.StringIO(head + '>' + rest), reify=True)
    out, evenodd = [], False
    for el in svg.elements():
        if not isinstance(el, Shape):
            continue
        stroke = el.stroke is not None and el.stroke.value is not None
        fill = el.fill is not None and el.fill.value is not None
        if stroked and not stroke: continue
        if not stroked and not fill: continue
        if (el.values.get('fill-rule') or '') == 'evenodd': evenodd = True
        path = Path(el)
        path.reify()
        for seg in path.segments():
            if isinstance(seg, Move):
                out.append('M' + pt(seg.end))
            elif isinstance(seg, Close):
                out.append('Z')
            elif isinstance(seg, Line):
                out.append('L' + pt(seg.end))
            elif isinstance(seg, CubicBezier):
                out.append('C' + pt(seg.control1) + ' ' + pt(seg.control2) + ' ' + pt(seg.end))
            elif isinstance(seg, QuadraticBezier):
                p0, q, p2 = seg.start, seg.control, seg.end
                c1 = p0 + (q - p0) * (2 / 3.0)
                c2 = p2 + (q - p2) * (2 / 3.0)
                out.append('C' + pt(c1) + ' ' + pt(c2) + ' ' + pt(p2))
            elif isinstance(seg, Arc):
                for c in seg.as_cubic_curves():
                    out.append('C' + pt(c.control1) + ' ' + pt(c.control2) + ' ' + pt(c.end))
    kind = 'S' if stroked else ('E' if evenodd else 'F')
    return kind + ' ' + ''.join(out)

def main():
    groups, order = [], []
    for line in io.open(os.path.join(ROOT, 'tools', 'icons.txt'), encoding='utf-8'):
        line = line.split('#', 1)[0].strip()
        if not line: continue
        if line.startswith('['):
            groups.append((line.strip('[]'), []))
            continue
        for tok in line.split():
            groups[-1][1].append(tok)
            if tok not in order: order.append(tok)
    # filled counterparts of gallery icons: tiny tray icons (16–20 px) use them, outlines turn grey at that size
    FILLED = {'material': 'materialf', 'phosphor': 'phosphorf', 'fluentui': 'fluentuif', 'tabler': 'tablerf'}
    for iid in list(order):
        pack, name = iid.split(':', 1)
        if pack in FILLED:
            f = FILLED[pack] + ':' + name
            if f not in order and os.path.exists(os.path.join(NM, PACKS[FILLED[pack]][0].format(name))): order.append(f)
        if pack == 'mdi' and name.endswith('-outline'):
            f = 'mdi:' + name[:-len('-outline')]
            if f not in order and os.path.exists(os.path.join(NM, PACKS['mdi'][0].format(name[:-len('-outline')]))): order.append(f)
    # ids used in code (UI icons, defaults) and by older versions (saved settings keep working)
    for dirpath, _, files in os.walk(os.path.join(ROOT, 'src')):
        for f in files:
            if not f.endswith('.cs'): continue
            for m in re.finditer(r'"((?:lucide|tabler|tablerf|material|materialf|phosphor|phosphorf|fluentui|fluentuif|mdi):[a-z0-9_\-]+)"',
                                 io.open(os.path.join(dirpath, f), encoding='utf-8-sig').read()):
                if m.group(1) not in order: order.append(m.group(1))
    legacy = os.path.join(ROOT, 'tools', 'icons-legacy.txt')
    if os.path.exists(legacy):
        for line in io.open(legacy, encoding='utf-8'):
            for tok in line.split('#', 1)[0].split():
                if tok not in order: order.append(tok)

    records, missing = [], []
    for iid in order:
        pack, name = iid.split(':', 1)
        pattern, stroked = PACKS[pack]
        file = os.path.join(NM, pattern.format(name))
        if not os.path.exists(file):
            missing.append(iid); continue
        records.append(iid + '\t' + convert(file, stroked))
    if missing:
        print('missing:', ' '.join(missing))
    blob = '\n'.join(records).encode('utf-8')
    c = zlib.compressobj(9, zlib.DEFLATED, -15)      # raw deflate, read with DeflateStream
    packed = c.compress(blob) + c.flush()
    io.open(os.path.join(ROOT, 'assets', 'icons.dat'), 'wb').write(packed)

    have = set(r.split('\t', 1)[0] for r in records)
    cs = ['// Generated by tools/gen_icons.py from tools/icons.txt — do not edit by hand.',
          'namespace Arctery', '{', '    static partial class IconLib', '    {',
          '        // gallery groups: title key grp.<name>, then the icons',
          '        public static readonly string[] GroupNames = { ' + ', '.join('"%s"' % g for g, _ in groups) + ' };',
          '        public static readonly string[][] Groups =', '        {']
    for g, ids in groups:
        cs.append('            new[] { ' + ', '.join('"%s"' % i for i in ids if i in have) + ' },')
    cs += ['        };', '    }', '}', '']
    io.open(os.path.join(ROOT, 'src', 'Rendering', 'IconSet.g.cs'), 'w', encoding='utf-8', newline='\n').write('\n'.join(cs))
    print('%d icons, %d KB text, %d KB packed' % (len(records), len(blob) // 1024, len(packed) // 1024))

main()
