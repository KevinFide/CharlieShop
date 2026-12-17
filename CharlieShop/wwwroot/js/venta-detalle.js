
document.addEventListener("DOMContentLoaded", function () {
    const modal = document.getElementById("cancelSaleModal");
    const openButton = document.getElementById("openCancelModal");
    const closeButton = document.getElementById("closeCancelModal");
    const confirmButton = document.getElementById("confirmCancelSale");
    const form = document.getElementById("cancelSaleForm");
    const reason = document.getElementById("cancelSaleReason");

    if (!modal || !openButton || !closeButton ||
        !confirmButton || !form || !reason) {
        return;
    }

    let previousFocus = null;

    function openModal() {
        previousFocus = document.activeElement;
        modal.classList.add("is-visible");
        modal.setAttribute("aria-hidden", "false");
        document.body.style.overflow = "hidden";
        reason.focus();
    }

    function closeModal() {
        modal.classList.remove("is-visible");
        modal.setAttribute("aria-hidden", "true");
        document.body.style.overflow = "";

        if (previousFocus && typeof previousFocus.focus === "function") {
            previousFocus.focus();
        } else {
            openButton.focus();
        }
    }

    openButton.addEventListener("click", openModal);
    closeButton.addEventListener("click", closeModal);

    modal.addEventListener("click", function (event) {
        if (event.target === modal) {
            closeModal();
        }
    });

    document.addEventListener("keydown", function (event) {
        if (!modal.classList.contains("is-visible")) return;

        if (event.key === "Escape") {
            event.preventDefault();
            closeModal();
            return;
        }

        if (event.key === "Tab") {
            const focusable = Array.from(
                modal.querySelectorAll(
                    'button:not([disabled]), textarea:not([disabled]), input:not([disabled]), a[href], [tabindex]:not([tabindex="-1"])'
                )
            ).filter(element => element.offsetParent !== null);

            if (focusable.length === 0) return;

            const first = focusable[0];
            const last = focusable[focusable.length - 1];

            if (event.shiftKey && document.activeElement === first) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && document.activeElement === last) {
                event.preventDefault();
                first.focus();
            }
        }
    });

    reason.addEventListener("input", function () {
        reason.setCustomValidity("");
    });

    function validateReason() {
        reason.value = reason.value.trim();

        reason.setCustomValidity(
            reason.value ? "" : "Indique el motivo de la anulación."
        );

        return form.reportValidity();
    }

    form.addEventListener("submit", function (event) {
        if (!validateReason()) {
            event.preventDefault();
            return;
        }

        confirmButton.disabled = true;

        confirmButton.innerHTML =
            '<span class="spinner-border spinner-border-sm me-2" aria-hidden="true"></span>Procesando...';
    });

    confirmButton.addEventListener("click", function () {
        if (validateReason()) {
            form.requestSubmit();
        }
    });
});
