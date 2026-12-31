(function () {
    "use strict";

    const STORAGE_KEY = "cb-book-assistant-history";
    const ENDPOINT = "/ai/book-assistant";
    const MAX_HISTORY = 10;

    document.addEventListener("DOMContentLoaded", function () {
        const launcher = document.getElementById("cbAssistantLauncher");
        const panel = document.getElementById("cbAssistantPanel");
        const closeBtn = document.getElementById("cbAssistantClose");
        const clearBtn = document.getElementById("cbAssistantClear");
        const form = document.getElementById("cbAssistantForm");
        const input = document.getElementById("cbAssistantInput");
        const sendBtn = document.getElementById("cbAssistantSend");
        const messagesEl = document.getElementById("cbAssistantMessages");

        if (!launcher || !panel || !form || !input || !messagesEl) return;

        let history = loadHistory();

        function loadHistory() {
            try {
                const raw = sessionStorage.getItem(STORAGE_KEY);
                const arr = JSON.parse(raw || "[]");
                return Array.isArray(arr) ? arr.slice(-MAX_HISTORY) : [];
            } catch (e) {
                return [];
            }
        }

        function saveHistory() {
            try {
                sessionStorage.setItem(STORAGE_KEY, JSON.stringify(history.slice(-MAX_HISTORY)));
            } catch (e) { }
        }

        function escapeHtml(str) {
            return String(str || "")
                .replace(/&/g, "&amp;")
                .replace(/</g, "&lt;")
                .replace(/>/g, "&gt;")
                .replace(/"/g, "&quot;");
        }

        function formatCondition(val) {
            const map = { 1: "New", 2: "Good", 3: "Fair", 4: "Poor" };
            return map[val] || String(val || "");
        }

        function formatExchangeType(val) {
            const map = { 1: "Sale", 2: "Exchange", 3: "Donation", 4: "Exclusive Auction" };
            return map[val] || String(val || "");
        }

        function renderMessages() {
            messagesEl.innerHTML = "";
            if (history.length === 0) {
                const welcome = document.createElement("div");
                welcome.className = "cb-assistant-msg bot";
                welcome.innerHTML =
                    '<div class="fw-semibold mb-1"><i class="bi bi-stars text-primary me-1"></i>Hi! Looking for a course textbook?</div>' +
                    '<div class="small text-muted">Tell me the subject, max price in ৳, condition, or whether you want to exchange. I will search live CampusBook listings.</div>';
                messagesEl.appendChild(welcome);
                return;
            }

            history.forEach(function (item) {
                const wrap = document.createElement("div");
                wrap.className = "cb-assistant-msg " + (item.role === "user" ? "user" : "bot");

                if (item.role === "user") {
                    wrap.textContent = item.text;
                } else {
                    const badgeLabel = item.usedAi ? "AI" : "Smart search";
                    const badgeClass = item.usedAi ? "bg-primary" : "bg-secondary";
                    let html =
                        '<div class="d-flex justify-content-between align-items-center mb-1">' +
                        '<span class="badge ' + badgeClass + '" style="font-size:0.65rem;">' + badgeLabel + '</span>' +
                        '</div>' +
                        '<div>' + escapeHtml(item.text) + '</div>';

                    if (Array.isArray(item.appliedFilters) && item.appliedFilters.length > 0) {
                        html += '<div class="d-flex flex-wrap gap-1 mt-2">';
                        item.appliedFilters.forEach(function (f) {
                            html += '<span class="badge badge-neu-inset" style="font-size:0.66rem;">' + escapeHtml(f) + '</span>';
                        });
                        html += '</div>';
                    }

                    if (Array.isArray(item.books) && item.books.length > 0) {
                        item.books.forEach(function (b) {
                            const typeStr = formatExchangeType(b.exchangeType);
                            const condStr = formatCondition(b.condition);
                            const priceStr = (b.exchangeType === 2 || typeStr === "Exchange")
                                ? "Exchange"
                                : (b.isExclusive ? "Auction • ৳" + Number(b.price || 0).toLocaleString() : "৳" + Number(b.price || 0).toLocaleString());

                            html +=
                                '<a class="cb-assistant-book-card" href="/books/details/' + encodeURIComponent(b.bookId) + '">' +
                                '<div class="flex-grow-1 min-w-0">' +
                                '<div class="fw-bold small text-truncate">' + escapeHtml(b.title) + '</div>' +
                                '<div class="text-muted text-truncate" style="font-size:0.74rem;">by ' + escapeHtml(b.author) + '</div>' +
                                '<div class="d-flex align-items-center gap-2 mt-1">' +
                                '<span class="fw-bold text-primary" style="font-size:0.78rem;">' + escapeHtml(priceStr) + '</span>' +
                                '<span class="badge bg-secondary" style="font-size:0.65rem;">' + escapeHtml(condStr) + '</span>' +
                                '</div>' +
                                '</div>' +
                                '<span class="align-self-center text-muted"><i class="bi bi-chevron-right"></i></span>' +
                                '</a>';
                        });
                    }

                    if (item.browseUrl) {
                        html += '<div class="mt-2"><a class="small fw-semibold text-decoration-none" href="' + escapeHtml(item.browseUrl) + '">' +
                            '<i class="bi bi-box-arrow-up-right me-1"></i>See all matching results</a></div>';
                    }

                    wrap.innerHTML = html;
                }

                messagesEl.appendChild(wrap);
            });

            messagesEl.scrollTop = messagesEl.scrollHeight;
        }

        function openPanel() {
            panel.classList.remove("d-none");
            launcher.setAttribute("aria-expanded", "true");
            renderMessages();
            setTimeout(function () { input.focus(); }, 60);
        }

        function closePanel() {
            panel.classList.add("d-none");
            launcher.setAttribute("aria-expanded", "false");
        }

        launcher.addEventListener("click", function () {
            if (panel.classList.contains("d-none")) openPanel();
            else closePanel();
        });

        if (closeBtn) closeBtn.addEventListener("click", closePanel);

        if (clearBtn) {
            clearBtn.addEventListener("click", function () {
                history = [];
                saveHistory();
                renderMessages();
            });
        }

        document.addEventListener("keydown", function (e) {
            if (e.key === "Escape" && !panel.classList.contains("d-none")) {
                closePanel();
            }
        });

        document.querySelectorAll("[data-cb-open-assistant]").forEach(function (trigger) {
            trigger.addEventListener("click", function (e) {
                e.preventDefault();
                openPanel();
            });
        });

        panel.querySelectorAll(".cb-assistant-chip[data-prompt]").forEach(function (chip) {
            chip.addEventListener("click", function () {
                input.value = chip.getAttribute("data-prompt") || "";
                form.dispatchEvent(new Event("submit", { cancelable: true }));
            });
        });

        input.addEventListener("keydown", function (e) {
            if (e.key === "Enter" && !e.shiftKey) {
                e.preventDefault();
                form.dispatchEvent(new Event("submit", { cancelable: true }));
            }
        });

        form.addEventListener("submit", async function (e) {
            e.preventDefault();
            const text = (input.value || "").trim();
            if (!text) return;

            history.push({ role: "user", text: text });
            saveHistory();
            input.value = "";
            renderMessages();

            // Typing indicator
            const typing = document.createElement("div");
            typing.className = "cb-assistant-msg bot";
            typing.innerHTML = '<span class="spinner-border spinner-border-sm text-primary me-2" role="status"></span>Searching CampusBook...';
            messagesEl.appendChild(typing);
            messagesEl.scrollTop = messagesEl.scrollHeight;
            sendBtn.disabled = true;

            try {
                const tokenEl = form.querySelector('input[name="__RequestVerificationToken"]');
                const resp = await fetch(ENDPOINT, {
                    method: "POST",
                    headers: {
                        "Content-Type": "application/json",
                        "RequestVerificationToken": tokenEl ? tokenEl.value : ""
                    },
                    body: JSON.stringify({ message: text })
                });

                typing.remove();

                if (resp.status === 429) {
                    history.push({ role: "bot", text: "Too many requests — please wait a minute and try again.", usedAi: false, books: [] });
                } else if (!resp.ok) {
                    history.push({ role: "bot", text: "Sorry, I could not process that search right now. Please try again.", usedAi: false, books: [] });
                } else {
                    const data = await resp.json();
                    history.push({
                        role: "bot",
                        text: data.reply || "Here is what I found.",
                        usedAi: !!data.usedAi,
                        books: data.books || [],
                        appliedFilters: data.appliedFilters || [],
                        browseUrl: data.browseUrl || "/books"
                    });
                }
            } catch (err) {
                typing.remove();
                history.push({ role: "bot", text: "Network error while contacting the book finder.", usedAi: false, books: [] });
            } finally {
                sendBtn.disabled = false;
                saveHistory();
                renderMessages();
            }
        });
    });
})();
