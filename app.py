"""Portable offline document reader and one-click copy UI."""
from __future__ import annotations

import ctypes
import os
import queue
import re
import struct
import threading
import tkinter as tk
from tkinter import filedialog, messagebox, ttk

from extractor import (
    OCRExecutionError,
    OCRLanguageError,
    OCRTimeoutError,
    OCRUnavailableError,
    ProcessingCancelled,
    extract_fields,
    read_document,
)

FIELDS = [
    ("nombre", "Nombres"), ("apellido_paterno", "Apellido paterno"),
    ("apellido_materno", "Apellido materno"), ("nombre_completo", "Nombre completo"),
    ("curp", "CURP"), ("rfc", "RFC"), ("nss", "NSS"), ("correo", "Correo"),
]
SENSITIVE_CLIPBOARD_FORMATS = (
    "ExcludeClipboardContentFromMonitorProcessing",
    "CanIncludeInClipboardHistory",
    "CanUploadToCloudClipboard",
)


def shorten_middle(value: str, limit: int = 90) -> str:
    if len(value) <= limit:
        return value
    left = (limit - 1) // 2
    return value[:left] + "…" + value[-(limit - left - 1):]


def result_notice(result) -> str:
    """Only display generated notices; redact field values if a warning includes one."""
    parts = [f"{result.kind} · {result.pages} página(s)."]
    for warning in result.warnings:
        safe = warning
        for value in sorted((v for v in result.fields.values() if len(v) >= 4), key=len, reverse=True):
            safe = re.sub(re.escape(value), "[dato oculto]", safe, flags=re.I)
        parts.append(safe)
    return " ".join(parts)


def _hglobal_from_bytes(kernel32, payload: bytes):
    GMEM_MOVEABLE = 0x0002
    handle = kernel32.GlobalAlloc(GMEM_MOVEABLE, len(payload))
    if not handle:
        raise OSError("No se pudo reservar memoria para el portapapeles.")
    ptr = kernel32.GlobalLock(handle)
    if not ptr:
        kernel32.GlobalFree(handle)
        raise OSError("No se pudo preparar el portapapeles.")
    try:
        ctypes.memmove(ptr, payload, len(payload))
    finally:
        kernel32.GlobalUnlock(handle)
    return handle


def copy_sensitive_windows(value: str) -> int:
    """Copy text and opt it out of Windows clipboard history/cloud synchronization."""
    if os.name != "nt":
        raise OSError("Protección especial de portapapeles disponible solo en Windows.")
    user32 = ctypes.WinDLL("user32", use_last_error=True)
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    CF_UNICODETEXT = 13

    kernel32.GlobalAlloc.argtypes = [ctypes.c_uint, ctypes.c_size_t]
    kernel32.GlobalAlloc.restype = ctypes.c_void_p
    kernel32.GlobalLock.argtypes = [ctypes.c_void_p]
    kernel32.GlobalLock.restype = ctypes.c_void_p
    kernel32.GlobalUnlock.argtypes = [ctypes.c_void_p]
    kernel32.GlobalUnlock.restype = ctypes.c_int
    kernel32.GlobalFree.argtypes = [ctypes.c_void_p]
    kernel32.GlobalFree.restype = ctypes.c_void_p
    user32.OpenClipboard.argtypes = [ctypes.c_void_p]
    user32.OpenClipboard.restype = ctypes.c_int
    user32.EmptyClipboard.restype = ctypes.c_int
    user32.SetClipboardData.argtypes = [ctypes.c_uint, ctypes.c_void_p]
    user32.SetClipboardData.restype = ctypes.c_void_p
    user32.RegisterClipboardFormatW.argtypes = [ctypes.c_wchar_p]
    user32.RegisterClipboardFormatW.restype = ctypes.c_uint
    user32.GetClipboardSequenceNumber.restype = ctypes.c_uint

    if not user32.OpenClipboard(None):
        raise OSError("Windows tiene ocupado el portapapeles. Intenta copiar nuevamente.")
    owned_handles = []
    protection_complete = False
    try:
        if not user32.EmptyClipboard():
            raise OSError("No se pudo limpiar el portapapeles antes de copiar.")
        text_handle = _hglobal_from_bytes(kernel32, (value + "\0").encode("utf-16-le"))
        owned_handles.append(text_handle)
        if not user32.SetClipboardData(CF_UNICODETEXT, text_handle):
            raise OSError("No se pudo copiar el texto al portapapeles.")
        owned_handles.remove(text_handle)

        for name in SENSITIVE_CLIPBOARD_FORMATS:
            fmt = user32.RegisterClipboardFormatW(name)
            if not fmt:
                raise OSError("Windows no pudo registrar la protección del portapapeles.")
            marker = _hglobal_from_bytes(kernel32, struct.pack("<I", 0))
            owned_handles.append(marker)
            if not user32.SetClipboardData(fmt, marker):
                raise OSError("Windows no pudo aplicar la protección del portapapeles.")
            owned_handles.remove(marker)
        protection_complete = True
        return int(user32.GetClipboardSequenceNumber())
    except Exception:
        if not protection_complete:
            user32.EmptyClipboard()
        raise
    finally:
        user32.CloseClipboard()
        for handle in owned_handles:
            kernel32.GlobalFree(handle)


