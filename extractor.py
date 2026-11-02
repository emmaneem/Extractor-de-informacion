"""Local document extraction. No network, telemetry, document cache, or result history."""
from __future__ import annotations

import csv
import io
import math
import os
import re
import statistics
import subprocess
import sys
import time
import warnings as pywarnings
from dataclasses import dataclass, field
from datetime import date
from pathlib import Path
from typing import Callable

MAX_BYTES = 20 * 1024 * 1024
MAX_PAGES = 12
MAX_IMAGE_PIXELS = 20_000_000
OCR_WORK_PIXELS = 12_000_000
LOW_TEXT_HEIGHT_PX = 15.0
OCR_LOW_CONFIDENCE = 70.0
OCR_CALL_TIMEOUT = 45.0
DOCUMENT_TIMEOUT = 180.0
MAX_TEXT_CHARS = 250_000

CURP_RE = re.compile(r'(?<![A-Z0-9Ñ])[A-Z][AEIOUX][A-Z]{2}\d{6}[HM][A-Z]{5}[A-Z0-9]\d(?![A-Z0-9Ñ])')
CURP_FUZZY_RE = re.compile(r'(?<![A-Z0-9Ñ])[A-Z0-9Ñ]{18}(?![A-Z0-9Ñ])')
RFC_RE = re.compile(r'(?<![A-Z0-9Ñ&])[A-ZÑ&]{3,4}\d{6}[A-Z0-9]{3}(?![A-Z0-9Ñ&])')
RFC_FUZZY_RE = re.compile(r'(?<![A-Z0-9Ñ&])[A-ZÑ&]{3,4}[A-Z0-9]{6}[A-Z0-9]{3}(?![A-Z0-9Ñ&])')
NSS_RE = re.compile(r'(?<![A-Z0-9])(?:[A-Z0-9][\s\-]?){10}[A-Z0-9](?![A-Z0-9])')
EMAIL_RE = re.compile(r'(?<![\w.+-])[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}(?![\w.-])')

# Common OCR substitutions are tolerated only in labels; extracted values are handled separately.
LABELS = {
    "nombre": r"(?:N[O0]MBRE(?:\s*\(S\)|S)?)",
    "apellido1": r"(?:PRIMER\s+APELL[I1]DO|APELL[I1]DO\s+PATERNO)",
    "apellido2": r"(?:SEGUNDO\s+APELL[I1]DO|APELL[I1]DO\s+MATERNO)",
}
STOP_WORDS = (
    "RFC", "CURP", "FECHA", "DOMICILIO", "REGISTRO", "CÓDIGO", "CODIGO", "ENTIDAD",
    "RÉGIMEN", "REGIMEN", "FOLIO", "PÁGINA", "PAGINA", "ESTATUS", "CLAVE", "SEXO",
    "NSS", "DATOS", "CONTRIBUYENTE", "CÉDULA", "CEDULA",
)

_NUMERIC_OCR = str.maketrans({"O": "0", "S": "5", "I": "1", "B": "8", "Z": "2"})
_ALPHA_OCR = str.maketrans({"0": "O", "5": "S", "1": "I", "8": "B", "2": "Z"})
_CURP_TABLE = "0123456789ABCDEFGHIJKLMNÑOPQRSTUVWXYZ"


class OCRUnavailableError(RuntimeError):
    pass


class OCRLanguageError(RuntimeError):
    pass


class OCRTimeoutError(RuntimeError):
    pass


class OCRExecutionError(RuntimeError):
    pass


class ProcessingCancelled(RuntimeError):
    pass


@dataclass
class Extraction:
    fields: dict[str, str] = field(default_factory=dict)
    warnings: list[str] = field(default_factory=list)
    kind: str = "No identificado"
    pages: int = 0
    review_fields: set[str] = field(default_factory=set)

    def review(self, field_name: str, reason: str) -> None:
        self.review_fields.add(field_name)
        message = f"{field_name.upper()}: REVISAR — {reason}"
        if message not in self.warnings:
            self.warnings.append(message)


@dataclass(frozen=True)
class Candidate:
    value: str
    changed: bool
    start: int


@dataclass
class OCRWord:
    text: str
    confidence: float
    height: int


@dataclass
class OCRResult:
    text: str
    warnings: list[str] = field(default_factory=list)
    review_fields: set[str] = field(default_factory=set)
    pages: int = 1


def normalize_text(raw: str) -> str:
    return re.sub(r"[ \t]+", " ", raw.replace("\x00", " ")).upper()


def _contains_stop_word(candidate: str) -> bool:
    # Exact words only. CLAVEL must not match CLAVE; JOHNSSON must not match NSS.
    words = set(re.findall(r"[A-ZÁÉÍÓÚÜÑ]+", candidate.upper()))
    return any(stop in words for stop in STOP_WORDS)


