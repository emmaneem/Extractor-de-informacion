"""Tests with invented data only. No real personal information is used."""
import io
import unittest
from unittest import mock
from pathlib import Path

import extractor
from extractor import OCRResult, OCRWord, extract_fields, ocr_image_bytes, validate_curp


class ExtractionTests(unittest.TestCase):
    def test_fields_from_labeled_mock(self):
        text = '''CONSTANCIA DE SITUACION FISCAL
NOMBRE: MARIA ELENA
PRIMER APELLIDO: GARCIA
SEGUNDO APELLIDO: LOPEZ
CURP: GALM990315MJCRPR08
RFC: GALM990315A12
NUMERO DE SEGURIDAD SOCIAL: 12345678901
Correo: Maria.Example@correo.com'''
        result = extract_fields(text)
        fields = result.fields
        self.assertEqual(fields['nombre'], 'MARIA ELENA')
        self.assertEqual(fields['apellido_paterno'], 'GARCIA')
        self.assertEqual(fields['apellido_materno'], 'LOPEZ')
        self.assertEqual(fields['curp'], 'GALM990315MJCRPR08')
        self.assertIn('curp', result.review_fields)  # intentionally invalid verifier
        self.assertEqual(fields['rfc'], 'GALM990315A12')
        self.assertEqual(fields['nss'], '12345678901')
        self.assertEqual(fields['correo'], 'maria.example@correo.com')

    def test_unknown_returns_blank(self):
        self.assertFalse(any(extract_fields('TEXTO SIN DATOS').fields.values()))

    def test_curp_numeric_ocr_confusions_are_positionally_corrected_and_reviewed(self):
        result = extract_fields('CURP: GACO9O0315MJCRPR08')
        self.assertEqual(result.fields['curp'], 'GACO900315MJCRPR08')
        self.assertIn('curp', result.review_fields)

    def test_curp_o_in_alphanumeric_position_is_not_silently_changed(self):
        result = extract_fields('CURP: GALM990315MJCRPRO8')
        self.assertEqual(result.fields['curp'], 'GALM990315MJCRPRO8')
        self.assertIn('curp', result.review_fields)
        self.assertTrue(any('dígito verificador' in w for w in result.warnings))

    def test_curp_check_digit_accepts_consistent_synthetic_value(self):
        ok, reason = validate_curp('GALM990315MJCRPR06')
        self.assertTrue(ok, reason)

    def test_rfc_date_ocr_confusion_is_corrected_and_reviewed(self):
        result = extract_fields('RFC: GALA99O315A12')
        self.assertEqual(result.fields['rfc'], 'GALA990315A12')
        self.assertIn('rfc', result.review_fields)

    def test_nss_ocr_confusion_is_corrected_and_reviewed(self):
        result = extract_fields('NUMERO DE SEGURIDAD SOCIAL: 12345O789O1')
        self.assertEqual(result.fields['nss'], '12345078901')
        self.assertIn('nss', result.review_fields)

    def test_leading_typographic_quote_before_label(self):
        result = extract_fields('NOMBRE: MARIA\nPRIMER APELLIDO: GARCIA\n‘SEGUNDO APELLIDO: RUIZ')
        self.assertEqual(result.fields['apellido_materno'], 'RUIZ')

    def test_ocr_error_inside_apellido_label(self):
        result = extract_fields('NOMBRE: MARIA\nPRIMER APELL1DO: GARCIA\nSEGUNDO APELL1DO: RUIZ')
        self.assertEqual(result.fields['apellido_paterno'], 'GARCIA')
        self.assertEqual(result.fields['apellido_materno'], 'RUIZ')

    def test_stop_words_use_whole_words_clavel(self):
        result = extract_fields('NOMBRE: JUAN CLAVEL\nPRIMER APELLIDO: RUIZ')
        self.assertEqual(result.fields['nombre'], 'JUAN CLAVEL')

    def test_stop_words_use_whole_words_johnsson(self):
        result = extract_fields('NOMBRE: ANA JOHNSSON\nPRIMER APELLIDO: RUIZ')
        self.assertEqual(result.fields['nombre'], 'ANA JOHNSSON')

    def test_multiple_curp_warns_and_prefers_nearest_label(self):
        text = 'REFERENCIA: GALM990315MJCRPR06\nOTROS DATOS\nCURP: GACO900315MJCRPR08'
        result = extract_fields(text)
        self.assertEqual(result.fields['curp'], 'GACO900315MJCRPR08')
        self.assertIn('curp', result.review_fields)
        self.assertTrue(any('2 CURP diferentes' in warning for warning in result.warnings))

    def test_multiple_email_warns_and_prefers_labeled_one(self):
        text = 'Contacto alterno: otro@ejemplo.com\nCORREO: principal@ejemplo.com'
        result = extract_fields(text)
        self.assertEqual(result.fields['correo'], 'principal@ejemplo.com')
        self.assertIn('correo', result.review_fields)