class DocumentApp(tk.Tk):
    def __init__(self):
        super().__init__()
        self.title("Sistema Documental Portable · v0.3.1")
        self.geometry("820x710")
        self.minsize(710, 610)
        self.configure(bg="#f4f6f9")
        self.values = {key: tk.StringVar() for key, _ in FIELDS}
        self.review_labels = {key: tk.StringVar(value="") for key, _ in FIELDS}
        self.order = tk.StringVar(value="apellidos")
        self.upper = tk.BooleanVar(value=True)
        self.status = tk.StringVar(value="Selecciona un documento. No se guarda historial.")
        self.file_display = tk.StringVar(value="Sin documento")
        self.file_path = ""
        self.busy = False
        self.events: queue.Queue = queue.Queue()
        self.cancel_event: threading.Event | None = None
        self.worker: threading.Thread | None = None
        self.closing = False
        self.close_checks = 0
        self._build()
        for key in ("nombre", "apellido_paterno", "apellido_materno"):
            self.values[key].trace_add("write", lambda *_: self._update_full())
        self.order.trace_add("write", lambda *_: self._update_full())
        self.upper.trace_add("write", lambda *_: self._update_full())
        self.protocol("WM_DELETE_WINDOW", self.exit_app)
        self.after(100, self._poll_events)

    def _build(self):
        root = ttk.Frame(self, padding=18)
        root.pack(fill="both", expand=True)
        ttk.Label(root, text="EXTRACTOR DOCUMENTAL", font=("Segoe UI", 18, "bold")).pack(anchor="w")
        ttk.Label(root, text="Todo se procesa localmente · Los resultados no se guardan automáticamente", foreground="#50596c").pack(anchor="w", pady=(0, 10))
        top = ttk.Frame(root)
        top.pack(fill="x", pady=(0, 8))
        self.choose_btn = ttk.Button(top, text="Abrir PDF o imagen", command=self.open_file)
        self.choose_btn.pack(side="left")
        self.cancel_btn = ttk.Button(top, text="Cancelar", command=self.cancel_processing, state="disabled")
        self.cancel_btn.pack(side="left", padx=(8, 0))
        ttk.Button(top, text="Limpiar datos", command=self.clear).pack(side="left", padx=8)
        ttk.Button(top, text="Salir", command=self.exit_app).pack(side="right")
        self.file_entry = ttk.Entry(root, textvariable=self.file_display, state="readonly")
        self.file_entry.pack(fill="x")
        self.file_entry.bind("<FocusIn>", lambda _e: self._show_file_path(full=True))
        self.file_entry.bind("<FocusOut>", lambda _e: self._show_file_path(full=False))
        self.file_entry.bind("<<Copy>>", self._copy_selection)
        self.file_entry.bind("<Control-c>", self._copy_selection)
        self.file_entry.bind("<Control-Insert>", self._copy_selection)
        ttk.Label(root, text="Resultado y avisos (seleccionables):", foreground="#50596c").pack(anchor="w", pady=(6, 0))
        self.notice = tk.Text(root, height=4, wrap="word", bg="#fffaf0", fg="#7a3e0e", relief="flat")
        self.notice.pack(fill="x")
        self.notice.configure(state="disabled")
        self.notice.bind("<<Copy>>", self._copy_selection)
        self.notice.bind("<Control-c>", self._copy_selection)
        self.notice.bind("<Control-Insert>", self._copy_selection)
        self.status_entry = ttk.Entry(root, textvariable=self.status, state="readonly")
        self.status_entry.pack(fill="x", pady=(4, 10))
        self.status_entry.bind("<<Copy>>", self._copy_selection)
        self.status_entry.bind("<Control-c>", self._copy_selection)
        self.status_entry.bind("<Control-Insert>", self._copy_selection)
        opts = ttk.Frame(root)
        opts.pack(fill="x", pady=(0, 8))
        ttk.Label(opts, text="Nombre completo:").pack(side="left")
        ttk.Radiobutton(opts, text="Apellidos primero", variable=self.order, value="apellidos").pack(side="left", padx=(10, 5))
        ttk.Radiobutton(opts, text="Nombres primero", variable=self.order, value="nombres").pack(side="left")
        ttk.Checkbutton(root, text="Convertir nombre a MAYÚSCULAS (el correo siempre en minúsculas)", variable=self.upper).pack(anchor="w", pady=(0, 10))
        outer = ttk.Frame(root)
        outer.pack(fill="both", expand=True)
        canvas = tk.Canvas(outer, highlightthickness=0)
        bar = ttk.Scrollbar(outer, orient="vertical", command=canvas.yview)
        self.fields_area = ttk.Frame(canvas)
        self.fields_area.bind("<Configure>", lambda _e: canvas.configure(scrollregion=canvas.bbox("all")))
        self.windowid = canvas.create_window((0, 0), window=self.fields_area, anchor="nw")
        canvas.bind("<Configure>", lambda e: canvas.itemconfig(self.windowid, width=e.width))
        canvas.configure(yscrollcommand=bar.set)
        canvas.pack(side="left", fill="both", expand=True)
        bar.pack(side="right", fill="y")
        for i, (key, label) in enumerate(FIELDS):
            ttk.Label(self.fields_area, text=label, font=("Segoe UI", 10, "bold")).grid(row=i, column=0, sticky="w", padx=(0, 10), pady=8)
            entry = ttk.Entry(self.fields_area, textvariable=self.values[key], font=("Consolas", 11))
            entry.grid(row=i, column=1, sticky="ew", pady=7)
            if key == "nombre_completo":
                entry.configure(state="readonly")
            ttk.Label(self.fields_area, textvariable=self.review_labels[key], foreground="#b54708").grid(row=i, column=2, sticky="w", padx=(8, 0))
            ttk.Button(self.fields_area, text="Copiar", command=lambda k=key: self.copy_value(k)).grid(row=i, column=3, sticky="e", padx=(10, 0), pady=7)
        self.fields_area.columnconfigure(1, weight=1)
        ttk.Label(root, text="Antes de pegar, verifica los datos. En Windows, la app intenta excluir cada copia de Win+V y de la sincronización en la nube.", foreground="#667085", wraplength=750).pack(anchor="w", pady=(12, 0))

    def _update_full(self):
        first = self.values["nombre"].get().strip()
        pat = self.values["apellido_paterno"].get().strip()
        mat = self.values["apellido_materno"].get().strip()
        parts = [pat, mat, first] if self.order.get() == "apellidos" else [first, pat, mat]
        formatted = " ".join(x for x in parts if x)
        self.values["nombre_completo"].set(formatted.upper() if self.upper.get() else formatted)

    def _show_file_path(self, full: bool = False):
        self.file_display.set(self.file_path if full else shorten_middle(self.file_path) if self.file_path else "Sin documento")

    def _set_notice(self, value: str):
        self.notice.configure(state="normal")
        self.notice.delete("1.0", "end")
        self.notice.insert("1.0", value)
        self.notice.configure(state="disabled")

    def _copy_text(self, value: str):
        if os.name == "nt":
            copy_sensitive_windows(value)
        else:
            self.clipboard_clear()
            self.clipboard_append(value)
            self.update()

    def _copy_selection(self, event):
        try:
            if event.widget == self.notice:
                selected = self.notice.get("sel.first", "sel.last")
            else:
                selected = event.widget.get()[event.widget.index("sel.first"):event.widget.index("sel.last")]
        except tk.TclError:
            return "break"
        if selected:
            try:
                self._copy_text(selected)
                self.status.set("Texto seleccionado copiado con protección del portapapeles.")
            except OSError as exc:
                self.status.set("No se copió el texto seleccionado.")
                messagebox.showerror("Portapapeles protegido", str(exc))
        return "break"

    def _poll_events(self):
        if self.closing and not self.winfo_exists():
            return
        try:
            while True:
                event, payload = self.events.get_nowait()
                if event == "progress":
                    self.status.set(payload)
                elif event == "result":
                    self.show_result(payload)
                elif event == "error":
                    self.show_error(payload)
                elif event == "cancelled":
                    self.busy = False
                    self.choose_btn.configure(state="normal")
                    self.cancel_btn.configure(state="disabled")
                    self.status.set("Procesamiento cancelado. No se conservaron resultados.")
        except queue.Empty:
            pass
        if not self.closing:
            self.after(100, self._poll_events)

    def open_file(self):
        if self.busy:
            return
        path = filedialog.askopenfilename(title="Selecciona un documento", filetypes=[("PDF e imágenes", "*.pdf *.png *.jpg *.jpeg *.tif *.tiff *.bmp")])
        if not path:
            return
        self.clear()
        self.busy = True
        self.cancel_event = threading.Event()
        self.choose_btn.configure(state="disabled")
        self.cancel_btn.configure(state="normal")
        self.file_path = path
        self._show_file_path()
        self.status.set("Preparando documento...")

        def progress(message: str):
            self.events.put(("progress", message))

        def work():
            try:
                raw, warnings, pages, ocr_review = read_document(path, progress=progress, cancel_event=self.cancel_event)
                result = extract_fields(raw)
                result.warnings.extend(warnings)
                result.review_fields.update(ocr_review)
                result.pages = pages
                self.events.put(("result", result))
            except ProcessingCancelled:
                self.events.put(("cancelled", None))
            except OCRUnavailableError:
                self.events.put(("error", "OCR no instalado. Falta la carpeta ocr con Tesseract junto al programa."))
            except OCRLanguageError:
                self.events.put(("error", "El OCR está instalado, pero faltan los idiomas español o inglés."))
            except OCRTimeoutError:
                self.events.put(("error", "El procesamiento tardó demasiado y fue detenido para proteger el equipo."))
            except OCRExecutionError:
                self.events.put(("error", "El motor OCR no pudo leer este documento."))
            except ValueError as exc:
                self.events.put(("error", str(exc)))
            except Exception:
                self.events.put(("error", "Error inesperado al leer el archivo."))

        self.worker = threading.Thread(target=work, daemon=True)
        self.worker.start()

    def cancel_processing(self):
        if self.busy and self.cancel_event is not None:
            self.cancel_event.set()
            self.cancel_btn.configure(state="disabled")
            self.status.set("Cancelando procesamiento...")

    def show_result(self, result):
        self.busy = False
        self.choose_btn.configure(state="normal")
        self.cancel_btn.configure(state="disabled")
        for key, value in result.fields.items():
            self.values[key].set(value)
        for key in self.review_labels:
            self.review_labels[key].set("REVISAR" if key in result.review_fields else "")
        if any(key in result.review_fields for key in ("nombre", "apellido_paterno", "apellido_materno")):
            self.review_labels["nombre_completo"].set("REVISAR")
        self._set_notice(result_notice(result))
        self.status.set("Resultado listo. Revisa los campos marcados antes de copiarlos.")

    def show_error(self, detail):
        self.busy = False
        self.choose_btn.configure(state="normal")
        self.cancel_btn.configure(state="disabled")
        self._set_notice("No se pudo procesar este documento.")
        self.status.set("No se pudo procesar este documento.")
        messagebox.showerror("Error al leer", detail)

    def copy_value(self, key):
        value = self.values[key].get().strip()
        if not value:
            self.status.set("Campo vacío: revisa o captura el dato antes de copiarlo.")
            return
        if key == "correo":
            value = value.lower()
        elif key in ("nombre", "apellido_paterno", "apellido_materno") and self.upper.get():
            value = value.upper()
        if os.name == "nt":
            try:
                self._copy_text(value)
            except OSError as exc:
                self.status.set("No se copió el dato porque Windows no pudo aplicar la protección del portapapeles.")
                messagebox.showerror("Portapapeles protegido", str(exc))
                return
        else:
            self._copy_text(value)
        suffix = " Este campo está marcado REVISAR." if self.review_labels[key].get() else ""
        self.status.set("Dato copiado con protección de historial. Pega con Ctrl + V y comprueba el valor." + suffix)

    def clear(self):
        if self.busy:
            return
        for var in self.values.values():
            var.set("")
        for var in self.review_labels.values():
            var.set("")
        self.file_path = ""
        self._show_file_path()
        self._set_notice("")
        self.status.set("Datos eliminados de la pantalla.")

    def exit_app(self):
        if self.closing:
            return
        if self.busy:
            if not messagebox.askyesno("Procesamiento activo", "Hay un archivo procesándose. ¿Cancelar y cerrar?"):
                return
            if self.cancel_event is not None:
                self.cancel_event.set()
            self.closing = True
            self.close_checks = 0
            self.status.set("Cerrando de forma segura...")
            self.after(50, self._finish_exit)
            return
        self._destroy_clean()

    def _finish_exit(self):
        self.close_checks += 1
        if self.worker is None or not self.worker.is_alive() or self.close_checks >= 40:
            self._destroy_clean()
        else:
            self.after(50, self._finish_exit)

    def _destroy_clean(self):
        for var in self.values.values():
            var.set("")
        self.destroy()


if __name__ == "__main__":
    DocumentApp().mainloop()
