// Ejecutar con Node.js 22 o posterior desde PitStop.Web: node --test .\Pruebas\comprobar-avisos.cjs
const { test } = require("node:test");
const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { resolve } = require("node:path");
const vm = require("node:vm");

const ruta = resolve(__dirname, "../wwwroot/js/solicitudes.js");
const fuente = new vm.Script(readFileSync(ruta, "utf8"), { filename: "solicitudes.js" });

class Eventos {
    observadores = new Map();
    addEventListener(nombre, accion) {
        this.observadores.set(nombre, [...(this.observadores.get(nombre) || []), accion]);
    }
    emitir(nombre, datos) {
        for (const accion of this.observadores.get(nombre) || []) accion(datos);
    }
}

class Formulario {
    action = "https://pitstop.example/pago";
    target = "";
    method = "post";
    dataset = {};
    atributos = new Map();
    setAttribute(clave, valor) { this.atributos.set(clave, valor); }
    removeAttribute(clave) { this.atributos.delete(clave); }
}

function preparar(responder = async () => new Response(null, {status: 404})) {
    const ventana = { hidden: true };
    const texto = { textContent: "" };
    const error = { textContent: "" };
    const elementos = {"[data-carga-ventana]": ventana, "[data-carga-texto]": texto, "[data-error-descarga]": error};
    const document = Object.assign(new Eventos(), {
        baseURI: "https://pitstop.example/facturas",
        querySelector: selector => elementos[selector] || null
    });
    const window = new Eventos();
    let redireccion = "";
    const location = {origin: "https://pitstop.example", pathname: "/facturas", search: "", replace(url) { redireccion = url; }};
    window.location = location;
    const alarmas = new Map();
    let instante = 0;
    let siguienteId = 0;
    function avanzar(ms) {
        instante += ms;
        for (const [id, evento] of alarmas) {
            if (evento.vence <= instante) {
                alarmas.delete(id);
                evento.accion();
            }
        }
    }
    const entorno = vm.createContext({
        document, window, location, URL, URLSearchParams, AbortController,
        HTMLFormElement: Formulario, fetch: responder,
        setTimeout(accion, demora) {
            const id = ++siguienteId;
            alarmas.set(id, { accion, vence: instante + demora });
            return id;
        },
        clearTimeout(id) { alarmas.delete(id); }
    });
    fuente.runInContext(entorno);
    return { ventana, texto, error, entorno, avanzar, document, window, redireccion: () => redireccion };
}

test("El aviso aparece al cumplirse 300 ms", () => {
    const b = preparar();
    b.entorno.indicarCarga("Consultando");
    b.avanzar(299);
    assert.equal(b.ventana.hidden, true);
    b.avanzar(1);
    assert.equal(b.ventana.hidden, false);
    assert.equal(b.texto.textContent, "Consultando");
});

test("Una respuesta terminada antes del umbral mantiene oculto el aviso", () => {
    const b = preparar();
    const terminar = b.entorno.indicarCarga("Consultando");
    b.avanzar(120);
    terminar();
    b.avanzar(500);
    assert.equal(b.ventana.hidden, true);
    assert.equal(b.texto.textContent, "");
});

test("Dos operaciones simultáneas conservan el aviso que sigue activo", () => {
    const b = preparar();
    const primera = b.entorno.indicarCarga("Consulta");
    const segunda = b.entorno.indicarCarga("PDF");
    b.avanzar(300);
    assert.equal(b.texto.textContent, "PDF");
    segunda();
    assert.equal(b.texto.textContent, "Consulta");
    primera();
    assert.equal(b.ventana.hidden, true);
});

function enviar(b, formulario) {
    const e = { target: formulario, defaultPrevented: false, preventDefault() { this.defaultPrevented = true; }};
    b.document.emitir("submit", e);
    return e;
}
test("El primer envío marca el formulario ocupado y el segundo se bloquea", () => {
    const b = preparar();
    const f = new Formulario();
    assert.equal(enviar(b, f).defaultPrevented, false);
    assert.equal(f.atributos.get("aria-busy"), "true");
    assert.equal(enviar(b, f).defaultPrevented, true);
});
test("Al volver con la caché del navegador se libera el formulario", () => {
    const b = preparar();
    const f = new Formulario();
    enviar(b, f); b.avanzar(300);
    b.window.emitir("pageshow", { persisted: true });
    assert.equal(f.atributos.has("aria-busy"), false);
    assert.equal(b.ventana.hidden, true);
    assert.equal(enviar(b, f).defaultPrevented, false);
});
for (const [estado, mensaje] of [
    [403, "No tienes permiso para descargar esta factura."],
    [404, "La factura o su PDF ya no están disponibles."],
    [503, "El servicio de facturación no está disponible en este momento."],
    [504, "El PDF tardó demasiado en responder. Intenta de nuevo."]
]) {
    test("La descarga traduce HTTP " + estado + " en un mensaje específico", async () => {
        const b = preparar(async () => new Response(null, {status: estado}));
        await b.entorno.descargarFactura("/facturas/1/pdf");
        assert.equal(b.error.textContent, mensaje);
        assert.equal(b.ventana.hidden, true);
    });
}
test("La descarga con sesión vencida conduce al acceso y conserva el retorno", async () => {
    const b = preparar(async () => new Response(null, {status: 401}));
    await b.entorno.descargarFactura("/facturas/1/pdf");
    const destino = new URL(b.redireccion(), b.document.baseURI);
    assert.equal(destino.pathname, "/cuenta/entrar");
    assert.equal(destino.searchParams.get("vencida"), "true");
    assert.equal(destino.searchParams.get("returnUrl"), "/facturas");
});
for (const [nombre, tipo, contenido] of [["HTML", "text/html", "<p>Respuesta</p>"], ["PDF vacío", "application/pdf", ""]]) {
    test("Se reconoce como inválida la descarga de " + nombre, async () => {
        const b = preparar(async () => new Response(contenido, { headers: {"Content-Type": tipo} }));
        await b.entorno.descargarFactura("/facturas/1/pdf");
        assert.equal(b.error.textContent, "El servidor no devolvió un PDF válido.");
    });
}
