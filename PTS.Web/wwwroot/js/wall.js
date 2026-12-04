/* Wall / TV dashboard: builds the slides from /Wall/Data, switches them by itself, refreshes every minute. */
(function () {
    "use strict";
    var cfg = window.WALL || {};
    var stage = document.getElementById("stage");
    var dotsEl = document.getElementById("dots");
    var barEl = document.getElementById("bar");
    var playBtn = document.getElementById("play");
    var factorySel = document.getElementById("factorySel");

    var data = null, slides = [], idx = 0, playing = true, elapsed = 0, last = 0, charts = [];
    var factoryId = cfg.factoryId;
    var from = cfg.from || "", to = cfg.to || "";
    var SLIDE_MS = (cfg.seconds || 12) * 1000;

    function esc(s) { return String(s == null ? "" : s).replace(/[&<>"]/g, function (c) { return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]; }); }
    function n0(v) { return Math.round(+v || 0).toLocaleString(); }
    function n1(v) { return (Math.round((+v || 0) * 10) / 10).toLocaleString(); }
    function cls(st) { return st === "good" || st === "watch" || st === "bad" ? st : "idle"; }
    function paceCls(p, has) { return !has ? "idle" : p >= 95 ? "good" : p >= 80 ? "watch" : "bad"; }

    // ------------------------------------------------------------------ slides
    function overview(d) {
        var k = d.kpi;
        function card(tint, icon, label, value, sub, pct, suffix) {
            return '<div class="card3d ' + tint + '"><div class="kbadge"><i class="fa-solid ' + icon + '"></i></div><div class="lbl"><i class="fa-solid ' + icon + '"></i> ' + label + '</div>' +
                '<div class="big" data-count="' + value + '" data-suffix="' + (suffix || "") + '">0</div><div class="sub">' + sub + '</div>' +
                (pct == null ? "" : '<div class="meter"><i data-w="' + Math.min(100, pct) + '"></i></div>') + '</div>';
        }
        var qcRate = k.lineOut > 0 ? k.qcOut * 100 / k.lineOut : 0;
        return '<div class="stitle"><i class="fa-solid fa-gauge-high"></i> Today at a glance<small>' + esc(d.factoryName) + '</small></div>' +
            '<div class="kpis">' +
            card("tint-a", "fa-bullseye", "Forecast", k.forecast, "Planned for the day", null) +
            card("tint-g", "fa-arrow-right-from-bracket", "Line out", k.lineOut, n1(k.achievement) + "% of forecast", k.achievement) +
            card("tint-b", "fa-circle-check", "QC out", k.qcOut, n1(qcRate) + "% passed QC", qcRate) +
            card("tint-w", "fa-bolt", "Efficiency", k.eff, "Plan vs man-hours used", k.eff, "%") +
            card("tint-c", "fa-person-running", "Pace", k.pace, "Against what the forecast expects by now", k.pace, "%") +
            card("tint-r", "fa-scale-unbalanced", "Still to make", Math.max(0, k.forecast - k.lineOut), n0(k.lines) + " lines running", null) +
            '</div>';
    }

    function lineSort(a, b) {
        var na = (String(a).match(/\d+/) || [1e9])[0], nb = (String(b).match(/\d+/) || [1e9])[0];
        return (+na - +nb) || (a < b ? -1 : a > b ? 1 : 0);
    }

    function factories(d) {
        var f = d.factoryCards || [];
        var single = !!d.factoryId || f.length <= 1;
        var what = "Factory comparison";
        if (single) {
            // one factory chosen: comparing factories makes no sense, so compare its lines instead (the 8 biggest by forecast)
            f = (d.lines || []).slice().sort(function (a, b) { return b.forecast - a.forecast; }).slice(0, 8)
                .sort(function (a, b) { return lineSort(a.lineNo, b.lineNo); })
                .map(function (l) { return { factoryName: l.lineNo, forecastQty: l.forecast, lineOut: l.lineOut, qcOut: l.qcOut, pace: l.pace, efficiency: l.eff, status: l.status }; });
            what = "Line comparison";
        }
        if (!f.length) return null;
        var max = Math.max.apply(null, f.map(function (x) { return Math.max(x.forecastQty, x.lineOut, x.qcOut, 1); }));
        var groups = f.map(function (x) {
            function col(c, v) { return '<div class="col3 ' + c + '" data-h="' + (v / max * 100) + '"><em>' + n0(v) + '</em><div class="f"></div><div class="s"></div><div class="t"></div></div>'; }
            return '<div class="fgroup"><div class="cols">' + col("fc", x.forecastQty) + col("lo", x.lineOut) + col("qc", x.qcOut) + '</div>' +
                '<div class="fname ' + cls(x.status) + '">' + esc(x.factoryName) + '</div>' +
                '<div class="fmeta">Pace ' + n0(x.pace) + '% &middot; Eff ' + n1(x.efficiency) + '%</div></div>';
        }).join("");
        return '<div class="stitle"><i class="fa-solid fa-industry"></i> ' + what + '<small>' + (single ? esc(d.factoryName) + ' &middot; ' : '') + '3D view</small></div>' +
            '<div class="bars">' + groups + '</div>' +
            '<div class="legend"><span style="--k:#38bdf8">Forecast</span><span style="--k:#22c55e">Line out</span><span style="--k:#a855f7">QC out</span></div>';
    }

    function leaders(d) {
        var top = (d.top || []).slice(0, 3), watch = (d.watch || []).slice(0, 6);
        if (!top.length && !watch.length) return null;
        var order = [1, 0, 2], heights = [450, 560, 380];     // podium heights in canvas pixels: 2nd, 1st, 3rd
        var steps = order.map(function (i, pos) {
            var l = top[i];
            if (!l) return '<div class="pstep"></div>';
            return '<div class="pstep p' + (i + 1) + '">' + (i === 0 ? '<div class="crown"><i class="fa-solid fa-crown"></i></div>' : '') +
                '<div class="blk"><div class="rank">' + (i + 1) + '</div><div class="ln" style="font-size:' + (l.lineNo.length <= 8 ? 1.9 : l.lineNo.length <= 11 ? 1.45 : 1.2) + 'em">' + esc(l.lineNo) + '</div>' +
                '<div class="pc">' + n0(l.pace) + '%</div><div class="pcs">' + n0(l.lineOut) + ' pcs</div><div class="of">of ' + n0(l.forecast) + ' forecast</div></div></div>';
        }).join("");
        var rows = watch.map(function (l) {
            return '<div class="row ' + cls(l.status) + '"><div><b>' + esc(l.lineNo) + '</b> <small>' + esc(l.styleCode) + '</small><br><small>' + n0(l.lineOut) + ' of ' + n0(l.forecast) + ' pcs</small></div>' +
                '<div class="v ' + cls(l.status) + '">' + n0(l.pace) + '%<br><small>' + (l.short > 0 ? n0(l.short) + ' short' : 'on pace') + '</small></div></div>';
        }).join("") || '<div class="empty" style="font-size:1.1em">Every line is on pace</div>';
        return '<div class="stitle"><i class="fa-solid fa-trophy"></i> Line leaders<small>by pace</small></div>' +
            '<div class="podiumwrap"><div class="card3d podium">' + steps + '</div>' +
            '<div class="card3d"><div class="lbl" style="margin-bottom:1vmin"><i class="fa-solid fa-triangle-exclamation"></i> Needs attention</div><div class="list">' + rows + '</div></div></div>';
    }

    function hourly(d) {
        if (!d.hours || !d.hours.labels || !d.hours.labels.length) return null;
        var H = d.hours, made = H.lineOut.map(function (v) { return +v || 0; });
        var cnt = made.filter(function (v) { return v > 0; }).length;
        var sum = made.reduce(function (s, v) { return s + v; }, 0);
        var bi = 0, wi = -1;
        made.forEach(function (v, i) { if (v > made[bi]) bi = i; if (v > 0 && (wi < 0 || v < made[wi])) wi = i; });
        var tgt = H.target.length ? H.target.reduce(function (s, v) { return s + (+v || 0); }, 0) / H.target.length : 0;
        function st(c, icon, label, val, sub) { return '<div class="card3d ' + c + '"><i class="wm fa-solid ' + icon + '"></i><div class="lbl">' + label + '</div><div class="big" style="font-size:2.6em">' + val + '</div><div class="sub">' + sub + '</div></div>'; }
        return '<div class="stitle"><i class="fa-solid fa-chart-column"></i> Hour by hour<small>Line out, QC out and the hourly target</small></div>' +
            '<div class="hstat">' +
            st("tint-g", "fa-arrow-up-right-dots", "Best hour", cnt ? esc(H.labels[bi]) : "-", cnt ? n0(made[bi]) + " pcs" : "no counts yet") +
            st("tint-r", "fa-arrow-trend-down", "Weakest hour", wi >= 0 ? esc(H.labels[wi]) : "-", wi >= 0 ? n0(made[wi]) + " pcs" : "no counts yet") +
            st("tint-a", "fa-gauge", "Average per hour", cnt ? n0(sum / cnt) : "-", "pcs over " + cnt + " hour(s)") +
            st("tint-w", "fa-bullseye", "Hourly target", n0(tgt), "pcs every hour") + '</div>' +
            '<div class="two"><div class="card3d"><div class="lbl">Today by hour</div><div class="chartbox"><canvas id="cHour"></canvas></div></div>' +
            '<div class="card3d"><div class="lbl">Last 7 days</div><div class="chartbox"><canvas id="cTrend"></canvas></div></div></div>';
    }

    // Employee figures: relaxed, working heavy, stressed. Drawn as small pictures (no icon font has workers with moods).
    (function addFigures() {
        var svg = '<svg xmlns="http://www.w3.org/2000/svg" width="0" height="0" style="position:absolute" aria-hidden="true"><defs>' +
            // relaxed: sitting back in a chair, hands behind the head, a coffee on the side
            '<symbol id="fig-relax" viewBox="0 0 100 100" fill="none" stroke="currentColor" stroke-width="6" stroke-linecap="round" stroke-linejoin="round">' +
            '<circle cx="46" cy="24" r="10" fill="currentColor" stroke="none"/><path d="M47 36 L54 62"/><path d="M48 42 L64 34 L58 22"/><path d="M54 62 L76 62 L78 88"/>' +
            '<path d="M30 52 L36 90"/><path d="M36 72 L76 72"/><path d="M80 40 h10 v10 a5 5 0 0 1 -5 5 h-0 a5 5 0 0 1 -5 -5 z" stroke-width="4"/><path d="M82 32 q2 -4 0 -7 M88 32 q2 -4 0 -7" stroke-width="3"/></symbol>' +
            // heavy work: bent over, carrying a big box, sweat drops
            '<symbol id="fig-heavy" viewBox="0 0 100 100" fill="none" stroke="currentColor" stroke-width="6" stroke-linecap="round" stroke-linejoin="round">' +
            '<circle cx="36" cy="30" r="10" fill="currentColor" stroke="none"/><path d="M41 40 L60 62"/><path d="M47 46 L68 50"/><rect x="62" y="36" width="30" height="28" rx="3"/><path d="M62 50 h30" stroke-width="3"/>' +
            '<path d="M60 62 L54 90"/><path d="M60 62 L76 90"/><circle cx="22" cy="20" r="3" fill="currentColor" stroke="none"/><circle cx="16" cy="32" r="3" fill="currentColor" stroke="none"/><circle cx="24" cy="42" r="2.5" fill="currentColor" stroke="none"/></symbol>' +
            // stressed: hands on head, alarm marks around
            '<symbol id="fig-upset" viewBox="0 0 100 100" fill="none" stroke="currentColor" stroke-width="6" stroke-linecap="round" stroke-linejoin="round">' +
            '<circle cx="50" cy="36" r="10" fill="currentColor" stroke="none"/><path d="M50 48 L50 70"/><path d="M50 54 L34 42 L42 26"/><path d="M50 54 L66 42 L58 26"/>' +
            '<path d="M50 70 L38 92"/><path d="M50 70 L62 92"/><path d="M24 22 L30 30"/><path d="M76 22 L70 30"/><path d="M50 8 L50 16"/><path d="M16 40 L24 40"/><path d="M84 40 L76 40"/></symbol>' +
            // waiting: sitting still
            '<symbol id="fig-wait" viewBox="0 0 100 100" fill="none" stroke="currentColor" stroke-width="6" stroke-linecap="round" stroke-linejoin="round">' +
            '<circle cx="46" cy="26" r="10" fill="currentColor" stroke="none"/><path d="M46 38 L46 64"/><path d="M46 46 L64 58"/><path d="M46 64 L72 64 L74 90"/><path d="M30 56 L34 90"/><path d="M34 74 L74 74"/>' +
            '<circle cx="78" cy="30" r="12" stroke-width="4"/><path d="M78 24 v7 l5 3" stroke-width="3.5"/></symbol>' +
            '</defs></svg>';
        document.body.insertAdjacentHTML("afterbegin", svg);
    })();
    function fig(sym) { return '<svg class="fig" viewBox="0 0 100 100"><use href="#' + sym + '"/></svg>'; }

    // The mood of a line, shown as a worker: happy on target, working hard a little behind, upset when well behind
    function mood(pace, has) {
        if (!has) return { k: "wait", sym: "fig-wait", label: "Waiting to start" };
        if (pace >= 100) return { k: "happy", sym: "fig-relax", label: "Relaxed, ahead of plan" };
        if (pace >= 95) return { k: "happy", sym: "fig-relax", label: "Relaxed, on target" };
        if (pace >= 80) return { k: "hard", sym: "fig-heavy", label: "Heavy work, a little behind" };
        return { k: "upset", sym: "fig-upset", label: "Stressed, well behind" };
    }

    function tilePages(d) {
        var lines = d.lines || [];
        if (!lines.length) return [];
        var per = 12, pages = [];
        for (var i = 0; i < lines.length; i += per) pages.push(lines.slice(i, i + per));
        return pages.map(function (page, pi) {
            var cols = page.length <= 3 ? page.length : page.length <= 6 ? 3 : 4;
            var tiles = page.map(function (l, ti) {
                var has = l.forecast > 0, st = paceCls(l.pace, has), m = mood(l.pace, has);
                return '<div class="tile mood-' + m.k + ' ' + st + '" style="animation-delay:' + (ti * 45) + 'ms">' +
                    '<div class="face">' + fig(m.sym) + '</div>' +
                    '<div class="tbody"><div class="n" style="font-size:' + (l.lineNo.length <= 9 ? 1.5 : l.lineNo.length <= 12 ? 1.2 : 1) + 'em">' + esc(l.lineNo) + '</div>' +
                    '<div class="p">' + (has ? n0(l.pace) + '%' : '-') + '</div>' +
                    '<div class="d">' + n0(l.lineOut) + ' / ' + n0(l.forecast) + ' pcs' + (l.short > 0 ? ' &middot; ' + n0(l.short) + ' short' : '') + '</div>' +
                    '</div><div class="ml">' + m.label + '</div></div>';
            }).join("");
            return {
                id: "tiles" + pi,
                html: '<div class="stitle"><i class="fa-solid fa-people-group"></i> Every line, live<small>' + (pages.length > 1 ? 'page ' + (pi + 1) + ' of ' + pages.length + ' &middot; ' : '') + 'how the team on each line is doing</small></div>' +
                    '<div class="tiles" style="grid-template-columns:repeat(' + cols + ',1fr)">' + tiles + '</div>' +
                    '<div class="moodkey"><span style="color:#5dffb0">' + fig("fig-relax") + ' Relaxed, on target (95% +)</span>' +
                    '<span style="color:#ffd45e">' + fig("fig-heavy") + ' Heavy work (80 to 95%)</span>' +
                    '<span style="color:#ff7b93">' + fig("fig-upset") + ' Stressed, behind (under 80%)</span>' +
                    '<span style="color:#94a3b8">' + fig("fig-wait") + ' Waiting to start</span></div>'
            };
        });
    }

    // ---- AI Decision Center: reads the hourly output so far, predicts where each line ends today, and says who will meet the target
    var predState = null;
    function predictLine(hours, made, forecast) {
        var h = hours || [], W = h.length, act = 0;
        h.forEach(function (v, i) { if (v > 0) act = i + 1; });
        var left = Math.max(0, W - act);
        var recent = h.slice(0, act).filter(function (v) { return v > 0; }).slice(-3);      // the speed of the last 3 working hours
        var rate = recent.length ? recent.reduce(function (s, v) { return s + v; }, 0) / recent.length : 0;
        var pred = made + rate * left;
        var need = left > 0 ? Math.max(0, (forecast - made) / left) : 0;
        var p = pct(pred, forecast);
        var res = act === 0 ? "wait" : p >= 99.5 ? "meet" : p >= 90 ? "close" : "miss";
        return { act: act, left: left, rate: rate, pred: pred, need: need, pct: p, res: res, gap: pred - forecast };
    }

    function insights(d) {
        var H = d.hours;
        if (d.isPeriod || !H || !H.labels || !H.labels.length) return null;      // a prediction needs one running day
        var k = d.kpi, target = k.forecast;
        // the factory's FULL working day, not just the hours that already have counts (those labels stop at the last entered hour)
        var WH = 0;
        (d.factoryCards || []).forEach(function (x) { WH = Math.max(WH, Math.round(x.workingHours || 0)); });
        (d.lines || []).forEach(function (l) { WH = Math.max(WH, (l.hours || []).length); });
        var W = Math.max(H.labels.length, WH);
        var made = [], labelsAll = [];
        for (var q = 0; q < W; q++) { made.push(q < H.lineOut.length ? (+H.lineOut[q] || 0) : 0); labelsAll.push(q < H.labels.length ? H.labels[q] : "H" + (q + 1)); }
        var total = made.reduce(function (s, v) { return s + v; }, 0);
        var tgtHr = W > 0 ? target / W : 0;
        var f = predictLine(made, total, target);

        // chart data: per hour (made / predicted) and running totals (made+predicted / target)
        var perMade = [], perPred = [], cumA = [], cumP = [], cumT = [], ca = 0, cp = 0, ct = 0;
        for (var i = 0; i < W; i++) {
            if (i < f.act) { perMade.push(made[i]); perPred.push(null); ca += made[i]; cumA.push(ca); cumP.push(i === f.act - 1 ? ca : null); cp = ca; }
            else { perMade.push(null); perPred.push(Math.round(f.rate)); cp += f.rate; cumA.push(null); cumP.push(Math.round(cp)); }
            ct += i < H.target.length ? (+H.target[i] || 0) : tgtHr; cumT.push(Math.round(ct));
        }
        predState = { labels: labelsAll, perMade: perMade, perPred: perPred, cumA: cumA, cumP: cumP, cumT: cumT };

        var verdict = target <= 0 ? "idle" : f.act === 0 ? "wait" : f.res;
        var label = H.labels[Math.max(0, f.act - 1)];
        var banner = {
            idle: ['idle', 'fa-hourglass-half', 'No forecast set for today'],
            wait: ['idle', 'fa-hourglass-half', 'Waiting for the first hourly count'],
            meet: ['good', 'fa-circle-check', 'WILL MEET TODAY\'S TARGET'],
            close: ['warn', 'fa-triangle-exclamation', 'CLOSE: ' + n0(-f.gap) + ' PCS SHORT'],
            miss: ['bad', 'fa-circle-xmark', 'WILL MISS TARGET BY ' + n0(-f.gap) + ' PCS']
        }[verdict];

        var say = verdict === "idle" || verdict === "wait" ? "I will predict the day as soon as the counts and the forecast are in."
            : "After " + label + " we have made " + n0(total) + " pcs. At the speed of the last hours we finish with about " + n0(f.pred) + " pcs, " + n0(f.pct) + "% of the " + n0(target) + " target."
              + (f.left > 0 && f.need > 0 && f.res !== "meet" ? " To meet it every remaining hour must give " + n0(f.need) + " pcs." : "");

        // line by line
        var lines = (d.lines || []).filter(function (l) { return l.forecast > 0; }).map(function (l) {
            var p = predictLine(l.hours, l.lineOut, l.forecast);
            return { name: l.lineNo, made: l.lineOut, forecast: l.forecast, p: p };
        });
        var order = { miss: 0, close: 1, wait: 2, meet: 3 };
        lines.sort(function (x, y) { return (order[x.p.res] - order[y.p.res]) || (x.p.gap - y.p.gap); });
        var meetN = lines.filter(function (x) { return x.p.res === "meet"; }).length;
        var rowH = Math.min(56, Math.max(24, Math.floor(560 / (lines.length + 1))));
        var fs = Math.max(13, Math.min(25, Math.floor(rowH * 0.5)));
        var rows = lines.map(function (x, i) {
            var p = x.p, txt = { meet: "WILL MEET", close: "CLOSE -" + n0(-p.gap), miss: "MISS -" + n0(-p.gap), wait: "NOT STARTED" }[p.res];
            return '<tr class="pd-row" style="height:' + rowH + 'px;--dl:' + (1.2 + i * 0.12) + 's"><td>' + esc(x.name) + '</td><td>' + n0(x.made) + '</td><td><b>' + (p.res === "wait" ? "-" : n0(p.pred)) + '</b></td><td>' + n0(x.forecast) + '</td>' +
                '<td>' + (p.left > 0 && p.res !== "meet" && p.res !== "wait" ? n0(p.need) : "-") + '</td><td><span class="pd-res ' + p.res + '">' + txt + '</span></td></tr>';
        }).join("");

        return '<div class="stitle"><i class="fa-solid fa-robot"></i> AI Decision Center<small>can we meet today\'s target? &middot; ' + esc(d.factoryName) + '</small></div>' +
            '<div class="pd">' +
            '<div class="pd-left">' +
            '<div class="card3d pd-agent"><div class="ai-bot"><i class="fa-solid fa-robot"></i><span class="ai-scan"></span></div>' +
            '<div class="ai-say"><b>AI AGENT <span class="ai-dot"></span></b><span class="ai-type" data-text="' + esc(say) + '"></span></div></div>' +
            '<div class="pd-banner ' + banner[0] + '"><i class="fa-solid ' + banner[1] + '"></i><span>' + banner[2] + '</span></div>' +
            '<div class="pd-nums">' +
            '<div class="pd-n"><small>Made so far</small><b data-count="' + total + '">0</b></div>' +
            '<div class="pd-n"><small>Predicted today</small><b class="' + (f.res === "meet" ? "good" : f.res === "close" ? "watch" : "bad") + '" data-count="' + f.pred + '">0</b></div>' +
            '<div class="pd-n"><small>Target</small><b data-count="' + target + '">0</b></div>' +
            '<div class="pd-n"><small>Hours left</small><b data-count="' + f.left + '">0</b></div></div>' +
            '<div class="card3d pd-chart"><div class="chartbox"><canvas id="cPred"></canvas></div></div></div>' +
            '<div class="card3d pd-right"><div class="lbl"><i class="fa-solid fa-list-check"></i> Line by line: will it meet today? <span class="pd-sum">' + meetN + ' of ' + lines.length + ' will meet</span></div>' +
            '<table class="pd-t" style="font-size:' + fs + 'px"><thead><tr><th>Line</th><th>Made</th><th>Predicted</th><th>Target</th><th>Needs/hr</th><th>Result</th></tr></thead><tbody>' + rows + '</tbody></table></div></div>';
    }

    function animateAI(root) {
        root.querySelectorAll(".pd-row").forEach(function (el) { el.classList.add("go"); });
        var t = root.querySelector(".ai-type");
        if (t) {
            var text = t.getAttribute("data-text") || "", n = 0;
            t.textContent = "";
            var timer = setInterval(function () { n++; t.textContent = text.slice(0, n); if (n >= text.length) clearInterval(timer); }, 22);
        }
        if (!window.Chart || !predState) return;
        Chart.defaults.color = "#c3cff0"; Chart.defaults.font.size = 18;
        var p = predState, grid = { color: "rgba(255,255,255,.1)" };
        charts.push(new Chart(root.querySelector("#cPred"), {
            data: { labels: p.labels, datasets: [
                { type: "bar", label: "Made (per hour)", data: p.perMade, backgroundColor: "#22e58b", borderRadius: 6, yAxisID: "y", order: 3 },
                { type: "bar", label: "Predicted (per hour)", data: p.perPred, backgroundColor: "rgba(56,189,248,.55)", borderColor: "#38bdf8", borderWidth: 2, borderRadius: 6, yAxisID: "y", order: 3 },
                { type: "line", label: "Total made", data: p.cumA, borderColor: "#fff", backgroundColor: "#fff", borderWidth: 4, pointRadius: 5, tension: .2, yAxisID: "y1", order: 1 },
                { type: "line", label: "Total predicted", data: p.cumP, borderColor: "#38bdf8", borderDash: [10, 8], borderWidth: 4, pointRadius: 4, tension: .2, yAxisID: "y1", order: 1 },
                { type: "line", label: "Target total", data: p.cumT, borderColor: "#ffc233", borderDash: [4, 6], borderWidth: 3, pointRadius: 0, yAxisID: "y1", order: 2 }] },
            options: { maintainAspectRatio: false, animation: { duration: 1600 }, plugins: { legend: { labels: { boxWidth: 14 } } },
                scales: { y: { grid: grid, beginAtZero: true, title: { display: true, text: "per hour" } }, y1: { position: "right", grid: { display: false }, beginAtZero: true, title: { display: true, text: "running total" } }, x: { grid: { display: false } } } }
        }));
    }

    // ---- Cadre balance: how many MO and helpers each line needs to still meet today's target, and who can move where
    var cadreState = null;
    function cadre(d) {
        if (d.isPeriod) return null;
        var rowsD = (d.lines || []).filter(function (l) { return l.forecast > 0; }).map(function (l) {
            var h = l.hours || [], W = h.length, act = 0;
            h.forEach(function (v, i) { if (v > 0) act = i + 1; });
            var left = Math.max(0, W - act);
            var measured = l.pcsPerOperatorHour > 0;
            // pieces one operator makes in an hour: measured today, or from the SMV at 85% efficiency when there are no counts yet
            var perOp = measured ? l.pcsPerOperatorHour : (l.smv > 0 ? 60 * 0.85 / l.smv : 0);
            var rate = left > 0 ? Math.max(0, (l.forecast - l.lineOut) / left) : 0;     // pieces each remaining hour must give
            var req = perOp > 0 && left > 0 ? Math.ceil(rate / perOp - 0.0001) : 0;
            var mo = +l.mo || 0, hp = +l.helper || 0, present = mo + hp;
            var share = present > 0 ? mo / present : 1;
            var reqMo = Math.round(req * share), reqHp = Math.max(0, req - reqMo);
            var done = left === 0 || l.lineOut >= l.forecast;
            var bal = done ? 0 : present - req;
            return { name: l.lineNo, mo: mo, hp: hp, present: present, req: done ? present : req, reqMo: reqMo, reqHp: reqHp, bal: Math.round(bal), measured: measured, done: done, noPerOp: perOp <= 0 };
        });
        if (!rowsD.length) return null;

        // who can help whom: spare people go to the lines that are short
        var spare = rowsD.filter(function (x) { return x.bal > 0; }).map(function (x) { return { name: x.name, n: x.bal }; }).sort(function (a, b) { return b.n - a.n; });
        var short = rowsD.filter(function (x) { return x.bal < 0; }).map(function (x) { return { name: x.name, n: -x.bal }; }).sort(function (a, b) { return b.n - a.n; });
        var moves = [];
        short.forEach(function (t) {
            spare.forEach(function (sp) {
                if (t.n > 0 && sp.n > 0) { var m = Math.min(t.n, sp.n); moves.push({ from: sp.name, to: t.name, n: m }); t.n -= m; sp.n -= m; }
            });
        });
        var shortTot = rowsD.reduce(function (s, x) { return s + (x.bal < 0 ? -x.bal : 0); }, 0);
        var spareTot = rowsD.reduce(function (s, x) { return s + (x.bal > 0 ? x.bal : 0); }, 0);
        var stillShort = moves.length ? short.reduce(function (s, t) { return s + t.n; }, 0) : shortTot;
        var presentMo = rowsD.reduce(function (s, x) { return s + x.mo; }, 0), presentHp = rowsD.reduce(function (s, x) { return s + x.hp; }, 0);
        var reqTot = rowsD.reduce(function (s, x) { return s + x.req; }, 0);

        var banner = stillShort > 0
            ? ['bad', 'fa-user-plus', 'SHORT ' + n0(stillShort) + ' PEOPLE EVEN AFTER MOVING SPARE STAFF: ADD CADRE OR PLAN OVERTIME']
            : shortTot > 0 ? ['warn', 'fa-people-arrows', n0(shortTot) + ' PEOPLE SHORT: MOVE SPARE STAFF AND TODAY\'S TARGET CAN BE MET']
            : ['good', 'fa-circle-check', 'ENOUGH CADRE TO MEET TODAY\'S TARGET' + (spareTot > 0 ? ' (' + n0(spareTot) + ' SPARE)' : '')];

        cadreState = rowsD;
        var rowH = Math.min(50, Math.max(24, Math.floor(540 / (rowsD.length + 1))));
        var fs = Math.max(13, Math.min(24, Math.floor(rowH * 0.5)));
        var order = rowsD.slice().sort(function (a, b) { return a.bal - b.bal; });
        var trs = order.map(function (x, i) {
            var cls2 = x.done ? "wait" : x.bal < 0 ? "miss" : x.bal > 0 ? "meet" : "close";
            var txt = x.done ? "DONE" : x.bal < 0 ? "SHORT " + n0(-x.bal) : x.bal > 0 ? "SPARE " + n0(x.bal) : "BALANCED";
            return '<tr class="pd-row" style="height:' + rowH + 'px;--dl:' + (1.1 + i * 0.1) + 's"><td>' + esc(x.name) + '</td><td>' + n0(x.mo) + '</td><td>' + n0(x.hp) + '</td>' +
                '<td><b>' + (x.done ? "-" : x.noPerOp ? "?" : n0(x.req) + " <small>(" + n0(x.reqMo) + "+" + n0(x.reqHp) + ")</small>") + '</b></td><td><span class="pd-res ' + cls2 + '">' + txt + '</span></td></tr>';
        }).join("");
        var mv = moves.slice(0, 5).map(function (m, i) {
            return '<div class="cb-move" style="--dl:' + (1 + i * 0.25) + 's"><i class="fa-solid fa-people-arrows"></i><span>Move <b>' + n0(m.n) + '</b> from <b>' + esc(m.from) + '</b> to <b>' + esc(m.to) + '</b></span></div>';
        }).join("") || '<div class="cb-move none"><i class="fa-solid fa-circle-check"></i><span>' + (shortTot > 0 ? 'No spare staff on other lines to move' : 'No move needed: every line has enough people') + '</span></div>';
        var assumed = rowsD.some(function (x) { return !x.measured && !x.done; });

        return '<div class="stitle"><i class="fa-solid fa-people-arrows"></i> Cadre balance<small>MO and helpers needed to meet today\'s target &middot; ' + esc(d.factoryName) + '</small></div>' +
            '<div class="pd-banner ' + banner[0] + '"><i class="fa-solid ' + banner[1] + '"></i><span>' + banner[2] + '</span></div>' +
            '<div class="pd-nums">' +
            '<div class="pd-n"><small>MO present</small><b data-count="' + presentMo + '">0</b></div>' +
            '<div class="pd-n"><small>Helpers present</small><b data-count="' + presentHp + '">0</b></div>' +
            '<div class="pd-n"><small>People needed</small><b class="' + (reqTot > presentMo + presentHp ? "bad" : "good") + '" data-count="' + reqTot + '">0</b></div>' +
            '<div class="pd-n"><small>Net balance</small><b class="' + (presentMo + presentHp - reqTot < 0 ? "bad" : "good") + '">' + ((presentMo + presentHp - reqTot) > 0 ? "+" : "") + n0(presentMo + presentHp - reqTot) + '</b></div></div>' +
            '<div class="pd"><div class="pd-left"><div class="card3d pd-chart"><div class="lbl">People present vs people needed, line by line</div><div class="chartbox"><canvas id="cCadre"></canvas></div></div>' +
            '<div class="card3d cb-moves"><div class="lbl"><i class="fa-solid fa-lightbulb"></i> What to do</div>' + mv + '</div></div>' +
            '<div class="card3d pd-right"><div class="lbl">Line by line <span class="pd-sum">' + (assumed ? 'some lines estimated at 85% efficiency' : 'from today\'s real speed') + '</span></div>' +
            '<table class="pd-t" style="font-size:' + fs + 'px"><thead><tr><th>Line</th><th>MO</th><th>Helper</th><th>Needed (MO+H)</th><th>Balance</th></tr></thead><tbody>' + trs + '</tbody></table></div></div>';
    }
    function drawCadre(root) {
        root.querySelectorAll(".pd-row, .cb-move").forEach(function (el) { el.classList.add("go"); });
        if (!window.Chart || !cadreState) return;
        Chart.defaults.color = "#c3cff0"; Chart.defaults.font.size = 18;
        var r = cadreState;
        charts.push(new Chart(root.querySelector("#cCadre"), {
            type: "bar",
            data: { labels: r.map(function (x) { return x.name; }), datasets: [
                { label: "Present (MO + helper)", data: r.map(function (x) { return x.present; }), backgroundColor: "#38bdf8", borderRadius: 6 },
                { label: "Needed to meet target", data: r.map(function (x) { return x.req; }), backgroundColor: r.map(function (x) { return x.done ? "#64748b" : x.bal < 0 ? "#ff4d6d" : "#22e58b"; }), borderRadius: 6 }] },
            options: { maintainAspectRatio: false, animation: { duration: 1500 }, scales: { y: { grid: { color: "rgba(255,255,255,.1)" }, beginAtZero: true, ticks: { precision: 0 } }, x: { grid: { display: false }, ticks: { autoSkip: false, maxRotation: 60 } } } }
        }));
    }

    // Same three charts as the existing dashboard: Forecast vs Actual, Efficiency line-wise, Line out vs QC out
    function lineCharts(d) {
        if (!(d.lines || []).length) return null;
        return '<div class="stitle"><i class="fa-solid fa-chart-simple"></i> Line performance<small>' + esc(d.factoryName) + '</small></div>' +
            '<div class="three">' +
            '<div class="card3d"><div class="lbl">Forecast vs Actual</div><div class="chartbox"><canvas id="cFA"></canvas></div></div>' +
            '<div class="card3d"><div class="lbl">Efficiency line-wise</div><div class="chartbox"><canvas id="cEF"></canvas></div></div>' +
            '<div class="card3d"><div class="lbl">Line out vs QC out</div><div class="chartbox"><canvas id="cLQ"></canvas></div></div>' +
            '</div>';
    }

    function wavg(lines, key) {
        var w = 0, s = 0;
        lines.forEach(function (l) { if (l.avHr > 0) { w += l.avHr; s += (+l[key] || 0) * l.avHr; } });
        return w > 0 ? s / w : 0;
    }

    // The tiles of the existing dashboard: Forecast / Actual / Balance, MO + Helper, Best line, efficiencies, buyers
    function scoreboard(d) {
        var k = d.kpi, ls = d.lines || [];
        var mo = 0, hp = 0;
        ls.forEach(function (l) { mo += +l.mo || 0; hp += +l.helper || 0; });
        var best = (d.top || [])[0];
        var planEff = k.eff, actEff = wavg(ls, "effQc");
        var balance = k.forecast - k.lineOut;
        var buyers = (d.buyers || []).map(function (b) { return '<span class="chip">' + esc(b) + '</span>'; }).join("") || '<span class="sub">No customer data</span>';
        function t(tint, icon, label, body, meter) {
            return '<div class="card3d ' + tint + '"><div class="kbadge"><i class="fa-solid ' + icon + '"></i></div><div class="lbl">' + label + '</div>' + body +
                (meter == null ? "" : '<div class="meter"><i data-w="' + Math.min(100, meter) + '"></i></div>') + '</div>';
        }
        return '<div class="stitle"><i class="fa-solid fa-table-cells-large"></i> Scoreboard<small>' + esc(d.factoryName) + '</small></div>' +
            '<div class="score">' +
            t("tint-a", "fa-chart-line", "Total forecast", '<div class="big" data-count="' + k.forecast + '">0</div>') +
            t("tint-g", "fa-circle-check", "Total actual", '<div class="big" data-count="' + k.lineOut + '">0</div><div class="sub">Line out</div>') +
            t(balance > 0 ? "tint-w" : "tint-g", "fa-scale-balanced", "Total balance", '<div class="big" data-count="' + balance + '">0</div>') +
            t("tint-r", "fa-people-group", "MO / Helper", '<div class="duo"><div><div class="big" data-count="' + mo + '">0</div><div class="sub">MO</div></div><div><div class="big" data-count="' + hp + '">0</div><div class="sub">Helper</div></div></div>') +
            t("tint-w", "fa-trophy", "Best line", best ? '<div class="big" style="font-size:3em">' + esc(best.lineNo) + '</div><div class="sub">' + n0(best.pace) + '% pace &middot; ' + n0(best.lineOut) + ' pcs</div>' : '<div class="sub">No line yet</div>') +
            t("tint-a", "fa-chart-line", "Plan efficiency", '<div class="big" data-count="' + planEff + '" data-suffix="%">0</div>', planEff) +
            t("tint-c", "fa-bolt", "Actual efficiency", '<div class="big" data-count="' + actEff + '" data-suffix="%">0</div>', actEff) +
            t("tint-b", "fa-users", "Today's running buyers", '<div class="chips">' + buyers + '</div>') +
            '</div>';
    }

    // Production details: one row per line with the hour counts (like the existing detail table)
    function detailPages(d) {
        var ls = d.lines || [];
        if (!ls.length) return [];
        var per = 1000, pages = [], maxH = 0;   // every line on ONE screen (never split into pages)
        ls.forEach(function (l) { maxH = Math.max(maxH, (l.hours || []).length); });
        for (var i = 0; i < ls.length; i += per) pages.push(ls.slice(i, i + per));
        return pages.map(function (page, pi) {
            // row height and text size are worked out so ALL the lines of the page fit the screen: no scrolling, up or across
            var rowH = Math.min(58, Math.max(11, Math.floor(650 / (page.length + 1))));
            var fs = Math.max(8, Math.min(26, Math.floor(rowH * 0.56)));
            var head = '<tr><th class="w-line">Line</th><th class="w-style">Style</th><th class="w-s">SMV</th><th class="w-m">Forecast</th><th class="w-s">MO</th><th class="w-s">Helper</th>';
            for (var h = 1; h <= maxH; h++) head += '<th>' + h + 'h</th>';
            head += '<th class="w-m">Line out</th><th class="w-m">QC out</th><th class="w-m">Balance</th><th class="w-m">Plan EFF</th><th class="w-m">Actual EFF</th></tr>';
            var rows = page.map(function (l) {
                var cells = '';
                for (var h = 0; h < maxH; h++) {
                    var v = (l.hours || [])[h];
                    var c = v == null ? "" : v <= 0 ? "bad" : (l.targetPerHour > 0 && v >= l.targetPerHour ? "good" : "watch");
                    cells += '<td><span class="hc ' + c + '">' + (v == null ? "-" : n0(v)) + '</span></td>';
                }
                var bal = l.forecast - l.lineOut;
                return '<tr style="height:' + rowH + 'px"><td class="ln"><b>' + esc(l.lineNo) + '</b></td><td>' + esc(l.styles) + '</td><td>' + n1(l.smv) + '</td><td>' + n0(l.forecast) + '</td><td><span class="hc info">' + n0(l.mo) + '</span></td><td><span class="hc info">' + n0(l.helper) + '</span></td>' + cells +
                    '<td><b>' + n0(l.lineOut) + '</b></td><td><b>' + n0(l.qcOut) + '</b></td><td><span class="hc ' + (bal > 0 ? "watch" : "good") + '">' + n0(bal) + '</span></td>' +
                    '<td><span class="hc ' + (l.eff >= 80 ? "good" : l.eff > 0 ? "bad" : "") + '">' + n1(l.eff) + '%</span></td><td><span class="hc ' + (l.effQc >= 80 ? "good" : l.effQc > 0 ? "bad" : "") + '">' + n1(l.effQc) + '%</span></td></tr>';
            }).join("");
            return {
                id: "detail" + pi,
                html: '<div class="stitle"><i class="fa-solid fa-table-list"></i> Production details<small>' + (pages.length > 1 ? 'page ' + (pi + 1) + ' of ' + pages.length : esc(d.factoryName)) + '</small></div>' +
                    '<div class="card3d tbl"><table class="dt" style="font-size:' + fs + 'px"><thead>' + head + '</thead><tbody>' + rows + '</tbody></table></div>'
            };
        });
    }

    function drawLineCharts(root) {
        if (!window.Chart) return;
        Chart.defaults.color = "#94a3c8";
        Chart.defaults.font.size = 18;
        var ls = data.lines || [], labels = ls.map(function (l) { return l.lineNo; });
        var grid = { color: "rgba(255,255,255,.08)" };
        var opt = function (extra) {
            return Object.assign({ maintainAspectRatio: false, animation: { duration: 1400 }, plugins: { legend: { labels: { boxWidth: 12 } } },
                scales: { y: { grid: grid, beginAtZero: true }, x: { grid: { display: false }, ticks: { maxRotation: 70, autoSkip: false } } } }, extra || {});
        };
        charts.push(new Chart(root.querySelector("#cFA"), { type: "bar", data: { labels: labels, datasets: [
            { label: "Forecast", data: ls.map(function (l) { return l.forecast; }), backgroundColor: "#38bdf8", borderRadius: 6 },
            { label: "Actual", data: ls.map(function (l) { return l.lineOut; }), backgroundColor: "#22e58b", borderRadius: 6 }] }, options: opt() }));
        charts.push(new Chart(root.querySelector("#cEF"), { type: "bar", data: { labels: labels, datasets: [
            { label: "Plan eff %", data: ls.map(function (l) { return l.eff; }), backgroundColor: "#a78bfa", borderRadius: 6 },
            { label: "Actual eff %", data: ls.map(function (l) { return l.effQc; }), backgroundColor: "#ffc233", borderRadius: 6 }] }, options: opt() }));
        charts.push(new Chart(root.querySelector("#cLQ"), { type: "bar", data: { labels: labels, datasets: [
            { label: "Line out", data: ls.map(function (l) { return l.lineOut; }), backgroundColor: "#6366f1", borderRadius: 6 },
            { label: "QC out", data: ls.map(function (l) { return l.qcOut; }), backgroundColor: "#f472b6", borderRadius: 6 }] }, options: opt() }));
    }


    // ---- Management summary: factory ranking table + achievement doughnut + loss Pareto
    function management(d) {
        var f = d.factoryCards || [];
        var single = !!d.factoryId || f.length <= 1;
        var items;
        if (single) {
            // one factory chosen: a single factory row would leave the table empty, so rank its lines instead
            items = (d.lines || []).slice().sort(function (a, b) { return b.pace - a.pace; }).map(function (l) {
                return { name: l.lineNo, forecast: l.forecast, lineOut: l.lineOut, qcOut: l.qcOut, ach: pct(l.lineOut, l.forecast), eff: l.eff,
                    short: l.short, status: l.status };
            });
        } else {
            items = f.slice().sort(function (a, b) { return b.pace - a.pace; }).map(function (x) {
                var proj = x.activeHours > 0 && !d.isPeriod ? x.lineOut * Math.max(1, x.workingHours) / x.activeHours : x.lineOut;
                return { name: x.factoryName, forecast: x.forecastQty, lineOut: x.lineOut, qcOut: x.qcOut, ach: x.achievement, eff: x.efficiency,
                    short: d.isPeriod ? null : Math.max(0, x.forecastQty - proj), status: x.status };
            });
        }
        if (!items.length) return null;

        // rows share the height: the more rows, the smaller the text, but everything is always visible
        var rowH = Math.min(70, Math.max(24, Math.floor(600 / (items.length + 1))));
        var fs = Math.max(13, Math.min(28, Math.floor(rowH * 0.46)));
        var rows = items.map(function (x) {
            var qr = pct(x.qcOut, x.lineOut), st = cls(x.status);
            return '<tr style="height:' + rowH + 'px"><td>' + esc(x.name) + '</td><td>' + n0(x.forecast) + '</td><td>' + n0(x.lineOut) + '</td><td>' + n0(x.qcOut) + '</td>' +
                '<td class="' + (x.ach >= 95 ? "good" : x.ach >= 80 ? "watch" : "bad") + '">' + n1(x.ach) + '%</td>' +
                '<td>' + n1(x.eff) + '%</td><td class="' + (qr >= 95 ? "good" : "watch") + '">' + n1(qr) + '%</td>' +
                '<td>' + (x.short == null ? "-" : n0(x.short)) + '</td><td><span class="pill ' + st + '">' + ({ good: "ON TRACK", watch: "WATCH", bad: "BEHIND", idle: "WAITING" }[st]) + '</span></td></tr>';
        }).join("");
        var k = d.kpi, done = Math.min(100, pct(k.lineOut, k.forecast));
        return '<div class="stitle"><i class="fa-solid fa-briefcase"></i> Management summary<small>' + esc(d.factoryName) + ' &middot; ' + esc(d.date) + '</small></div>' +
            '<div class="mgmt"><div class="card3d"><div class="lbl">' + (single ? "Line ranking" : "Factory ranking") + '</div>' +
            '<table class="ft" style="font-size:' + fs + 'px"><thead><tr><th>' + (single ? "Line" : "Factory") + '</th><th>Forecast</th><th>Line out</th><th>QC out</th><th>Achieved</th><th>EFF</th><th>QC pass</th><th>' + (d.isPeriod ? "-" : (single ? "Short" : "Short by day end")) + '</th><th>Status</th></tr></thead><tbody>' + rows + '</tbody></table></div>' +
            '<div class="card3d"><div class="lbl">Forecast achieved</div><div class="chartbox"><canvas id="cDonut"></canvas>' +
            '<div class="dn-center"><b>' + n0(done) + '%</b><small>of forecast</small></div></div></div></div>';
    }

    function drawMgmt(root) {
        if (!window.Chart) return;
        Chart.defaults.color = "#c3cff0";
        Chart.defaults.font.size = 20;
        var k = data.kpi, left = Math.max(0, k.forecast - k.lineOut);
        charts.push(new Chart(root.querySelector("#cDonut"), {
            type: "doughnut",
            data: { labels: ["Line out", "Still to make"], datasets: [{ data: [k.lineOut, left], backgroundColor: ["#22e58b", "rgba(255,255,255,.16)"], borderWidth: 0 }] },
            options: { maintainAspectRatio: false, cutout: "70%", animation: { duration: 1600 }, plugins: { legend: { position: "bottom" } } }
        }));
    }

    // ---- Decision board: what to do, in order of impact
    function decisionItems(d) {
        var k = d.kpi, ls = d.lines || [], f = d.factoryCards || [], items = [];
        var behind = ls.filter(function (l) { return l.short > 0; }).sort(function (a, b) { return b.short - a.short; });
        behind.slice(0, 3).forEach(function (l) {
            items.push({ level: "bad", impact: l.short, title: "Support line " + l.lineNo + " (" + l.factoryName + ")",
                text: n0(l.short) + " pcs behind pace" + (l.catchUpPerHour > 0 ? "; needs " + n0(l.catchUpPerHour) + " pcs/hour to recover. Add operators, remove the blocker or plan overtime." : ".") });
        });
        if (d.reasons && d.reasons.length) {
            var r = d.reasons[0];
            items.push({ level: "warn", impact: r.lost, title: "Fix the top loss: " + r.reason, text: n0(r.hours) + " hour(s) lost. Remove this first, it gives back the most output." });
        }
        if (f.length > 1) {
            var s = f.slice().sort(function (a, b) { return b.pace - a.pace; });
            var worst = s[s.length - 1], best = s[0];
            if (worst.pace < 90) items.push({ level: "warn", impact: Math.max(0, worst.forecastQty - worst.lineOut), title: "Review " + worst.factoryName, text: "Pace " + n0(worst.pace) + "% against " + best.factoryName + " at " + n0(best.pace) + "%. Learn from the best floor." });
        }
        var qr = k.lineOut > 0 ? k.qcOut * 100 / k.lineOut : 100;
        if (k.lineOut > 0 && qr < 95) items.push({ level: "bad", impact: k.lineOut - k.qcOut, title: "QC pass rate is low (" + n1(qr) + "%)", text: n0(k.lineOut - k.qcOut) + " pcs not passed. Check the defect source before it builds up." });
        if (k.potential > 0) items.push({ level: "info", impact: k.potential, title: "Productivity opportunity", text: n0(k.potential) + " pcs could be recovered with better productivity today." });
        var onTrack = ls.filter(function (l) { return l.forecast > 0 && l.pace >= 95; });
        if (onTrack.length) items.push({ level: "good", impact: onTrack.length, title: onTrack.length + " line(s) on or above pace", text: "Keep them stable. Consider moving spare capacity to the lines that are behind." });
        (d.decisions || []).forEach(function (x) { items.push({ level: x.level, impact: null, title: x.title, text: x.text }); });
        // the 4 highest risks only: serious (red) first, then warnings, then by how many pieces are at stake
        var rank = { bad: 0, warn: 1, info: 2, good: 3 };
        items.sort(function (a, b) { return ((rank[a.level] == null ? 2 : rank[a.level]) - (rank[b.level] == null ? 2 : rank[b.level])) || ((b.impact || 0) - (a.impact || 0)); });
        return items;
    }

    function decisions(d) {
        var items = decisionItems(d).slice(0, 4);
        if (!items.length) return null;
        var html = items.map(function (c, i) {
            return '<div class="dcard ' + esc(c.level) + '"><div class="no">' + (i + 1) + '</div><div><b>' + esc(c.title) + '</b><span>' + esc(c.text) + '</span></div>' +
                '<div class="imp">' + (c.impact ? n0(c.impact) + '<br><small style="font-weight:500;color:var(--muted)">pcs</small>' : "") + '</div></div>';
        }).join("");
        var fsz = 34;
        return '<div class="stitle"><i class="fa-solid fa-flag-checkered"></i> Decision board<small>the 4 biggest risks, act on these first</small></div><div class="decide big4" style="font-size:' + fsz + 'px;grid-template-rows:repeat(' + items.length + ',1fr)">' + html + '</div>';
    }


    // ---- speedometers: Pace / Efficiency / QC pass, readable from across the floor
    function gauge(label, value, icon, idPrefix) {
        var v = Math.max(0, +value || 0), p = Math.min(100, v);
        var st = v >= 95 ? "good" : v >= 80 ? "watch" : v > 0 ? "bad" : "idle";
        var col = { good: "#22e58b", watch: "#ffc233", bad: "#ff4d6d", idle: "#64748b" }[st];
        var word = { good: "GREAT", watch: "WATCH IT", bad: "LOW", idle: "WAITING" }[st];
        return '<div class="card3d gauge"><div class="lbl"><i class="fa-solid ' + icon + '"></i> ' + label + '</div>' +
            '<svg viewBox="0 0 200 118"><path class="arc-bg" d="M20 100 A80 80 0 0 1 180 100" fill="none" stroke-width="16" stroke-linecap="round"/>' +
            '<path class="arc" data-p="' + p + '" d="M20 100 A80 80 0 0 1 180 100" fill="none" stroke="' + col + '" stroke-width="16" stroke-linecap="round" stroke-dasharray="0 252" style="filter:drop-shadow(0 0 6px ' + col + ')"/>' +
            '<g class="needle" data-p="' + p + '"><line x1="100" y1="100" x2="100" y2="34" stroke="#fff" stroke-width="4" stroke-linecap="round"/><circle cx="100" cy="100" r="8" fill="#fff"/></g></svg>' +
            '<div class="gv" style="color:' + col + '" data-count="' + v + '" data-suffix="%">0</div><div class="gs" style="color:' + col + '">' + word + '</div></div>';
    }
    function speedometers(d) {
        var k = d.kpi, qr = k.lineOut > 0 ? k.qcOut * 100 / k.lineOut : 0;
        return '<div class="stitle"><i class="fa-solid fa-gauge-high"></i> How are we doing?<small>' + esc(d.factoryName) + '</small></div>' +
            '<div class="gauges">' + gauge("Pace vs plan", k.pace, "fa-person-running") + gauge("Efficiency", k.eff, "fa-bolt") + gauge("QC pass rate", qr, "fa-shield-halved") + '</div>';
    }
    function animateGauges(root) {
        root.querySelectorAll(".arc").forEach(function (a) { setTimeout(function () { a.setAttribute("stroke-dasharray", (a.getAttribute("data-p") * 2.513) + " 252"); }, 120); });
        root.querySelectorAll(".needle").forEach(function (n) { setTimeout(function () { n.style.transform = "rotate(" + (-90 + n.getAttribute("data-p") * 1.8) + "deg)"; }, 120); });
    }

    // ---- the race: every line runs toward its forecast
    function race(d) {
        var ls = (d.lines || []).filter(function (l) { return l.forecast > 0; }).sort(function (a, b) { return b.pace - a.pace; });
        if (!ls.length) return null;
        var show = ls.length > 10 ? ls.slice(0, 5).concat(ls.slice(-5)) : ls;
        var lanes = show.map(function (l) {
            var st = paceCls(l.pace, true);
            return '<div class="lane ' + st + '"><div class="nm">' + esc(l.lineNo) + '</div><div class="trk"><div class="fill" data-w="' + Math.min(100, l.pace) + '"></div>' +
                '<div class="run" data-w="' + Math.min(100, l.pace) + '"><i class="fa-solid fa-person-running"></i></div><div class="flag"><i class="fa-solid fa-flag-checkered"></i></div></div>' +
                '<div class="pc ' + st + '">' + n0(l.pace) + '%</div></div>';
        }).join("");
        return '<div class="stitle"><i class="fa-solid fa-flag-checkered"></i> The line race<small>' + (ls.length > 10 ? "5 front runners and 5 who need a push" : "pace against plan") + '</small></div><div class="race">' + lanes + '</div>';
    }
    function animateRace(root) {
        root.querySelectorAll(".fill").forEach(function (f, i) { setTimeout(function () { f.style.width = f.getAttribute("data-w") + "%"; }, 150 + i * 90); });
        root.querySelectorAll(".run").forEach(function (r, i) { setTimeout(function () { r.style.left = Math.max(2, r.getAttribute("data-w")) + "%"; }, 150 + i * 90); });
    }

    // ---- ahead or behind: running total of the target against the running total made
    function ahead(d) {
        var h = d.hours;
        if (d.isPeriod || !h || !h.labels || !h.labels.length) return null;
        var last = -1;
        h.lineOut.forEach(function (v, i) { if (v > 0) last = i; });
        var ca = 0, ct = 0, A = [], T = [];
        h.labels.forEach(function (_, i) { ca += h.lineOut[i] || 0; ct += h.target[i] || 0; A.push(i <= last ? ca : null); T.push(Math.round(ct)); });
        var gap = last >= 0 ? A[last] - T[last] : 0;
        var banner = last < 0 ? '<div class="banner idle"><i class="fa-solid fa-hourglass-half"></i> Waiting for the first count</div>'
            : gap >= 0 ? '<div class="banner good"><i class="fa-solid fa-circle-arrow-up"></i> AHEAD of target by ' + n0(gap) + ' pcs</div>'
                : '<div class="banner bad"><i class="fa-solid fa-circle-arrow-down"></i> BEHIND target by ' + n0(-gap) + ' pcs</div>';
        return { html: '<div class="stitle"><i class="fa-solid fa-chart-area"></i> Ahead or behind?<small>running total through the day</small></div><div class="ahead">' + banner +
            '<div class="card3d"><div class="chartbox"><canvas id="cAhead"></canvas></div></div></div>', A: A, T: T, labels: h.labels };
    }
    function drawAhead(root) {
        if (!window.Chart || !aheadData) return;
        Chart.defaults.color = "#c3cff0";
        Chart.defaults.font.size = 18;
        charts.push(new Chart(root.querySelector("#cAhead"), {
            type: "line",
            data: { labels: aheadData.labels, datasets: [
                { label: "Made so far", data: aheadData.A, borderColor: "#22e58b", backgroundColor: "rgba(34,229,139,.25)", fill: true, tension: .3, borderWidth: 5, pointRadius: 5 },
                { label: "Where we should be", data: aheadData.T, borderColor: "#ffc233", borderDash: [10, 8], borderWidth: 4, pointRadius: 0, tension: .1 }] },
            options: { maintainAspectRatio: false, animation: { duration: 1800 }, scales: { y: { grid: { color: "rgba(255,255,255,.1)" }, beginAtZero: true }, x: { grid: { display: false } } } }
        }));
    }
    var aheadData = null;

    // ---- the ticker at the bottom
    function ticker(d) {
        var k = d.kpi, items = [];
        items.push('<b class="g">TODAY</b>' + esc(d.factoryName) + ': ' + n0(k.lineOut) + ' pcs made of ' + n0(k.forecast) + ' forecast (' + n1(k.achievement) + '%)');
        items.push('<b class="g">EFFICIENCY</b>' + n1(k.eff) + '%');
        var best = (d.top || [])[0];
        if (best) items.push('<b class="g">BEST LINE</b>' + esc(best.lineNo) + ' at ' + n0(best.pace) + '% pace');
        (d.watch || []).slice(0, 3).forEach(function (l) { items.push('<b class="r">ATTENTION</b>' + esc(l.lineNo) + ' is ' + n0(l.short) + ' pcs behind'); });
        if (d.reasons && d.reasons.length) items.push('<b class="w">TOP LOSS</b>' + esc(d.reasons[0].reason) + ' (' + n0(d.reasons[0].lost) + ' pcs)');
        if (d.verdict) items.push('<b class="w">SUMMARY</b>' + esc(d.verdict));
        var html = items.join('<span style="opacity:.4"> &nbsp;&#9670;&nbsp; </span>');
        document.getElementById("ticker").innerHTML = html + '<span style="opacity:.4"> &nbsp;&#9670;&nbsp; </span>' + html;
    }

    // ---- confetti when the day's forecast is made
    var celebrated = "";
    function celebrate(d) {
        var k = d.kpi, key = d.date + "|" + d.factoryName;
        if (k.forecast <= 0 || k.lineOut < k.forecast || celebrated === key) return;
        celebrated = key;
        var box = document.getElementById("confetti"), cols = ["#38bdf8", "#a78bfa", "#f472b6", "#22e58b", "#ffc233"];
        for (var i = 0; i < 140; i++) {
            var p = document.createElement("i");
            p.style.left = Math.random() * 100 + "vw"; p.style.background = cols[i % cols.length];
            p.style.animationDuration = 3 + Math.random() * 3 + "s"; p.style.animationDelay = Math.random() * 1.5 + "s";
            box.appendChild(p);
        }
        setTimeout(function () { box.innerHTML = ""; }, 9000);
    }


    // ---- Defects and their reasons: how many pieces failed QC, where, why, and what to do first
    var defectData = null;
    function defects(d) {
        var f = d.defects;
        if (!f || f.lineOut <= 0) return null;
        defectData = f;
        var rate = f.total * 100 / f.lineOut;
        var worst = f.byLine[0], top = f.byReason[0];
        var rcls = rate <= 2 ? "good" : rate <= 5 ? "watch" : "bad";
        var rtot = f.byReason.reduce(function (s, x) { return s + x.defects; }, 0) || 1;
        var rows = f.byReason.slice(0, 6).map(function (x) {
            var sh = x.defects * 100 / rtot;
            return '<div class="nm">' + esc(x.reason) + '</div><div class="ct">' + n0(x.defects) + '</div><div class="sh">' + n0(sh) + '%</div><div class="bar"><i data-w="' + sh + '"></i></div>';
        }).join("") || '<div class="sub" style="grid-column:1/-1">No defect reasons recorded</div>';
        var action = top
            ? '<b>DO FIRST:</b> fix "' + esc(top.reason) + '". It causes ' + n0(top.defects) + ' of ' + n0(f.total) + ' defects (' + n0(top.defects * 100 / (f.total || 1)) + '%).' +
              (worst ? ' Line ' + esc(worst.line) + ' has the most (' + n0(worst.defects) + ') - check it now.' : '')
            : '<b>' + (f.total > 0 ? "ASK THE LINES TO RECORD A REASON for every missed hour so the cause can be found." : "No defects. Keep the checks as they are.") + '</b>';
        return '<div class="stitle"><i class="fa-solid fa-triangle-exclamation"></i> Defects and reasons<small>' + esc(d.factoryName) + ' &middot; ' + esc(d.date) + '</small></div>' +
            '<div class="defkpis">' +
            '<div class="card3d tint-r"><i class="wm fa-solid fa-bug"></i><div class="lbl">Defect count</div><div class="big bad" data-count="' + f.total + '">0</div><div class="sub">Line out - QC out</div></div>' +
            '<div class="card3d tint-w"><i class="wm fa-solid fa-percent"></i><div class="lbl">Defect rate</div><div class="big ' + rcls + '" data-count="' + rate + '" data-suffix="%">0</div><div class="sub">of ' + n0(f.lineOut) + ' pcs made</div></div>' +
            '<div class="card3d tint-b"><i class="wm fa-solid fa-location-crosshairs"></i><div class="lbl">Worst line</div><div class="big" style="font-size:2.6em">' + (worst ? esc(worst.line) : "-") + '</div><div class="sub">' + (worst ? n0(worst.defects) + ' defects' : "none") + '</div></div>' +
            '<div class="card3d tint-c"><i class="wm fa-solid fa-magnifying-glass"></i><div class="lbl">Top reason</div><div class="big" style="font-size:1.7em;line-height:1.15">' + (top ? esc(top.reason) : "-") + '</div><div class="sub">' + (top ? n0(top.defects) + ' pcs' : "") + '</div></div>' +
            '</div>' +
            '<div class="defmain"><div class="card3d"><div class="lbl">Defects by line (most first)</div><div class="chartbox"><canvas id="cDefLine"></canvas></div></div>' +
            '<div class="card3d"><div class="lbl">Defect reasons</div><div class="rsn">' + rows + '</div><div class="act">' + action + '</div></div></div>';
    }
    function drawDefects(root) {
        root.querySelectorAll(".rsn .bar i").forEach(function (b, i) { setTimeout(function () { b.style.width = b.getAttribute("data-w") + "%"; }, 150 + i * 120); });
        if (!window.Chart || !defectData) return;
        Chart.defaults.color = "#c3cff0"; Chart.defaults.font.size = 18;
        var L = defectData.byLine;
        charts.push(new Chart(root.querySelector("#cDefLine"), {
            type: "bar",
            data: { labels: L.map(function (x) { return x.line; }), datasets: [
                { label: "Defects", data: L.map(function (x) { return x.defects; }), backgroundColor: L.map(function (x, i) { return i === 0 ? "#ff4d6d" : i < 3 ? "#ff8a5c" : "#ffc233"; }), borderRadius: 8 }] },
            options: { maintainAspectRatio: false, animation: { duration: 1500 }, plugins: { legend: { display: false } },
                scales: { y: { grid: { color: "rgba(255,255,255,.1)" }, beginAtZero: true }, x: { grid: { display: false }, ticks: { autoSkip: false, maxRotation: 60 } } } }
        }));
    }


    // =====================  slides built from the database  =====================
    function pct(a, b) { return b > 0 ? a * 100 / b : 0; }

    // ---- Order progress: purchase orders, what is done and what is left
    function poProgress(d) {
        var p = d.pos || [];
        if (!p.length) return null;
        var worst = p[0];
        var rows = p.map(function (x) {
            var pc = Math.min(100, pct(x.done, x.plan));
            return '<tr><td>' + esc(x.po) + '<span class="pbar"><i style="width:' + pc + '%"></i></span></td><td>' + esc(x.style) + '</td><td>' + n0(x.plan) + '</td><td>' + n0(x.done) + '</td>' +
                '<td class="' + (pc >= 80 ? "good" : pc >= 40 ? "watch" : "bad") + '">' + n0(pc) + '%</td></tr>';
        }).join("");
        return '<div class="stitle"><i class="fa-solid fa-boxes-stacked"></i> Order progress<small>purchase orders running ' + esc(d.date) + '</small></div>' +
            '<div class="callout warn"><i class="fa-solid fa-flag"></i><span>Most left to make: <b>PO ' + esc(worst.po) + '</b> (' + esc(worst.style) + '), <b>' + n0(Math.max(0, worst.plan - worst.done)) + ' pcs</b> still to pass QC, ' + n0(pct(worst.done, worst.plan)) + '% done. Plan the next days around it.</span></div>' +
            '<div class="split"><div class="card3d"><div class="lbl">Ordered vs passed QC</div><div class="chartbox"><canvas id="cPO"></canvas></div></div>' +
            '<div class="card3d"><div class="lbl">Order list</div><table class="mini"><thead><tr><th>PO</th><th>Style</th><th>Ordered</th><th>Passed</th><th>Done</th></tr></thead><tbody>' + rows + '</tbody></table></div></div>';
    }
    function drawPO(root) {
        if (!window.Chart) return;
        Chart.defaults.color = "#c3cff0"; Chart.defaults.font.size = 18;
        var p = data.pos;
        charts.push(new Chart(root.querySelector("#cPO"), {
            type: "bar",
            data: { labels: p.map(function (x) { return x.po; }), datasets: [
                { label: "Passed QC", data: p.map(function (x) { return Math.min(x.done, x.plan); }), backgroundColor: "#22e58b", borderRadius: 6, stack: "a" },
                { label: "Still to make", data: p.map(function (x) { return Math.max(0, x.plan - x.done); }), backgroundColor: "rgba(255,255,255,.22)", borderRadius: 6, stack: "a" }] },
            options: { indexAxis: "y", maintainAspectRatio: false, animation: { duration: 1500 }, scales: { x: { stacked: true, grid: { color: "rgba(255,255,255,.1)" } }, y: { stacked: true, grid: { display: false } } } }
        }));
    }

    // ---- Buyer and style mix
    function mixSlide(d) {
        var m = d.mix;
        if (!m || !(m.buyers || []).length) return null;
        var tot = m.buyers.reduce(function (s, x) { return s + x.lineOut; }, 0) || 1;
        var top = m.buyers[0];
        var rows = (m.styles || []).map(function (x) {
            var dr = pct(x.defects, x.lineOut);
            return '<tr><td>' + esc(x.style) + '</td><td>' + n0(x.lineOut) + '</td><td>' + n0(x.qcOut) + '</td><td class="' + (dr <= 2 ? "good" : dr <= 5 ? "watch" : "bad") + '">' + n1(dr) + '%</td></tr>';
        }).join("");
        var badStyle = (m.styles || []).filter(function (x) { return x.lineOut > 50; }).sort(function (a, b) { return pct(b.defects, b.lineOut) - pct(a.defects, a.lineOut); })[0];
        return '<div class="stitle"><i class="fa-solid fa-handshake"></i> Buyers and styles<small>' + esc(d.factoryName) + '</small></div>' +
            '<div class="callout"><i class="fa-solid fa-lightbulb"></i><span><b>' + esc(top.buyer) + '</b> is the biggest buyer: ' + n0(pct(top.lineOut, tot)) + '% of the output (' + n0(top.lineOut) + ' pcs).' +
            (badStyle && pct(badStyle.defects, badStyle.lineOut) > 3 ? ' Watch style <b>' + esc(badStyle.style) + '</b>: ' + n1(pct(badStyle.defects, badStyle.lineOut)) + '% defects.' : '') + '</span></div>' +
            '<div class="split"><div class="card3d"><div class="lbl">Output by buyer</div><div class="chartbox"><canvas id="cBuyer"></canvas></div></div>' +
            '<div class="card3d"><div class="lbl">Top styles</div><table class="mini"><thead><tr><th>Style</th><th>Line out</th><th>QC out</th><th>Defects</th></tr></thead><tbody>' + rows + '</tbody></table></div></div>';
    }
    function drawMix(root) {
        if (!window.Chart) return;
        Chart.defaults.color = "#c3cff0"; Chart.defaults.font.size = 18;
        var b = data.mix.buyers, cols = ["#38bdf8", "#a78bfa", "#f472b6", "#22e58b", "#ffc233", "#fb7185", "#2dd4bf", "#94a3b8"];
        charts.push(new Chart(root.querySelector("#cBuyer"), {
            type: "doughnut",
            data: { labels: b.map(function (x) { return x.buyer; }), datasets: [{ data: b.map(function (x) { return x.lineOut; }), backgroundColor: cols, borderWidth: 0 }] },
            options: { maintainAspectRatio: false, cutout: "58%", animation: { duration: 1600 }, plugins: { legend: { position: "right" } } }
        }));
    }

    // ---- Hour-by-hour heat map: which line loses which hour
    function heatmap(d) {
        var ls = (d.lines || []).filter(function (l) { return (l.hours || []).length; });
        if (!ls.length) return null;
        var maxH = 0; ls.forEach(function (l) { maxH = Math.max(maxH, l.hours.length); });
        var rowsN = ls.length + 1;
        var fs = Math.max(9, Math.min(24, Math.floor(560 / rowsN * 0.5)));
        var cols = '10em repeat(' + maxH + ', 1fr)';
        var sum = [], cnt = [];
        for (var h = 0; h < maxH; h++) { sum.push(0); cnt.push(0); }
        var head = '<div class="hm-row hm-head" style="grid-template-columns:' + cols + '"><div class="hm-n">Line</div>';
        for (var h2 = 1; h2 <= maxH; h2++) head += '<div class="hm-c">' + h2 + 'h</div>';
        head += '</div>';
        var body = ls.map(function (l) {
            var cells = '';
            for (var i = 0; i < maxH; i++) {
                var v = l.hours[i], t = l.targetPerHour, c = "na", txt = "";
                if (v != null && t > 0) {
                    var p = v * 100 / t; sum[i] += p; cnt[i]++;
                    c = p >= 90 ? "g" : p >= 60 ? "a" : "r"; txt = n0(v);
                } else if (v != null) txt = n0(v);
                cells += '<div class="hm-c ' + c + '">' + txt + '</div>';
            }
            return '<div class="hm-row" style="grid-template-columns:' + cols + '"><div class="hm-n">' + esc(l.lineNo) + '</div>' + cells + '</div>';
        }).join("");
        var weak = -1, wv = 1e9;
        for (var k = 0; k < maxH; k++) if (cnt[k] > 0) { var av = sum[k] / cnt[k]; if (av < wv) { wv = av; weak = k; } }
        var msg = weak >= 0 ? 'Weakest hour: <b>' + (weak + 1) + 'h</b>, lines average <b>' + n0(wv) + '%</b> of their hourly target. Check breaks, line feeding and machine stops at that time.' : 'Counts will colour the grid as they come in.';
        return '<div class="stitle"><i class="fa-solid fa-table-cells"></i> Hourly heat map<small>each hour against the line\'s hourly target</small></div>' +
            '<div class="callout warn"><i class="fa-solid fa-clock"></i><span>' + msg + '</span></div>' +
            '<div class="card3d" style="flex:1;display:flex;flex-direction:column;min-height:0;padding:14px"><div class="hm" style="font-size:' + fs + 'px">' + head + body + '</div></div>' +
            '<div class="hm-key"><span style="--k:#16a34a">90% or more of target</span><span style="--k:#d97706">60 to 90%</span><span style="--k:#dc2626">under 60%</span><span style="--k:#3a4466">no target</span></div>';
    }

    // ---- Productivity: pieces per operator per hour, line by line
    function productivity(d) {
        var ls = (d.lines || []).filter(function (l) { return l.pcsPerOperatorHour > 0; });
        if (ls.length < 2) return null;
        var avg = ls.reduce(function (s, l) { return s + l.pcsPerOperatorHour; }, 0) / ls.length;
        var sorted = ls.slice().sort(function (a, b) { return a.pcsPerOperatorHour - b.pcsPerOperatorHour; });
        var low = sorted.slice(0, 3).map(function (l) { return esc(l.lineNo); }).join(", ");
        var high = sorted.slice(-2).reverse().map(function (l) { return esc(l.lineNo); }).join(", ");
        return '<div class="stitle"><i class="fa-solid fa-people-group"></i> Productivity per operator<small>pieces per operator per hour</small></div>' +
            '<div class="callout"><i class="fa-solid fa-scale-balanced"></i><span>Average <b>' + n1(avg) + '</b> pcs per operator-hour. Best: <b>' + high + '</b>. Lowest: <b>' + low + '</b>. Look at methods, skills and machine downtime on the lowest lines first, and learn from the best.</span></div>' +
            '<div class="card3d" style="flex:1;display:flex;flex-direction:column;min-height:0"><div class="chartbox"><canvas id="cProd"></canvas></div></div>';
    }
    function drawProd(root) {
        if (!window.Chart) return;
        Chart.defaults.color = "#c3cff0"; Chart.defaults.font.size = 18;
        var ls = (data.lines || []).filter(function (l) { return l.pcsPerOperatorHour > 0; });
        var avg = ls.reduce(function (s, l) { return s + l.pcsPerOperatorHour; }, 0) / ls.length;
        charts.push(new Chart(root.querySelector("#cProd"), {
            data: { labels: ls.map(function (l) { return l.lineNo; }), datasets: [
                { type: "bar", label: "Pcs per operator-hour", data: ls.map(function (l) { return l.pcsPerOperatorHour; }),
                    backgroundColor: ls.map(function (l) { return l.pcsPerOperatorHour >= avg ? "#22e58b" : l.pcsPerOperatorHour >= avg * 0.7 ? "#ffc233" : "#ff4d6d"; }), borderRadius: 8 },
                { type: "line", label: "Average", data: ls.map(function () { return avg; }), borderColor: "#fff", borderDash: [10, 8], borderWidth: 3, pointRadius: 0 }] },
            options: { maintainAspectRatio: false, animation: { duration: 1500 }, scales: { y: { grid: { color: "rgba(255,255,255,.1)" }, beginAtZero: true }, x: { grid: { display: false }, ticks: { autoSkip: false, maxRotation: 60 } } } }
        }));
    }

    // ---- The week: how steady is the achievement
    function week(d) {
        var t = d.trend;
        if (!t || !t.labels || t.labels.length < 2) return null;
        var ach = t.labels.map(function (_, i) { return pct(t.lineOut[i], t.forecast[i]); });
        var have = ach.filter(function (a) { return a > 0; });
        if (!have.length) return null;
        var avg = have.reduce(function (s, a) { return s + a; }, 0) / have.length;
        var bi = ach.indexOf(Math.max.apply(null, ach)), wi = ach.indexOf(Math.min.apply(null, have));
        return '<div class="stitle"><i class="fa-solid fa-calendar-week"></i> The week in numbers<small>forecast achieved each day</small></div>' +
            '<div class="callout ' + (avg >= 95 ? "" : "warn") + '"><i class="fa-solid fa-chart-line"></i><span>Average <b>' + n0(avg) + '%</b> of forecast. Best day <b>' + esc(t.labels[bi]) + '</b> (' + n0(ach[bi]) + '%). ' +
            (have.length > 1 ? 'Weakest <b>' + esc(t.labels[wi]) + '</b> (' + n0(ach[wi]) + '%). Ask what was different on that day.' : '') + '</span></div>' +
            '<div class="card3d" style="flex:1;display:flex;flex-direction:column;min-height:0"><div class="chartbox"><canvas id="cWeek"></canvas></div></div>';
    }
    function drawWeek(root) {
        if (!window.Chart) return;
        Chart.defaults.color = "#c3cff0"; Chart.defaults.font.size = 18;
        var t = data.trend, ach = t.labels.map(function (_, i) { return pct(t.lineOut[i], t.forecast[i]); });
        charts.push(new Chart(root.querySelector("#cWeek"), {
            data: { labels: t.labels, datasets: [
                { type: "bar", label: "Forecast achieved %", data: ach, backgroundColor: ach.map(function (a) { return a >= 95 ? "#22e58b" : a >= 80 ? "#ffc233" : a > 0 ? "#ff4d6d" : "#475569"; }), borderRadius: 10, yAxisID: "y" },
                { type: "line", label: "Efficiency %", data: t.eff, borderColor: "#38bdf8", borderWidth: 4, tension: .3, pointRadius: 6, yAxisID: "y" },
                { type: "line", label: "100% target", data: t.labels.map(function () { return 100; }), borderColor: "#fff", borderDash: [10, 8], borderWidth: 2, pointRadius: 0, yAxisID: "y" }] },
            options: { maintainAspectRatio: false, animation: { duration: 1500 }, scales: { y: { grid: { color: "rgba(255,255,255,.1)" }, beginAtZero: true }, x: { grid: { display: false } } } }
        }));
    }

    function buildSlides(d) {
        var list = [{ id: "overview", html: overview(d) }];
        list.push({ id: "gauges", html: speedometers(d), after: animateGauges });
        var rc = race(d); if (rc) list.push({ id: "race", html: rc, after: animateRace });
        var ah = ahead(d); aheadData = ah; if (ah) list.push({ id: "ahead", html: ah.html, after: drawAhead });
        var lc = lineCharts(d); if (lc) list.push({ id: "linecharts", html: lc, after: drawLineCharts });
        list.push({ id: "scoreboard", html: scoreboard(d) });
        var po = poProgress(d); if (po) list.push({ id: "pos", html: po, after: drawPO });
        var mx = mixSlide(d); if (mx) list.push({ id: "mix", html: mx, after: drawMix });
        var hm = heatmap(d); if (hm) list.push({ id: "heat", html: hm });
        var pr = productivity(d); if (pr) list.push({ id: "prod", html: pr, after: drawProd });
        var wk = week(d); if (wk) list.push({ id: "week", html: wk, after: drawWeek });
        var mg = management(d); if (mg) list.push({ id: "management", html: mg, after: drawMgmt });
        var df = defects(d); if (df) list.push({ id: "defects", html: df, after: drawDefects });
        var f = factories(d); if (f) list.push({ id: "factories", html: f, after: animateBars });
        var l = leaders(d); if (l) list.push({ id: "leaders", html: l, after: animatePodium });
        var h = hourly(d); if (h) list.push({ id: "hourly", html: h, after: drawCharts });
        detailPages(d).forEach(function (t) { list.push(t); });
        tilePages(d).forEach(function (t) { list.push(t); });
        var ai = insights(d); if (ai) list.push({ id: "insights", html: ai, after: animateAI });
        var cb = cadre(d); if (cb) list.push({ id: "cadre", html: cb, after: drawCadre });
        return list;
    }

    // ------------------------------------------------------------------ animation helpers
    function countUp(root) {
        root.querySelectorAll("[data-count]").forEach(function (el) {
            var to = +el.getAttribute("data-count") || 0, suf = el.getAttribute("data-suffix") || "", t0 = performance.now(), dur = 1400;
            function step(t) {
                var p = Math.min(1, (t - t0) / dur), e = 1 - Math.pow(1 - p, 3);
                var v = to * e;
                el.textContent = (suf ? Math.round(v * 10) / 10 : Math.round(v)).toLocaleString() + suf;
                if (p < 1) requestAnimationFrame(step);
            }
            requestAnimationFrame(step);
        });
        root.querySelectorAll(".meter i[data-w]").forEach(function (el) { setTimeout(function () { el.style.width = el.getAttribute("data-w") + "%"; }, 80); });
    }
    function animateBars(root) { root.querySelectorAll(".col3").forEach(function (c, i) { setTimeout(function () { c.style.height = c.getAttribute("data-h") + "%"; }, 120 + i * 60); }); }
    function animatePodium(root) { root.querySelectorAll(".pstep").forEach(function (p, i) { setTimeout(function () { p.classList.add("go"); }, 150 + i * 250); }); }
    function animateRing(root) { root.querySelectorAll(".ring").forEach(function (r) { setTimeout(function () { r.style.setProperty("--p", r.getAttribute("data-p")); }, 100); }); }

    function drawCharts(root) {
        if (!window.Chart) return;
        Chart.defaults.color = "#94a3c8";
        Chart.defaults.font.size = 18;
        var grid = { color: "rgba(255,255,255,.08)" };
        var h = data.hours, t = data.trend;
        charts.push(new Chart(root.querySelector("#cHour"), {
            data: { labels: h.labels, datasets: [
                { type: "bar", label: "Line out", data: h.lineOut, backgroundColor: "#38bdf8", borderRadius: 8 },
                { type: "bar", label: "QC out", data: h.qcOut, backgroundColor: "#a78bfa", borderRadius: 8 },
                { type: "line", label: "Hourly target", data: h.target, borderColor: "#ffc233", borderDash: [8, 6], pointRadius: 0, borderWidth: 3 }] },
            options: { maintainAspectRatio: false, animation: { duration: 1400 }, scales: { y: { grid: grid, beginAtZero: true }, x: { grid: { display: false } } } }
        }));
        charts.push(new Chart(root.querySelector("#cTrend"), {
            data: { labels: t.labels, datasets: [
                { type: "bar", label: "Line out", data: t.lineOut, backgroundColor: "#22e58b", borderRadius: 8, yAxisID: "y" },
                { type: "line", label: "Forecast", data: t.forecast, borderColor: "#f472b6", borderWidth: 3, tension: .35, yAxisID: "y" },
                { type: "line", label: "Efficiency %", data: t.eff, borderColor: "#ffc233", borderWidth: 3, tension: .35, yAxisID: "y1" }] },
            options: { maintainAspectRatio: false, animation: { duration: 1400 }, scales: { y: { grid: grid, beginAtZero: true }, y1: { position: "right", grid: { display: false }, beginAtZero: true }, x: { grid: { display: false } } } }
        }));
    }
    function killCharts() { charts.forEach(function (c) { c.destroy(); }); charts = []; }

    // ------------------------------------------------------------------ fit to any screen
    var canvas = document.getElementById("canvas");
    function fitCanvas() {
        var k = Math.min(window.innerWidth / 1920, window.innerHeight / 1080);
        canvas.style.transform = "scale(" + k + ")";
        canvas.style.left = Math.max(0, (window.innerWidth - 1920 * k) / 2) + "px";
        canvas.style.top = Math.max(0, (window.innerHeight - 1080 * k) / 2) + "px";
        if (window.Chart) Chart.defaults.devicePixelRatio = k * (window.devicePixelRatio || 1);   // stay sharp when scaled up
    }
    window.addEventListener("resize", fitCanvas);
    fitCanvas();

    // line names are never cut: the text shrinks only as much as needed so the FULL name shows
    function fitNames() {
        stage.querySelectorAll(".tile .n, .tile .ml, .pstep .ln, .lane .nm, .hm-n").forEach(function (n) {
            n.style.fontSize = "";
            var size = parseFloat(getComputedStyle(n).fontSize);
            while (n.scrollWidth > n.clientWidth + 1 && size > 11) { size -= 1; n.style.fontSize = size + "px"; }
        });
    }

    // a slide whose content is taller or wider than the screen is shrunk until it all fits (never scrolls)
    function fitSlide(el) {
        var inner = el.firstElementChild;
        if (!inner) return;
        inner.style.width = ""; inner.style.height = ""; inner.style.transform = "";
        var sH = inner.scrollHeight, cH = inner.clientHeight, sW = inner.scrollWidth, cW = inner.clientWidth;
        var k = Math.min(1, cH / Math.max(sH, 1), cW / Math.max(sW, 1));
        if (k < 0.99) {
            inner.style.width = (100 / k) + "%";
            inner.style.height = (100 / k) + "%";
            inner.style.transform = "scale(" + k + ")";
        }
    }

    // ------------------------------------------------------------------ show / rotate
    function render() {
        var keep = slides[idx] ? slides[idx].id : null;
        killCharts();
        slides = buildSlides(data);
        stage.innerHTML = "";
        slides.forEach(function (s) {
            var el = document.createElement("section");
            el.className = "slide";
            el.innerHTML = '<div class="inner">' + s.html + '</div>';
            s.el = el;
            stage.appendChild(el);
        });
        slides.forEach(function (s) { fitSlide(s.el); });
        fitNames();
        dotsEl.innerHTML = slides.map(function (s, i) { return '<i data-i="' + i + '"></i>'; }).join("");
        var at = keep ? slides.findIndex(function (s) { return s.id === keep; }) : 0;
        show(at < 0 ? 0 : at, true);
    }

    function show(i, instant) {
        if (!slides.length) return;
        var prev = slides[idx];
        idx = (i + slides.length) % slides.length;
        slides.forEach(function (s, k) {
            if (k === idx) return;
            if (s.el.classList.contains("on")) { s.el.classList.remove("on"); s.el.classList.add("out"); (function (e) { setTimeout(function () { e.classList.remove("out"); }, 1100); })(s.el); }
        });
        killCharts();
        var cur = slides[idx];
        cur.el.classList.remove("out");
        // let the browser register the starting pose, then fly in
        requestAnimationFrame(function () { requestAnimationFrame(function () { cur.el.classList.add("on"); }); });
        setTimeout(function () { countUp(cur.el); if (cur.after) cur.after(cur.el); }, instant ? 150 : 500);
        setTimeout(function () { fitSlide(cur.el); }, instant ? 1800 : 2200);
        Array.prototype.forEach.call(dotsEl.children, function (d, k) { d.classList.toggle("on", k === idx); });
        elapsed = 0;
    }

    function tick(t) {
        if (!last) last = t;
        var dt = t - last; last = t;
        if (playing && slides.length > 1) {
            elapsed += dt;
            barEl.style.width = Math.min(100, elapsed / SLIDE_MS * 100) + "%";
            if (elapsed >= SLIDE_MS) show(idx + 1);
        }
        requestAnimationFrame(tick);
    }

    // ------------------------------------------------------------------ data
    function header(d) {
        var sc = document.getElementById("scope"); if (sc) sc.textContent = d.factoryName + " - " + d.date;
        document.getElementById("verdict").innerHTML = '<span class="pill ' + cls(d.status) + '">' + ({ good: "ON TRACK", watch: "WATCH", bad: "BEHIND", idle: "WAITING" }[cls(d.status)]) + '</span><b>' + esc(d.verdict || "") + '</b>';
        var opts = '<option value="">All factories</option>' + (d.factories || []).map(function (f) { return '<option value="' + f.id + '"' + (d.factoryId === f.id ? " selected" : "") + '>' + esc(f.name) + '</option>'; }).join("");
        if (factorySel.innerHTML !== opts) factorySel.innerHTML = opts;
    }

    function load(first) {
        var q = [];
        if (factoryId) q.push("factoryId=" + factoryId);
        if (from) q.push("from=" + from);
        if (to) q.push("to=" + to);
        var url = cfg.dataUrl + (q.length ? "?" + q.join("&") : "");
        fetch(url, { credentials: "same-origin", headers: { "X-Requested-With": "XMLHttpRequest" } })
            .then(function (r) { if (r.redirected || !r.ok) throw new Error("x"); return r.json(); })
            .then(function (d) { data = d; header(d); ticker(d); render(); celebrate(d); var st = document.getElementById("inStatus"); if (st) st.textContent = "Live data ready"; })
            .catch(function () { if (first) stage.innerHTML = '<div class="empty">Could not load the numbers. Check the connection or sign in again.</div>'; });
    }

    // ------------------------------------------------------------------ controls
    function clock() {
        var n = new Date();
        document.getElementById("clock").textContent = n.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
        document.getElementById("dateText").textContent = n.toLocaleDateString([], { weekday: "long", day: "numeric", month: "long" });
    }
    function setPlay(on) { playing = on; playBtn.innerHTML = '<i class="fa-solid ' + (on ? "fa-pause" : "fa-play") + '"></i>'; }
    function fullscreen() {
        if (document.fullscreenElement) document.exitFullscreen(); else document.documentElement.requestFullscreen && document.documentElement.requestFullscreen();
    }

    document.getElementById("prev").onclick = function () { show(idx - 1); };
    document.getElementById("next").onclick = function () { show(idx + 1); };
    playBtn.onclick = function () { setPlay(!playing); };
    document.getElementById("full").onclick = fullscreen;
    dotsEl.addEventListener("click", function (e) { var i = e.target.getAttribute && e.target.getAttribute("data-i"); if (i != null) show(+i); });
    factorySel.onchange = function () { factoryId = factorySel.value ? +factorySel.value : null; idx = 0; load(false); };
    document.addEventListener("keydown", function (e) {
        if (e.key === "ArrowRight") show(idx + 1);
        else if (e.key === "ArrowLeft") show(idx - 1);
        else if (e.key === " ") { e.preventDefault(); setPlay(!playing); }
        else if (e.key === "f" || e.key === "F") fullscreen();
    });

    // hide the mouse and the controls when nobody touches them (a TV on a wall)
    var idleT;
    function wake() { document.body.classList.remove("idle-cursor", "chrome-hide"); clearTimeout(idleT); idleT = setTimeout(function () { document.body.classList.add("idle-cursor", "chrome-hide"); }, 4000); }
    ["mousemove", "keydown", "click", "touchstart"].forEach(function (ev) { document.addEventListener(ev, wake); });
    wake();

    var dFrom = document.getElementById("dFrom");
    // one day only: pick a date and press Show (Today goes back to the live day)
    document.getElementById("dGo").onclick = function () { from = dFrom.value; to = ""; idx = 0; load(false); };
    document.getElementById("dToday").onclick = function () { from = ""; to = ""; dFrom.value = ""; idx = 0; load(false); };

    // ---- welcome screen: shows first, then fades into the live slides (?intro=0 skips it)
    var intro = document.getElementById("intro");
    var dataReady = false;
    function endIntro() {
        if (!intro || intro.classList.contains("gone")) return;
        intro.classList.add("gone");
        var el = intro; intro = null;
        setTimeout(function () { el.remove(); }, 1300);
        elapsed = 0; last = 0;
        setPlay(true);
        if (slides.length) show(idx, true);          // play the first slide's animation now that it can be seen
    }
    if (intro && !/[?&]intro=0/.test(location.search)) {
        setPlay(false);
        var parts = document.getElementById("inParticles");
        for (var pi = 0; pi < 40; pi++) {
            var pe = document.createElement("i");
            pe.style.left = Math.random() * 100 + "%";
            pe.style.setProperty("--dx", (Math.random() * 20 - 10) + "vmin");
            pe.style.animationDuration = 5 + Math.random() * 7 + "s";
            pe.style.animationDelay = -Math.random() * 8 + "s";
            parts.appendChild(pe);
        }
        var icons = ["fa-shirt", "fa-scissors", "fa-socks", "fa-vest", "fa-shirt", "fa-bag-shopping"], belt = "";
        for (var bi = 0; bi < 30; bi++) belt += '<i class="fa-solid ' + icons[bi % icons.length] + '" style="color:' + ["#38bdf8", "#f472b6", "#a78bfa", "#22e58b", "#ffc233", "#fb7185"][bi % 6] + '"></i>';
        document.getElementById("inBelt").innerHTML = belt + belt;
        intro.addEventListener("click", endIntro);
        document.addEventListener("keydown", endIntro, { once: true });
        setTimeout(endIntro, 6800);
    } else if (intro) { intro.remove(); intro = null; }

    clock(); setInterval(clock, 10000);
    load(true);
    setInterval(function () {
        var today = new Date().toISOString().slice(0, 10);
        if (!from || from === today) load(false);      // live today only: a past day or a range does not change
    }, 60000);
    requestAnimationFrame(tick);
})();
