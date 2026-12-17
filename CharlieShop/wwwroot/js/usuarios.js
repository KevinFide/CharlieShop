
/* Charlie Shop - Administración de usuarios
   JavaScript externo para evitar que Razor procese comentarios JSDoc.
*/

"use strict";

document.addEventListener("DOMContentLoaded", function () {
    const tablaElement = document.getElementById("tablaUsuarios");
    const tablaUsuarios = tablaElement instanceof HTMLTableElement ? tablaElement : null;

    const buscarElement = document.getElementById("buscarUsuario");
    const buscarUsuario = buscarElement instanceof HTMLInputElement ? buscarElement : null;

    const pageSizeElement = document.getElementById("pageSize");
    const pageSizeSelect = pageSizeElement instanceof HTMLSelectElement ? pageSizeElement : null;
    const paginationInfo = document.getElementById("paginationInfo");
    const paginationButtons = document.getElementById("paginationButtons");

    let paginaActual = 1;
    let usuariosPorPagina = pageSizeSelect
        ? Number.parseInt(pageSizeSelect.value, 10)
        : 10;

    /** @type {HTMLTableRowElement[]} */
    const filasUsuarios = tablaUsuarios
        ? Array.from(tablaUsuarios.querySelectorAll("tbody tr"))
        : [];

    function obtenerUsuariosFiltrados() {
        const texto = buscarUsuario
            ? buscarUsuario.value.trim().toLocaleLowerCase()
            : "";

        return filasUsuarios.filter(function (fila) {
            return (fila.textContent || "").toLocaleLowerCase().includes(texto);
        });
    }

    /**
     * @param {string | number} texto
     * @param {number} pagina
     * @param {{ activo?: boolean, deshabilitado?: boolean }} [opciones]
     */
    function crearBotonPagina(texto, pagina, opciones = {}) {
        if (!(paginationButtons instanceof HTMLElement)) return;

        const boton = document.createElement("button");
        boton.type = "button";
        boton.className = "pagination-btn";
        boton.textContent = String(texto);

        if (opciones.activo) {
            boton.classList.add("active");
            boton.setAttribute("aria-current", "page");
        }

        boton.disabled = Boolean(opciones.deshabilitado);

        if (!boton.disabled && !opciones.activo) {
            boton.addEventListener("click", function () {
                paginaActual = pagina;
                actualizarPaginacion();
            });
        }

        paginationButtons.appendChild(boton);
    }

    function actualizarPaginacion() {
        if (!(tablaUsuarios instanceof HTMLTableElement) ||
            !(paginationInfo instanceof HTMLElement) ||
            !(paginationButtons instanceof HTMLElement)) {
            return;
        }

        const usuariosFiltrados = obtenerUsuariosFiltrados();
        const totalUsuarios = usuariosFiltrados.length;
        const totalPaginas = Math.max(
            1,
            Math.ceil(totalUsuarios / usuariosPorPagina)
        );

        paginaActual = Math.min(paginaActual, totalPaginas);

        const inicio = totalUsuarios === 0
            ? 0
            : (paginaActual - 1) * usuariosPorPagina;

        const fin = Math.min(inicio + usuariosPorPagina, totalUsuarios);

        filasUsuarios.forEach(function (fila) {
            fila.style.display = "none";
        });

        usuariosFiltrados.slice(inicio, fin).forEach(function (fila) {
            fila.style.display = "";
        });

        paginationInfo.textContent =
            `Mostrando ${totalUsuarios === 0 ? 0 : inicio + 1}–${fin} de ${totalUsuarios} usuarios`;

        paginationButtons.innerHTML = "";

        crearBotonPagina("«", paginaActual - 1, {
            deshabilitado: paginaActual === 1
        });

        for (let pagina = 1; pagina <= totalPaginas; pagina += 1) {
            crearBotonPagina(pagina, pagina, {
                activo: pagina === paginaActual
            });
        }

        crearBotonPagina("»", paginaActual + 1, {
            deshabilitado: paginaActual === totalPaginas
        });
    }

    if (buscarUsuario instanceof HTMLInputElement) {
        buscarUsuario.addEventListener("input", function () {
            paginaActual = 1;
            actualizarPaginacion();
        });
    }

    if (pageSizeSelect instanceof HTMLSelectElement) {
        pageSizeSelect.addEventListener("change", function () {
            const cantidad = Number.parseInt(pageSizeSelect.value, 10);
            usuariosPorPagina = Number.isFinite(cantidad) && cantidad > 0
                ? cantidad
                : 10;
            paginaActual = 1;
            actualizarPaginacion();
        });
    }

    actualizarPaginacion();

    /**
     * @param {number | string} id
     * @param {string} nombre
     * @param {boolean} estado
     */
    function abrirModalEstado(id, nombre, estado) {
        const usuarioId = document.getElementById("estadoUsuarioId");
        const usuarioEstado = document.getElementById("estadoUsuarioEstado");
        const modal = document.getElementById("estadoUsuarioModal");
        const icon = document.getElementById("estadoModalIcon");
        const titulo = document.getElementById("estadoModalTitulo");
        const mensaje = document.getElementById("estadoModalMensaje");
        const confirmar = document.getElementById("estadoModalConfirmar");

        if (!(usuarioId instanceof HTMLInputElement) ||
            !(usuarioEstado instanceof HTMLInputElement) ||
            !(modal instanceof HTMLElement) ||
            !(icon instanceof HTMLElement) ||
            !(titulo instanceof HTMLElement) ||
            !(mensaje instanceof HTMLElement) ||
            !(confirmar instanceof HTMLElement)) {
            return;
        }

        usuarioId.value = String(id);
        usuarioEstado.value = String(estado);

        if (estado) {
            icon.classList.add("activar");
            icon.innerHTML = '<i class="bi bi-person-check"></i>';
            titulo.textContent = "Activar usuario";
            mensaje.textContent = `¿Desea volver a activar a ${nombre}?`;
            confirmar.value = "Activar usuario";
        } else {
            icon.classList.remove("activar");
            icon.innerHTML = '<i class="bi bi-person-x"></i>';
            titulo.textContent = "Desactivar usuario";
            mensaje.textContent = `¿Está seguro de que desea desactivar a ${nombre}?`;
            confirmar.value = "Desactivar usuario";
        }

        modal.classList.add("active");
    }

    function cerrarModalEstado() {
        const modal = document.getElementById("estadoUsuarioModal");
        if (modal instanceof HTMLElement) {
            modal.classList.remove("active");
        }
    }

    /**
     * @param {number | string} id
     * @param {string} nombre
     */
    function abrirModalContrasena(id, nombre) {
        const usuarioId = document.getElementById("contrasenaUsuarioId");
        const nombreUsuario = document.getElementById("contrasenaUsuarioNombre");
        const nuevaContrasena = document.getElementById("nuevaContrasena");
        const confirmarContrasena = document.getElementById("confirmarContrasena");
        const error = document.getElementById("contrasenaError");
        const modal = document.getElementById("contrasenaUsuarioModal");

        if (!(usuarioId instanceof HTMLInputElement) ||
            !(nombreUsuario instanceof HTMLElement) ||
            !(nuevaContrasena instanceof HTMLInputElement) ||
            !(confirmarContrasena instanceof HTMLInputElement) ||
            !(error instanceof HTMLElement) ||
            !(modal instanceof HTMLElement)) {
            return;
        }

        usuarioId.value = String(id);
        nombreUsuario.textContent = `Cambiar contraseña de ${nombre}`;
        nuevaContrasena.value = "";
        confirmarContrasena.value = "";
        error.classList.remove("active");
        modal.classList.add("active");
    }

    function cerrarModalContrasena() {
        const modal = document.getElementById("contrasenaUsuarioModal");
        if (modal instanceof HTMLElement) {
            modal.classList.remove("active");
        }
    }

    /**
     * @param {string} id
     * @param {HTMLButtonElement} boton
     */
    function alternarContrasena(id, boton) {
        const input = document.getElementById(id);
        const icon = boton.querySelector("i");

        if (!(input instanceof HTMLInputElement) ||
            !(icon instanceof HTMLElement)) {
            return;
        }

        const mostrar = input.type === "password";
        input.type = mostrar ? "text" : "password";
        icon.className = mostrar ? "bi bi-eye-slash" : "bi bi-eye";

        boton.setAttribute("aria-pressed", String(mostrar));

        const etiqueta = boton.dataset.inputId === "nuevaContrasena"
            ? "nueva contraseña"
            : "confirmación de contraseña";

        boton.setAttribute(
            "aria-label",
            mostrar ? `Ocultar ${etiqueta}` : `Mostrar ${etiqueta}`
        );
    }

    // Delegación de eventos para los controles de la tabla y los modales.
    document.addEventListener("click", function (event) {
        const origen = event.target;
        if (!(origen instanceof Element)) return;

        const control = origen.closest("[data-action]");
        if (!(control instanceof HTMLElement)) return;

        const accion = control.dataset.action;

        if (accion === "abrir-contrasena") {
            abrirModalContrasena(
                control.dataset.userId || "",
                control.dataset.userName || ""
            );
        } else if (accion === "cambiar-estado") {
            abrirModalEstado(
                control.dataset.userId || "",
                control.dataset.userName || "",
                control.dataset.userState === "true"
            );
        } else if (accion === "cerrar-estado") {
            cerrarModalEstado();
        } else if (accion === "cerrar-contrasena") {
            cerrarModalContrasena();
        } else if (accion === "alternar-contrasena") {
            const inputId = control.dataset.inputId;
            if (inputId && control instanceof HTMLButtonElement) {
                alternarContrasena(inputId, control);
            }
        }
    });

    const cambiarContrasenaForm = document.getElementById("cambiarContrasenaForm");

    if (cambiarContrasenaForm instanceof HTMLFormElement) {
        cambiarContrasenaForm.addEventListener("submit", function (event) {
            const nuevaInput = document.getElementById("nuevaContrasena");
            const confirmarInput = document.getElementById("confirmarContrasena");
            const error = document.getElementById("contrasenaError");

            if (!(nuevaInput instanceof HTMLInputElement) ||
                !(confirmarInput instanceof HTMLInputElement) ||
                !(error instanceof HTMLElement)) {
                event.preventDefault();
                return;
            }

            const nueva = nuevaInput.value.trim();
            const confirmar = confirmarInput.value.trim();

            if (nueva === "" || confirmar === "") {
                event.preventDefault();
                error.textContent = "Debe completar ambos campos de contraseña.";
                error.classList.add("active");
                return;
            }

            if (nueva !== confirmar) {
                event.preventDefault();
                error.textContent = "Las contraseñas no coinciden.";
                error.classList.add("active");
                return;
            }

            error.classList.remove("active");
        });
    }
});
