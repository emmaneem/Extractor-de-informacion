// Prueba de punta a punta con navegador real (solo datos ficticios).
// Uso (con la aplicación corriendo en modo Development y un usuario de RH creado):
//   python3 generar_archivos_prueba.py /ruta/archivos
//   PORTAL_URL=http://localhost:5273 PORTAL_ARCHIVOS=/ruta/archivos \
//   PORTAL_USUARIO=admin.rh PORTAL_CONTRASENA='...' node prueba_navegador.js /ruta/capturas
// Nunca la ejecutes contra el portal real: crea y borra candidatos.
const { chromium, devices } = require('playwright');
const fs = require('fs');
const path = require('path');

const BASE = process.env.PORTAL_URL || 'http://localhost:5273';
const FX = process.env.PORTAL_ARCHIVOS || path.join(__dirname, 'archivos');
const OUT = process.argv[2] || path.join(__dirname, 'capturas');
const USUARIO = process.env.PORTAL_USUARIO || 'admin.rh';
const CONTRASENA = process.env.PORTAL_CONTRASENA;
if (!CONTRASENA) { console.error('Define PORTAL_CONTRASENA'); process.exit(2); }
fs.mkdirSync(OUT, { recursive: true });

function check(cond, msg) { if (!cond) { throw new Error('FALLÓ: ' + msg); } console.log('OK  ' + msg); }

