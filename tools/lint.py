# Project checks that a compiler does not do. Runs in CI; exits with 1 if anything is wrong.
#   python tools/lint.py
import io, os, re, sys, zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
errors = []
def err(msg): errors.append(msg)
def read(*p): return io.open(os.path.join(ROOT, *p), encoding='utf-8-sig').read()

# ---- sources (without generated strings)
src = ''
for d, _, files in os.walk(os.path.join(ROOT, 'src')):
    for f in files:
        if f.endswith('.cs') and f != 'L.g.cs':
            src += read(os.path.relpath(os.path.join(d, f), ROOT))

# ---- strings: 20 languages, nothing empty, same placeholders everywhere, every key used, every used key present
rows = [l.rstrip('\n') for l in io.open(os.path.join(ROOT, 'tools', 'i18n_table.txt'), encoding='utf-8')
        if l.strip() and not l.startswith('#')]
keys = []
for r in rows:
    parts = [p.strip() for p in r.split('|')]
    key = parts[0]
    keys.append(key)
    if len(parts) != 21: err('i18n: %s has %d columns, expected 21' % (key, len(parts))); continue
    want = sorted(set(re.findall(r'\{\d\}', parts[1])))
    for i, cell in enumerate(parts[1:]):
        if not cell: err('i18n: %s is empty in column %d' % (key, i + 1))
        elif sorted(set(re.findall(r'\{\d\}', cell))) != want: err('i18n: %s — placeholders differ in column %d' % (key, i + 1))
        # the owner's text rule: only commas and periods, no parentheses, dashes, middle dots or slashes between words
        elif (re.search(u'[()\uff08\uff09\u2012-\u2015\u00b7\u2022\u30fb]| - ', re.sub(r'\{\d\}', '', cell))
              or re.search(r'(?<=\w)\s*/\s*(?=\w)', re.sub(r'\{\d\}', '', cell))):
            err('i18n: %s has a parenthesis, dash, middle dot or slash in column %d' % (key, i + 1))
if len(set(keys)) != len(keys): err('i18n: duplicate keys')
literals = set(re.findall(r'"([a-z0-9_.]+)"', src))
for k in keys:
    if k not in literals and not k.startswith('grp.'): err('i18n: key %s is not used in src' % k)
for k in set(re.findall(r'L\.[TF]\("([a-z0-9_.]*[a-z0-9_])"', src)):
    if k not in keys: err('i18n: src uses %s, which is not in i18n_table.txt' % k)

# ---- L.g.cs is what the exe compiles: it must match the table, or a forgotten gen_l.py ships raw keys or old text
try:
    import importlib.util
    spec = importlib.util.spec_from_file_location('gen_l', os.path.join(ROOT, 'tools', 'gen_l.py'))
    gen = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(gen)
    if gen.out.replace('\r\n', '\n') != read('src', 'Localization', 'L.g.cs').replace('\r\n', '\n'):
        err('i18n: src/Localization/L.g.cs is out of date, run python tools/gen_l.py')
except Exception as e:
    err('i18n: could not render L.g.cs from the table: %r' % e)

# ---- icons: every icon id in the code exists in assets/icons.dat
blob = zlib.decompress(open(os.path.join(ROOT, 'assets', 'icons.dat'), 'rb').read(), -15).decode('utf-8')
have = set(l.split('\t', 1)[0] for l in blob.split('\n'))
packs = 'lucide|tabler|tablerf|material|materialf|phosphor|phosphorf|fluentui|fluentuif|mdi'
for m in sorted(set(re.findall(r'"((?:%s):[a-z0-9_\-]+)"' % packs, src))):
    if m not in have: err('icons: %s is used in src but missing from icons.dat' % m)

# ---- one version everywhere. The app reports AssemblyVersion (Major.Minor.Build only) and compares it with the
# release tag, which matches InformationalVersion; if they differ, every copy reinstalls the same release forever.
info = read('src', 'AssemblyInfo.cs')
ver = re.search(r'AssemblyInformationalVersion\("([^"]+)"\)', info).group(1)
if not re.match(r'^\d+\.\d+(\.\d+)?$', ver): err('version: InformationalVersion %s must be X.Y or X.Y.Z' % ver)
full = ver + '.0' * (3 - ver.count('.'))
for what, text, pattern in (('AssemblyVersion', info, r'AssemblyVersion\("([^"]+)"\)'),
                            ('AssemblyFileVersion', info, r'AssemblyFileVersion\("([^"]+)"\)'),
                            ('app.manifest', read('src', 'app.manifest'), r'<assemblyIdentity\s[^>]*?\bversion="([^"]+)"')):
    m = re.search(pattern, text)
    if not m: err('version: %s not found' % what)
    elif m.group(1) != full: err('version: %s says %s, expected %s' % (what, m.group(1), full))
tag = os.environ.get('GITHUB_REF_NAME', '')
if os.environ.get('GITHUB_EVENT_NAME') == 'release' and tag.lstrip('v') != ver:
    err('version: release tag %s does not match the app version %s' % (tag, ver))

# ---- .cmd files: plain ASCII (cmd.exe reads them in the OEM code page)
for f in os.listdir(ROOT):
    if f.endswith('.cmd'):
        data = open(os.path.join(ROOT, f), 'rb').read()
        if any(b > 127 for b in data): err('%s contains non-ASCII characters' % f)

for e in errors: print('ERROR', e)
print('%d problem(s); %d strings, %d icons checked, version %s' % (len(errors), len(keys), len(have), ver))
sys.exit(1 if errors else 0)
