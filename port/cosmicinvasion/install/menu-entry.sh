#!/bin/bash
# Adds the port's Ports menu entry with its picture to the ports folder's gamelist.xml, once, after the first game.
# Started by the launcher through systemd-run (a job of its own: stopping EmulationStation must not stop it).
# EmulationStation keeps the list in memory and writes it when it stops, so: stop ES, add the entry, start ES.
# A copy of the list before the change: gamelist.xml.bak-cosmicinvasion. An entry already there keeps its play count,
# rating, favourite mark and so on; only a missing picture or description is added.
GAMEDIR="$1"; P=$(dirname "$GAMEDIR"); GL="$P/gamelist.xml"
sleep 3
systemctl stop emulationstation; sleep 2
[ -f "$GL" ] && cp -f "$GL" "$GL.bak-cosmicinvasion"
python3 - "$GL" "$GAMEDIR/gameinfo.xml" <<'PY'
import re, sys, os
gl, info = sys.argv[1], sys.argv[2]
block = re.search(r'<game>.*?</game>', open(info, encoding='utf-8').read(), re.S).group(0)
path = re.search(r'<path>(.*?)</path>', block).group(1)
if not os.path.exists(gl):
    open(gl, 'w', encoding='utf-8').write('<?xml version="1.0"?>\n<gameList>\n\t' + block.replace('\n  ', '\n\t') + '\n</gameList>\n')
    sys.exit(0)
s = open(gl, encoding='utf-8').read()
m = None
for g in re.finditer(r'<game>.*?</game>', s, re.S):
    if '<path>' + path + '</path>' in g.group(0): m = g; break
if m is None:
    i = s.rfind('</gameList>')
    if i < 0: sys.exit(0)
    s = s[:i] + '\t' + block.replace('\n  ', '\n\t') + '\n' + s[i:]
else:
    g = m.group(0); add = ''
    for tag in ('image', 'desc'):
        if '<' + tag + '>' not in g:
            v = re.search(r'<%s>.*?</%s>' % (tag, tag), block, re.S)
            if v: add += '\n\t\t' + v.group(0)
    if not add: sys.exit(0)
    g2 = g.replace('</path>', '</path>' + add, 1)
    s = s[:m.start()] + g2 + s[m.end():]
open(gl, 'w', encoding='utf-8').write(s)
PY
chown --reference="$P" "$GL" 2>/dev/null
touch "$GAMEDIR/.menu-entry"
systemctl start emulationstation