class OCRSafetyTests(unittest.TestCase):
    def test_disallowed_internal_image_format_is_rejected_before_ocr(self):
        from PIL import Image
        buf = io.BytesIO()
        Image.new('RGB', (20, 20), 'white').save(buf, format='GIF')
        with self.assertRaisesRegex(ValueError, 'Formato interno'):
            ocr_image_bytes(buf.getvalue())

    def test_pixel_limit_rejects_oversized_image(self):
        from PIL import Image
        buf = io.BytesIO()
        Image.new('RGB', (100, 100), 'white').save(buf, format='PNG')
        with mock.patch.object(extractor, 'MAX_IMAGE_PIXELS', 5_000):
            with self.assertRaisesRegex(ValueError, 'tamaño'):
                ocr_image_bytes(buf.getvalue())

    def test_multipage_tiff_processes_up_to_twelve_frames_and_warns(self):
        from PIL import Image
        frames = [Image.new('RGB', (30, 30), 'white') for _ in range(13)]
        buf = io.BytesIO()
        frames[0].save(buf, format='TIFF', save_all=True, append_images=frames[1:])
        fake = OCRResult('TEXTO')
        with mock.patch.object(extractor, '_ocr_single_pil', return_value=fake) as mocked:
            out = ocr_image_bytes(buf.getvalue())
        self.assertEqual(mocked.call_count, 12)
        self.assertIn('más de 12 páginas', ' '.join(out.warnings))

    def test_low_resolution_text_produces_warning(self):
        from PIL import Image
        img = Image.new('RGB', (1776, 557), 'white')
        # _prepare_image scales this roughly x2.15. A returned word height of 15px
        # therefore represents about 7px in the original image.
        fake_text = 'CURP GALM990315MJCRPR08\nRFC GALM990315A12'
        fake_words = [OCRWord('CURP', 95, 15), OCRWord('GALM990315MJCRPR08', 95, 15)]
        with mock.patch.object(extractor, '_run_tesseract_tsv', return_value=(fake_text, fake_words)):
            out = extractor._ocr_single_pil(img)
        self.assertTrue(any('baja resolución' in warning for warning in out.warnings))

    def test_low_ocr_confidence_marks_identifier_for_review(self):
        result = OCRResult('CURP: GALM990315MJCRPR08')
        words = [OCRWord('GALM990315MJCRPR08', 42, 24)]
        extractor._mark_low_confidence_identifiers(result.text, words, result)
        self.assertIn('curp', result.review_fields)
        self.assertTrue(any('confianza OCR baja' in warning for warning in result.warnings))

    def test_second_psm_attempt_is_used_when_it_finds_more_fields(self):
        from PIL import Image
        img = Image.new('RGB', (1200, 1200), 'white')
        weak = ('TEXTO ILEGIBLE', [OCRWord('TEXTO', 90, 22)])
        better_text = 'NOMBRE: MARIA\nPRIMER APELLIDO: GARCIA\nCURP: GALM990315MJCRPR08\nRFC: GALM990315A12'
        better = (better_text, [OCRWord('GALM990315MJCRPR08', 95, 22)])
        with mock.patch.object(extractor, '_run_tesseract_tsv', side_effect=[weak, better]):
            out = extractor._ocr_single_pil(img)
        self.assertIn('CURP:', out.text)
        self.assertTrue(any('segundo intento' in warning for warning in out.warnings))


