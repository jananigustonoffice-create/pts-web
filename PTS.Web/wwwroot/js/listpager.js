// Paging for lists that are drawn in the page (Customers, Factories, Users).
// Items hidden by a tab filter carry data-filtered="1"; the pager pages the rest.
//   var pager = ptsPager({ items: function () { return [...]; }, mount: element, key: "customers", sizes: [12, 24, 48, 96], label: "customers" });
//   pager.refresh(true)   // after a filter change (true = back to page 1)
(function () {
    window.ptsPager = function (opts) {
        var sizes = opts.sizes || [10, 25, 50, 100];
        var size = sizes[0], page = 1;
        try { var s = parseInt(localStorage.getItem("pts.pager." + opts.key), 10); if (sizes.indexOf(s) >= 0) size = s; } catch (e) { }

        function render(total, pages) {
            var from = total === 0 ? 0 : (page - 1) * size + 1, to = Math.min(page * size, total);
            var nums = [];
            for (var i = 1; i <= pages; i++) if (i === 1 || i === pages || Math.abs(i - page) <= 2) nums.push(i);
            var html = '<div class="lp-info">Showing <b>' + from + '</b>-<b>' + to + '</b> of <b>' + total + '</b> ' + (opts.label || "items") + '</div>';
            html += '<nav class="lp-pages" aria-label="Pages"><button type="button" class="pg' + (page <= 1 ? ' disabled' : '') + '" data-go="' + (page - 1) + '" aria-label="Previous page"><i class="fa-solid fa-chevron-left"></i></button>';
            var last = 0;
            nums.forEach(function (n) {
                if (last && n - last > 1) html += '<span class="pg gap">...</span>';
                html += '<button type="button" class="pg' + (n === page ? ' active' : '') + '" data-go="' + n + '">' + n + '</button>';
                last = n;
            });
            html += '<button type="button" class="pg' + (page >= pages ? ' disabled' : '') + '" data-go="' + (page + 1) + '" aria-label="Next page"><i class="fa-solid fa-chevron-right"></i></button></nav>';
            html += '<div class="lp-size"><label>Rows <select>' + sizes.map(function (v) { return '<option value="' + v + '"' + (v === size ? ' selected' : '') + '>' + v + '</option>'; }).join("") + '</select></label></div>';
            opts.mount.innerHTML = html;
            opts.mount.querySelectorAll("[data-go]").forEach(function (b) {
                b.addEventListener("click", function () { page = parseInt(b.getAttribute("data-go"), 10); refresh(false); });
            });
            opts.mount.querySelector("select").addEventListener("change", function (e) {
                size = parseInt(e.target.value, 10); page = 1;
                try { localStorage.setItem("pts.pager." + opts.key, String(size)); } catch (x) { }
                refresh(false);
            });
        }

        function refresh(reset) {
            if (reset) page = 1;
            var all = opts.items();
            var shown = all.filter(function (el) { return el.getAttribute("data-filtered") !== "1"; });
            var pages = Math.max(1, Math.ceil(shown.length / size));
            if (page > pages) page = pages;
            all.forEach(function (el) { el.style.display = "none"; });
            shown.slice((page - 1) * size, page * size).forEach(function (el) { el.style.display = ""; });
            opts.mount.style.display = shown.length > size || size !== sizes[0] ? "" : "none";
            render(shown.length, pages);
        }

        refresh(true);
        return { refresh: refresh };
    };
})();
