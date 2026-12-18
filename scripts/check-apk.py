#!/usr/bin/env python3
"""Check for accidentally packaged private settings by filename (not a secret scanner)."""
import sys
from pathlib import Path
from zipfile import ZipFile
apk = Path(sys.argv[1])
with ZipFile(apk) as z:
    for name in z.namelist():
        base = name.rsplit('/', 1)[-1].lower()
        if base in ('engine.json', 'engine.local.json', 'engine.settings.enc') or base.startswith('engine.json.'):
            raise SystemExit('ERROR: private settings filename found in APK')
print(f'APK: {apk.resolve()}')
print('APK filename check passed (not a comprehensive secret scan).')
