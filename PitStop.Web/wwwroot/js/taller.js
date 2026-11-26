"use strict";
document.documentElement.classList.add("js");

const opener = document.querySelector("[data-abrir-menu]");
const sidebar = document.getElementById("lateral");
const backdrop = document.querySelector(".velo");

// Al abrir o cerrar el menú móvil, lleva el foco al control que continúa la navegación.
function abrirMenu(abierto) {
    document.body.classList.toggle("menu-abierto", abierto);
    opener?.setAttribute("aria-expanded", String(abierto));
    if (backdrop) {
        backdrop.hidden = !abierto;
    }
    if (abierto) {
        sidebar.querySelector("[data-cerrar-menu]")?.focus();
    } else {
        opener?.focus();
    }
}
opener?.addEventListener("click", () => abrirMenu(true));
document.querySelectorAll("[data-cerrar-menu]").forEach(b => b.addEventListener("click", () => abrirMenu(false)));
document.addEventListener("keydown", e => {
    if (!document.body.classList.contains("menu-abierto")) return;
    if (e.key === "Escape") abrirMenu(false);
    if (e.key !== "Tab") return;
    const focos = [...sidebar.querySelectorAll("a[href], button")].filter(b => b.offsetParent !== null);
    if (e.shiftKey && document.activeElement === focos[0]) {
        e.preventDefault();
        focos.at(-1).focus();
    } else if (!e.shiftKey && document.activeElement === focos.at(-1)) {
        e.preventDefault();
        focos[0].focus();
    }
});
matchMedia("(min-width:981px)").addEventListener("change", e => {
    if (e.matches && document.body.classList.contains("menu-abierto")) abrirMenu(false);
});

// El botón de visibilidad conserva la contraseña escrita y comunica su estado al lector de pantalla.
const clave = document.querySelector("[data-ver-clave]");
clave?.addEventListener("click", () => {
    const input = document.getElementById("Contrasena");
    const mostrar = input.type === "password";
    input.type = mostrar ? "text" : "password";
    clave.setAttribute("aria-label", mostrar ? "Ocultar contraseña" : "Mostrar contraseña");
    clave.setAttribute("aria-pressed", String(mostrar));
    clave.firstElementChild.className = mostrar ? "bi bi-eye-slash" : "bi bi-eye";
});

// Evita dos envíos desde el mismo formulario mientras llega la respuesta.
for (const form of document.querySelectorAll("form[method=post]")) {
    form.addEventListener("submit", event => {
        if (form.dataset.enviado || (form.dataset.confirmar && !window.confirm(form.dataset.confirmar))) {
            event.preventDefault();
            return;
        }
        form.dataset.enviado = "1";
        form.setAttribute("aria-busy", "true");
        form.querySelectorAll("button:not([type=button]), input[type=submit]").forEach(b => {
            b.disabled = true;
        });
    });
}
// El navegador puede restaurar el formulario al volver con el botón Atrás.
window.addEventListener("pageshow", () => {
    for (const form of document.querySelectorAll("form[data-enviado]")) {
        delete form.dataset.enviado;
        form.removeAttribute("aria-busy");
        form.querySelectorAll("button:disabled, input[type=submit]:disabled").forEach(b => {
            b.disabled = false;
        });
    }
});

// Conserva la opción elegida al filtrar una lista larga.
for (const input of document.querySelectorAll("[data-buscar-opcion]")) {
    const select = document.getElementById(input.dataset.buscarOpcion);
    const opciones = [...select.options].map(o => ({ valor: o.value, etiqueta: o.textContent }));
    input.addEventListener("input", () => {
        const consulta = input.value.trim().toLocaleLowerCase("es");
        const valor = select.value;
        const candidatas = opciones.filter(o => !o.valor || o.valor === valor ||
            o.etiqueta.toLocaleLowerCase("es").includes(consulta));
        select.replaceChildren(...candidatas.map(o => new Option(o.etiqueta, o.valor, false, o.valor === valor)));
    });
}

// Un cambio de búsqueda mantiene visibles los códigos ya marcados.
const filtroObd = document.querySelector("[data-filtro-obd]");
if (filtroObd) {
    const grupo = filtroObd.closest("fieldset");
    const opciones = [...grupo.querySelectorAll(".opcion-obd")].map(fila => ({
        fila,
        casilla: fila.querySelector("input"),
        texto: fila.textContent.toLocaleLowerCase("es-CR")
    }));
    const mensaje = grupo.querySelector("[data-obd-sin-resultados]");
    filtroObd.closest(".campo").hidden = false;

    const filtrar = () => {
        const consulta = filtroObd.value.trim().toLocaleLowerCase("es-CR");
        for (const { fila, casilla, texto } of opciones) {
            fila.hidden = !casilla.checked && !texto.includes(consulta);
        }
        mensaje.hidden = opciones.some(({ fila }) => !fila.hidden);
    };

    filtroObd.addEventListener("input", filtrar);
    grupo.addEventListener("change", filtrar);
}

