/* ===========================================================
   Popup forms. Any link like
       <a href="/Customer/Create" data-form-modal data-modal-size="lg">Add</a>
   opens the form it points to in a popup on the same page (the server returns just the form for these
   requests). On save the popup closes and the page refreshes so the list and the message update.
   Validation errors are shown inside the popup and nothing the user typed is lost.
   =========================================================== */
(function () {
    var modalEl, body, dialog, modal, currentUrl = "";
    var headers = { "X-Requested-With": "XMLHttpRequest" };

    function ensure() {
        if (modalEl) return;
        modalEl = document.createElement("div");
        modalEl.className = "modal fade";
        modalEl.tabIndex = -1;
        modalEl.setAttribute("aria-hidden", "true");
        modalEl.setAttribute("data-bs-backdrop", "static");
        modalEl.innerHTML =
            '<div class="modal-dialog modal-dialog-centered modal-dialog-scrollable">' +
            '<div class="modal-content"><div class="modal-body p-0"></div></div></div>';
        // appended to <body> so the page animation cannot trap it beneath the backdrop
        document.body.appendChild(modalEl);
        dialog = modalEl.querySelector(".modal-dialog");
        body = modalEl.querySelector(".modal-body");
        modal = bootstrap.Modal.getOrCreateInstance(modalEl);
    }

    function runScripts(container) {
        container.querySelectorAll("script").forEach(function (old) {
            var s = document.createElement("script");
            s.text = old.textContent;
            old.parentNode.replaceChild(s, old);
        });
    }

    function bindForm() {
        var form = body.querySelector("form");
        if (!form) return;

        body.querySelectorAll(".js-cancel").forEach(function (a) {
            a.addEventListener("click", function (e) { e.preventDefault(); modal.hide(); });
        });

        form.addEventListener("submit", function (e) {
            if (e.defaultPrevented) return;      // the form blocked it itself (e.g. nothing added yet)
            e.preventDefault();

            var btn = form.querySelector("button[type=submit]");
            var label = btn ? btn.innerHTML : "";
            if (btn) { btn.disabled = true; btn.innerHTML = '<i class="fa-solid fa-spinner fa-spin"></i> Saving...'; }

            fetch(currentUrl, { method: "POST", body: new FormData(form), headers: headers, credentials: "same-origin" })
                .then(function (r) {
                    if (r.redirected) { window.location.reload(); return null; }
                    var type = r.headers.get("content-type") || "";
                    if (type.indexOf("application/json") >= 0) return r.json();
                    return r.text().then(function (html) { return { html: html }; });
                })
                .then(function (res) {
                    if (!res) return;
                    if (res.ok) { window.location.reload(); return; }
                    show(res.html);
                })
                .catch(function () {
                    if (btn) { btn.disabled = false; btn.innerHTML = label; }
                    if (window.ptsToast) window.ptsToast("error", "Could not save. Please check your connection and try again.");
                });
        });
    }

    function show(html) {
        body.innerHTML = html;
        runScripts(body);
        bindForm();
        var first = body.querySelector("input:not([type=hidden]):not([readonly]), select, textarea");
        setTimeout(function () { if (first) first.focus(); }, 150);
    }

    function open(url, size) {
        ensure();
        currentUrl = url;
        dialog.className = "modal-dialog modal-dialog-centered modal-dialog-scrollable" +
            (size === "xl" ? " modal-xl" : size === "lg" ? " modal-lg" : "");
        body.innerHTML = '<div class="modal-loading"><div class="spinner-border" role="status"></div><span>Loading...</span></div>';
        modal.show();
        fetch(url, { headers: headers, credentials: "same-origin" })
            .then(function (r) {
                if (r.redirected || !r.ok) { window.location.href = url; return null; }
                return r.text();
            })
            .then(function (html) { if (html) show(html); })
            .catch(function () { window.location.href = url; });
    }

    document.addEventListener("click", function (e) {
        var a = e.target.closest ? e.target.closest("a[data-form-modal]") : null;
        if (!a) return;
        e.preventDefault();
        open(a.getAttribute("href"), a.getAttribute("data-modal-size"));
    });
})();
