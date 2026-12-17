
document.addEventListener("DOMContentLoaded", function () {
    const input = document.getElementById("ImagenArchivo");
    const preview = document.getElementById("productImagePreview");
    const fileInfo = document.getElementById("productImageFileInfo");
    const error = document.getElementById("productImageError");
    const removeButton = document.getElementById("removeProductImage");
    const form = document.getElementById("productCreateForm");

    // El control de imagen solo está disponible para administradores.
    if (!input || !preview || !fileInfo || !error || !removeButton || !form) {
        return;
    }

    const maxBytes = 5 * 1024 * 1024;
    const allowedExtensions = /\.(jpg|jpeg|png|webp|gif|bmp)$/i;
    let currentUrl = null;

    function showError(message) {
        error.textContent = message || "";
        error.style.display = message ? "block" : "none";
    }

    function clearPreview() {
        if (currentUrl) {
            URL.revokeObjectURL(currentUrl);
            currentUrl = null;
        }

        const placeholder = document.createElement("div");
        placeholder.className = "image-placeholder";

        const icon = document.createElement("i");
        icon.className = "bi bi-image";
        icon.setAttribute("aria-hidden", "true");

        const title = document.createElement("strong");
        title.textContent = "Vista previa";

        const description = document.createElement("span");
        description.textContent = "La imagen aparecerá aquí";

        placeholder.append(icon, title, description);
        preview.replaceChildren(placeholder);

        fileInfo.textContent = "No se ha seleccionado ninguna imagen.";
        removeButton.hidden = true;
    }

    input.addEventListener("change", function () {
        showError("");

        const file = input.files && input.files[0];

        if (!file) {
            clearPreview();
            return;
        }

        if (!allowedExtensions.test(file.name)) {
            input.value = "";
            clearPreview();
            showError("Formato no válido. Seleccioná una imagen JPG, JPEG, PNG, WEBP, GIF o BMP.");
            input.focus();
            return;
        }

        if (file.size === 0 || file.size > maxBytes) {
            input.value = "";
            clearPreview();
            showError("La imagen debe contener datos y no superar los 5 MB.");
            input.focus();
            return;
        }

        if (currentUrl) {
            URL.revokeObjectURL(currentUrl);
        }

        currentUrl = URL.createObjectURL(file);

        const image = document.createElement("img");
        image.src = currentUrl;
        image.alt = "Vista previa de la imagen del producto";

        image.addEventListener("error", function () {
            showError("No fue posible mostrar la vista previa de esta imagen.");
        });

        preview.replaceChildren(image);

        fileInfo.textContent =
            file.name + " · " + (file.size / (1024 * 1024)).toFixed(2) + " MB";

        removeButton.hidden = false;
    });

    removeButton.addEventListener("click", function () {
        input.value = "";
        showError("");
        clearPreview();
        input.focus();
    });

    form.addEventListener("submit", function (event) {
        const file = input.files && input.files[0];

        if (!file) {
            return;
        }

        if (!allowedExtensions.test(file.name) || file.size === 0 || file.size > maxBytes) {
            event.preventDefault();
            showError("Revisá el formato y el tamaño de la imagen antes de continuar.");
            input.focus();
        }
    });

    window.addEventListener("beforeunload", function () {
        if (currentUrl) {
            URL.revokeObjectURL(currentUrl);
        }
    });
});
