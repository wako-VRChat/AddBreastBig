import json
import pathlib
import sys
import zipfile

root = pathlib.Path(__file__).resolve().parent.parent
info = json.loads((root / 'version.json').read_text(encoding='utf-8-sig'))
if len(sys.argv) > 1 and sys.argv[1] != 'v' + info['version']:
    raise SystemExit('Tag must match version.json')
paths = []
for folder in ('Editor', 'Data'):
    paths += [p for p in (root / folder).rglob('*') if p.is_file()]
for name in ('Editor.meta', 'Data.meta', 'README.md', 'README.md.meta', 'version.json', 'version.json.meta'):
    path = root / name
    if not path.is_file():
        raise SystemExit('Missing release file: ' + name)
    paths.append(path)
with zipfile.ZipFile(root / 'AddBreastBig.zip', 'w', zipfile.ZIP_DEFLATED) as archive:
    for path in sorted(paths):
        archive.write(path, path.relative_to(root).as_posix())
print('Built AddBreastBig.zip', info['version'], len(paths), 'files')
