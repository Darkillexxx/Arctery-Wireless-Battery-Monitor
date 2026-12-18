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
        # the owner's text rule: only commas and periods, no parentheses, dashes or middle dots
        elif re.search(u'[()–—·（）]', re.sub(r'\{\d\}', '', cell)):
            err('i18n: %s has a parenthesis, dash or middle dot in column %d' % (key, i + 1))
if len(set(keys)) != len(keys): err('i18n: duplicate keys')
literals = set(re.findall(r'"([a-z0-9_.]+)"', src))
for k in keys:
    if k not in literals and not k.startswith('grp.'): err('i18n: key %s is not used in src' % k)
for k in set(re.findall(r'L\.[TF]\("([a-z0-9_.]*[a-z0-9_])"', src)):
    if k not in keys: err('i18n: src uses %s, which is not in i18n_table.txt' % k)

# ---- icons: every icon id in the code exists in assets/icons.dat
blob = zlib.decompress(open(os.path.join(ROOT, 'assets', 'icons.dat'), 'rb').read(), -15).decode('utf-8')
have = set(l.split('\t', 1)[0] for l in blob.split('\n'))
packs = 'lucide|tabler|tablerf|material|materialf|phosphor|phosphorf|fluentui|fluentuif|mdi'
for m in sorted(set(re.findall(r'"((?:%s):[a-z0-9_\-]+)"' % packs, src))):
    if m not in have: err('icons: %s is used in src but missing from icons.dat' % m)

# ---- one version everywhere
ver = re.search(r'AssemblyInformationalVersion\("([^"]+)"\)', read('src', 'AssemblyInfo.cs')).group(1)
full = ver + '.0' * (3 - ver.count('.'))
for what, text in (('AssemblyVersion', read('src', 'AssemblyInfo.cs')), ('app.manifest', read('src', 'app.manifest'))):
    if full not in text: err('version: %s does not say %s' % (what, full))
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
