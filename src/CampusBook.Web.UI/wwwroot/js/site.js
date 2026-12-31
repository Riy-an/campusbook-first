/**
 * CampusBook — Theme, Collapsible Sidebar, Chart Theming & UI Controller
 */

(function () {
    "use strict";

    document.addEventListener("DOMContentLoaded", function () {
        initThemeToggle();
        initSidebar();
        initCollapsibleNavGroups();
        initNeumorphicInteractions();
        initAuctionCountdowns();
        if (typeof window.cbApplyChartTheme === "function") {
            window.cbApplyChartTheme();
        }
    });

    /**
     * Dark / Light Theme Toggle with localStorage + cb:themechange event
     */
    function initThemeToggle() {
        const toggleBtn = document.getElementById("cbThemeToggle");
        const root = document.documentElement;

        function getTheme() {
            return root.getAttribute("data-bs-theme") === "dark" ? "dark" : "light";
        }

        function syncToggleIcon(theme) {
            if (!toggleBtn) return;
            const icon = toggleBtn.querySelector("i");
            if (icon) {
                icon.className = theme === "dark" ? "bi bi-sun" : "bi bi-moon-stars";
            }
            toggleBtn.setAttribute("title", theme === "dark" ? "Switch to Light Mode" : "Switch to Dark Mode");
            toggleBtn.setAttribute("aria-pressed", (theme === "dark").toString());
        }

        syncToggleIcon(getTheme());

        if (toggleBtn) {
            toggleBtn.addEventListener("click", function () {
                const next = getTheme() === "dark" ? "light" : "dark";
                root.setAttribute("data-bs-theme", next);
                try {
                    localStorage.setItem("cb-theme", next);
                } catch (e) { }
                syncToggleIcon(next);
                document.dispatchEvent(new CustomEvent("cb:themechange", { detail: { theme: next } }));
            });
        }
    }

    /**
     * Apply current CSS theme tokens to all active Chart.js instances
     */
    window.cbApplyChartTheme = function () {
        if (typeof window.Chart === "undefined") return;
        const styles = getComputedStyle(document.documentElement);
        const textColor = styles.getPropertyValue("--cb-text-main").trim() || "#1e293b";
        const mutedColor = styles.getPropertyValue("--cb-text-muted").trim() || "#64748b";
        const gridColor = styles.getPropertyValue("--cb-border-subtle").trim() || "rgba(148, 163, 184, 0.25)";

        window.Chart.defaults.color = mutedColor;
        window.Chart.defaults.borderColor = gridColor;

        const instances = window.Chart.instances ? Object.values(window.Chart.instances) : [];
        instances.forEach(function (chart) {
            if (!chart || !chart.options) return;
            if (chart.options.plugins && chart.options.plugins.legend && chart.options.plugins.legend.labels) {
                chart.options.plugins.legend.labels.color = textColor;
            }
            if (chart.options.scales) {
                Object.keys(chart.options.scales).forEach(function (axisKey) {
                    const axis = chart.options.scales[axisKey];
                    if (axis.ticks) axis.ticks.color = mutedColor;
                    if (axis.grid) axis.grid.color = gridColor;
                    if (axis.title) axis.title.color = textColor;
                });
            }
            chart.update("none");
        });
    };

    document.addEventListener("cb:themechange", function () {
        if (typeof window.cbApplyChartTheme === "function") {
            window.cbApplyChartTheme();
        }
    });

    /**
     * Collapsible Sidebar Navigation Groups (persisted in localStorage)
     */
    function initCollapsibleNavGroups() {
        const groups = document.querySelectorAll(".cb-nav-group[data-group-id]");
        if (!groups.length) return;

        let savedState = {};
        try {
            savedState = JSON.parse(localStorage.getItem("cb-nav-groups") || "{}") || {};
        } catch (e) {
            savedState = {};
        }

        function saveState() {
            try {
                localStorage.setItem("cb-nav-groups", JSON.stringify(savedState));
            } catch (e) { }
        }

        groups.forEach(function (group) {
            const id = group.getAttribute("data-group-id");
            const toggle = group.querySelector(".cb-nav-group-toggle");
            if (!id || !toggle) return;

            const hasActive = !!group.querySelector(".cb-nav-link.active");
            let isOpen = hasActive ? true : (typeof savedState[id] === "boolean" ? savedState[id] : group.classList.contains("is-open"));

            // Default Discover & Exchange Hub open on first visit if nothing saved yet
            if (!hasActive && typeof savedState[id] !== "boolean" && (id === "discover" || id === "exchange")) {
                isOpen = true;
            }

            group.classList.toggle("is-open", isOpen);
            toggle.setAttribute("aria-expanded", isOpen.toString());

            toggle.addEventListener("click", function () {
                if (document.body.classList.contains("cb-sidebar-collapsed") && window.innerWidth >= 992) {
                    document.body.classList.remove("cb-sidebar-collapsed");
                    try { localStorage.setItem("cb-sidebar-collapsed", "false"); } catch (e) { }
                }
                const nextOpen = !group.classList.contains("is-open");
                group.classList.toggle("is-open", nextOpen);
                toggle.setAttribute("aria-expanded", nextOpen.toString());
                savedState[id] = nextOpen;
                saveState();
            });
        });
    }

    /**
     * Sidebar Navigation (Desktop Collapsible + Mobile Responsive Drawer)
     */
    function initSidebar() {
        const sidebar = document.getElementById("cbSidebar");
        const backdrop = document.getElementById("cbSidebarBackdrop");
        const desktopToggle = document.getElementById("cbDesktopSidebarToggle");
        const mobileToggle = document.getElementById("cbMobileSidebarToggle");
        const body = document.body;

        if (!sidebar) return;

        const isCollapsed = localStorage.getItem("cb-sidebar-collapsed") === "true";
        if (isCollapsed && window.innerWidth >= 992) {
            body.classList.add("cb-sidebar-collapsed");
            updateToggleIcon(true);
        }

        if (desktopToggle) {
            desktopToggle.addEventListener("click", function (e) {
                e.preventDefault();
                const willCollapse = !body.classList.contains("cb-sidebar-collapsed");
                body.classList.toggle("cb-sidebar-collapsed", willCollapse);
                localStorage.setItem("cb-sidebar-collapsed", willCollapse);
                updateToggleIcon(willCollapse);
            });
        }

        function updateToggleIcon(collapsed) {
            if (!desktopToggle) return;
            desktopToggle.setAttribute("title", collapsed ? "Expand Sidebar" : "Collapse Sidebar");
            desktopToggle.setAttribute("aria-expanded", (!collapsed).toString());
        }

        if (mobileToggle) {
            mobileToggle.addEventListener("click", function (e) {
                e.preventDefault();
                openMobileSidebar();
            });
        }

        if (backdrop) {
            backdrop.addEventListener("click", function () {
                closeMobileSidebar();
            });
        }

        function openMobileSidebar() {
            sidebar.classList.add("show");
            if (backdrop) backdrop.classList.add("show");
            body.style.overflow = "hidden";
        }

        function closeMobileSidebar() {
            sidebar.classList.remove("show");
            if (backdrop) backdrop.classList.remove("show");
            body.style.overflow = "";
        }

        document.addEventListener("keydown", function (e) {
            if (e.key === "Escape" && sidebar.classList.contains("show")) {
                closeMobileSidebar();
            }
        });

        const navLinks = sidebar.querySelectorAll(".cb-nav-link");
        navLinks.forEach(function (link) {
            link.addEventListener("click", function () {
                if (window.innerWidth < 992) {
                    closeMobileSidebar();
                }
            });
        });

        window.addEventListener("resize", function () {
            if (window.innerWidth >= 992) {
                closeMobileSidebar();
                const savedCollapsed = localStorage.getItem("cb-sidebar-collapsed") === "true";
                body.classList.toggle("cb-sidebar-collapsed", savedCollapsed);
                updateToggleIcon(savedCollapsed);
            } else {
                body.classList.remove("cb-sidebar-collapsed");
            }
        });
    }

    /**
     * Soft UI Micro-interactions
     */
    function initNeumorphicInteractions() {
        const autoDismissAlerts = document.querySelectorAll(".alert-dismissible");
        autoDismissAlerts.forEach(function (alert) {
            setTimeout(function () {
                try {
                    const bsAlert = bootstrap.Alert.getOrCreateInstance(alert);
                    if (bsAlert) bsAlert.close();
                } catch (e) {
                    alert.classList.remove("show");
                    setTimeout(() => alert.remove(), 250);
                }
            }, 5500);
        });
    }

    /**
     * Live Auction Countdown Timers for Exclusive Books
     */
    function initAuctionCountdowns() {
        const timers = document.querySelectorAll("[data-auction-end]");
        if (!timers.length) return;

        function updateAll() {
            const now = Date.now();
            timers.forEach(function (el) {
                const endStr = el.getAttribute("data-auction-end");
                if (!endStr) return;
                const endMs = Date.parse(endStr);
                if (isNaN(endMs)) return;

                const diff = endMs - now;
                if (diff <= 0) {
                    el.textContent = "Auction Ended";
                    return;
                }

                const totalSec = Math.floor(diff / 1000);
                const days = Math.floor(totalSec / 86400);
                const hrs = Math.floor((totalSec % 86400) / 3600);
                const mins = Math.floor((totalSec % 3600) / 60);
                const secs = totalSec % 60;

                const pad = (n) => (n < 10 ? "0" + n : "" + n);
                el.textContent = days > 0
                    ? `${days}d ${pad(hrs)}h ${pad(mins)}m ${pad(secs)}s`
                    : `${pad(hrs)}h ${pad(mins)}m ${pad(secs)}s`;
            });
        }

        updateAll();
        setInterval(updateAll, 1000);
    }
})();
