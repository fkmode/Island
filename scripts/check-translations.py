#!/usr/bin/env python3
"""Liste les textes d'interface qui n'ont pas de traduction anglaise dans src/Island/Loc.cs.
Usage (depuis la racine du dépôt) : python scripts/check-translations.py
Sort avec le code 1 s'il manque des traductions."""
import glob, os, re, sys

SRC = os.path.join(os.path.dirname(__file__), '..', 'src', 'Island')
L = r'"((?:[^"\\]|\\.)*)"'
dict_keys = set(re.findall(r'\["((?:[^"\\]|\\.)*)"\]\s*=', open(os.path.join(SRC, 'Loc.cs'), encoding='utf-8').read()))
used = set()
for f in glob.glob(os.path.join(SRC, '*.cs')):
    if f.endswith('Loc.cs'):
        continue
    s = open(f, encoding='utf-8').read()
    for m in re.finditer(r'\b(?:Loc\.)?[TF]\(\s*' + L, s): used.add(m.group(1))                       # T("..."), F("..."), Loc.T("...")
    for m in re.finditer(r'\bRow\(\s*' + L + r'\s*,\s*(?:' + L + r'|null)', s):                          # Row("libellé", "description" | null, ...)
        used.add(m.group(1))
        if m.group(2): used.add(m.group(2))
    for m in re.finditer(r'\bStyleCard\(\s*' + L + r'\s*,\s*' + L, s): used.update(m.groups())
    for m in re.finditer(r'=>\s*"((?:[^"\\]|\\.)*)"\s*[,;]?\s*$', s, re.M): used.add(m.group(1))        # arms de switch (titres, sous-titres)
    for m in re.finditer(r'\?\s*"((?:[^"\\]|\\.)*)"\s*$', s, re.M): used.add(m.group(1))                # ternaires sur plusieurs lignes
    for m in re.finditer(r'^\s*:\s*"((?:[^"\\]|\\.)*)";?\s*$', s, re.M): used.add(m.group(1))

# identiques dans les deux langues, ou qui ne sont pas du texte d'interface
ignore = {'fr', 'en', 'auto', 'top', 'bottom', 'noir', 'glass', 'center', 'left', 'right', 'eco', 'mid', 'hi',
          'Animation', 'Performance', 'Normal', 'Version', 'Stable', 'Position', 'Island', 'Français', 'English', 'SOURCES', 'principal'}
missing = sorted(u for u in used if u not in dict_keys and u not in ignore and re.search(r'[A-Za-zÀ-ÿ]{3}', u))
print(f'{len(missing)} texte(s) sans traduction anglaise')
for m in missing:
    print('  ', repr(m))
sys.exit(1 if missing else 0)
