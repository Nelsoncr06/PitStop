"use strict";

const demoraCarga = 300;
const ventanaCarga = document.querySelector("[data-carga-ventana]");
const textoCarga = document.querySelector("[data-carga-texto]");
const errorDescarga = document.querySelector("[data-error-descarga]");
const cargasVisibles = new Map();
let navegacionPendiente;
let descargaPendiente;

// El aviso aparece solo si la respuesta demora. Cada solicitud retira su propio mensaje.
function indicarCarga(mensaje) {
    const operacion = Symbol();
    const timer = setTimeout(() => {
        cargasVisibles.set(operacion, mensaje);
        ventanaCarga.hidden = false;
        textoCarga.textContent = mensaje;
    }, demoraCarga);

    return () => {
        clearTimeout(timer);
        if (cargasVisibles.delete(operacion)) {
            const actual = [...cargasVisibles.values()].at(-1);
            textoCarga.textContent = actual ?? "";
            ventanaCarga.hidden = actual === undefined;
        }
    };
}

function terminarNavegacion(operacion = navegacionPendiente) {
    if (!operacion || operacion !== navegacionPendiente) return;
    operacion.ocultar();
    operacion.formulario?.removeAttribute("aria-busy");
    navegacionPendiente = undefined;
}

function iniciarNavegacion(mensaje, formulario) {
    terminarNavegacion();
    formulario?.setAttribute("aria-busy", "true");
    navegacionPendiente = { ocultar: indicarCarga(mensaje), formulario };
}

function destinoActual(destino) {
    return !destino || destino.toLowerCase() === "_self";
}

// El navegador valida los campos antes de emitir submit y conserva el envío y sus redirecciones.
document.addEventListener("submit", evento => {
    const form = evento.target;
    if (evento.defaultPrevented || !(form instanceof HTMLFormElement)) return;

    if (navegacionPendiente?.formulario === form || (form.dataset.confirmar && !window.confirm(form.dataset.confirmar))) {
        evento.preventDefault();
        return;
    }

    const boton = evento.submitter;
    const destino = boton?.getAttribute("formtarget") ?? form.target;
    const metodo = (boton?.getAttribute("formmethod") ?? form.method).toLowerCase();
    const accion = new URL(boton?.getAttribute("formaction") || form.action, document.baseURI);
    if (!destinoActual(destino) || metodo === "dialog" || accion.origin !== location.origin) return;

    iniciarNavegacion(form.dataset.mensajeCarga ?? (metodo === "post" ? "Procesando solicitud…" : "Consultando datos…"), form);
});

document.addEventListener("click", evento => {
    if (evento.defaultPrevented || evento.button !== 0 || evento.ctrlKey || evento.metaKey || evento.altKey || evento.shiftKey) return;
    const enlace = evento.target instanceof Element ? evento.target.closest("a[href]") : null;
    if (!enlace || !destinoActual(enlace.target) || enlace.hasAttribute("download")) return;

    const url = new URL(enlace.href);
    if (url.origin !== location.origin || !["http:", "https:"].includes(url.protocol)) return;
    if (url.pathname === location.pathname && url.search === location.search &&
        (url.hash || enlace.getAttribute("href").startsWith("#"))) return;

    if (enlace.hasAttribute("data-descargar-pdf")) {
        evento.preventDefault();
        descargarFactura(url);
        return;
    }

    iniciarNavegacion("Cargando pantalla…");
});

// El navegador libera una navegación que el usuario cancela y restablece la página al volver.
window.navigation?.addEventListener("navigate", evento => {
    if (evento.destination.sameDocument || typeof evento.downloadRequest === "string" ||
        new URL(evento.destination.url).origin !== location.origin) return;

    if (!navegacionPendiente) iniciarNavegacion("Cargando pantalla…");
    const operacion = navegacionPendiente;
    evento.signal.addEventListener("abort", () => terminarNavegacion(operacion), { once: true });
});
window.addEventListener("pageshow", evento => {
    if (evento.persisted) terminarNavegacion();
});
window.addEventListener("pagehide", () => {
    terminarNavegacion();
    descargaPendiente?.abort();
});

function irAlAcceso() {
    const parametros = new URLSearchParams({ vencida: "true", returnUrl: location.pathname + location.search });
    iniciarNavegacion("Abriendo inicio de sesión…");
    window.location.replace(`/cuenta/entrar?${parametros}`);
}