def _label_match(line: str, regex: str, capture_value: bool) -> re.Match | None:
    # Ignore leading quotes, bullets, dashes, and OCR garbage before a known label.
    prefix = r"^[^A-ZÁÉÍÓÚÜÑ0-9]*"
    if capture_value:
        pattern = prefix + regex + r"\s*[:：-]\s*(.+?)\s*$"
    else:
        pattern = prefix + regex + r"\s*[:：-]?\s*$"
    return re.search(pattern, line, re.I)


def find_label(text: str, regex: str) -> str:
    for line in text.splitlines():
        match = _label_match(line, regex, True)
        if match:
            candidate = re.sub(r"\s{2,}", " ", match.group(1)).strip(" -:：")
            if candidate and not _contains_stop_word(candidate) and len(candidate) <= 90:
                return candidate
    return ""


def names_from_text(text: str) -> tuple[str, str, str]:
    first = find_label(text, LABELS["nombre"])
    pat = find_label(text, LABELS["apellido1"])
    mat = find_label(text, LABELS["apellido2"])
    if not (first and (pat or mat)):
        lines = [x.strip() for x in text.splitlines() if x.strip()]
        current = {"nombre": first, "apellido1": pat, "apellido2": mat}
        for key, regex in LABELS.items():
            if current[key]:
                continue
            for i, line in enumerate(lines[:-1]):
                if _label_match(line, regex, False):
                    candidate = lines[i + 1].strip()
                    if len(candidate) < 70 and not _contains_stop_word(candidate):
                        current[key] = candidate
                        break
        first, pat, mat = current["nombre"], current["apellido1"], current["apellido2"]
    return first, pat, mat


def _valid_yymmdd(yymmdd: str) -> bool:
    if len(yymmdd) != 6 or not yymmdd.isdigit():
        return False
    year_2 = int(yymmdd[:2])
    month, day = int(yymmdd[2:4]), int(yymmdd[4:])
    # The identifier does not always disambiguate the century. Check both
    # possible centuries, but never substitute an unrelated leap year.
    for century in (1900, 2000):
        try:
            date(century + year_2, month, day)
            return True
        except ValueError:
            pass
    return False


def normalize_curp_candidate(raw: str) -> tuple[str, bool]:
    """Correct only characters whose CURP position has a fixed letter/digit type."""
    value = re.sub(r"[^A-Z0-9Ñ]", "", raw.upper())
    if len(value) != 18:
        return value, False
    chars = list(value)
    changed = False
    alpha_positions = set(range(0, 4)) | set(range(10, 16))
    numeric_positions = set(range(4, 10)) | {17}
    for idx in alpha_positions:
        new = chars[idx].translate(_ALPHA_OCR)
        changed |= new != chars[idx]
        chars[idx] = new
    for idx in numeric_positions:
        new = chars[idx].translate(_NUMERIC_OCR)
        changed |= new != chars[idx]
        chars[idx] = new
    return "".join(chars), changed


def curp_check_digit(curp: str) -> str | None:
    curp = curp.upper()
    if len(curp) != 18:
        return None
    try:
        total = sum(_CURP_TABLE.index(ch) * (18 - i) for i, ch in enumerate(curp[:17]))
    except ValueError:
        return None
    return str((10 - total % 10) % 10)


def validate_curp(curp: str) -> tuple[bool, str]:
    if not CURP_RE.fullmatch(curp):
        return False, "la estructura no coincide con una CURP completa"
    if not _valid_yymmdd(curp[4:10]):
        return False, "la fecha interna no parece válida"
    expected = curp_check_digit(curp)
    if expected is None or curp[-1] != expected:
        return False, "el dígito verificador no coincide"
    return True, ""


def normalize_rfc_candidate(raw: str) -> tuple[str, bool]:
    value = re.sub(r"[^A-Z0-9Ñ&]", "", raw.upper())
    if len(value) not in (12, 13):
        return value, False
    prefix_len = len(value) - 9
    chars = list(value)
    changed = False
    for idx in range(prefix_len, prefix_len + 6):
        new = chars[idx].translate(_NUMERIC_OCR)
        changed |= new != chars[idx]
        chars[idx] = new
    return "".join(chars), changed


def validate_rfc_structure(rfc: str) -> tuple[bool, str]:
    if not RFC_RE.fullmatch(rfc):
        return False, "la estructura no coincide con un RFC completo"
    prefix_len = len(rfc) - 9
    if not _valid_yymmdd(rfc[prefix_len:prefix_len + 6]):
        return False, "la fecha interna no parece válida"
    return True, ""


