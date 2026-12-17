
document.addEventListener("DOMContentLoaded", () => {
    const form = document.getElementById("paymentForm");
    if (!form) return;

    const amount = document.getElementById("Monto");
    const method = document.getElementById("MetodoPago");
    const messageBox = document.getElementById("paymentSystemMessage");
    const submitButton = form.querySelector('button[type="submit"]');

    function clearErrors() {
        [amount, method].forEach(field => {
            if (!field) return;
            field.classList.remove("is-invalid");
            field.removeAttribute("aria-invalid");
        });

        if (messageBox) {
            messageBox.hidden = true;
            messageBox.replaceChildren();
        }
    }

    function showError(message, field) {
        if (!messageBox) return;

        messageBox.replaceChildren();

        const heading = document.createElement("strong");
        heading.textContent = "No se pudo registrar el pago";

        const description = document.createElement("span");
        description.textContent = message;

        messageBox.append(heading, description);
        messageBox.hidden = false;

        if (field) {
            field.classList.add("is-invalid");
            field.setAttribute("aria-invalid", "true");
            field.focus();
        }

        messageBox.scrollIntoView({
            behavior: "smooth",
            block: "nearest"
        });
    }

    [amount, method].forEach(field => {
        if (!field) return;

        field.addEventListener("input", clearErrors);
        field.addEventListener("change", clearErrors);
    });

    form.addEventListener("submit", event => {
        event.preventDefault();
        clearErrors();

        const value = Number(amount?.value);
        const max = Number(amount?.getAttribute("max"));

        if (
            !amount ||
            amount.value.trim() === "" ||
            !Number.isFinite(value) ||
            value <= 0
        ) {
            showError(
                "Ingrese un monto de pago válido, mayor que cero.",
                amount
            );
            return;
        }

        if (!Number.isFinite(max) || max <= 0) {
            showError(
                "No fue posible determinar el saldo disponible. Actualice la página e inténtelo nuevamente."
            );
            return;
        }

        if (value > max) {
            showError(
                `El monto no puede superar el saldo pendiente de ${max.toLocaleString("es-CR", {
                    minimumFractionDigits: 2,
                    maximumFractionDigits: 2
                })}.`,
                amount
            );
            return;
        }

        if (!method || !method.value) {
            showError(
                "Seleccione un método de pago para continuar.",
                method
            );
            return;
        }

        if (submitButton) {
            submitButton.disabled = true;
            submitButton.setAttribute("aria-busy", "true");
        }

        form.submit();
    });
});