(async () => {
  const browser = await chromium.launch();
  const rh = await browser.newContext({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 1, acceptDownloads: true });
  const p = await rh.newPage();

  // --- Login fallido y correcto
  await p.goto(BASE + '/rh');
  check(p.url().includes('/rh/entrar'), 'el panel pide iniciar sesión');
  await p.fill('#Usuario', USUARIO);
  await p.fill('#Contrasena', 'incorrecta-123456');
  await p.click('main button[type=submit]');
  check(await p.isVisible('text=Usuario o contraseña incorrectos'), 'contraseña incorrecta se rechaza');
  await p.fill('#Usuario', USUARIO);
  await p.fill('#Contrasena', CONTRASENA);
  await p.click('main button[type=submit]');
  check(p.url().endsWith('/rh'), 'inicio de sesión correcto');

  // --- Alta de candidato con errores y luego correcta
  await p.goto(BASE + '/rh/nuevo');
  await p.fill('#WhatsApp', '123');
  await p.fill('#Correo', 'no-es-correo');
  await p.click('main button[type=submit]');
  check(await p.isVisible('text=10 dígitos'), 'WhatsApp inválido se detecta');
  check(await p.isVisible('text=formato válido'), 'correo inválido se detecta');
  await p.fill('#NombreCompleto', 'Juana Pérez Prueba');
  await p.fill('#WhatsApp', '55 1234 5678');
  await p.fill('#Correo', 'juana.prueba@example.com');
  await p.fill('#Vacante', 'Auxiliar administrativo');
  await p.click('main button[type=submit]');
  check(p.url().includes('/rh/enlace/'), 'se genera el enlace');
  const mensaje = await p.inputValue('#mensaje-enlace');
  const url = mensaje.match(/http:\/\/\S+\/c\/[A-Za-z0-9_-]{43}/)[0];
  check(!!url, 'el mensaje contiene el enlace personal');
  await p.screenshot({ path: path.join(OUT, '02_rh_enlace_generado.png'), fullPage: true });
  await p.reload();
  check(await p.isVisible('text=solo se muestra una vez'), 'el enlace no se vuelve a mostrar al recargar');
  const idCandidato = p.url().split('/').pop();

  // --- Colaborador en celular
  const cel = await browser.newContext({ ...devices['iPhone 13'] });
  const m = await cel.newPage();
  await m.goto(BASE + '/c/' + 'A'.repeat(43));
  check(await m.isVisible('text=no está disponible'), 'un enlace inventado no funciona');
  await m.goto(url);
  check(m.url().endsWith('/colaborador'), 'el enlace redirige a /colaborador (sin token en la barra)');
  await m.screenshot({ path: path.join(OUT, '03_colaborador_aviso.png'), fullPage: true });
  await m.click('text=Acepto y continuar'); // sin marcar: el navegador lo impide (required)
  check(m.url().endsWith('/colaborador'), 'sin marcar la casilla no avanza');
  await m.check('input[name=acepto]');
  await m.click('text=Acepto y continuar');
  check(await m.isVisible('text=1. Tus datos'), 'tras aceptar aparece el formulario');

  // Datos con errores
  await m.fill('#Datos_Nombres', 'Juana');
  await m.fill('#Datos_ApellidoPaterno', 'Pérez');
  await m.fill('#Datos_Curp', 'PEPJ900101HDFRRN08');
  await m.fill('#Datos_Rfc', 'PEPJ9001');
  await m.fill('#Datos_Nss', '1234');
  await m.click('text=Guardar mis datos');
  check(await m.isVisible('text=último dígito no corresponde'), 'CURP con dígito verificador incorrecto se detecta');
  check(await m.isVisible('text=13 caracteres'), 'RFC incompleto se detecta');
  check(await m.isVisible('text=11 números'), 'NSS incompleto se detecta');
  await m.screenshot({ path: path.join(OUT, '04_colaborador_errores_datos.png'), fullPage: true });
  await m.fill('#Datos_Curp', 'pepj900101hdfrrn09');
  await m.fill('#Datos_Rfc', 'PEPJ900101AB1');
  await m.fill('#Datos_Nss', '12345678903');
  await m.click('text=Guardar mis datos');
  check(await m.isVisible('text=Tus datos se guardaron'), 'datos válidos se guardan');

  async function subir(tipo, archivos) {
    const sel = `#doc-${tipo} input[type=file]`;
    await m.setInputFiles(sel, archivos.map(a => path.join(FX, a)));
    await m.click(`#doc-${tipo} button[type=submit]`);
    await m.waitForLoadState('load');
  }
  async function errorEn(tipo) { return (await m.locator(`#doc-${tipo} .aviso.error`).allTextContents()).join(' '); }

  // Rechazos de archivos peligrosos o inválidos
  await subir(1, ['programa.pdf']);
  check((await errorEn(1)).includes('Formato no permitido'), 'ejecutable renombrado a .pdf se rechaza');
  await subir(2, ['con_javascript.pdf']);
  check((await errorEn(2)).includes('elementos activos'), 'PDF con JavaScript se rechaza');
  await subir(6, ['cv_macros.docx']);
  check((await errorEn(6)).includes('macros'), 'Word con macros se rechaza');
  await subir(6, ['cv_con_exe.docx']);
  check((await errorEn(6)).includes('programa incrustado'), 'Word con ejecutable incrustado se rechaza');
  await subir(1, ['cv.docx']);
  check((await errorEn(1)).includes('No se acepta Word'), 'INE en Word se rechaza');
  await subir(5, ['muy_pequena.jpg']);
  check((await errorEn(5)).includes('baja resolución'), 'foto demasiado pequeña se rechaza');
  await m.screenshot({ path: path.join(OUT, '05_colaborador_error_archivo.png'), fullPage: true });

  // Subidas válidas
  await subir(1, ['ine_frente_exif6.jpg', 'ine_reverso.png']);
  check(await m.isVisible('text=Recibimos tu documento: INE'), 'INE con 2 fotos se acepta');
  await subir(2, ['curp.pdf']);
  await subir(3, ['curp.pdf']);
  await subir(4, ['curp.pdf']);
  await subir(5, ['comprobante.jpg']);
  await subir(6, ['cv.docx']);
  check(await m.isVisible('text=Recibimos tu documento: Currículum'), 'CV en Word se acepta');
  await m.screenshot({ path: path.join(OUT, '06_colaborador_documentos_enviados.png'), fullPage: true });

  // --- RH revisa
  await p.goto(BASE + '/rh?filtro=revisar');
  check(await p.isVisible('text=Juana Pérez Prueba'), 'el candidato aparece en "Por revisar"');
  await p.screenshot({ path: path.join(OUT, '01_rh_lista.png'), fullPage: true });
  await p.goto(BASE + '/rh/candidato/' + idCandidato);

  // Descarga del PDF de la INE para revisarlo
  const [descarga] = await Promise.all([
    p.waitForEvent('download'),
    p.locator('tr', { hasText: 'INE (frente y reverso)' }).locator('a', { hasText: 'Descargar' }).click(),
  ]);
  const rutaIne = path.join(OUT, 'INE_convertida.pdf');
  await descarga.saveAs(rutaIne);
  check(fs.readFileSync(rutaIne).subarray(0, 5).toString() === '%PDF-', 'la INE se descarga como PDF');

  // Rechazar comprobante
  const filaComp = p.locator('tr', { hasText: 'Comprobante de domicilio' });
  await filaComp.locator('summary').click();
  await filaComp.locator('textarea[name=motivo]').fill('El comprobante está a nombre de otra persona.');
  await filaComp.locator('button', { hasText: 'Rechazar documento' }).click();
  check(await p.isVisible('text=Mensaje para avisar del rechazo'), 'tras rechazar se ofrece el mensaje para WhatsApp');
  await p.screenshot({ path: path.join(OUT, '07_rh_expediente.png'), fullPage: true });

  // Aprobar el resto
  for (const nombre of ['INE (frente y reverso)', 'CURP', 'RFC', 'Número de Seguridad Social (NSS)', 'Currículum (CV)']) {
    const fila = p.locator('tbody tr', { has: p.locator('td:first-child strong', { hasText: new RegExp('^' + nombre.replace(/[()]/g, '\\$&') + '$') }) });
    await fila.locator('button', { hasText: 'Aprobar' }).click();
    await p.waitForLoadState('load');
  }

  // Colaborador ve el rechazo y vuelve a subir
  await m.goto(BASE + '/colaborador');
  check(await m.isVisible('text=a nombre de otra persona'), 'el colaborador ve el motivo del rechazo');
  check(!(await m.isVisible('#doc-1 input[type=file]')), 'un documento aprobado ya no se puede reemplazar');
  await m.screenshot({ path: path.join(OUT, '08_colaborador_rechazo.png'), fullPage: true });
  await subir(5, ['comprobante.jpg']);

  // RH aprueba el último → expediente completo y enlace cerrado
  await p.goto(BASE + '/rh/candidato/' + idCandidato);
  await p.locator('tr', { hasText: 'Comprobante de domicilio' }).locator('button', { hasText: 'Aprobar' }).click();
  check(await p.isVisible('text=expediente está completo'), 'al aprobar todo, el expediente queda completo');
  await m.goto(BASE + '/colaborador');
  check(await m.isVisible('text=no está disponible'), 'al completar, el enlace se cierra solo');

  // ZIP
  const [zip] = await Promise.all([p.waitForEvent('download'), p.click('text=Descargar todo (ZIP)')]);
  const rutaZip = path.join(OUT, 'expediente.zip');
  await zip.saveAs(rutaZip);
  check(fs.statSync(rutaZip).size > 1000, 'el ZIP del expediente se descarga');
  await p.screenshot({ path: path.join(OUT, '09_rh_expediente_completo.png'), fullPage: true });

  // --- Segundo candidato: no contratado → se borra
  await p.goto(BASE + '/rh/nuevo');
  await p.fill('#NombreCompleto', 'Pedro Ficticio Borrable');
  await p.fill('#WhatsApp', '5512345679');
  await p.fill('#Correo', 'pedro@example.com');
  await p.fill('#Vacante', 'Almacenista');
  await p.click('main button[type=submit]');
  const url2 = (await p.inputValue('#mensaje-enlace')).match(/http:\/\/\S+\/c\/[A-Za-z0-9_-]{43}/)[0];
  const id2 = p.url().split('/').pop();
  const m2 = await (await browser.newContext({ ...devices['Pixel 7'] })).newPage();
  await m2.goto(url2);
  await m2.check('input[name=acepto]');
  await m2.click('text=Acepto y continuar');
  await m2.setInputFiles('#doc-6 input[type=file]', path.join(FX, 'cv.docx'));
  await m2.click('#doc-6 button[type=submit]');
  await p.goto(BASE + '/rh/candidato/' + id2);
  p.once('dialog', d => d.accept());
  await p.check('form[action*="NoContratado"] input[name=confirmar]');
  await p.click('text=No contratado: eliminar expediente');
  check(await p.isVisible('text=sus datos y documentos se eliminaron'), 'no contratado: se elimina el expediente');
  const r = await p.goto(BASE + '/rh/candidato/' + id2);
  check(r.status() === 404, 'el expediente eliminado ya no existe');
  await m2.goto(BASE + '/colaborador');
  check(await m2.isVisible('text=no está disponible'), 'el enlace del no contratado deja de funcionar');
  await p.goto(BASE + '/rh/bitacora');
  check(await p.isVisible('text=No contratado: expediente eliminado'), 'la bitácora registra la eliminación');
  check(!(await p.isVisible('text=Pedro Ficticio')), 'la bitácora no guarda el nombre del eliminado');
  await p.screenshot({ path: path.join(OUT, '10_rh_bitacora.png'), fullPage: true });

  await browser.close();
  console.log('\nTODAS LAS VERIFICACIONES PASARON');
})().catch(e => { console.error(e); process.exit(1); });