class ProcessingControlTests(unittest.TestCase):
    def test_long_digital_page_without_recognizable_fields_is_sent_to_ocr(self):
        text = ('ESTE ES TEXTO DIGITAL SIN CAMPOS RECONOCIBLES. ' * 8)
        self.assertFalse(extractor._digital_page_is_sufficient(text))

    def test_digital_page_with_recognizable_fields_can_skip_ocr(self):
        text = ('CONSTANCIA DE SITUACION FISCAL ' * 3) + 'RFC: GALA990315A12'
        self.assertTrue(extractor._digital_page_is_sufficient(text))

    def test_cancel_event_stops_processing(self):
        import threading
        event = threading.Event()
        event.set()
        with self.assertRaises(extractor.ProcessingCancelled):
            extractor._check_control(event, None)

    def test_tesseract_path_is_absolute_and_not_a_bare_command(self):
        from pathlib import Path
        path = extractor.tesseract_path()
        self.assertTrue(Path(path).is_absolute())
        self.assertNotEqual(path.lower(), 'tesseract')


class CrossValidationTests(unittest.TestCase):
    def test_empty_text_is_safe(self):
        result = extract_fields('')
        self.assertFalse(any(result.fields.values()))

    def test_curp_rfc_mismatch_marks_both_for_review(self):
        text = 'CURP: GALM990315MJCRPR06\nRFC: GALA990315A12'
        result = extract_fields(text)
        self.assertIn('curp', result.review_fields)
        self.assertIn('rfc', result.review_fields)
        self.assertTrue(any('no coinciden' in warning for warning in result.warnings))

    def test_curp_rfc_matching_prefix_does_not_add_mismatch_warning(self):
        text = 'CURP: GALM990315MJCRPR06\nRFC: GALM990315A12'
        result = extract_fields(text)
        self.assertFalse(any('CURP y RFC no coinciden' in warning for warning in result.warnings))

    def test_nss_luhn_verifier(self):
        self.assertEqual(extractor.nss_check_digit('7992739871'), '3')
        ok, _ = extractor.validate_nss('79927398713')
        self.assertTrue(ok)

    def test_bad_nss_verifier_is_marked_review(self):
        result = extract_fields('NUMERO DE SEGURIDAD SOCIAL: 79927398714')
        self.assertEqual(result.fields['nss'], '79927398714')
        self.assertIn('nss', result.review_fields)
        self.assertTrue(any('dígito verificador del NSS' in warning for warning in result.warnings))

    def test_regex_input_is_bounded(self):
        huge = ('X' * (extractor.MAX_TEXT_CHARS + 5000)) + '\nRFC: GALA990315A12'
        result = extract_fields(huge)
        self.assertEqual(result.fields['rfc'], '')
        self.assertTrue(any('Texto interno muy largo' in warning for warning in result.warnings))


class OfflineArchitectureTests(unittest.TestCase):
    def test_application_sources_do_not_import_network_clients(self):
        from pathlib import Path
        combined = (Path('extractor.py').read_text(encoding='utf-8') + Path('app.py').read_text(encoding='utf-8')).lower()
        for forbidden in ('import requests', 'import urllib', 'import socket', 'import http.client'):
            self.assertNotIn(forbidden, combined)


