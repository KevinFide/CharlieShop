
document.addEventListener("DOMContentLoaded", () => {
    const widget = document.getElementById("charlie-widget");

    if (!widget) return;

    const toggle = document.getElementById("charlie-toggle");
    const close = document.getElementById("charlie-close");
    const panel = document.getElementById("charlie-panel");
    const messages = document.getElementById("charlie-messages");
    const input = document.getElementById("charlie-input");
    const send = document.getElementById("charlie-send");

    const createUrl = widget.dataset.createUrl;
    const historyUrl = widget.dataset.historyUrl;
    const sendUrl = widget.dataset.sendUrl;

    const token = document.querySelector(
        '#charlie-antiforgery input[name="__RequestVerificationToken"]'
    )?.value;

    const conversationStorageKey = "charlie_conversacion_id";

    let conversationId = null;
    let conversationPromise = null;
    let historyLoaded = false;
    let sending = false;

    function getStoredConversationId() {
        const storedId = Number(
            sessionStorage.getItem(conversationStorageKey)
        );

        return Number.isInteger(storedId) && storedId > 0
            ? storedId
            : null;
    }

    function saveConversationId(id) {
        conversationId = Number(id);

        sessionStorage.setItem(
            conversationStorageKey,
            String(conversationId)
        );
    }

    function clearConversationId() {
        conversationId = null;

        sessionStorage.removeItem(conversationStorageKey);

        historyLoaded = false;
    }

    async function createConversation() {
        if (!createUrl) {
            throw new Error(
                "No está configurada la dirección para crear conversaciones."
            );
        }

        const response = await fetch(createUrl, {
            method: "POST",
            headers: {
                "RequestVerificationToken": token
            }
        });

        const result = await response.json();

        if (!response.ok || !result.exito || !result.conversacionId) {
            throw new Error(
                result.error ||
                "No fue posible crear una conversación."
            );
        }

        saveConversationId(result.conversacionId);

        return conversationId;
    }

    async function ensureConversation() {
        if (conversationId && conversationId > 0) {
            return conversationId;
        }

        if (conversationPromise) {
            return conversationPromise;
        }

        conversationPromise = (async () => {
            const storedId = getStoredConversationId();

            if (storedId) {
                conversationId = storedId;
                return conversationId;
            }

            return await createConversation();
        })();

        try {
            return await conversationPromise;
        } finally {
            conversationPromise = null;
        }
    }

    function openChat() {
        panel.classList.add("open");
        panel.setAttribute("aria-hidden", "false");

        toggle.setAttribute("aria-expanded", "true");

        input.focus();

        if (!historyLoaded) {
            loadHistory();
        }
    }

    function closeChat() {
        // La conversación se conserva al cerrar el widget.
        panel.classList.remove("open");

        panel.setAttribute("aria-hidden", "true");

        toggle.setAttribute("aria-expanded", "false");
    }

    function scrollToBottom() {
        messages.scrollTop = messages.scrollHeight;
    }

    function formatTime(dateValue) {
        const date = new Date(dateValue);

        if (Number.isNaN(date.getTime())) {
            return "";
        }

        return date.toLocaleTimeString("es-CR", {
            hour: "2-digit",
            minute: "2-digit"
        });
    }

    function addMessage(role, content, dateValue = new Date()) {
        const isUser = role === "user";

        const message = document.createElement("div");

        message.className =
            `charlie-message ${isUser ? "user" : "bot"}`;

        const bubble = document.createElement("div");

        bubble.className = "charlie-message-bubble";

        bubble.textContent = content;

        const time = document.createElement("small");

        time.className = "charlie-message-time";

        time.textContent = formatTime(dateValue);

        message.appendChild(bubble);

        message.appendChild(time);

        messages.appendChild(message);

        scrollToBottom();

        return message;
    }

    async function requestHistory(id) {
        const separator = historyUrl.includes("?") ? "&" : "?";

        const url =
            `${historyUrl}${separator}conversacionId=${encodeURIComponent(id)}`;

        return await fetch(url);
    }

    async function loadHistory() {
        historyLoaded = false;

        messages.innerHTML = `
            <div class="charlie-loading">
                Cargando conversación...
            </div>
        `;

        try {
            let id = await ensureConversation();

            let response = await requestHistory(id);

            // Si la conversación ya no existe o no pertenece
            // al usuario, se crea una nueva.
            if ([400, 403, 404].includes(response.status)) {
                clearConversationId();

                id = await createConversation();

                response = await requestHistory(id);
            }

            if (!response.ok) {
                throw new Error(
                    "No fue posible recuperar el historial."
                );
            }

            const history = await response.json();

            messages.innerHTML = "";

            if (!Array.isArray(history) || history.length === 0) {
                addMessage(
                    "assistant",
                    "¡Hola! Soy Charlie, tu asistente virtual. ¿En qué puedo ayudarte?"
                );
            } else {
                history.forEach(message => {
                    addMessage(
                        message.rol,
                        message.contenido,
                        message.fechaCreacion
                    );
                });
            }

            historyLoaded = true;

        } catch (error) {
            messages.innerHTML = "";

            addMessage(
                "assistant",
                "No fue posible recuperar el historial. Intenta nuevamente."
            );

            console.error(
                "Error cargando historial:",
                error
            );
        }
    }

    async function sendMessage() {
        const messageText = input.value.trim();

        if (!messageText || sending) return;

        sending = true;

        send.disabled = true;

        input.disabled = true;

        let loadingMessage = null;

        try {
            const id = await ensureConversation();

            if (!historyLoaded) {
                await loadHistory();
            }

            addMessage("user", messageText);

            input.value = "";

            loadingMessage = document.createElement("div");

            loadingMessage.className = "charlie-message bot";

            const typingIndicator = document.createElement("div");

            typingIndicator.className =
                "charlie-message-bubble charlie-typing";

            typingIndicator.textContent = "•••";

            typingIndicator.setAttribute(
                "aria-label",
                "Charlie está escribiendo"
            );

            loadingMessage.appendChild(typingIndicator);

            messages.appendChild(loadingMessage);

            scrollToBottom();

            const response = await fetch(sendUrl, {
                method: "POST",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": token
                },
                body: JSON.stringify({
                    conversacionId: id,
                    mensaje: messageText
                })
            });

            const result = await response.json();

            loadingMessage.remove();

            loadingMessage = null;

            if (!response.ok || !result.exito) {
                throw new Error(
                    result.error ||
                    "No fue posible procesar el mensaje."
                );
            }

            addMessage("assistant", result.respuesta);

        } catch (error) {
            if (loadingMessage) {
                loadingMessage.remove();
            }

            addMessage(
                "assistant",
                error.message ||
                "Ocurrió un error al comunicarse con Charlie."
            );

            console.error(
                "Error enviando mensaje:",
                error
            );

        } finally {
            sending = false;

            send.disabled = false;

            input.disabled = false;

            input.focus();
        }
    }

    // Apertura y cierre del chat.
    toggle.addEventListener("click", () => {
        if (panel.classList.contains("open")) {
            closeChat();
        } else {
            openChat();
        }
    });

    close.addEventListener("click", closeChat);

    // Enviar mensaje mediante el botón.
    send.addEventListener("click", sendMessage);

    // Enviar mensaje presionando Enter.
    input.addEventListener("keydown", event => {
        if (event.key === "Enter" && !event.shiftKey) {
            event.preventDefault();

            sendMessage();
        }
    });

    // Detectar el cierre de sesión.
    function esAccionCerrarSesion(elemento) {
        if (!elemento) return false;

        const texto = (
            elemento.textContent || ""
        ).trim().toLowerCase();

        const aria = (
            elemento.getAttribute("aria-label") || ""
        ).toLowerCase();

        const titulo = (
            elemento.getAttribute("title") || ""
        ).toLowerCase();

        const href = (
            elemento.getAttribute("href") || ""
        ).toLowerCase();

        const action = (
            elemento.form?.getAttribute("action") ||
            elemento.getAttribute("action") ||
            ""
        ).toLowerCase();

        const indicador =
            `${texto} ${aria} ${titulo} ${href} ${action}`;

        return /cerrar\s*sesi[oó]n|logout|logoff|signout|sign-out|salir/.test(
            indicador
        );
    }

    document.addEventListener("click", event => {
        const elemento = event.target.closest(
            "a, button, input[type='submit'], [role='button']"
        );

        if (esAccionCerrarSesion(elemento)) {
            clearConversationId();

            conversationPromise = null;

            historyLoaded = false;
        }
    }, true);

    // Detectar formularios de cierre de sesión.
    document.addEventListener("submit", event => {
        const formulario = event.target;

        const action = (
            formulario.getAttribute("action") || ""
        ).toLowerCase();

        if (
            /logout|logoff|signout|sign-out|cerrarsesion|cerrar-sesion|salir/.test(
                action
            )
        ) {
            clearConversationId();

            conversationPromise = null;

            historyLoaded = false;
        }
    }, true);
});
