
document.addEventListener("DOMContentLoaded", () => {
    const form = document.getElementById("clientEditForm");
    if (!form) return;

    const messageBox = document.getElementById("clientSystemMessage");
    const firstName = document.getElementById("Nombre");
    const lastName = document.getElementById("Apellido");
    const identification = document.getElementById("Identificacion");
    const phone = document.getElementById("Telefono");
    const email = document.getElementById("Email");
    const previewName = document.getElementById("clientPreviewName");
    const previewAvatar = document.getElementById("clientPreviewAvatar");

    function updatePreview() {
        const first = firstName ? firstName.value.trim() : "";
        const last = lastName ? lastName.value.trim() : "";
        const fullName = `${first} ${last}`.trim();

        if (previewName) {
            previewName.textContent = fullName || "Nombre del cliente";
        }

        if (previewAvatar) {
            const initials = `${first.charAt(0)}${last.charAt(0)}`.toUpperCase();
            previewAvatar.textContent = initials || "CL";
        }
    }

    function clearFieldErrors() {
        form.querySelectorAll(".is-invalid").forEach(field => {
            field.classList.remove("is-invalid");
            field.removeAttribute("aria-invalid");
        });
    }

    function clearSystemMessage() {
        if (messageBox) {
            messageBox.hidden = true;
            messageBox.textContent = "";
        }

        clearFieldErrors();
    }

    function showSystemMessage(message, field) {
        if (!messageBox) return;

        messageBox.replaceChildren();

        const heading = document.createElement("strong");
        heading.textContent = "No se pudieron validar los datos";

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

    function keepDigitsOnly(field, maxLength) {
        if (!field) return;

        field.value = field.value
            .replace(/[^0-9]/g, "")
            .slice(0, maxLength);
    }

    if (firstName) {
        firstName.addEventListener("input", updatePreview);
    }

    if (lastName) {
        lastName.addEventListener("input", updatePreview);
    }

    if (identification) {
        identification.addEventListener("input", () => {
            keepDigitsOnly(identification, 9);
            clearSystemMessage();
        });
    }

    if (phone) {
        phone.addEventListener("input", () => {
            keepDigitsOnly(phone, 8);
            clearSystemMessage();
        });
    }

    [firstName, lastName, email].forEach(field => {
        if (field) {
            field.addEventListener("input", clearSystemMessage);
        }
    });

    form.addEventListener("submit", event => {
        clearSystemMessage();

        if (!firstName || !firstName.value.trim()) {
            event.preventDefault();
            showSystemMessage(
                "Ingrese el nombre del cliente.",
                firstName
            );
            return;
        }

        if (!lastName || !lastName.value.trim()) {
            event.preventDefault();
            showSystemMessage(
                "Ingrese el apellido del cliente.",
                lastName
            );
            return;
        }

        const idValue = identification
            ? identification.value.trim()
            : "";

        if (idValue && !/^\d{9}$/.test(idValue)) {
            event.preventDefault();

            showSystemMessage(
                "La identificación debe contener exactamente 9 dígitos numéricos, sin guiones.",
                identification
            );
            return;
        }

        const phoneValue = phone
            ? phone.value.trim()
            : "";

        if (phoneValue && !/^\d{8}$/.test(phoneValue)) {
            event.preventDefault();

            showSystemMessage(
                "El teléfono debe contener exactamente 8 dígitos numéricos, sin guiones.",
                phone
            );
            return;
        }

        const emailValue = email
            ? email.value.trim()
            : "";

        if (
            emailValue &&
            !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(emailValue)
        ) {
            event.preventDefault();

            showSystemMessage(
                "Ingrese una dirección de correo electrónico válida.",
                email
            );
        }
    });
});