// La descarga tiene su propio fin de espera porque el archivo no reemplaza la página.
async function descargarFactura(url) {
    if (descargaPendiente) return;
    const control = new AbortController();
    descargaPendiente = control;
    errorDescarga.textContent = "";
    const ocultar = indicarCarga("Preparando el PDF…");
    try {
        const respuesta = await fetch(url, { credentials: "same-origin", cache: "no-store", signal: control.signal });
        if (respuesta.status === 401 || (respuesta.redirected && new URL(respuesta.url).pathname === "/cuenta/entrar")) {
            irAlAcceso();
            return;
        }

        if (!respuesta.ok) {
            const mensajes = {
                403: "No tienes permiso para descargar esta factura.",
                404: "La factura o su PDF ya no están disponibles.",
                502: "No se recibió un PDF válido. Intenta de nuevo.",
                503: "El servicio de facturación no está disponible en este momento.",
                504: "El PDF tardó demasiado en responder. Intenta de nuevo."
            };
            errorDescarga.textContent = mensajes[respuesta.status] ?? "No se pudo descargar la factura. Intenta de nuevo.";
            return;
        }

        const archivo = await respuesta.blob();
        if (archivo.type !== "application/pdf" || archivo.size === 0) {
            errorDescarga.textContent = "El servidor no devolvió un PDF válido.";
            return;
        }

        const disposicion = respuesta.headers.get("Content-Disposition") ?? "";
        const nombre = /(?:^|;)\s*filename="?([^";]+)"?/i.exec(disposicion)?.[1].trim();
        const objeto = URL.createObjectURL(archivo);
        const enlace = document.createElement("a");
        enlace.href = objeto;
        enlace.download = nombre || "Factura.pdf";
        document.body.append(enlace);
        enlace.click();
        enlace.remove();
        setTimeout(() => URL.revokeObjectURL(objeto), 1000);
    } catch {
        if (!control.signal.aborted) errorDescarga.textContent = "No se pudo conectar para descargar la factura. Intenta de nuevo.";
    } finally {
        ocultar();
        descargaPendiente = undefined;
    }
}

// La consulta automática muestra su estado dentro de la tarjeta del portal.
const progreso = document.querySelector("[data-progreso]");
if (progreso) {
    const aviso = document.querySelector("[data-estado-sondeo]");
    const hora = document.querySelector("[data-hora-consulta]");
    const reloj = new Intl.DateTimeFormat("es-CR", { timeZone: "America/Costa_Rica", hour: "2-digit", minute: "2-digit", hourCycle: "h23" });
    let pendiente = false;
    let detenido = false;
    let anterior = progreso.innerHTML.trim();

    const actualizar = async () => {
        if (document.hidden || pendiente || detenido) return;
        pendiente = true;
        progreso.setAttribute("aria-busy", "true");
        const espera = setTimeout(() => {
            aviso.dataset.cargando = "";
            aviso.textContent = "Actualizando estado…";
        }, demoraCarga);

        try {
            const respuesta = await fetch(progreso.dataset.progreso, { credentials: "same-origin", cache: "no-store", redirect: "error" });
            if ([401, 403, 404].includes(respuesta.status)) {
                detenido = true;
                clearInterval(timer);
                aviso.textContent = "";
                if (respuesta.status === 401) {
                    irAlAcceso();
                } else {
                    progreso.replaceChildren();
                    aviso.textContent = respuesta.status === 403 ? "Tu cuenta ya no tiene permiso para consultar este vehículo." :
                        "El vehículo ya no está disponible en tu portal.";
                }
                return;
            }
            if (!respuesta.ok) throw new Error();

            const html = (await respuesta.text()).trim();
            if (html !== anterior) {
                const nuevo = new DOMParser().parseFromString(html, "text/html");
                progreso.replaceChildren(...nuevo.body.childNodes);
                anterior = html;
            }
            aviso.textContent = "";
            hora.textContent = reloj.format(new Date());
        } catch {
            aviso.textContent = "No se pudo actualizar el estado. Se volverá a consultar.";
        } finally {
            clearTimeout(espera);
            delete aviso.dataset.cargando;
            progreso.removeAttribute("aria-busy");
            pendiente = false;
        }
    };

    const timer = setInterval(actualizar, 5000);
    document.addEventListener("visibilitychange", actualizar);
}
