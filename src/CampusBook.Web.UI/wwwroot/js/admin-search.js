(function () {
    "use strict";

    document.addEventListener("DOMContentLoaded", function () {
        const input = document.getElementById("cbAdminSearchInput");
        const dropdown = document.getElementById("cbAdminSearchResults");

        if (!input || !dropdown) return;

        let debounceTimer = null;
        let currentItems = [];
        let activeIndex = -1;
        let lastQuery = "";

        function escapeHtml(str) {
            return String(str || "")
                .replace(/&/g, "&amp;")
                .replace(/</g, "&lt;")
                .replace(/>/g, "&gt;")
                .replace(/"/g, "&quot;");
        }

        function closeDropdown() {
            dropdown.classList.add("d-none");
            input.setAttribute("aria-expanded", "false");
            activeIndex = -1;
        }

        function openDropdown() {
            dropdown.classList.remove("d-none");
            input.setAttribute("aria-expanded", "true");
        }

        function renderResults(items, query, usedAi) {
            currentItems = items || [];
            activeIndex = -1;

            let html = "";
            if (currentItems.length === 0) {
                html += '<div class="p-3 text-center text-muted small">' +
                    '<i class="bi bi-search me-1"></i>No matches for "<strong>' + escapeHtml(query) + '</strong>".' +
                    '</div>';
            } else {
                currentItems.forEach(function (item, idx) {
                    const sectionBadge = item.section === "Permission"
                        ? "bg-warning text-dark"
                        : (item.section === "AI suggestion" ? "bg-primary" : "bg-secondary");

                    html +=
                        '<a class="cb-admin-search-item" role="option" data-idx="' + idx + '" href="' + escapeHtml(item.url) + '">' +
                        '<span class="text-primary pt-1"><i class="bi ' + escapeHtml(item.icon || "bi-arrow-right-circle") + '"></i></span>' +
                        '<div class="flex-grow-1 min-w-0">' +
                        '<div class="d-flex align-items-center justify-content-between gap-2">' +
                        '<span class="fw-bold small text-truncate">' + escapeHtml(item.title) + '</span>' +
                        '<span class="badge ' + sectionBadge + '" style="font-size:0.65rem;">' + escapeHtml(item.section) + '</span>' +
                        '</div>' +
                        '<div class="text-muted text-truncate" style="font-size:0.76rem;">' + escapeHtml(item.description) + '</div>' +
                        '</div>' +
                        '</a>';
                });
            }

            html +=
                '<div class="cb-admin-search-footer">' +
                '<span class="text-muted" style="font-size:0.72rem;"><i class="bi bi-keyboard me-1"></i>Use &uarr;/&darr; &amp; Enter</span>' +
                '<button type="button" id="cbAdminSearchAskAi" class="btn btn-link btn-sm p-0 text-decoration-none fw-semibold">' +
                '<i class="bi bi-stars me-1"></i>' + (usedAi ? "AI Checked" : "Ask AI") +
                '</button>' +
                '</div>';

            dropdown.innerHTML = html;
            openDropdown();

            const askAiBtn = document.getElementById("cbAdminSearchAskAi");
            if (askAiBtn && !usedAi) {
                askAiBtn.addEventListener("click", function (e) {
                    e.preventDefault();
                    fetchResults(lastQuery, true);
                });
            }
        }

        function setActive(index) {
            const nodes = dropdown.querySelectorAll(".cb-admin-search-item");
            nodes.forEach(function (el, i) {
                el.classList.toggle("is-active", i === index);
                if (i === index) el.scrollIntoView({ block: "nearest" });
            });
            activeIndex = index;
        }

        async function fetchResults(query, withAi) {
            const trimmed = (query || "").trim();
            lastQuery = trimmed;
            if (!trimmed) {
                closeDropdown();
                return;
            }

            try {
                const url = "/admin/search?q=" + encodeURIComponent(trimmed) + (withAi ? "&ai=true" : "");
                const resp = await fetch(url);
                if (!resp.ok) {
                    closeDropdown();
                    return;
                }
                const data = await resp.json();
                renderResults(data, trimmed, withAi);
            } catch (e) {
                closeDropdown();
            }
        }

        input.addEventListener("input", function () {
            clearTimeout(debounceTimer);
            const val = input.value;
            if (!val.trim()) {
                closeDropdown();
                return;
            }
            debounceTimer = setTimeout(function () {
                fetchResults(val, false);
            }, 200);
        });

        input.addEventListener("keydown", function (e) {
            if (dropdown.classList.contains("d-none")) return;
            if (e.key === "ArrowDown") {
                e.preventDefault();
                if (currentItems.length > 0) setActive((activeIndex + 1) % currentItems.length);
            } else if (e.key === "ArrowUp") {
                e.preventDefault();
                if (currentItems.length > 0) setActive((activeIndex - 1 + currentItems.length) % currentItems.length);
            } else if (e.key === "Enter" && activeIndex >= 0 && currentItems[activeIndex]) {
                e.preventDefault();
                window.location.href = currentItems[activeIndex].url;
            } else if (e.key === "Escape") {
                closeDropdown();
            }
        });

        document.addEventListener("keydown", function (e) {
            if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
                e.preventDefault();
                input.focus();
                input.select();
            }
        });

        document.addEventListener("click", function (e) {
            if (!dropdown.contains(e.target) && e.target !== input) {
                closeDropdown();
            }
        });
    });
})();