// La referencia es obligatoria en pagos con tarjeta o transferencia.
const metodo = document.getElementById("f-metodo");
const referencia = document.getElementById("f-referencia");
if (metodo && referencia) {
    const ajustar = () => {
        referencia.required = ["Tarjeta", "Transferencia"].includes(metodo.value);
        const indicacion = document.querySelector("label[for='f-referencia'] small");
        if (indicacion) indicacion.textContent = referencia.required ? "(obligatoria)" : "(opcional)";
    };
    metodo.addEventListener("change", ajustar);
    ajustar();
}
// Las líneas de repuestos se describen sin elegir un servicio del catálogo.
const tipo = document.getElementById("f-tipo");
const servicio = document.getElementById("f-tipoServicioId");
if (tipo && servicio) {
    const ajustar = () => {
        servicio.disabled = tipo.value === "Repuesto";
        if (servicio.disabled) servicio.value = "";
    };
    tipo.addEventListener("change", ajustar);
    ajustar();
}

// El sondeo es una lectura sin renovación. Los eventos humanos de edición registran actividad por separado.
const progreso = document.querySelector("[data-progreso]");
if (progreso) {
    const aviso = document.querySelector("[data-estado-sondeo]");
    const hora = document.querySelector("[data-hora-consulta]");
    const reloj = new Intl.DateTimeFormat("es-CR", {timeZone: "America/Costa_Rica", hour: "2-digit", minute: "2-digit", hourCycle: "h23"});
    let pendiente = false;
    let anterior = progreso.innerHTML.trim();
    const actualizar = async () => {
        if (document.hidden || pendiente) return;
        pendiente = true;
        try {
            const respuesta = await fetch(progreso.dataset.progreso, { credentials: "same-origin", cache: "no-store", redirect: "error" });
            if (respuesta.status === 401) {
                clearInterval(timer);
                window.location.replace("/cuenta/entrar?vencida=true");
                return;
            }
            if (respuesta.status === 403) {
                clearInterval(timer);
                progreso.replaceChildren();
                aviso.replaceChildren("Tu sesión ya no está disponible. ");
                const link = document.createElement("a");
                link.href = "/cuenta/entrar";
                link.textContent = "Iniciar sesión";
                aviso.append(link);
                return;
            }
            if (respuesta.status === 404) {
                clearInterval(timer);
                progreso.replaceChildren();
                aviso.textContent = "El vehículo ya no está disponible en tu portal.";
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
            pendiente = false;
        }
    };
    const timer = setInterval(actualizar, 5000);
    document.addEventListener("visibilitychange", () => { if (!document.hidden) actualizar(); });
}

// Las ediciones y la navegación por teclado notifican actividad con el token antifalsificación.
const csrf = document.querySelector(".identidad input[name=__RequestVerificationToken]");
if (csrf) {
    let ultimaActividad = 0;
    let enCurso = false;
    const registrarEdicion = async evento => {
        if (!evento.isTrusted || document.hidden || enCurso || Date.now() - ultimaActividad < 15000) return;
        enCurso = true;
        ultimaActividad = Date.now();
        try {
            await fetch("/cuenta/actividad", { method: "POST", credentials: "same-origin", redirect: "error",
                headers: { "X-PitStop-CSRF": csrf.value } });
        } catch { /* El siguiente envío o navegación comprobará la sesión. */ }
        finally { enCurso = false; }
    };
    document.addEventListener("input", registrarEdicion);
    document.addEventListener("keydown", e => { if (e.key === "Tab") registrarEdicion(e); });
}

// El gráfico usa los mismos recuentos que se muestran en la leyenda accesible.
const anillo = document.querySelector("[data-anillo]");
if (anillo) {
    const ctx = anillo.getContext("2d");
    const filas = [...anillo.closest(".anillo-wrap").querySelectorAll("[data-cantidad]")];
    const total = filas.reduce((s, f) => s + Number(f.dataset.cantidad), 0);
    let angulo = -Math.PI / 2;
    for (const fila of filas) {
        const siguiente = angulo + Number(fila.dataset.cantidad) * Math.PI * 2 / total;
        if (siguiente > angulo) {
            ctx.beginPath();
            ctx.arc(87.5, 87.5, 68, angulo, siguiente);
            ctx.strokeStyle = getComputedStyle(fila.querySelector(".punto")).backgroundColor;
            ctx.lineWidth = 22;
            ctx.stroke();
        }
        angulo = siguiente;
    }
}
// Redibuja los seis meses al cambiar el tamaño disponible o la densidad de pantalla.
const barras = document.querySelector("[data-barras]");
if (barras) {
    const dibujar = () => {
        const ctx = barras.getContext("2d");
        const datos = [...document.querySelectorAll(".meses [data-cantidad]")].map(x => Number(x.dataset.cantidad));
        const ancho = Math.max(1, barras.clientWidth), alto = Math.max(1, barras.clientHeight);
        const escala = devicePixelRatio || 1;
        barras.width = ancho * escala;
        barras.height = alto * escala;
        ctx.scale(escala, escala);
        const max = Math.max(1, ...datos), columna = ancho / Math.max(1, datos.length);
        ctx.strokeStyle = "#e3eaf1";
        for (let i = 0; i < 4; i++) {
            const y = 4 + i * (alto - 7) / 3;
            ctx.beginPath();
            ctx.moveTo(0, y);
            ctx.lineTo(ancho, y);
            ctx.stroke();
        }
        datos.forEach((n, i) => {
            const h = n / max * (alto - 9);
            ctx.fillStyle = i === datos.length - 1 ? "#155bc0" : "#82afea";
            ctx.beginPath();
            ctx.roundRect(i * columna + columna * .27, alto - 3 - h, columna * .46, h, Math.min(4, h / 2));
            ctx.fill();
        });
    };
    new ResizeObserver(dibujar).observe(barras);
}