def normalize_nss_candidate(raw: str) -> tuple[str, bool]:
    compact = re.sub(r"[\s\-]", "", raw.upper())
    corrected = compact.translate(_NUMERIC_OCR)
    return corrected, corrected != compact


def nss_check_digit(first_ten: str) -> str | None:
    """Luhn/Mod-10 check used for the 11th NSS digit."""
    if len(first_ten) != 10 or not first_ten.isdigit():
        return None
    total = 0
    for index, char in enumerate(first_ten):
        value = int(char) * (2 if index % 2 else 1)
        total += value - 9 if value > 9 else value
    return str((10 - total % 10) % 10)


def validate_nss(nss: str) -> tuple[bool, str]:
    if len(nss) != 11 or not nss.isdigit():
        return False, "el NSS no contiene 11 dígitos"
    expected = nss_check_digit(nss[:10])
    if expected is None or expected != nss[-1]:
        return False, "el dígito verificador del NSS no coincide"
    return True, ""


def _candidate_score(text: str, start: int, label_regex: str) -> int:
    label_positions = [m.end() for m in re.finditer(label_regex, text, re.I)]
    if not label_positions:
        return 100_000 + start
    scores = []
    for end in label_positions:
        delta = start - end
        if 0 <= delta <= 180:
            scores.append(delta)
        else:
            scores.append(10_000 + abs(delta))
    return min(scores)


def _select(candidates: list[Candidate], text: str, label_regex: str) -> tuple[Candidate | None, int]:
    distinct: dict[str, Candidate] = {}
    for candidate in candidates:
        distinct.setdefault(candidate.value, candidate)
    values = list(distinct.values())
    if not values:
        return None, 0
    values.sort(key=lambda c: (_candidate_score(text, c.start, label_regex), c.start))
    return values[0], len(values)


def _curp_candidates(text: str) -> list[Candidate]:
    out: list[Candidate] = []
    for match in CURP_FUZZY_RE.finditer(text):
        normalized, changed = normalize_curp_candidate(match.group(0))
        if CURP_RE.fullmatch(normalized):
            out.append(Candidate(normalized, changed, match.start()))
    return out


def _rfc_candidates(text: str) -> list[Candidate]:
    out: list[Candidate] = []
    for match in RFC_FUZZY_RE.finditer(text):
        normalized, changed = normalize_rfc_candidate(match.group(0))
        if RFC_RE.fullmatch(normalized):
            out.append(Candidate(normalized, changed, match.start()))
    return out


def _nss_candidates(text: str) -> list[Candidate]:
    out: list[Candidate] = []
    label_re = r"(?:NSS|SEGURIDAD\s+SOCIAL|N[ÚU]MERO\s+DE\s+SEGURO)"
    label_ends = [m.end() for m in re.finditer(label_re, text, re.I)]
    for match in NSS_RE.finditer(text):
        if not label_ends or min(abs(match.start() - end) for end in label_ends) > 180:
            continue
        normalized, changed = normalize_nss_candidate(match.group(0))
        if len(normalized) == 11 and normalized.isdigit():
            out.append(Candidate(normalized, changed, match.start()))
    return out


def _email_candidates(text: str) -> list[Candidate]:
    return [Candidate(m.group(0).lower(), False, m.start()) for m in EMAIL_RE.finditer(text)]


def valid_email_structure(value: str) -> bool:
    """Check syntax only; a plausible address may still be incomplete after OCR."""
    if not EMAIL_RE.fullmatch(value) or len(value) > 254:
        return False
    local, domain = value.rsplit("@", 1)
    labels = domain.split(".")
    return (len(local) <= 64 and not local.startswith(".") and not local.endswith(".")
            and ".." not in local and all(label and not label.startswith("-")
            and not label.endswith("-") for label in labels))


