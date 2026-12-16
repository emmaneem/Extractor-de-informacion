// Pequeñas ayudas de pantalla. Todo funciona también sin JavaScript.
(function () {
  "use strict";

  // Botones "Copiar": copian el texto de un cuadro de texto.
  document.querySelectorAll("[data-copiar]").forEach(function (boton) {
    boton.addEventListener("click", function () {
      var id = boton.getAttribute("data-copiar");
      var origen = document.getElementById(id);
      if (!origen) return;
      var aviso = document.querySelector('[data-copiado-para="' + id + '"]');
      var mostrar = function () {
        if (aviso) { aviso.hidden = false; setTimeout(function () { aviso.hidden = true; }, 2500); }
      };
      if (navigator.clipboard && window.isSecureContext) {
        navigator.clipboard.writeText(origen.value).then(mostrar, function () { origen.select(); });
      } else {
        origen.focus();
        origen.select();
        try { document.execCommand("copy"); mostrar(); } catch (e) { /* el texto queda seleccionado para copiarlo a mano */ }
      }
    });
  });

  // Formularios que piden confirmación antes de enviarse.
  document.querySelectorAll("form[data-confirmar]").forEach(function (form) {
    form.addEventListener("submit", function (e) {
      if (!window.confirm(form.getAttribute("data-confirmar"))) e.preventDefault();
    });
  });

  // Muestra el nombre de los archivos elegidos y avisa si alguno pesa demasiado.
  document.querySelectorAll("input[type=file][data-archivos-nombres]").forEach(function (input) {
    var destino = document.getElementById(input.getAttribute("data-archivos-nombres"));
    input.addEventListener("change", function () {
      if (!destino) return;
      var nombres = [];
      var demasiado = false;
      for (var i = 0; i < input.files.length; i++) {
        nombres.push(input.files[i].name);
        if (input.files[i].size > 10 * 1024 * 1024) demasiado = true;
      }
      destino.textContent = nombres.length ? nombres.join(", ") : "Ningún archivo elegido";
      destino.classList.toggle("error-campo", demasiado);
      if (demasiado) destino.textContent += " (pesa más de 10 MB)";
    });
  });

  // Evita doble envío al subir archivos (conexiones lentas).
  document.querySelectorAll("form.form-subida").forEach(function (form) {
    form.addEventListener("submit", function () {
      var boton = form.querySelector("button[type=submit]");
      if (boton) { boton.disabled = true; boton.textContent = "Subiendo…"; }
    });
  });

  // CURP y RFC en mayúsculas mientras se escriben.
  document.querySelectorAll("input.mayusculas").forEach(function (input) {
    input.addEventListener("input", function () {
      var pos = input.selectionStart;
      input.value = input.value.toUpperCase();
      try { input.setSelectionRange(pos, pos); } catch (e) { /* sin cursor */ }
    });
  });
})();
