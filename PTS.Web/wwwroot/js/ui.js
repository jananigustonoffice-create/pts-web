/* ===========================================================
   PTS UI helpers: toast messages + confirmation dialog
   - window.ptsToast(type, message, title?)   type: success | error | warning | info
   - window.ptsConfirm({ title, message, okText, danger }) -> Promise<boolean>
   - Every page-level success / error banner is shown as a toast automatically.
   - Every delete / confirm() form uses the nice dialog instead of the browser's plain box.
   =========================================================== */
(function () {
    var ICONS = {
        success: "fa-circle-check",
        error: "fa-circle-xmark",
        warning: "fa-triangle-exclamation",
        info: "fa-circle-info"
    };
    var TITLES = {
        success: "Success",
        error: "Something went wrong",
        warning: "Please note",
        info: "Information"
    };

    function el(tag, cls, html) {
        var e = document.createElement(tag);
        if (cls) e.className = cls;
        if (html != null) e.innerHTML = html;
        return e;
    }
    function esc(s) {
        return String(s).replace(/[&<>"']/g, function (c) {
            return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c];
        });
    }

    /* ---------------- toast ---------------- */
    var stack;
    function ensureStack() {
        if (!stack) {
            stack = el("div", "pts-toasts");
            stack.setAttribute("aria-live", "polite");
            document.body.appendChild(stack);
        }
        return stack;
    }

    window.ptsToast = function (type, message, title) {
        type = ICONS[type] ? type : "info";
        var ms = type === "error" ? 7000 : 3500;
        var t = el("div", "pts-toast " + type);
        t.setAttribute("role", type === "error" ? "alert" : "status");
        t.innerHTML =
            '<div class="pt-ico"><i class="fa-solid ' + ICONS[type] + '"></i></div>' +
            '<div class="pt-text"><strong>' + esc(title || TITLES[type]) + '</strong><span>' + esc(message) + '</span></div>' +
            '<button type="button" class="pt-x" aria-label="Close"><i class="fa-solid fa-xmark"></i></button>' +
            '<div class="pt-bar"><i style="animation-duration:' + ms + 'ms"></i></div>';

        var timer;
        function close() {
            clearTimeout(timer);
            t.classList.add("leaving");
            setTimeout(function () { t.remove(); }, 250);
        }
        t.querySelector(".pt-x").addEventListener("click", close);
        t.addEventListener("mouseenter", function () { clearTimeout(timer); t.classList.add("paused"); });
        t.addEventListener("mouseleave", function () { t.classList.remove("paused"); timer = setTimeout(close, 2500); });
        ensureStack().appendChild(t);
        timer = setTimeout(close, ms);
    };

    /* ---------------- confirm dialog ---------------- */
    window.ptsConfirm = function (opts) {
        opts = opts || {};
        return new Promise(function (resolve) {
            var danger = !!opts.danger;
            var back = el("div", "pts-confirm-back");
            var box = el("div", "pts-confirm" + (danger ? " danger" : ""));
            box.setAttribute("role", "alertdialog");
            box.setAttribute("aria-modal", "true");
            box.innerHTML =
                '<div class="pc-ico"><i class="fa-solid ' + (danger ? "fa-trash-can" : "fa-circle-question") + '"></i></div>' +
                '<h3>' + esc(opts.title || "Please confirm") + '</h3>' +
                '<p>' + esc(opts.message || "Are you sure?") + '</p>' +
                '<div class="pc-actions">' +
                '<button type="button" class="btn btn-outline-secondary pc-cancel">' + esc(opts.cancelText || "Cancel") + '</button>' +
                '<button type="button" class="btn ' + (danger ? "btn-danger" : "btn-primary") + ' pc-ok">' + esc(opts.okText || "Yes, continue") + '</button>' +
                '</div>';
            back.appendChild(box);
            document.body.appendChild(back);
            requestAnimationFrame(function () { back.classList.add("show"); });

            var ok = box.querySelector(".pc-ok");
            ok.focus();

            function done(result) {
                document.removeEventListener("keydown", onKey, true);
                back.classList.remove("show");
                setTimeout(function () { back.remove(); }, 180);
                resolve(result);
            }
            function onKey(e) {
                if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); done(false); }
                else if (e.key === "Tab") {
                    var f = box.querySelectorAll("button");
                    var first = f[0], last = f[f.length - 1];
                    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
                    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
                }
            }
            document.addEventListener("keydown", onKey, true);
            ok.addEventListener("click", function () { done(true); });
            box.querySelector(".pc-cancel").addEventListener("click", function () { done(false); });
            back.addEventListener("mousedown", function (e) { if (e.target === back) done(false); });
        });
    };

    /* Forms with  onsubmit="return confirm('...')"  get the nice dialog (captured before the inline handler runs). */
    document.addEventListener("submit", function (e) {
        var form = e.target;
        if (!form || !form.getAttribute) return;
        var attr = form.getAttribute("onsubmit");
        var m = attr && attr.match(/confirm\(\s*(['"])([\s\S]*?)\1\s*\)/);
        if (!m) return;

        e.preventDefault();
        e.stopImmediatePropagation();

        var message = m[2].replace(/\\'/g, "'");
        var danger = /delete|remove/i.test(message);
        window.ptsConfirm({
            title: danger ? "Delete this record?" : "Please confirm",
            message: message,
            okText: danger ? "Yes, delete" : "Yes, continue",
            danger: danger
        }).then(function (yes) {
            if (!yes) return;
            form.removeAttribute("onsubmit");
            form.submit();
        });
    }, true);

    /* Page-level success / error banners (from TempData) become toasts. */
    document.addEventListener("DOMContentLoaded", function () {
        document.querySelectorAll(".content-area > .alert").forEach(function (a) {
            var type = a.classList.contains("alert-success") ? "success"
                : a.classList.contains("alert-danger") ? "error"
                : a.classList.contains("alert-warning") ? "warning" : "info";
            var text = (a.textContent || "").trim();
            if (text) window.ptsToast(type, text);
            a.remove();
        });
    });
})();
