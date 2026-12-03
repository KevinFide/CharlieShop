document.addEventListener("DOMContentLoaded", () => {
    const widget = document.getElementById("charlie-widget");

    if (!widget) return;

    const toggle = document.getElementById("charlie-toggle");
    const close = document.getElementById("charlie-close");
    const panel = document.getElementById("charlie-panel");
    const messages = document.getElementById("charlie-messages");
    const input = document.getElementById("charlie-input");
    const send = document.getElementById("charlie-send");

    const historyUrl = widget.dataset.historyUrl;
    const sendUrl = widget.dataset.sendUrl;

    const token = document.querySelector(
        '#charlie-antiforgery input[name="__RequestVerificationToken"]'
    )?.value;

    let historyLoaded = false;
    let sending = false;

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
        panel.classList.remove("open");
        panel.setAttribute("aria-hidden", "true");
        toggle.setAttribute("aria-expanded", "false");
    }

    function scrollToBottom() {
        messages.scrollTop = messages.scrollHeight;
    }

    function formatTime(dateValue) {
        const date = new Date(dateValue);

        if (Number.isNaN(date.getTime())) return "";

        return date.toLocaleTimeString("es-CR", {
            hour: "2-digit",
            minute: "2-digit"
        });
    }

    function addMessage(role, content, dateValue = new Date()) {
        const isUser = role === "user";

        const message = document.createElement("div");
        message.className = `charlie-message ${isUser ? "user" : "bot"}`;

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

    async function loadHistory() {
        messages.innerHTML = `
            <div class="charlie-loading">
                Cargando conversación...
            </div>
        `;

        try {
            const response = await fetch(historyUrl);

            if (!response.ok) {
                throw new Error("No fue posible recuperar el historial.");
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

            console.error("Error cargando historial:", error);
        }
    }

    async function sendMessage() {
        const messageText = input.value.trim();

        if (!messageText || sending) return;

        sending = true;
        send.disabled = true;
        input.disabled = true;

        addMessage("user", messageText);
        input.value = "";
   
        const loadingMessage = document.createElement("div");
        loadingMessage.className = "charlie-message bot";

        const typingIndicator = document.createElement("div");
        typingIndicator.className = "charlie-message-bubble charlie-typing";
        typingIndicator.textContent = "•••";
        typingIndicator.setAttribute("aria-label", "Charlie está escribiendo");

        loadingMessage.appendChild(typingIndicator);
        messages.appendChild(loadingMessage);

        scrollToBottom();
 
        try {
            const response = await fetch(sendUrl, {
                method: "POST",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": token
                },
                body: JSON.stringify({
                    mensaje: messageText
                })
            });

            const result = await response.json();

            loadingMessage.remove();

            if (!response.ok || !result.exito) {
                throw new Error(
                    result.error || "No fue posible procesar el mensaje."
                );
            }

            addMessage("assistant", result.respuesta);
        } catch (error) {
            loadingMessage.remove();

            addMessage(
                "assistant",
                error.message || "Ocurrió un error al comunicarse con Charlie."
            );

            console.error("Error enviando mensaje:", error);
        } finally {
            sending = false;
            send.disabled = false;
            input.disabled = false;
            input.focus();
        }
    }

    toggle.addEventListener("click", () => {
        if (panel.classList.contains("open")) {
            closeChat();
        } else {
            openChat();
        }
    });

    close.addEventListener("click", closeChat);

    send.addEventListener("click", sendMessage);

    input.addEventListener("keydown", event => {
        if (event.key === "Enter" && !event.shiftKey) {
            event.preventDefault();
            sendMessage();
        }
    });
});