def extract_fields(text: str) -> Extraction:
    truncated = len(text) > MAX_TEXT_CHARS
    source = text[:MAX_TEXT_CHARS]
    upper = normalize_text(source)
    result = Extraction(fields={k: "" for k in ("nombre", "apellido_paterno", "apellido_materno", "curp", "rfc", "nss", "correo")})
    if truncated:
        result.warnings.append(f"Texto interno muy largo: se analizaron solo los primeros {MAX_TEXT_CHARS:,} caracteres.")

    curp, curp_count = _select(_curp_candidates(upper), upper, r"\bCURP\b")
    if curp:
        result.fields["curp"] = curp.value
        valid, reason = validate_curp(curp.value)
        if curp.changed:
            if valid:
                result.review("curp", "corregido por posición; dígito verificador válido")
            else:
                result.review("curp", "se corrigieron caracteres por posición; requiere comprobación")
        if not valid:
            result.review("curp", reason)
        if curp_count > 1:
            result.review("curp", f"se detectaron {curp_count} CURP diferentes; se eligió la más cercana a la etiqueta CURP")

    rfc, rfc_count = _select(_rfc_candidates(upper), upper, r"\bRFC\b")
    if rfc:
        result.fields["rfc"] = rfc.value
        valid, reason = validate_rfc_structure(rfc.value)
        if rfc.changed:
            result.review("rfc", "se corrigieron caracteres típicos de OCR en la fecha")
        if not valid:
            result.review("rfc", reason)
        if rfc_count > 1:
            result.review("rfc", f"se detectaron {rfc_count} RFC diferentes; se eligió el más cercano a la etiqueta RFC")

    nss, nss_count = _select(_nss_candidates(upper), upper, r"(?:NSS|SEGURIDAD\s+SOCIAL|N[ÚU]MERO\s+DE\s+SEGURO)")
    if nss:
        result.fields["nss"] = nss.value
        valid_nss, nss_reason = validate_nss(nss.value)
        if nss.changed:
            result.review("nss", "se corrigieron caracteres típicos de OCR; confirma los 11 dígitos")
        if not valid_nss:
            result.review("nss", nss_reason)
        if nss_count > 1:
            result.review("nss", f"se detectaron {nss_count} NSS diferentes; se eligió el más cercano a su etiqueta")

    email, email_count = _select(_email_candidates(source), source, r"(?:CORREO|E-?MAIL)")
    if email:
        result.fields["correo"] = email.value
        if not valid_email_structure(email.value):
            result.review("correo", "la estructura del correo es dudosa")
        if email_count > 1:
            result.review("correo", f"se detectaron {email_count} correos diferentes; se eligió el más cercano a su etiqueta")
    elif re.search(r"\b(?:CORREO|E-?MAIL)\b", upper):
        result.review("correo", "se menciona un correo, pero no se reconoció una dirección completa")

    name, pat, mat = names_from_text(upper)
    result.fields["nombre"] = name
    result.fields["apellido_paterno"] = pat
    result.fields["apellido_materno"] = mat

    # A 13-character RFC for a person normally shares its first 10 characters with CURP.
    if result.fields["curp"] and len(result.fields["rfc"]) == 13:
        if result.fields["curp"][:10] != result.fields["rfc"][:10]:
            result.review("curp", "CURP y RFC no coinciden en sus primeros 10 caracteres")
            result.review("rfc", "RFC y CURP no coinciden en sus primeros 10 caracteres")

    if "SITUACI" in upper and ("FISCAL" in upper or "RFC" in upper):
        result.kind = "Constancia fiscal (probable)"
    elif "SEGURIDAD SOCIAL" in upper or "NSS" in upper:
        result.kind = "Documento NSS (probable)"
    elif "CURP" in upper:
        result.kind = "Documento CURP (probable)"

    if not (name and (pat or mat)):
        result.warnings.append("Nombre o apellidos incompletos: captura o revisa manualmente. No se infieren apellidos desde la CURP.")
    if not any(result.fields.values()):
        result.warnings.append("No se reconocieron campos; verifica la calidad del documento.")
    result.warnings.append("Los patrones reconocidos no verifican autenticidad, identidad ni vigencia.")
    return result


def portable_base() -> Path:
    return Path(sys.executable).resolve().parent if getattr(sys, "frozen", False) else Path(__file__).resolve().parent


def tesseract_path() -> str:
    """Use only verified absolute paths. Never search CWD or PATH on Windows."""
    candidates: list[Path] = [portable_base() / "ocr" / "tesseract.exe"]
    if os.name == "nt":
        for env_name in ("ProgramFiles", "ProgramFiles(x86)"):
            root = os.environ.get(env_name)
            if root:
                candidates.append(Path(root) / "Tesseract-OCR" / "tesseract.exe")
    else:
        candidates.extend((Path("/usr/bin/tesseract"), Path("/usr/local/bin/tesseract")))
    for candidate in candidates:
        try:
            resolved = candidate.resolve(strict=True)
        except (FileNotFoundError, OSError):
            continue
        if resolved.is_file() and resolved.is_absolute() and resolved.name.lower() in ("tesseract.exe", "tesseract"):
            return str(resolved)
    raise OCRUnavailableError("OCR no instalado: falta ocr\\tesseract.exe junto al programa.")


def _check_control(cancel_event=None, deadline: float | None = None) -> None:
    if cancel_event is not None and cancel_event.is_set():
        raise ProcessingCancelled("Procesamiento cancelado.")
    if deadline is not None and time.monotonic() >= deadline:
        raise OCRTimeoutError("El documento superó el tiempo máximo de procesamiento.")


