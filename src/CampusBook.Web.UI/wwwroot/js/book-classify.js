(function () {
    "use strict";

    document.addEventListener("DOMContentLoaded", function () {
        const btn = document.getElementById("cbSuggestClassifyBtn");
        const statusEl = document.getElementById("cbClassifyStatus");
        const titleEl = document.getElementById("Title");
        const authorEl = document.getElementById("Author");
        const descEl = document.getElementById("Description");
        const catSelect = document.getElementById("CategoryId");
        const deptSelect = document.getElementById("DepartmentId");

        if (!btn || !catSelect || !deptSelect || !descEl) return;

        let catManuallyChanged = false;
        let deptManuallyChanged = false;
        let isRequesting = false;

        catSelect.addEventListener("change", function () { catManuallyChanged = true; });
        deptSelect.addEventListener("change", function () { deptManuallyChanged = true; });

        function flashField(el) {
            el.classList.add("cb-ai-highlight-field");
            setTimeout(function () { el.classList.remove("cb-ai-highlight-field"); }, 1800);
        }

        async function runSuggestion(isManualTrigger) {
            if (isRequesting) return;

            const title = (titleEl ? titleEl.value : "").trim();
            const author = (authorEl ? authorEl.value : "").trim();
            const description = (descEl.value || "").trim();

            if (!isManualTrigger && description.length < 20) return;
            if (!isManualTrigger && catManuallyChanged && deptManuallyChanged) return;
            if (!title && !description) {
                if (statusEl) statusEl.textContent = "Enter a book title or description first.";
                return;
            }

            isRequesting = true;
            btn.disabled = true;
            if (statusEl) {
                statusEl.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status"></span>Analyzing book details...';
            }

            try {
                const tokenEl = document.querySelector('form input[name="__RequestVerificationToken"]');
                const resp = await fetch("/ai/suggest-classification", {
                    method: "POST",
                    headers: {
                        "Content-Type": "application/json",
                        "RequestVerificationToken": tokenEl ? tokenEl.value : ""
                    },
                    body: JSON.stringify({ title: title, author: author, description: description })
                });

                if (resp.status === 429) {
                    if (statusEl) statusEl.textContent = "Rate limit reached — please wait a minute or choose manually.";
                    return;
                }
                if (!resp.ok) {
                    if (statusEl) statusEl.textContent = "Could not suggest category automatically — select manually.";
                    return;
                }

                const data = await resp.json();
                const parts = [];

                if (data.categoryId && (isManualTrigger || !catManuallyChanged)) {
                    catSelect.value = String(data.categoryId);
                    flashField(catSelect);
                    parts.push(data.categoryName || "Category #" + data.categoryId);
                }

                if (data.departmentId && (isManualTrigger || !deptManuallyChanged)) {
                    deptSelect.value = String(data.departmentId);
                    flashField(deptSelect);
                    parts.push(data.departmentName || "Department #" + data.departmentId);
                }

                if (statusEl) {
                    const prefix = data.usedAi ? "AI suggested" : "Smart match";
                    if (parts.length > 0) {
                        statusEl.innerHTML =
                            '<i class="bi bi-check-circle-fill text-success me-1"></i>' +
                            '<strong>' + prefix + ':</strong> ' + parts.join(" &middot; ") +
                            ' <span class="badge bg-secondary ms-1">' + (data.confidence || "medium") + '</span>' +
                            (data.reason ? ' &mdash; <span class="text-muted">' + data.reason + '</span>' : '');
                    } else {
                        statusEl.textContent = data.reason || "No strong automatic match — please select manually.";
                    }
                }
            } catch (e) {
                if (statusEl) statusEl.textContent = "Unable to contact classifier — please select manually.";
            } finally {
                isRequesting = false;
                btn.disabled = false;
            }
        }

        btn.addEventListener("click", function () { runSuggestion(true); });
        descEl.addEventListener("blur", function () { runSuggestion(false); });
    });
})();
