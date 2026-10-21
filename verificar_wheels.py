"""Check the bundled Windows wheels before installing them offline."""
from pathlib import Path
import hashlib
import sys

root = Path(__file__).resolve().parent
expected = {}
for line in (root / 'WHEELS_SHA256.txt').read_text(encoding='ascii').splitlines():
    digest, filename = line.split(maxsplit=1)
    expected[filename] = digest
actual = {path.name for path in (root / 'wheels').glob('*.whl')}
if actual != set(expected):
    print('FALLA: faltan o sobran archivos de bibliotecas en wheels.')
    sys.exit(1)
for filename, expected_digest in expected.items():
    with (root / 'wheels' / filename).open('rb') as stream:
        digest = hashlib.file_digest(stream, 'sha256').hexdigest()
    if digest != expected_digest:
        print(f'FALLA: no coincide la huella SHA-256 de {filename}.')
        sys.exit(1)
print('OK: integridad de las bibliotecas de Windows comprobada.')