def _run_tesseract_tsv(png_bytes: bytes, psm: int, cancel_event=None, deadline: float | None = None) -> tuple[str, list[OCRWord]]:
    _check_control(cancel_event, deadline)
    kwargs = {}
    if os.name == "nt":
        kwargs["creationflags"] = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    command = [tesseract_path(), "stdin", "stdout", "-l", "spa+eng", "--psm", str(psm)]
    bundled_data = portable_base() / "ocr" / "tessdata"
    if bundled_data.is_dir():
        command.extend(["--tessdata-dir", str(bundled_data.resolve())])
    command.append("tsv")

    try:
        proc = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, **kwargs)
    except OSError as exc:
        raise OCRUnavailableError("OCR no instalado o no ejecutable.") from exc

    call_deadline = time.monotonic() + OCR_CALL_TIMEOUT
    if deadline is not None:
        call_deadline = min(call_deadline, deadline)
    first_communicate = True
    try:
        while True:
            if cancel_event is not None and cancel_event.is_set():
                proc.kill()
                proc.communicate()
                raise ProcessingCancelled("Procesamiento cancelado.")
            remaining = call_deadline - time.monotonic()
            if remaining <= 0:
                proc.kill()
                proc.communicate()
                raise OCRTimeoutError("El OCR tardó demasiado y fue detenido.")
            try:
                stdout, stderr_bytes = proc.communicate(
                    input=png_bytes if first_communicate else None,
                    timeout=min(0.25, remaining),
                )
                break
            except subprocess.TimeoutExpired:
                first_communicate = False
                continue
    except Exception:
        if proc.poll() is None:
            proc.kill()
            proc.communicate()
        raise

    stderr = stderr_bytes.decode("utf-8", "replace").lower()
    if "failed loading language" in stderr or "error opening data file" in stderr:
        raise OCRLanguageError("Faltan los idiomas de OCR español/inglés en la carpeta tessdata.")
    if proc.returncode:
        raise OCRExecutionError("El motor OCR no pudo leer esta imagen.")

    decoded = stdout.decode("utf-8", "replace")
    reader = csv.DictReader(io.StringIO(decoded), delimiter="\t")
    if not {"text", "conf", "height"} <= set(reader.fieldnames or []):
        raise OCRExecutionError("El motor OCR no entregó datos TSV; revisa tessdata/configs/tsv.")
    lines: dict[tuple[str, str, str, str], list[str]] = {}
    words: list[OCRWord] = []
    for row in reader:
        token = (row.get("text") or "").strip()
        if not token:
            continue
        try:
            conf = float(row.get("conf", "-1"))
            height = int(row.get("height", "0"))
        except ValueError:
            conf, height = -1.0, 0
        key = (row.get("page_num", ""), row.get("block_num", ""), row.get("par_num", ""), row.get("line_num", ""))
        lines.setdefault(key, []).append(token)
        if conf >= 0:
            words.append(OCRWord(token, conf, height))
    text = "\n".join(" ".join(parts) for parts in lines.values())
    return text, words


def _field_score(text: str) -> int:
    extraction = extract_fields(text)
    return sum(1 for value in extraction.fields.values() if value) - len(extraction.review_fields)


def _digital_page_is_sufficient(text: str) -> bool:
    return len(re.sub(r"\W", "", text)) >= 40 and _field_score(text) > 0


def _pdf_render_scale(width: float, height: float) -> tuple[float, bool]:
    """Limit PDF rasterization before allocating its bitmap."""
    if not all(math.isfinite(value) and value > 0 for value in (width, height)):
        raise ValueError("El PDF contiene una página con dimensiones no válidas.")
    area = width * height
    if not math.isfinite(area):
        raise ValueError("El PDF contiene una página con dimensiones extremas.")
    standard_scale = 300 / 72
    # Leave room for PDFium's rounding of each rendered dimension.
    safe_scale = math.sqrt((OCR_WORK_PIXELS - 100_000) / area)
    scale = min(standard_scale, safe_scale, 10_000 / width, 10_000 / height)
    if min(width, height) * scale < 1:
        raise ValueError("El PDF contiene una página con dimensiones demasiado extremas.")
    return scale, scale < standard_scale