class RoundTwoTests(unittest.TestCase):
    fixtures = Path(__file__).resolve().parent / 'tests' / 'fixtures' / 'ronda2'

    def test_tiny_image_marks_every_ocr_field_for_review(self):
        raw, warnings, pages, review = extractor.read_document(
            str(self.fixtures / '06_captura_texto_diminuto_fondo_gris.png'))
        fields = extract_fields(raw).fields
        self.assertEqual(pages, 1)
        self.assertTrue(any('baja resolución' in warning for warning in warnings))
        self.assertTrue({key for key, value in fields.items() if value} <= review)

    def test_tiff_reports_actual_page_count(self):
        with mock.patch.object(extractor, '_ocr_single_pil', return_value=OCRResult('NOMBRE: LUCIA')):
            _, _, pages, _ = extractor.read_document(str(self.fixtures / '11_tiff_3_paginas.tif'))
        self.assertEqual(pages, 3)

    def test_no_ocr_keeps_available_digital_text(self):
        with mock.patch.object(extractor, '_ocr_single_pil', side_effect=extractor.OCRUnavailableError('missing')):
            raw, warnings, pages, _ = extractor.read_document(str(self.fixtures / '15_sin_datos.pdf'))
        self.assertEqual(pages, 1)
        self.assertTrue(raw.strip())
        self.assertTrue(any('se conserva el texto digital' in warning for warning in warnings))
        self.assertFalse(any('OCR aplicado' in warning for warning in warnings))

    def test_low_contrast_marks_fields_for_review(self):
        from PIL import Image, ImageDraw
        image = Image.new('RGB', (600, 200), 'white')
        draw = ImageDraw.Draw(image)
        for x in range(30, 570, 20):
            draw.rectangle((x, 40, x + 8, 75), fill=(180, 180, 180))
        text = 'NOMBRE: LUCIA\nPRIMER APELLIDO: ROMERO\nCORREO: lucia@ejemplo.com'
        words = [OCRWord('LUCIA', 95, 30), OCRWord('ROMERO', 95, 30), OCRWord('lucia@ejemplo.com', 95, 30)]
        with mock.patch.object(extractor, '_run_tesseract_tsv', return_value=(text, words)):
            result = extractor._ocr_single_pil(image)
        self.assertTrue(any('bajo contraste' in warning for warning in result.warnings))
        self.assertTrue({'nombre', 'apellido_paterno', 'correo'} <= result.review_fields)

    def test_real_low_contrast_fixture_warns_and_reviews_extracted_fields(self):
        raw, warnings, _, review = extractor.read_document(str(
            Path(__file__).resolve().parent / 'tests' / 'fixtures' / 'generated' / 'contraste_bajo_ficticio.png'))
        found = {key for key, value in extract_fields(raw).fields.items() if value}
        self.assertTrue(found)
        self.assertTrue(any('bajo contraste' in warning for warning in warnings))
        self.assertTrue(found <= review)

    def test_blank_image_does_not_claim_low_contrast(self):
        from PIL import Image
        self.assertEqual(extractor._contrast_ratio(Image.new('L', (100, 100), 'white')), float('inf'))

    def test_low_confidence_name_and_email_are_reviewed(self):
        text = 'NOMBRE: LUCIA\nCORREO: lucia@ejemplo.com'
        result = OCRResult(text)
        words = [OCRWord('LUCIA', 42, 25), OCRWord('lucia@ejemplo.com', 51, 25)]
        self.assertTrue(extractor._mark_low_confidence_identifiers(text, words, result))
        self.assertTrue({'nombre', 'correo'} <= result.review_fields)

    def test_missing_ocr_language_is_detected_even_with_success_exit_code(self):
        process = mock.Mock()
        process.returncode = 0
        process.communicate.return_value = (b'level\tconf\theight\ttext\n', b"Failed loading language 'spa'")
        with mock.patch.object(extractor, 'tesseract_path', return_value='/fake/tesseract'), \
             mock.patch.object(extractor.subprocess, 'Popen', return_value=process):
            with self.assertRaises(extractor.OCRLanguageError):
                extractor._run_tesseract_tsv(b'PNG', 3)

    def test_missing_tsv_configuration_is_not_silent(self):
        process = mock.Mock()
        process.returncode = 0
        process.communicate.return_value = (b'plain text instead of TSV', b'')
        with mock.patch.object(extractor, 'tesseract_path', return_value='/fake/tesseract'), \
             mock.patch.object(extractor.subprocess, 'Popen', return_value=process):
            with self.assertRaisesRegex(extractor.OCRExecutionError, 'TSV'):
                extractor._run_tesseract_tsv(b'PNG', 3)

    def test_ocr_email_stays_under_review_even_when_plausible(self):
        from PIL import Image
        text = 'CORREO: prueba@correo.com'
        words = [OCRWord('prueba@correo.com', 99, 25)]
        with mock.patch.object(extractor, '_run_tesseract_tsv', return_value=(text, words)):
            result = extractor._ocr_single_pil(Image.new('RGB', (1200, 1200), 'white'))
        self.assertIn('correo', result.review_fields)

    def test_invalid_email_label_is_marked(self):
        result = extract_fields('CORREO: lucia@dominio')
        self.assertIn('correo', result.review_fields)
        self.assertFalse(result.fields['correo'])

    def test_curp_corrected_with_valid_verifier_has_specific_notice(self):
        result = extract_fields('CURP: GALM99O315MJCRPR06')
        self.assertIn('curp', result.review_fields)
        self.assertTrue(any('dígito verificador válido' in warning for warning in result.warnings))

    def test_impossible_birth_date_keeps_identifiers_but_marks_review(self):
        base = 'GALA010229MJCRPR0'  # 29 February 2001 did not exist.
        curp = base + extractor.curp_check_digit(base + '0')
        rfc = 'GALA010229A12'
        result = extract_fields(f'CURP: {curp}\nRFC: {rfc}')
        self.assertEqual(result.fields['curp'], curp)
        self.assertEqual(result.fields['rfc'], rfc)
        self.assertTrue({'curp', 'rfc'} <= result.review_fields)
        self.assertTrue(any('fecha interna' in warning for warning in result.warnings))

    def test_real_leap_day_remains_valid(self):
        self.assertTrue(extractor._valid_yymmdd('000229'))
        self.assertTrue(extractor._valid_yymmdd('040229'))
        self.assertFalse(extractor._valid_yymmdd('010229'))
        self.assertFalse(extractor._valid_yymmdd('990431'))

    def test_result_notice_redacts_values_and_path_is_selectable_when_focused(self):
        import app
        result = extractor.Extraction(fields={'correo': 'lucia@ejemplo.com'}, warnings=[
            'CORREO: REVISAR — lucia@ejemplo.com requiere revisión.'], kind='Documento CURP', pages=1)
        notice = app.result_notice(result)
        self.assertNotIn('lucia@ejemplo.com', notice)
        path = 'C:\\Documentos\\' + ('carpeta\\' * 20) + 'prueba.pdf'
        self.assertIn('…', app.shorten_middle(path))
        self.assertTrue(app.shorten_middle(path).endswith('prueba.pdf'))

    def test_copy_value_does_not_replace_persistent_notices(self):
        import app
        class Variable:
            def __init__(self, value=''):
                self.value = value
            def get(self):
                return self.value
            def set(self, value):
                self.value = value
        class FakeWindow:
            values = {'curp': Variable('GALM990315MJCRPR06')}
            review_labels = {'curp': Variable('REVISAR')}
            upper = Variable(True)
            status = Variable('')
            notice = Variable('Aviso persistente')
            copied = ''
            def _copy_text(self, value):
                self.copied = value
        fake = FakeWindow()
        app.DocumentApp.copy_value(fake, 'curp')
        self.assertEqual(fake.copied, fake.values['curp'].get())
        self.assertEqual(fake.notice.get(), 'Aviso persistente')

    def test_notice_selection_uses_protected_copy_handler(self):
        import app
        class Variable:
            value = ''
            def set(self, value):
                self.value = value
        class Notice:
            def get(self, first, last):
                assert (first, last) == ('sel.first', 'sel.last')
                return 'Imagen de baja resolución: REVISAR.'
        class FakeWindow:
            notice = Notice()
            status = Variable()
            copied = ''
            def _copy_text(self, value):
                self.copied = value
        fake = FakeWindow()
        event = type('Event', (), {'widget': fake.notice})()
        self.assertEqual(app.DocumentApp._copy_selection(fake, event), 'break')
        self.assertEqual(fake.copied, 'Imagen de baja resolución: REVISAR.')


