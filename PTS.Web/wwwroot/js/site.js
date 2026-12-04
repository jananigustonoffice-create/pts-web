document.addEventListener("DOMContentLoaded", function () {
    var toggleBtn = document.getElementById("sidebarToggle");
    var sidebar = document.getElementById("sidebar");
    if (!toggleBtn || !sidebar) return;

    var mobile = window.matchMedia("(max-width: 992px)");
    var backdrop = document.createElement("div");
    backdrop.className = "sidebar-backdrop";
    document.body.appendChild(backdrop);

    var collapsed = false;
    try { collapsed = localStorage.getItem("pts.sidebarCollapsed") === "1"; } catch (e) { }
    sidebar.classList.toggle("collapsed", collapsed);

    function closeMenu() { sidebar.classList.remove("open"); document.body.classList.remove("nav-open"); }

    // wide screens: collapse to icons. phones and tablets: the menu slides in over the page.
    toggleBtn.addEventListener("click", function () {
        if (mobile.matches) {
            var open = sidebar.classList.toggle("open");
            document.body.classList.toggle("nav-open", open);
            return;
        }
        sidebar.classList.toggle("collapsed");
        try { localStorage.setItem("pts.sidebarCollapsed", sidebar.classList.contains("collapsed") ? "1" : "0"); } catch (e) { }
    });
    backdrop.addEventListener("click", closeMenu);
    sidebar.addEventListener("click", function (e) { if (mobile.matches && e.target.closest("a")) closeMenu(); });
    document.addEventListener("keydown", function (e) { if (e.key === "Escape") closeMenu(); });
    (mobile.addEventListener ? mobile.addEventListener("change", closeMenu) : mobile.addListener(closeMenu));
});

// Master data is stored in capital letters: upper-case any .caps-input as the user types.
document.addEventListener("input", function (e) {
    var el = e.target;
    if (el && el.classList && el.classList.contains("caps-input")) {
        var start = el.selectionStart, end = el.selectionEnd;
        el.value = el.value.toUpperCase();
        try { el.setSelectionRange(start, end); } catch (_) { }
    }
});

// Friendly forms: stop double-submits and show a "Saving..." state once the form passes validation.
document.addEventListener("submit", function (e) {
    var form = e.target;
    if (!form.matches || !form.matches("form.js-once")) return;
    setTimeout(function () {
        if (e.defaultPrevented) return;
        form.querySelectorAll("button[type=submit]").forEach(function (b) {
            b.disabled = true;
            b.innerHTML = '<i class="fa-solid fa-spinner fa-spin"></i> Saving...';
        });
    }, 0);
});

// Theme picker: choose a colour theme, remembered in this browser.
(function () {
    var btn = document.getElementById("themeBtn");
    var menu = document.getElementById("themeMenu");
    if (!btn || !menu) return;

    function current() { return document.documentElement.getAttribute("data-theme") || "ocean"; }
    function mark() {
        var t = current();
        menu.querySelectorAll(".theme-opt").forEach(function (o) {
            o.classList.toggle("active", o.getAttribute("data-theme") === t);
        });
    }
    function close() { menu.classList.remove("open"); btn.setAttribute("aria-expanded", "false"); }

    btn.addEventListener("click", function (e) {
        e.stopPropagation();
        var open = menu.classList.toggle("open");
        btn.setAttribute("aria-expanded", open ? "true" : "false");
        mark();
    });
    menu.addEventListener("click", function (e) {
        var opt = e.target.closest(".theme-opt");
        if (!opt) return;
        var t = opt.getAttribute("data-theme");
        document.documentElement.setAttribute("data-theme", t);
        try { localStorage.setItem("pts.theme", t); } catch (_) { }
        mark();
        window.dispatchEvent(new Event("pts-theme"));
    });
    document.addEventListener("click", function (e) { if (!menu.contains(e.target)) close(); });
    document.addEventListener("keydown", function (e) { if (e.key === "Escape") close(); });
    mark();
})();
