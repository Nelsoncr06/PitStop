"use strict";

const copiar = document.querySelector("[data-copiar-url]");
const estado = document.getElementById("estado-copia");
const respaldo = document.getElementById("copia-manual");
const campo = document.getElementById("url-base");

copiar.hidden = false;
copiar.addEventListener("click", async () => {
    const urlBase = new URL("./", window.location.href).href.replace(/\/$/, "");

    try {
        await navigator.clipboard.writeText(urlBase);
        respaldo.hidden = true;
        estado.textContent = "URL base copiada.";
    } catch {
        campo.value = urlBase;
        respaldo.hidden = false;
        estado.textContent = "Copia la dirección seleccionada.";
        campo.focus();
        campo.select();
    }
});

const openApi = document.querySelector("[data-openapi]");

// Presenta el contrato cuando el entorno lo publica con acceso público.
async function mostrarOpenApi() {
    try {
        const respuesta = await fetch(openApi.href, {
            headers: { Accept: "application/json" },
            credentials: "omit",
            redirect: "error"
        });

        if (!respuesta.ok || !respuesta.headers.get("content-type")?.includes("application/json"))
            return;

        const contrato = await respuesta.json();
        openApi.hidden = typeof contrato?.openapi !== "string";
    } catch {
        openApi.hidden = true;
    }
}

void mostrarOpenApi();
