"""Smoke checks with the fictional documents from round two; no result values are printed."""
from pathlib import Path
import sys

from extractor import extract_fields, read_document

ROOT = Path(__file__).resolve().parent / "tests" / "fixtures" / "ronda2"
FIELDS = {"nombre", "apellido_paterno", "apellido_materno", "curp", "rfc", "nss", "correo"}
CASES = {
    "01_digital_valido.pdf": (7, 1),
    "02_digital_verificadores_incorrectos.pdf": (7, 1),
    "03_imagen_300dpi.png": (7, 1),
    "04_imagen_150dpi.jpg": (7, 1),
    "05_baja_resolucion_90dpi.png": (7, 1),
    "06_captura_texto_diminuto_fondo_gris.png": (1, 1),
    "07_pdf_escaneado_300dpi.pdf": (7, 1),
    "11_tiff_3_paginas.tif": (7, 3),
    "12_dos_curp.pdf": (7, 1),
    "13_curp_rfc_no_coinciden.pdf": (7, 1),
    "14_apellidos_clavel_johnsson.pdf": (7, 1),
    "15_sin_datos.pdf": (0, 1),
    "16_pdf_mixto_digital_y_escaneado.pdf": (7, 2),
}
ERRORS = {
    "08_pdf_con_contrasena.pdf": "PDF protegido",
    "09_pdf_13_paginas.pdf": "más de 12 páginas",
    "10_foto_50megapixeles.png": "tamaño",
    "17_formato_no_permitido.txt": "Solo se permiten",
}


def check(name: str, minimum_fields: int, expected_pages: int) -> None:
    raw, warnings, pages, ocr_review = read_document(str(ROOT / name))
    result = extract_fields(raw)
    found = {key for key, value in result.fields.items() if value}
    review = result.review_fields | ocr_review
    assert len(found) >= minimum_fields, f"{len(found)} campos; se esperaban {minimum_fields}"
    assert pages == expected_pages, f"{pages} páginas; se esperaban {expected_pages}"
    if name.startswith("01_"):
        assert not review, "documento digital válido con campos REVISAR"
    elif name.startswith("02_") or name.startswith("13_"):
        assert {"curp", "nss" if name.startswith("02_") else "rfc"} <= review
    elif name.startswith("04_") or name.startswith("05_") or name.startswith("06_"):
        assert any("baja resolución" in warning for warning in warnings)
        assert found <= review, "hay campos OCR sin REVISAR en imagen de baja resolución"
    elif name.startswith("11_"):
        assert any("3 página(s) TIFF" in warning for warning in warnings)
    elif name.startswith("12_"):
        assert "curp" in review and any("2 CURP" in warning for warning in result.warnings)
    elif name.startswith("15_"):
        assert any("No se reconocieron campos" in warning for warning in result.warnings)
    elif name.startswith("16_"):
        assert any("OCR aplicado a 2 página(s)" in warning for warning in warnings)
    if found - FIELDS:
        raise AssertionError("campo inesperado")


def main() -> int:
    passed = 0
    failed = 0
    for name, (minimum_fields, pages) in CASES.items():
        try:
            check(name, minimum_fields, pages)
            print(f"OK {name}")
            passed += 1
        except Exception as exc:
            print(f"FALLA {name}: {type(exc).__name__}: {exc}")
            failed += 1
    for name, expected in ERRORS.items():
        try:
            read_document(str(ROOT / name))
            print(f"FALLA {name}: no se rechazó")
            failed += 1
        except ValueError as exc:
            if expected in str(exc):
                print(f"OK {name}")
                passed += 1
            else:
                print(f"FALLA {name}: rechazo diferente")
                failed += 1
        except Exception as exc:
            print(f"FALLA {name}: {type(exc).__name__}")
            failed += 1
    print(f"Resultado: {passed} aprobadas, {failed} fallidas. El archivo 18 es una prueba manual de cancelación.")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