class ContinuousReviewTests(unittest.TestCase):
    def test_pdf_render_scale_limits_large_pages_but_preserves_normal_pages(self):
        normal, normal_reduced = extractor._pdf_render_scale(612, 792)
        large, large_reduced = extractor._pdf_render_scale(2000, 2000)
        self.assertAlmostEqual(normal * 72, 300)
        self.assertFalse(normal_reduced)
        self.assertTrue(large_reduced)
        self.assertLessEqual((large * 2000) ** 2, extractor.OCR_WORK_PIXELS)
        with self.assertRaisesRegex(ValueError, 'extremas'):
            extractor._pdf_render_scale(1e308, 1e308)

    def test_large_pdf_marks_ocr_fields_after_reducing_resolution(self):
        from tempfile import TemporaryDirectory
        from pypdf import PdfWriter
        with TemporaryDirectory() as directory:
            path = Path(directory) / 'pagina_grande_ficticia.pdf'
            writer = PdfWriter()
            writer.add_blank_page(width=2000, height=2000)
            with path.open('wb') as stream:
                writer.write(stream)
            with mock.patch.object(extractor, '_ocr_single_pil', return_value=OCRResult('NOMBRE: ANA')):
                raw, warnings, pages, review = extractor.read_document(str(path))
        self.assertEqual(pages, 1)
        self.assertEqual(extract_fields(raw).fields['nombre'], 'ANA')
        self.assertIn('nombre', review)
        self.assertTrue(any('resolución PDF reducida' in warning for warning in warnings))


if __name__ == '__main__':
    unittest.main(verbosity=2)