def _mark_low_confidence_identifiers(text: str, words: list[OCRWord], result: OCRResult) -> bool:
    fields = extract_fields(text).fields
    tokens = [(re.sub(r"[^A-Z0-9Ñ]", "", word.text.upper()), word.confidence) for word in words]
    tokens = [(token, confidence) for token, confidence in tokens if token]
    low_confidence = False
    for field_name in ("nombre", "apellido_paterno", "apellido_materno", "curp", "rfc", "nss", "correo"):
        value = re.sub(r"[^A-Z0-9Ñ]", "", fields.get(field_name, "").upper())
        if not value:
            continue
        matching = []
        for start in range(len(tokens)):
            joined = ""
            confidence = 100.0
            for token, word_confidence in tokens[start:start + 8]:
                joined += token
                confidence = min(confidence, word_confidence)
                if joined == value:
                    matching.append(confidence)
                    break
                if len(joined) >= len(value) or not value.startswith(joined):
                    break
        if matching and min(matching) < OCR_LOW_CONFIDENCE:
            result.review_fields.add(field_name)
            result.warnings.append(f"{field_name.upper()}: REVISAR — confianza OCR baja ({min(matching):.0f}%).")
            low_confidence = True
    return low_confidence


def _mark_all_ocr_fields(text: str, result: OCRResult, reason: str) -> None:
    found = extract_fields(text).fields
    for field_name, value in found.items():
        if value:
            result.review_fields.add(field_name)
    if any(found.values()):
        result.warnings.append(f"Campos leídos por OCR: REVISAR — {reason}.")


def _contrast_ratio(gray) -> float:
    """Estimate text/background contrast from a small grayscale sample."""
    sample = gray.copy()
    sample.thumbnail((600, 600))
    histogram = sample.histogram()
    total = sum(histogram)
    if not total:
        return 1.0

    def percentile(fraction: float) -> int:
        target = total * fraction
        count = 0
        for shade, amount in enumerate(histogram):
            count += amount
            if count >= target:
                return shade
        return 255

    dark, light = percentile(0.005), percentile(0.95)
    if light - dark < 5:
        return float("inf")  # blank or nearly uniform: no text contrast to assess

    def luminance(shade: int) -> float:
        channel = shade / 255
        return channel / 12.92 if channel <= 0.04045 else ((channel + 0.055) / 1.055) ** 2.4

    return (luminance(light) + 0.05) / (luminance(dark) + 0.05)


