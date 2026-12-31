(function () {
    "use strict";

    document.addEventListener("DOMContentLoaded", function () {
        const host = document.getElementById("aiInsightsHost");
        if (!host) return;

        const getUrl = host.getAttribute("data-url") || "/admin/ai/insights";
        const refreshUrl = host.getAttribute("data-refresh-url") || "/admin/ai/insights/refresh";

        function bindRefresh() {
            const btn = document.getElementById("cbRefreshAiInsights");
            if (!btn) return;
            btn.addEventListener("click", async function () {
                btn.disabled = true;
                btn.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status"></span>Refreshing...';
                try {
                    const tokenEl = document.querySelector('#aiInsightsTokenForm input[name="__RequestVerificationToken"]')
                        || document.querySelector('input[name="__RequestVerificationToken"]');
                    const resp = await fetch(refreshUrl, {
                        method: "POST",
                        headers: {
                            "RequestVerificationToken": tokenEl ? tokenEl.value : ""
                        }
                    });
                    if (resp.status === 429) {
                        btn.disabled = false;
                        btn.innerHTML = '<i class="bi bi-hourglass-split"></i> Wait 1 min';
                        return;
                    }
                    if (resp.ok) {
                        host.innerHTML = await resp.text();
                        bindRefresh();
                    }
                } catch (e) {
                    btn.disabled = false;
                    btn.innerHTML = '<i class="bi bi-arrow-clockwise"></i> Retry';
                }
            });
        }

        async function loadInitial() {
            try {
                const resp = await fetch(getUrl);
                if (resp.ok) {
                    host.innerHTML = await resp.text();
                    bindRefresh();
                } else {
                    host.innerHTML = '<div class="alert alert-warning small">AI Analyst summary is temporarily unavailable.</div>';
                }
            } catch (e) {
                host.innerHTML = '<div class="alert alert-warning small">Could not load AI Analyst summary.</div>';
            }
        }

        loadInitial();
    });
})();
