/* Line Balancing from the cadre database.
   Lines = the teams of the cadre database for a factory and date (budget, allocated, present, absent, helpers, jumpers).
   Type the forecast / SMV / target efficiency, pick a skill level, and move the cadre up and down to see people needed,
   the efficiency and the output change. */
(function () {
    "use strict";
    var cfg = window.LB || {};
    var $ = function (id) { return document.getElementById(id); };
    var data = null, rows = [], skillChart = null;
    var SKILL_DEFAULT = [110, 100, 90, 80, 70];       // speed % of SMO A+, A, B, C, D compared with the target efficiency (an assumption, editable)

    function esc(s) { return String(s == null ? "" : s).replace(/[&<>"]/g, function (c) { return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]; }); }
    function n0(v) { return Math.round(+v || 0).toLocaleString(); }
    function n1(v) { return (Math.round((+v || 0) * 10) / 10).toLocaleString(); }
    function val(id, d) { var v = parseFloat($(id).value); return isNaN(v) || v < 0 ? d : v; }
    function W() { return val("lbHours", 9) || 9; }
    function baseEff() { return val("lbEff", 85) || 85; }

    // ------------------------------------------------------------ skill factors
    function smoGrades() { return ((data && data.skills) || []).filter(function (s) { return s.category === "SMO"; }); }
    var factors = {};                                   // grade name -> speed %
    function initFactors() {
        factors = {};
        smoGrades().forEach(function (s, i) { factors[s.grade] = SKILL_DEFAULT[i] != null ? SKILL_DEFAULT[i] : 100; });
    }
    function mixFactor() {
        var tot = 0, sum = 0;
        smoGrades().forEach(function (s) { tot += s.count; sum += s.count * (factors[s.grade] || 100); });
        return tot > 0 ? sum / tot / 100 : 1;
    }
    function skillOf(r) { return r.cur.skill === "mix" ? mixFactor() : (factors[r.cur.skill] || 100) / 100; }

    // ------------------------------------------------------------ the maths of one line
    function people(v) { return v.mo + v.helper + v.jumpers; }
    function expEff(r) { return baseEff() * skillOf(r); }
    function ready(r) { return r.cur.smv > 0 && r.cur.forecast > 0; }
    function needed(r) { return ready(r) ? Math.ceil(r.cur.smv * r.cur.forecast / (60 * W() * expEff(r) / 100) - 1e-4) : null; }
    function effWith(r, v) { var p = people(v); return ready(r) && p > 0 ? r.cur.smv * r.cur.forecast / (60 * p * W()) * 100 : null; }
    function possible(r, v) { return r.cur.smv > 0 ? people(v) * W() * 60 * (expEff(r) / 100) / r.cur.smv : null; }
    function arrow(now, scn, unit) {
        if (now == null || scn == null) return "";
        var d = scn - now;
        if (Math.abs(d) < 0.05) return "";
        return '<span class="arrow ' + (d > 0 ? "up" : "down") + '">' + (d > 0 ? "&#9650; +" : "&#9660; ") + n1(d) + (unit || "") + '</span>';
    }

    // ------------------------------------------------------------ build
    function init() {
        initFactors();
        var fc = val("lbFc", 0), smv = val("lbSmv", 0);
        rows = (data.lines || []).map(function (l, i) {
            var base = { mo: l.present, helper: l.helperPresent, jumpers: l.jumpers };
            var cur = Object.assign({ forecast: fc, smv: smv, skill: "mix" }, base);
            return { i: i, src: l, base: base, cur: cur };
        });
        $("lbHours").value = data.workingHours || 9;
        renderNote(); renderTable(); renderSkills(); update();
    }

    function renderNote() {
        var h = "";
        if (data.error) h += '<div class="warn">Could not read the cadre database: ' + esc(data.error) + '</div>';
        else if (data.dataDate && data.dataDate !== data.date) h += '<div class="info">The cadre database has no entries for ' + esc(data.date) + '. Showing its latest day, ' + esc(data.dataDate) + '.</div>';
        if (!data.error && !rows.length) h += '<div class="info">The cadre database has no lines for this factory and date.</div>';
        else if (rows.length && !(val("lbFc", 0) > 0 && val("lbSmv", 0) > 0)) h += '<div class="info">Type the <b>Forecast</b> and the <b>SMV</b> in the top boxes (or in each line) to see the people needed, efficiency and output.</div>';
        $("lbNote").innerHTML = h;
    }

    function stepper(r, k) {
        return '<td><span class="st"><button type="button" data-r="' + r.i + '" data-k="' + k + '" data-d="-1">&minus;</button>' +
            '<input type="number" min="0" step="1" data-r="' + r.i + '" data-k="' + k + '" value="' + r.cur[k] + '">' +
            '<button type="button" data-r="' + r.i + '" data-k="' + k + '" data-d="1">+</button></span></td>';
    }

    function renderTable() {
        var t = $("lbTable");
        if (!rows.length) { t.innerHTML = ""; return; }
        var head = '<thead><tr><th rowspan="2">Line</th><th colspan="6" class="db">Cadre database</th><th colspan="3" class="edit">Type here</th><th colspan="3" class="edit">Cadre (up / down)</th><th colspan="6">Result</th></tr>' +
            '<tr><th class="db">Budget</th><th class="db">Allocated</th><th class="db">Present</th><th class="db">Absent</th><th class="db">Helpers present</th><th class="db">Jumpers</th>' +
            '<th class="edit">Forecast</th><th class="edit">SMV</th><th class="edit">Skill</th><th class="edit">MO</th><th class="edit">Helper</th><th class="edit">Jumper</th>' +
            '<th>People needed</th><th>Balance</th><th>Eff to make forecast</th><th>Expected eff</th><th>Possible output</th><th>Can meet?</th></tr></thead>';
        var grades = smoGrades();
        var skillOpts = '<option value="mix">Factory mix</option>' + grades.map(function (g) { return '<option value="' + esc(g.grade) + '">' + esc(g.grade.replace("SMO GRADE ", "SMO ")) + '</option>'; }).join("");
        var body = rows.map(function (r) {
            var l = r.src;
            return '<tr><td class="l"><b>' + esc(l.name) + '</b></td><td class="dbc">' + n0(l.budget) + '</td><td class="dbc">' + n0(l.allocated) + '</td><td class="dbc">' + n0(l.present) + '</td><td class="dbc">' + n0(l.absent) +
                '</td><td class="dbc">' + n0(l.helperPresent) + '</td><td class="dbc">' + n0(l.jumpers) + '</td>' +
                '<td><input type="number" min="0" step="10" class="tgt" data-r="' + r.i + '" data-k="forecast" value="' + (r.cur.forecast || "") + '"></td>' +
                '<td><input type="number" min="0" step="0.1" data-r="' + r.i + '" data-k="smv" value="' + (r.cur.smv || "") + '"></td>' +
                '<td><select class="sk" data-r="' + r.i + '">' + skillOpts + '</select></td>' +
                stepper(r, "mo") + stepper(r, "helper") + stepper(r, "jumpers") +
                '<td class="c-need"></td><td class="c-bal"></td><td class="c-eff"></td><td class="c-exp"></td><td class="c-out"></td><td class="c-res"></td></tr>';
        }).join("");
        t.innerHTML = head + '<tbody>' + body + '</tbody><tfoot id="lbFoot"></tfoot>';
        t.querySelectorAll("input").forEach(function (el) {
            el.addEventListener("input", function () { var v = parseFloat(el.value); rows[+el.getAttribute("data-r")].cur[el.getAttribute("data-k")] = isNaN(v) || v < 0 ? 0 : v; update(); });
            el.addEventListener("focus", function () { el.select(); });
        });
        t.querySelectorAll("select.sk").forEach(function (el) { el.addEventListener("change", function () { rows[+el.getAttribute("data-r")].cur.skill = el.value; update(); }); });
        t.querySelectorAll("button[data-d]").forEach(function (b) {
            b.addEventListener("click", function () {
                var r = rows[+b.getAttribute("data-r")], k = b.getAttribute("data-k");
                r.cur[k] = Math.max(0, r.cur[k] + (+b.getAttribute("data-d")));
                b.parentNode.querySelector("input").value = r.cur[k];
                update();
            });
        });
    }

    function sumBy(fn) { return rows.reduce(function (s, r) { return s + fn(r); }, 0); }

    function update() {
        renderNoteLive();
        if (!rows.length) { $("lbTiles").innerHTML = ""; return; }
        var tr = $("lbTable").querySelectorAll("tbody tr");
        var need = 0, short = 0, spare = 0, calc = 0, can = 0, fcTot = 0, smvFc = 0, hrsNow = 0, outNow = 0, outBase = 0;
        rows.forEach(function (r, i) {
            var nd = needed(r), have = people(r.cur), c = tr[i].children;
            // 0 line, 1-6 db, 7 forecast, 8 smv, 9 skill, 10 mo, 11 helper, 12 jumper, 13 need, 14 balance, 15 eff, 16 expected, 17 output, 18 can meet
            c[13].innerHTML = nd == null ? "-" : '<b>' + n0(nd) + '</b><small>you have ' + n0(have) + '</small>';
            var eScn = effWith(r, r.cur), eNow = effWith(r, r.base), oScn = possible(r, r.cur), oNow = possible(r, r.base);
            c[16].innerHTML = r.cur.smv > 0 ? '<b>' + n1(expEff(r)) + '%</b><small>skill ' + n0(skillOf(r) * 100) + '%</small>' : "-";
            if (nd == null) { c[14].innerHTML = "-"; c[15].innerHTML = "-"; c[17].innerHTML = oScn == null ? "-" : '<b>' + n0(oScn) + '</b>' + arrow(oNow, oScn); c[18].innerHTML = "-"; return; }
            var bal = have - nd;
            calc++; need += nd; fcTot += r.cur.forecast; smvFc += r.cur.smv * r.cur.forecast; hrsNow += have * W(); outNow += oScn; outBase += oNow;
            if (bal < 0) { short += -bal; c[14].innerHTML = '<span class="chip miss">SHORT ' + n0(-bal) + '</span>'; }
            else if (bal > 0) { spare += bal; c[14].innerHTML = '<span class="chip meet">SPARE ' + n0(bal) + '</span>'; }
            else c[14].innerHTML = '<span class="chip close">JUST ENOUGH</span>';
            c[15].innerHTML = eScn == null ? "-" : '<b class="' + (eScn > 100 ? "down" : "") + '">' + n1(eScn) + '%</b>' + arrow(eNow, eScn, "%") + (eScn > 100 ? '<small class="down">over 100%</small>' : "");
            c[17].innerHTML = '<b>' + n0(oScn) + '</b>' + arrow(oNow, oScn) + '<small>' + (oScn >= r.cur.forecast ? 'reaches the forecast' : n0(r.cur.forecast - oScn) + ' short') + '</small>';
            var ok = bal >= 0; if (ok) can++;
            c[18].innerHTML = '<span class="chip ' + (ok ? "meet" : "miss") + '">' + (ok ? "CAN MEET" : "SHORT") + '</span>';
        });

        var budget = sumBy(function (r) { return r.src.budget; }), alloc = sumBy(function (r) { return r.src.allocated; }), abs = sumBy(function (r) { return r.src.absent; });
        var presentAll = sumBy(function (r) { return r.src.present + r.src.helperPresent; });
        var peopleNow = sumBy(function (r) { return people(r.cur); }), peopleBase = sumBy(function (r) { return people(r.base); });
        var poolPresent = data.poolPresent || 0;
        var free = poolPresent - (sumBy(function (r) { return r.cur.jumpers; }) - sumBy(function (r) { return r.base.jumpers; }));
        var effAll = hrsNow > 0 ? smvFc / (60 * hrsNow) * 100 : null;

        function tile(c, label, big, sub) { return '<div class="lb-tile" style="--c:' + c + '"><small>' + label + '</small><b>' + big + '</b><em>' + (sub || "") + '</em></div>'; }
        $("lbTiles").innerHTML =
            tile("#64748b", "Budget", n0(budget), "") +
            tile("#3b82f6", "Allocated", n0(alloc), "") +
            tile("#ef4444", "Absent", n0(abs), alloc > 0 ? n1(abs * 100 / alloc) + "% of allocated" : "") +
            tile("#10b981", "Present (operators + helpers)", n0(presentAll), "") +
            tile("#8b5cf6", "People on the lines now", n0(peopleNow), arrow(peopleBase, peopleNow) || '<span class="same">as the database says</span>') +
            tile("#f59e0b", "People needed", calc ? n0(need) : "-", calc ? "for " + calc + " line(s)" : "type forecast and SMV") +
            tile(short > 0 ? "#dc2626" : "#16a34a", short > 0 ? "Short" : "Balance", calc ? (short > 0 ? n0(short) : "+" + n0(spare)) : "-", short > 0 ? (spare > 0 ? "while " + n0(spare) + " spare elsewhere" : "people to add") : (calc ? "spare people" : "")) +
            tile("#0ea5e9", "Jumpers free", n0(free), free < 0 ? '<span class="down">over-assigned by ' + n0(-free) + '</span>' : 'of ' + n0(poolPresent) + ' present in the pool') +
            tile("#ec4899", "Efficiency to make the forecast", effAll == null ? "-" : n1(effAll) + "%", calc ? "with the people on the lines" : "") +
            tile("#14b8a6", "Possible output", calc ? n0(outNow) : "-", calc ? (n0(fcTot) + " forecast ") + arrow(outBase, outNow) : "") +
            tile("#16a34a", "Lines that can meet", calc ? n0(can) + ' of ' + calc : "-", "");

        var tot = function (fn) { return n0(sumBy(fn)); };
        $("lbFoot").innerHTML = '<tr><td class="l">Total</td><td>' + tot(function (r) { return r.src.budget; }) + '</td><td>' + tot(function (r) { return r.src.allocated; }) + '</td><td>' + tot(function (r) { return r.src.present; }) + '</td><td>' +
            tot(function (r) { return r.src.absent; }) + '</td><td>' + tot(function (r) { return r.src.helperPresent; }) + '</td><td>' + tot(function (r) { return r.src.jumpers; }) + '</td><td>' + tot(function (r) { return r.cur.forecast; }) +
            '</td><td></td><td></td><td>' + tot(function (r) { return r.cur.mo; }) + '</td><td>' + tot(function (r) { return r.cur.helper; }) + '</td><td>' + tot(function (r) { return r.cur.jumpers; }) + '</td><td>' + (calc ? n0(need) : "-") + '</td><td>' +
            (calc ? (short > 0 ? '<span class="chip miss">SHORT ' + n0(short) + '</span>' : '<span class="chip meet">SPARE ' + n0(spare) + '</span>') : "-") + '</td><td>' + (effAll == null ? "-" : n1(effAll) + "%") + '</td><td></td><td>' + (calc ? n0(outNow) : "-") + '</td><td></td></tr>';
    }
    function renderNoteLive() { if (data) renderNote(); }

    // ------------------------------------------------------------ auto-assign the free jumpers to the lines that are short
    function autoAssign() {
        var free = (data.poolPresent || 0) - (sumBy(function (r) { return r.cur.jumpers; }) - sumBy(function (r) { return r.base.jumpers; }));
        var guard = 500;
        while (free > 0 && guard-- > 0) {
            var best = null, gap = 0;
            rows.forEach(function (r) { var nd = needed(r); if (nd == null) return; var g = nd - people(r.cur); if (g > gap) { gap = g; best = r; } });
            if (!best) break;
            best.cur.jumpers += 1; free -= 1;
        }
        document.querySelectorAll('#lbTable input[data-k="jumpers"]').forEach(function (el) { el.value = rows[+el.getAttribute("data-r")].cur.jumpers; });
        update();
    }

    // ------------------------------------------------------------ skill matrix
    function renderSkills() {
        var tbl = $("lbSkillTable");
        if (skillChart) { skillChart.destroy(); skillChart = null; }
        var skills = data.skills || [];
        if (!skills.length) { tbl.innerHTML = '<tbody><tr><td class="l">Skill grades are not available.</td></tr></tbody>'; $("lbSkillMonth").textContent = ""; return; }
        $("lbSkillMonth").textContent = data.skillMonth ? data.skillMonth + " (whole factory)" : "";
        var group = skills.filter(function (s) { return s.benchmark > 0; });
        var gTot = group.reduce(function (s, x) { return s + x.count; }, 0);
        tbl.innerHTML = '<thead><tr><th>Category</th><th>Grade</th><th>People</th><th>Share</th><th>Benchmark</th><th class="edit">Skill speed %</th></tr></thead><tbody>' +
            skills.map(function (s) {
                var inGroup = s.benchmark > 0, share = inGroup && gTot > 0 ? s.count * 100 / gTot : null, off = share != null && Math.abs(share - s.benchmark) > 5;
                var f = factors[s.grade];
                return '<tr><td class="l">' + esc(s.category) + '</td><td class="l">' + esc(s.grade) + '</td><td><b>' + n0(s.count) + '</b></td><td' + (off ? ' class="down"' : '') + '>' + (share == null ? "-" : n1(share) + "%") + '</td><td>' + (inGroup ? n1(s.benchmark) + "%" : "-") +
                    '</td><td>' + (f != null ? '<input type="number" class="skf" min="10" max="200" step="5" data-g="' + esc(s.grade) + '" value="' + f + '">' : "-") + '</td></tr>';
            }).join("") + '</tbody>';
        tbl.querySelectorAll("input.skf").forEach(function (el) {
            el.addEventListener("input", function () { var v = parseFloat(el.value); factors[el.getAttribute("data-g")] = isNaN(v) || v <= 0 ? 100 : v; update(); });
            el.addEventListener("focus", function () { el.select(); });
        });
        if (!window.Chart || !group.length) return;
        skillChart = new Chart($("lbSkillChart"), {
            type: "bar",
            data: { labels: group.map(function (s) { return s.grade.replace("SMO GRADE ", "SMO "); }), datasets: [
                { label: "Actual share %", data: group.map(function (s) { return gTot > 0 ? Math.round(s.count * 1000 / gTot) / 10 : 0; }), backgroundColor: "#3b82f6", borderRadius: 6 },
                { label: "Benchmark %", data: group.map(function (s) { return s.benchmark; }), backgroundColor: "#f59e0b", borderRadius: 6 }] },
            options: { maintainAspectRatio: false, scales: { y: { beginAtZero: true, title: { display: true, text: "% of machine operators" } } } }
        });
    }

    // ------------------------------------------------------------ load
    function load() {
        var f = $("lbFactory").value, d = $("lbDate").value;
        if (!f) return;
        $("lbTiles").innerHTML = '<div class="lb-note">Loading...</div>';
        fetch(cfg.dataUrl + "?factoryId=" + encodeURIComponent(f) + "&date=" + encodeURIComponent(d), { credentials: "same-origin" })
            .then(function (r) { if (!r.ok) throw new Error("x"); return r.json(); })
            .then(function (j) { data = j; init(); })
            .catch(function () { $("lbTiles").innerHTML = ""; $("lbNote").innerHTML = '<div class="warn">Could not load the lines. Please try again.</div>'; });
    }
    $("lbFactory").addEventListener("change", load);
    $("lbDate").addEventListener("change", load);
    $("lbHours").addEventListener("input", update);
    $("lbEff").addEventListener("input", update);
    // the top boxes fill every line; a single line can then be changed in the table
    $("lbFc").addEventListener("input", function () {
        var v = val("lbFc", 0); rows.forEach(function (r) { r.cur.forecast = v; });
        document.querySelectorAll('#lbTable input[data-k="forecast"]').forEach(function (el) { el.value = v || ""; });
        update();
    });
    $("lbSmv").addEventListener("input", function () {
        var v = val("lbSmv", 0); rows.forEach(function (r) { r.cur.smv = v; });
        document.querySelectorAll('#lbTable input[data-k="smv"]').forEach(function (el) { el.value = v || ""; });
        update();
    });
    $("lbAuto").addEventListener("click", autoAssign);
    $("lbReset").addEventListener("click", function () { if (data) init(); });
    load();
})();
