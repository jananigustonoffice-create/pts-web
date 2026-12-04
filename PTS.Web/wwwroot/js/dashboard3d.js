/* Mouse-tilt for the dashboard cards (desktop only). */
(function () {
    "use strict";
    if (window.matchMedia("(hover: none), (max-width: 992px), (prefers-reduced-motion: reduce)").matches) return;

    var MAX = { "mg-hero": 3, "mg-kpi": 9, "mg-card": 3, "mg-fac": 8, "mv": 7 };
    var sel = ".mg-hero, .mg-kpi, .mg-card, .mg-fac, .mv";

    function max(el) { for (var k in MAX) if (el.classList.contains(k)) return MAX[k]; return 4; }

    function bind(el) {
        if (el.classList.contains("t3d")) return;
        el.classList.add("t3d");
        if (getComputedStyle(el).position === "static") el.style.position = "relative";
        var m = max(el), raf = 0;
        el.addEventListener("mousemove", function (e) {
            var r = el.getBoundingClientRect(), x = (e.clientX - r.left) / r.width, y = (e.clientY - r.top) / r.height;
            cancelAnimationFrame(raf);
            raf = requestAnimationFrame(function () {
                el.classList.add("on");
                el.style.setProperty("--ry", ((x - .5) * 2 * m).toFixed(2) + "deg");
                el.style.setProperty("--rx", ((.5 - y) * 2 * m).toFixed(2) + "deg");
                el.style.setProperty("--mx", (x * 100).toFixed(1) + "%");
                el.style.setProperty("--my", (y * 100).toFixed(1) + "%");
            });
        });
        el.addEventListener("mouseleave", function () {
            cancelAnimationFrame(raf);
            el.classList.remove("on");
            el.style.setProperty("--rx", "0deg");
            el.style.setProperty("--ry", "0deg");
        });
    }

    function init() {
        document.querySelectorAll(sel).forEach(function (el) {
            // big tables / wide cards: tilt would feel odd while scrolling, keep them flat
            if (el.classList.contains("p-0")) return;
            bind(el);
        });
    }
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init); else init();
})();
