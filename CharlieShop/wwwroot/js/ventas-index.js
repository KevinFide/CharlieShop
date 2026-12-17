
document.addEventListener("DOMContentLoaded", function () {
    const searchInput = document.getElementById("searchSale");
    const searchButton = document.getElementById("searchSaleButton");
    const statusFilter = document.getElementById("saleStatusFilter");
    const paginationInfo = document.getElementById("salesPaginationInfo");
    const paginationControls = document.getElementById("salesPaginationControls");
    const pageSizeSelect = document.getElementById("salesPageSize");
    const tbody = document.getElementById("salesHistoryBody");

    const rows = Array.from(
        document.querySelectorAll(".sales-history-row")
    );

    const emptyRow = document.querySelector(".sales-empty-row");

    let currentPage = 1;
    let pageSize = Number(pageSizeSelect?.value || 10);
    let filteredRows = rows.slice();

    function openSaleDetail(row) {
        const detailUrl = row.dataset.detailUrl;
        if (!detailUrl) return;

        row.classList.add("sales-history-row-selected");

        window.setTimeout(function () {
            window.location.href = detailUrl;
        }, 160);
    }

    rows.forEach(function (row) {
        row.addEventListener("click", function () {
            openSaleDetail(row);
        });

        row.addEventListener("keydown", function (event) {
            if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                openSaleDetail(row);
            }
        });
    });

    function createPageButton(label, page, disabled, active, ariaLabel) {
        const li = document.createElement("li");

        li.className = "page-item" +
            (disabled ? " disabled" : "") +
            (active ? " active" : "");

        const button = document.createElement("button");

        button.type = "button";
        button.className = "page-link";
        button.textContent = label;

        if (ariaLabel) {
            button.setAttribute("aria-label", ariaLabel);
        }

        if (disabled || active) {
            button.disabled = true;
        }

        if (!disabled && !active) {
            button.addEventListener("click", function () {
                currentPage = page;
                renderPage();
            });
        }

        li.appendChild(button);
        return li;
    }

    function renderPagination(totalPages) {
        if (!paginationControls) return;

        paginationControls.innerHTML = "";

        paginationControls.appendChild(
            createPageButton(
                "Anterior",
                currentPage - 1,
                currentPage <= 1,
                false,
                "Página anterior"
            )
        );

        let startPage = Math.max(1, currentPage - 2);
        let endPage = Math.min(totalPages, currentPage + 2);

        if (startPage > 1) {
            paginationControls.appendChild(
                createPageButton(
                    "1",
                    1,
                    false,
                    currentPage === 1,
                    "Página 1"
                )
            );

            if (startPage > 2) {
                const dots = document.createElement("li");
                dots.className = "page-item disabled";

                const span = document.createElement("span");
                span.className = "page-link";
                span.textContent = "…";

                dots.appendChild(span);
                paginationControls.appendChild(dots);
            }
        }

        for (let page = startPage; page <= endPage; page++) {
            if (page === 1 && startPage > 1) continue;

            paginationControls.appendChild(
                createPageButton(
                    String(page),
                    page,
                    false,
                    page === currentPage,
                    "Página " + page
                )
            );
        }

        if (endPage < totalPages) {
            if (endPage < totalPages - 1) {
                const dots = document.createElement("li");
                dots.className = "page-item disabled";

                const span = document.createElement("span");
                span.className = "page-link";
                span.textContent = "…";

                dots.appendChild(span);
                paginationControls.appendChild(dots);
            }

            paginationControls.appendChild(
                createPageButton(
                    String(totalPages),
                    totalPages,
                    false,
                    currentPage === totalPages,
                    "Página " + totalPages
                )
            );
        }

        paginationControls.appendChild(
            createPageButton(
                "Siguiente",
                currentPage + 1,
                currentPage >= totalPages,
                false,
                "Página siguiente"
            )
        );
    }

    function renderPage() {
        const total = filteredRows.length;

        const totalPages = Math.max(
            1,
            Math.ceil(total / pageSize)
        );

        if (currentPage > totalPages) {
            currentPage = totalPages;
        }

        if (currentPage < 1) {
            currentPage = 1;
        }

        const startIndex = total === 0
            ? 0
            : (currentPage - 1) * pageSize;

        const endIndex = Math.min(
            startIndex + pageSize,
            total
        );

        const visibleRows = new Set(
            filteredRows.slice(startIndex, endIndex)
        );

        rows.forEach(function (row) {
            row.hidden = !visibleRows.has(row);
        });

        if (emptyRow) {
            emptyRow.hidden = rows.length !== 0;
        }

        let filteredEmptyRow = document.getElementById(
            "salesFilteredEmptyRow"
        );

        if (total === 0 && rows.length > 0) {
            if (!filteredEmptyRow) {
                filteredEmptyRow = document.createElement("tr");
                filteredEmptyRow.id = "salesFilteredEmptyRow";

                filteredEmptyRow.innerHTML = `
                    <td colspan="7">
                        <div class="sales-history-placeholder">
                            <div class="sales-history-empty-icon">
                                <i class="bi bi-search"></i>
                            </div>
                            <strong>No se encontraron ventas</strong>
                            <span>Intente con otro código, cliente, vendedor o estado.</span>
                        </div>
                    </td>`;

                if (tbody) {
                    tbody.appendChild(filteredEmptyRow);
                }
            }

            filteredEmptyRow.hidden = false;
        } else if (filteredEmptyRow) {
            filteredEmptyRow.hidden = true;
        }

        if (paginationInfo) {
            const from = total === 0 ? 0 : startIndex + 1;
            const to = total === 0 ? 0 : endIndex;

            paginationInfo.textContent =
                `Mostrando ${from}–${to} de ${total} ventas`;
        }

        renderPagination(totalPages);
    }

    function filterSales() {
        const searchTerm = (
            searchInput?.value || ""
        ).trim().toLocaleLowerCase();

        const selectedStatus = (
            statusFilter?.value || ""
        ).trim().toLocaleLowerCase();

        filteredRows = rows.filter(function (row) {
            const saleCode = (
                row.dataset.saleCode || ""
            ).toLocaleLowerCase();

            const saleId = (
                row.dataset.saleId || ""
            ).toLocaleLowerCase();

            const client = (
                row.dataset.client || ""
            ).toLocaleLowerCase();

            const seller = (
                row.dataset.seller || ""
            ).toLocaleLowerCase();

            const status = (
                row.dataset.status || ""
            ).toLocaleLowerCase();

            const matchesSearch = !searchTerm ||
                saleCode.includes(searchTerm) ||
                ("#" + saleCode).includes(searchTerm) ||
                saleId.includes(searchTerm) ||
                ("#" + saleId).includes(searchTerm) ||
                client.includes(searchTerm) ||
                seller.includes(searchTerm);

            const matchesStatus =
                !selectedStatus || status === selectedStatus;

            return matchesSearch && matchesStatus;
        });

        currentPage = 1;
        renderPage();
    }

    if (searchButton) {
        searchButton.addEventListener("click", filterSales);
    }

    if (searchInput) {
        searchInput.addEventListener("input", filterSales);

        searchInput.addEventListener("keydown", function (event) {
            if (event.key === "Enter") {
                event.preventDefault();
                filterSales();
            }
        });
    }

    if (statusFilter) {
        statusFilter.addEventListener("change", filterSales);
    }

    if (pageSizeSelect) {
        pageSizeSelect.addEventListener("change", function () {
            pageSize = Number(pageSizeSelect.value) || 10;
            currentPage = 1;
            renderPage();
        });
    }

    filterSales();
});