def _crop_dark_background(gray):
    w, h = gray.size
    if w < 20 or h < 20:
        return gray
    edge = max(2, min(w, h) // 100)
    samples = [
        gray.crop((0, 0, w, edge)), gray.crop((0, h - edge, w, h)),
        gray.crop((0, 0, edge, h)), gray.crop((w - edge, 0, w, h)),
    ]
    values = []
    for sample in samples:
        sample.thumbnail((200, 200))
        if hasattr(sample, "get_flattened_data"):
            values.extend(sample.get_flattened_data())
        else:
            values.extend(sample.getdata())
    if not values or statistics.median(values) >= 90:
        return gray
    mask = gray.point(lambda p: 255 if p >= 125 else 0, mode="1")
    bbox = mask.getbbox()
    if not bbox:
        return gray
    left, top, right, bottom = bbox
    if (right - left) * (bottom - top) < (w * h * 0.30):
        return gray
    pad = max(8, min(w, h) // 100)
    return gray.crop((max(0, left - pad), max(0, top - pad), min(w, right + pad), min(h, bottom + pad)))


def _prepare_image(img, requested_scale: float = 1.0):
    from PIL import Image, ImageOps
    img = ImageOps.exif_transpose(img)
    width, height = img.size
    if width <= 0 or height <= 0 or width * height > MAX_IMAGE_PIXELS:
        raise ValueError("Imagen demasiado grande o con dimensiones no válidas.")
    gray = ImageOps.grayscale(img)
    gray = _crop_dark_background(gray)
    contrast = _contrast_ratio(gray)
    gray = ImageOps.autocontrast(gray)
    original_w, original_h = gray.size
    min_side = max(1, min(original_w, original_h))
    scale = max(requested_scale, min(3.0, 1200.0 / min_side) if min_side < 1200 else 1.0)
    pixel_cap_scale = (OCR_WORK_PIXELS / max(1, original_w * original_h)) ** 0.5
    scale = min(scale, 3.0, max(1.0, pixel_cap_scale))
    if scale > 1.05:
        gray = gray.resize((int(original_w * scale), int(original_h * scale)), Image.Resampling.LANCZOS)
    gray = ImageOps.expand(gray, border=12, fill=255)
    return gray, scale, (original_w, original_h), contrast


def _ocr_single_pil(img, cancel_event=None, deadline: float | None = None) -> OCRResult:
    _check_control(cancel_event, deadline)
    prepared, scale, original_size, contrast = _prepare_image(img)
    blob = io.BytesIO()
    prepared.save(blob, format="PNG")
    png = blob.getvalue()

    text3, words3 = _run_tesseract_tsv(png, 3, cancel_event=cancel_event, deadline=deadline)
    best_text, best_words, best_psm = text3, words3, 3
    if _field_score(text3) < 4:
        text6, words6 = _run_tesseract_tsv(png, 6, cancel_event=cancel_event, deadline=deadline)
        if _field_score(text6) > _field_score(text3):
            best_text, best_words, best_psm = text6, words6, 6

    original_heights = [word.height / max(scale, 0.01) for word in best_words
                        if word.height > 0 and len(word.text) >= 2]
    if original_heights and statistics.median(original_heights) < LOW_TEXT_HEIGHT_PX:
        target_scale = min(3.0, 20.0 / max(statistics.median(original_heights), 1.0))
        if target_scale > scale * 1.1:
            larger, new_scale, _, _ = _prepare_image(img, target_scale)
            if new_scale > scale * 1.1:
                enlarged = io.BytesIO()
                larger.save(enlarged, format="PNG")
                enlarged_text, enlarged_words = _run_tesseract_tsv(
                    enlarged.getvalue(), best_psm, cancel_event=cancel_event, deadline=deadline)
                if _field_score(enlarged_text) >= _field_score(best_text):
                    best_text, best_words = enlarged_text, enlarged_words
                    scale = new_scale

    result = OCRResult(best_text)
    if best_psm == 6:
        result.warnings.append("OCR realizó un segundo intento de lectura para mejorar la extracción.")
    if original_heights and statistics.median(original_heights) < LOW_TEXT_HEIGHT_PX:
        result.warnings.append("Imagen de baja resolución: el texto original parece menor a 15 px. Revisa cuidadosamente los datos.")
        _mark_all_ocr_fields(best_text, result, "imagen de baja resolución")
    elif min(original_size) < 650 and not original_heights:
        result.warnings.append("Imagen de baja resolución: no fue posible estimar bien el tamaño del texto.")
        _mark_all_ocr_fields(best_text, result, "resolución incierta")
    if contrast < 2.5:
        result.warnings.append("Imagen de bajo contraste: revisa todos los datos leídos por OCR.")
        _mark_all_ocr_fields(best_text, result, "bajo contraste")
    if _mark_low_confidence_identifiers(best_text, best_words, result):
        _mark_all_ocr_fields(best_text, result, "alguna palabra tiene confianza OCR baja")
    if extract_fields(best_text).fields["correo"]:
        result.review_fields.add("correo")
        result.warnings.append("CORREO: REVISAR — OCR no permite descartar un prefijo perdido.")
    return result


def ocr_image_bytes(data: bytes, cancel_event=None, deadline: float | None = None, progress: Callable[[str], None] | None = None) -> OCRResult:
    from PIL import Image, ImageSequence, UnidentifiedImageError
    old_pixel_limit = Image.MAX_IMAGE_PIXELS
    Image.MAX_IMAGE_PIXELS = MAX_IMAGE_PIXELS
    allowed = {"JPEG", "PNG", "TIFF", "BMP"}
    try:
        with pywarnings.catch_warnings():
            pywarnings.simplefilter("error", Image.DecompressionBombWarning)
            with Image.open(io.BytesIO(data)) as img:
                if img.format not in allowed:
                    raise ValueError("Formato interno de imagen no permitido. Usa JPEG, PNG, TIFF o BMP.")
                width, height = img.size
                if width <= 0 or height <= 0 or width * height > MAX_IMAGE_PIXELS:
                    raise ValueError("Imagen demasiado grande o con dimensiones no válidas.")
                frame_count = getattr(img, "n_frames", 1)
                texts: list[str] = []
                out = OCRResult("")
                for index, frame in enumerate(ImageSequence.Iterator(img)):
                    _check_control(cancel_event, deadline)
                    if index >= MAX_PAGES:
                        out.warnings.append(f"TIFF con más de {MAX_PAGES} páginas: se ignoraron las restantes.")
                        break
                    if progress:
                        progress(f"Procesando imagen {index + 1} de {min(frame_count, MAX_PAGES)}...")
                    frame_copy = frame.copy()
                    try:
                        single = _ocr_single_pil(frame_copy, cancel_event=cancel_event, deadline=deadline)
                    finally:
                        frame_copy.close()
                    texts.append(single.text)
                    out.warnings.extend(single.warnings)
                    out.review_fields.update(single.review_fields)
                if frame_count > 1:
                    out.warnings.append(f"OCR aplicado a {min(frame_count, MAX_PAGES)} página(s) TIFF.")
                out.text = "\n".join(texts)
                out.pages = len(texts)
                return out
    except Image.DecompressionBombWarning as exc:
        raise ValueError("Imagen rechazada por tamaño de seguridad.") from exc
    except Image.DecompressionBombError as exc:
        raise ValueError("Imagen rechazada por tamaño de seguridad.") from exc
    except UnidentifiedImageError as exc:
        raise ValueError("El archivo no contiene una imagen compatible.") from exc
    finally:
        Image.MAX_IMAGE_PIXELS = old_pixel_limit


def read_document(path: str, progress: Callable[[str], None] | None = None, cancel_event=None) -> tuple[str, list[str], int, set[str]]:
    deadline = time.monotonic() + DOCUMENT_TIMEOUT
    _check_control(cancel_event, deadline)
    file = Path(path)
    try:
        if not file.is_file():
            raise ValueError("No se encontró el archivo seleccionado.")
        if file.stat().st_size > MAX_BYTES:
            raise ValueError("Archivo mayor al límite de 20 MB.")
    except OSError as exc:
        raise ValueError("No se pudo acceder al archivo seleccionado.") from exc

    ext = file.suffix.lower()
    warnings: list[str] = []
    review_fields: set[str] = set()

    if ext in (".png", ".jpg", ".jpeg", ".tif", ".tiff", ".bmp"):
        try:
            data = file.read_bytes()
        except OSError as exc:
            raise ValueError("No se pudo leer la imagen seleccionada.") from exc
        ocr = ocr_image_bytes(data, cancel_event=cancel_event, deadline=deadline, progress=progress)
        return ocr.text, ocr.warnings, ocr.pages, ocr.review_fields
    if ext != ".pdf":
        raise ValueError("Solo se permiten PDF y formatos de imagen admitidos.")

    from pypdf import PdfReader
    try:
        reader = PdfReader(path, strict=False)
    except Exception as exc:
        raise ValueError("No se pudo leer el PDF seleccionado.") from exc
    if reader.is_encrypted:
        raise ValueError("PDF protegido: no se procesan documentos con contraseña.")
    if len(reader.pages) > MAX_PAGES:
        raise ValueError("PDF con más de 12 páginas: procesa un documento más pequeño.")

    total_pages = len(reader.pages)
    page_texts: list[str] = [""] * total_pages
    scan_pages: list[int] = []
    for i, page in enumerate(reader.pages):
        _check_control(cancel_event, deadline)
        if progress:
            progress(f"Revisando página {i + 1} de {total_pages}...")
        try:
            digital = page.extract_text() or ""
        except Exception:
            digital = ""
        page_texts[i] = digital
        if _digital_page_is_sufficient(digital):
            continue
        else:
            scan_pages.append(i)

    if scan_pages:
        ocr_pages = 0
        try:
            import pypdfium2 as pdfium
            pdf = pdfium.PdfDocument(path)
        except Exception as exc:
            raise ValueError("No se pudo preparar el PDF para OCR.") from exc
        try:
            for i in scan_pages:
                _check_control(cancel_event, deadline)
                if progress:
                    progress(f"OCR página {i + 1} de {total_pages}...")
                page = pdf[i]
                bitmap = None
                image = None
                try:
                    scale, reduced = _pdf_render_scale(page.get_width(), page.get_height())
                    bitmap = page.render(scale=scale)
                    image = bitmap.to_pil()
                    single = _ocr_single_pil(image, cancel_event=cancel_event, deadline=deadline)
                    if reduced:
                        single.warnings.append(
                            f"Página {i + 1}: resolución PDF reducida a aproximadamente {scale * 72:.0f} DPI para limitar memoria.")
                        _mark_all_ocr_fields(single.text, single, "resolución PDF reducida")
                    page_texts[i] = single.text
                    warnings.extend(single.warnings)
                    review_fields.update(single.review_fields)
                    ocr_pages += 1
                except (OCRUnavailableError, OCRLanguageError, OCRExecutionError):
                    if not page_texts[i].strip():
                        raise
                    warnings.append(f"Página {i + 1}: OCR no disponible; se conserva el texto digital para revisión.")
                    review_fields.update(key for key, value in extract_fields(page_texts[i]).fields.items() if value)
                except (OCRTimeoutError, ProcessingCancelled):
                    raise
                except ValueError:
                    raise
                except Exception as exc:
                    raise ValueError("No se pudo procesar una página del PDF.") from exc
                finally:
                    if image is not None:
                        image.close()
                    if bitmap is not None:
                        bitmap.close()
                    page.close()
        finally:
            pdf.close()
        if ocr_pages:
            warnings.append(f"OCR aplicado a {ocr_pages} página(s). Revisa los avisos de resolución por página.")

    _check_control(cancel_event, deadline)
    return "\n".join(page_texts), warnings, total_pages, review_fields
