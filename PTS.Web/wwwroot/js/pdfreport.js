/* ===========================================================
   PDF report download / share.
   A screen puts its data in  <script type="application/json" id="pdfData">  like
     { "title": "...", "subtitle": "...", "fileName": "...", "landscape": true, "user": "...",
       "sections": [ { "heading": "Factory", "note": "...", "columns": ["A","B"], "rows": [["1","2"]], "foot": ["Total","3"] } ] }
   and adds buttons:  <button data-pdf="download">  and  <button data-pdf="share">.
   The PDF is built in the browser (jsPDF, loaded only when a button is first used).
   =========================================================== */
(function () {
    var JSPDF = "https://cdnjs.cloudflare.com/ajax/libs/jspdf/2.5.1/jspdf.umd.min.js";
    var AUTOTABLE = "https://cdnjs.cloudflare.com/ajax/libs/jspdf-autotable/3.8.2/jspdf.plugin.autotable.min.js";

    function loadScript(src) {
        return new Promise(function (resolve, reject) {
            var s = document.createElement("script");
            s.src = src;
            s.onload = resolve;
            s.onerror = function () { reject(new Error("Could not load " + src)); };
            document.head.appendChild(s);
        });
    }

    function brandRgb() {
        var v = getComputedStyle(document.documentElement).getPropertyValue("--brand-rgb").trim();
        var p = v.split(",").map(function (x) { return parseInt(x, 10); });
        return p.length === 3 && p.every(function (n) { return !isNaN(n); }) ? p : [37, 99, 235];
    }

    function readReport() {
        var el = document.getElementById("pdfData");
        return el ? JSON.parse(el.textContent) : null;
    }

    // ---- sizes shown as small "size / quantity" boxes inside one cell ("S:100|M:80") ----
    var CHIP_W = 44, CHIP_H = 28, CHIP_GAP = 4, CHIP_PAD = 5, SIZE_COL_W = 300;
    function perLine() { return Math.max(1, Math.floor((SIZE_COL_W - 2 * CHIP_PAD + CHIP_GAP) / (CHIP_W + CHIP_GAP))); }
    function chipsHeight(n) { var lines = Math.max(1, Math.ceil(n / perLine())); return lines * (CHIP_H + CHIP_GAP) - CHIP_GAP + 2 * CHIP_PAD; }
    function parseChips(raw) {
        return String(raw || "").split("|").filter(Boolean).map(function (x) { var i = x.lastIndexOf(":"); return { size: x.slice(0, i), qty: x.slice(i + 1) }; });
    }
    function hasChips(sec, d) { return sec.sizeColumn != null && d.column.index === sec.sizeColumn && (d.section === "body" || d.section === "foot"); }
    function columnStyles(sec) {
        var cs = (sec.rightColumns || []).reduce(function (o, c) { o[c] = { halign: "right" }; return o; }, {});
        if (sec.sizeColumn != null) cs[sec.sizeColumn] = { cellWidth: SIZE_COL_W };
        return cs;
    }
    function drawChips(doc, d, brand) {
        var x0 = d.cell.x + CHIP_PAD, y0 = d.cell.y + CHIP_PAD, n = perLine();
        d.cell.chips.forEach(function (c, i) {
            var x = x0 + (i % n) * (CHIP_W + CHIP_GAP);
            var y = y0 + Math.floor(i / n) * (CHIP_H + CHIP_GAP);
            doc.setDrawColor(200, 210, 214); doc.setLineWidth(0.6);
            doc.setFillColor(255, 255, 255); doc.roundedRect(x, y, CHIP_W, CHIP_H, 3, 3, "FD");
            doc.setFillColor(232, 238, 240); doc.roundedRect(x + 0.3, y + 0.3, CHIP_W - 0.6, 11, 2.5, 2.5, "F");
            doc.setFont("helvetica", "bold"); doc.setFontSize(8); doc.setTextColor(60, 72, 88);
            doc.text(c.size, x + CHIP_W / 2, y + 8.5, { align: "center" });
            doc.setFontSize(10.5); doc.setTextColor(brand[0], brand[1], brand[2]);
            doc.text(c.qty, x + CHIP_W / 2, y + 23, { align: "center" });
        });
        doc.setTextColor(30, 41, 59); doc.setFont("helvetica", "normal");
    }

    function build(report) {
        return loadScript(JSPDF).then(function () { return loadScript(AUTOTABLE); }).then(function () {
            var jsPDF = window.jspdf.jsPDF;
            var doc = new jsPDF({ orientation: report.landscape ? "landscape" : "portrait", unit: "pt", format: "a4" });
            var pageW = doc.internal.pageSize.getWidth();
            var pageH = doc.internal.pageSize.getHeight();
            var margin = 36;
            var brand = brandRgb();

            // title band
            doc.setFillColor(brand[0], brand[1], brand[2]);
            doc.rect(0, 0, pageW, 70, "F");
            doc.setTextColor(255, 255, 255);
            doc.setFont("helvetica", "bold");
            doc.setFontSize(10);
            doc.text("CONCORD APPAREL", margin, 24);
            doc.setFontSize(20);
            doc.text(report.title || "Report", margin, 48);
            doc.setFont("helvetica", "normal");
            doc.setFontSize(12);
            doc.text(report.subtitle || "", pageW - margin, 48, { align: "right" });

            var y = 96;
            doc.setTextColor(30, 41, 59);

            (report.sections || []).forEach(function (sec, i) {
                if (y > pageH - 120) { doc.addPage(); y = 50; }
                doc.setFont("helvetica", "bold");
                doc.setFontSize(14);
                doc.text(sec.heading || "", margin, y);
                if (sec.note) {
                    doc.setFont("helvetica", "normal");
                    doc.setFontSize(10);
                    doc.setTextColor(100, 116, 139);
                    doc.text(sec.note, pageW - margin, y, { align: "right" });
                    doc.setTextColor(30, 41, 59);
                }

                doc.autoTable({
                    startY: y + 8,
                    head: [sec.columns || []],
                    body: sec.rows || [],
                    foot: sec.foot ? [sec.foot] : undefined,
                    margin: { left: margin, right: margin },
                    styles: { fontSize: sec.fontSize || 10, cellPadding: (sec.fontSize || 10) < 10 ? 4 : 6, textColor: [30, 41, 59], valign: "middle" },
                    headStyles: { fillColor: brand, textColor: 255, fontStyle: "bold" },
                    footStyles: { fillColor: [241, 245, 245], textColor: [30, 41, 59], fontStyle: "bold" },
                    alternateRowStyles: { fillColor: [247, 250, 250] },
                    columnStyles: columnStyles(sec),
                    didParseCell: function (d) { if (hasChips(sec, d)) { d.cell.chips = parseChips(d.cell.raw); d.cell.text = [""]; d.cell.styles.minCellHeight = chipsHeight(d.cell.chips.length); } },
                    didDrawCell: function (d) { if (hasChips(sec, d) && d.cell.chips) drawChips(doc, d, brand); }
                });
                y = doc.lastAutoTable.finalY + 28;
            });

            if (!(report.sections || []).length) {
                doc.setFontSize(12);
                doc.text("No records for this selection.", margin, y);
            }

            // footer on every page
            var pages = doc.internal.getNumberOfPages();
            var stamp = new Date().toLocaleString();
            for (var p = 1; p <= pages; p++) {
                doc.setPage(p);
                doc.setFontSize(9);
                doc.setTextColor(120, 130, 140);
                doc.text("Created " + stamp + (report.user ? " by " + report.user : ""), margin, pageH - 20);
                doc.text("Page " + p + " of " + pages, pageW - margin, pageH - 20, { align: "right" });
            }
            return doc.output("blob");
        });
    }

    function busy(btn, on) {
        if (!btn) return;
        if (on) { btn.dataset.label = btn.innerHTML; btn.disabled = true; btn.innerHTML = '<i class="fa-solid fa-spinner fa-spin"></i> Preparing PDF...'; }
        else { btn.disabled = false; if (btn.dataset.label) btn.innerHTML = btn.dataset.label; }
    }

    function download(blob, name) {
        var url = URL.createObjectURL(blob);
        var a = document.createElement("a");
        a.href = url;
        a.download = name;
        document.body.appendChild(a);
        a.click();
        a.remove();
        setTimeout(function () { URL.revokeObjectURL(url); }, 2000);
    }

    function run(btn, share) {
        var report = readReport();
        if (!report) return;
        var name = (report.fileName || "report") + ".pdf";
        busy(btn, true);
        build(report).then(function (blob) {
            var file = new File([blob], name, { type: "application/pdf" });
            if (share && navigator.canShare && navigator.canShare({ files: [file] })) {
                return navigator.share({ files: [file], title: report.title || "Report" }).catch(function (e) {
                    if (e && e.name === "AbortError") return;          // the user closed the share sheet
                    download(blob, name);
                });
            }
            download(blob, name);
            if (window.ptsToast) window.ptsToast("success", "PDF downloaded. You can now send it to your managers.");
        }).catch(function () {
            if (window.ptsToast) window.ptsToast("error", "Could not make the PDF. Please check the internet connection and try again.");
        }).then(function () { busy(btn, false); });
    }

    document.addEventListener("click", function (e) {
        var btn = e.target.closest ? e.target.closest("[data-pdf]") : null;
        if (!btn) return;
        e.preventDefault();
        run(btn, btn.getAttribute("data-pdf") === "share");
    });

    // the Share button is only useful where the device can share a file (phones, tablets, new Windows/Edge)
    document.addEventListener("DOMContentLoaded", function () {
        var canShare = !!(navigator.canShare && navigator.share && navigator.canShare({ files: [new File(["x"], "x.pdf", { type: "application/pdf" })] }));
        document.querySelectorAll('[data-pdf="share"]').forEach(function (b) { if (!canShare) b.style.display = "none"; });
    });
})();
