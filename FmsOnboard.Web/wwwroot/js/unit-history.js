// Riwayat sambungan satu unit di drawer. Data dari GET /api/units/{oid}/history?date=YYYY-MM-DD.
(function () {
  "use strict";
  const NAME = { R: "Radio", D: "Display", P: "PLE" }, KEYS = ["R", "D", "P"], STEP = 5, TICKS = [30, 60, 120, 180, 240];
  let box = null, tz = "Asia/Makassar", redAfter = 5, timer = null, token = 0;
  let oid = null, date = "", dev = "R", cur = null, m = null, wide = 0;

  const ymd = d => new Intl.DateTimeFormat("en-CA", { timeZone: tz, year: "numeric", month: "2-digit", day: "2-digit" }).format(d);
  const today = () => ymd(new Date());
  const minusDays = (s, n) => new Date(Date.parse(s + "T00:00:00Z") - n * 86400000).toISOString().slice(0, 10);
  // m.t0 is local midnight, so a minute outside 0..1440 belongs to another day and shows its date.
  const clock = min => new Date((m.t0 + min * 60) * 1000).toLocaleString("en-GB", Object.assign(
    { hour: "2-digit", minute: "2-digit", timeZone: tz }, min < 0 || min >= 1440 ? { day: "2-digit", month: "2-digit" } : {}));
  const q = sel => box.querySelector(sel);

  function build(j) {
    const t0 = Number(j.start), end = Math.max(1, (Number(j.end) - t0) / 60), now = (Date.now() / 1000 - t0) / 60;
    const N = Math.ceil(end / STEP), d = {}, b = {};
    KEYS.forEach(k => {
      const src = (j.devices && j.devices[k]) || { samples: [], rto: [] };
      const s = src.samples.map(p => [(p[0] - t0) / 60, p[1] == null ? null : Number(p[1]), Number(p[2]), !!p[3]]);
      // An open outage lasts until now, even when the chosen day already ended.
      const ev = src.rto.map(e => [(e[0] - t0) / 60, e[1] == null ? null : (e[1] - t0) / 60]);
      d[k] = { s, ev };
      const bins = Array.from({ length: N }, () => []);
      s.forEach(p => { const i = Math.floor(p[0] / STEP); if (i >= 0 && i < N) bins[i].push(p); });
      b[k] = bins.map((x, i) => {
        const got = x.filter(p => p[2] < 99), r = got.filter(p => p[1] != null).map(p => p[1]).sort((u, v) => u - v);
        return {
          a: i * STEP, b: Math.min((i + 1) * STEP, end), n: x.length, ok: got.length,
          // Time of the replies, not the window centre, so a point never lands inside an RTO.
          t: got.length ? got.reduce((sum, p) => sum + p[0], 0) / got.length : i * STEP + STEP / 2,
          med: r.length ? Math.round(r[r.length >> 1]) : null, max: r.length ? Math.round(r[r.length - 1]) : null,
          loss: x.length ? Math.round(x.reduce((t, p) => t + p[2], 0) / x.length) : 0,
          off: x.filter(p => p[3]).length * 2 > x.length
        };
      });
    });
    const events = [];
    KEYS.flatMap(k => d[k].ev.map(e => ({ a: e[0], b: e[1] ?? now, open: e[1] == null, k }))).sort((x, y) => x.a - y.a).forEach(e => {
      const last = events[events.length - 1];
      if (last && e.a < last.b) { last.b = Math.max(last.b, e.b); last.open = last.open || e.open; last.k.add(e.k); }
      else events.push({ a: e.a, b: e.b, open: e.open, k: new Set([e.k]) });
    });
    return { t0, end, N, d, b, events };
  }

  function state(text, retry) {
    m = null;
    const body = q(".uh-body");
    body.innerHTML = `<div class="uh-state"><span></span>${retry ? '<button type="button" data-retry>Coba lagi</button>' : ""}</div>`;
    body.querySelector("span").textContent = text;
  }

  function skeleton() {
    q(".uh-body").innerHTML = `<p class="uh-say"></p>
<div class="uh-seg" role="group" aria-label="Perangkat pada grafik"></div>
<div class="uh-panel"><div class="uh-read" aria-live="polite"></div><svg class="uh-chart" tabindex="0" role="img"></svg></div>
<h3>Scan dibalas tiap 5 menit, garis atas 100% dan garis bawah 0%</h3>
<div class="uh-tape"></div>
<h3>Kejadian RTO</h3>
<ol class="uh-events"></ol>`;
    const el = q(".uh-chart");
    const point = e => {
      const r = el.getBoundingClientRect(), L = +el.dataset.l;
      move(Math.floor((e.clientX - r.left - L) / (r.width - L - +el.dataset.r) * m.end / STEP));
    };
    el.addEventListener("pointermove", point);
    el.addEventListener("pointerdown", point);
    el.addEventListener("keydown", e => {
      if (e.key !== "ArrowLeft" && e.key !== "ArrowRight") return;
      e.preventDefault();
      move((cur ?? m.N) + (e.key === "ArrowLeft" ? -1 : 1));
    });
  }

  function summary() {
    const ev = m.events, longest = Math.max(0, ...ev.map(e => e.b - e.a)), multi = ev.filter(e => e.k.size > 1).length;
    q(".uh-say").textContent = !ev.length ? `Tidak ada RTO ${redAfter} menit atau lebih pada tanggal ini.`
      : `${ev.length} kejadian RTO, terlama ${Math.round(longest)} menit. ` + (multi === ev.length
        ? "Semuanya mengenai lebih dari satu perangkat, jadi periksa sambungan unit lebih dulu."
        : multi ? `${multi} di antaranya mengenai lebih dari satu perangkat.` : "Masing-masing hanya mengenai satu perangkat.");
    q(".uh-seg").innerHTML = KEYS.map(k => `<button type="button" data-k="${k}" aria-pressed="${k === dev}">${NAME[k]}</button>`).join("");
  }

  function chart(animate) {
    const el = q(".uh-chart"), W = el.clientWidth;
    if (!W) return;
    wide = box.clientWidth;
    const b = m.b[dev], end = m.end, H = W < 600 ? 180 : 240, L = 32, R = 44;
    // Multiple of 100, so the middle gridline stays a multiple of 50.
    const top = Math.max(100, Math.ceil(Math.max(...b.map(p => p.med ?? 0)) / 100) * 100);
    const x = v => L + Math.max(0, Math.min(end, v)) / end * (W - L - R), y = v => H - v / top * (H - 24), mid = p => x(p.t);
    let g = `<defs><pattern id="uh-off" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><line x1="0" y1="0" x2="0" y2="6" stroke="var(--border-hover)" stroke-width="2"/></pattern></defs>`;
    b.forEach(p => { if (p.off) g += `<rect x="${x(p.a)}" y="24" width="${x(p.b) - x(p.a)}" height="${H - 24}" fill="url(#uh-off)" opacity=".5"/>`; });
    let label = -Infinity;
    m.d[dev].ev.forEach(e => {
      const a = x(e[0]), w = x(e[1] ?? end) - a;
      if (w <= 0) return;
      g += `<rect x="${a}" y="24" width="${w}" height="${H - 24}" fill="var(--uh-crit)" opacity=".18"/><rect x="${a}" y="22" width="${w}" height="2" fill="var(--uh-crit)"/>`;
      // Outages close together share one label instead of printing over each other.
      if (a + w / 2 - label < 32) return;
      label = a + w / 2;
      g += `<text x="${label}" y="14" text-anchor="middle" style="fill:var(--uh-crit)">RTO</text>`;
    });
    [0, top / 2, top].forEach(v => g += `<line x1="${L}" x2="${W - R}" y1="${y(v)}" y2="${y(v)}" stroke="var(--border-subtle)"/><text x="${L - 8}" y="${y(v) + 4}" text-anchor="end">${v}</text>`);
    g += `<text x="${W - R + 8}" y="${y(top) + 4}">ms</text>`;
    const runs = [[]];
    b.forEach(p => {
      if (p.med == null) return runs.push([]);
      const run = runs[runs.length - 1], prev = run[run.length - 1];
      if (prev && m.d[dev].ev.some(e => e[0] > prev.t && e[0] < p.t)) runs.push([p]); else run.push(p);
    });
    let line = "", area = "", dots = "";
    runs.filter(r => r.length).forEach(r => {
      const d = r.map((p, i) => (i ? "L" : "M") + mid(p).toFixed(1) + " " + y(p.med).toFixed(1)).join("");
      if (r.length === 1) dots += `<circle cx="${mid(r[0])}" cy="${y(r[0].med)}" r="3" fill="var(--accent)"/>`;
      else { line += d; area += d + `L${mid(r[r.length - 1])} ${H}L${mid(r[0])} ${H}Z`; }
    });
    const last = [...b].reverse().find(p => p.med != null);
    g += `<g class="${animate ? "uh-reveal" : ""}"><path class="uh-fill" d="${area}" fill="var(--accent)" fill-opacity=".1"/><path class="uh-trace" pathLength="1" d="${line}" fill="none" stroke="var(--accent)" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/>${dots}`;
    if (last) g += `<circle cx="${mid(last)}" cy="${y(last.med)}" r="4" fill="var(--accent)" stroke="var(--bg-card)" stroke-width="2"/><text x="${mid(last) + 10}" y="${y(last.med) + 4}" style="fill:var(--text-primary)">${last.med}</text>`;
    g += `</g>`;
    const most = W < 600 ? 4 : 8, every = TICKS.find(s => Math.ceil(end / s) <= most) || TICKS[TICKS.length - 1];
    for (let t = 0; t < end; t += every) g += `<text x="${x(t)}" y="${H + 18}" text-anchor="middle">${clock(t)}</text>`;
    if (cur != null) g += `<line x1="${mid(b[cur])}" x2="${mid(b[cur])}" y1="24" y2="${H}" stroke="var(--text-secondary)"/>` + (b[cur].med != null ? `<circle cx="${mid(b[cur])}" cy="${y(b[cur].med)}" r="4" fill="var(--text-primary)"/>` : "");
    el.setAttribute("height", H + 24); el.setAttribute("viewBox", `0 0 ${W} ${H + 24}`); el.innerHTML = g;
    el.setAttribute("aria-label", `Waktu balas ${NAME[dev]}, median tiap 5 menit. Panah kiri dan kanan untuk membaca nilai.`);
    el.dataset.l = L; el.dataset.r = R;
  }

  function readout() {
    const p = cur == null ? null : m.b[dev][cur], el = q(".uh-read");
    if (!p) { el.textContent = `Waktu balas ${NAME[dev]}, median tiap 5 menit. Sentuh atau arahkan kursor untuk rincian.`; return; }
    el.innerHTML = `<b>${clock(p.a)} sampai ${clock(p.b)}</b>` + (!p.n ? "Tidak ada scan."
      : p.ok ? `median ${p.med ?? "-"} ms, tertinggi ${p.max ?? "-"} ms, ${p.ok} dari ${p.n} scan dibalas, paket hilang ${p.loss}%`
      : `tidak ada balasan dari ${p.n} scan`) + (p.off ? ", tidak dihitung (delay, breakdown, atau tidak aktif)" : "");
  }

  function tape() {
    const host = q(".uh-tape");
    host.innerHTML = KEYS.map(k => `<button type="button" class="uh-row" data-k="${k}" aria-pressed="${k === dev}" aria-label="Tampilkan ${NAME[k]} pada grafik"><span>${NAME[k]}</span><svg height="40"></svg></button>`).join("");
    host.querySelectorAll(".uh-row").forEach(row => {
      const el = row.querySelector("svg"), W = el.clientWidth, k = row.dataset.k;
      const x = v => Math.max(0, Math.min(m.end, v)) / m.end * W, y = v => 36 - v * .32;
      const d = m.b[k].filter(p => p.n).map((p, i) => (i ? "L" : "M") + x((p.a + p.b) / 2).toFixed(1) + " " + y(100 * p.ok / p.n).toFixed(1)).join("");
      el.innerHTML = m.d[k].ev.map(e => `<rect x="${x(e[0])}" y="2" width="${Math.max(0, x(e[1] ?? m.end) - x(e[0]))}" height="36" fill="var(--uh-crit)" opacity=".22"/>`).join("")
        + `<line x1="0" x2="${W}" y1="${y(100)}" y2="${y(100)}" stroke="var(--border-subtle)"/><line x1="0" x2="${W}" y1="${y(0)}" y2="${y(0)}" stroke="var(--border-subtle)"/>`
        + `<path d="${d}" fill="none" stroke="var(--${k === dev ? "accent" : "text-muted"})" stroke-width="1.5" stroke-linejoin="round" stroke-linecap="round"/>`;
    });
  }

  function events() {
    q(".uh-events").innerHTML = m.events.length ? [...m.events].reverse().map(e =>
      `<li><time>${clock(e.a)} ${e.open ? "masih berlangsung" : "sampai " + clock(e.b)}</time><strong>${Math.round(e.b - e.a)} menit</strong><span>${KEYS.filter(k => e.k.has(k)).map(k => NAME[k]).join(", ")}</span></li>`).join("")
      : "<li>Tidak ada kejadian RTO.</li>";
  }

  function show(animate) {
    // A refresh rebuilds the device buttons, so a keyboard user's focus is put back on the same button.
    const f = document.activeElement, k = box.contains(f) && f.dataset.k, group = k && (f.closest(".uh-seg") ? ".uh-seg" : ".uh-tape");
    if (!q(".uh-chart")) skeleton();
    summary(); chart(animate); readout(); tape(); events();
    if (group) q(`${group} [data-k="${k}"]`).focus();
  }

  function move(i) {
    if (!m) return;
    cur = Math.max(0, Math.min(m.N - 1, i));
    chart(false); readout();
  }

  function pick(k) { dev = k; summary(); chart(true); readout(); tape(); }

  // quiet: periodic refresh, keeps the chart and the chosen device, no entrance animation.
  function load(quiet) {
    const mine = ++token, unit = oid, day = date;
    if (!quiet) state("Memuat riwayat");
    fetch(`/api/units/${encodeURIComponent(unit)}/history?date=${encodeURIComponent(day)}`, { cache: "no-store" })
      .then(r => { if (!r.ok) throw new Error("HTTP " + r.status); return r.json(); })
      .then(j => {
        if (mine !== token) return;
        const next = build(j);
        if (!KEYS.some(k => next.d[k].s.length)) return state("Belum ada data ping untuk tanggal ini.");
        const fresh = !m;
        m = next;
        if (cur != null) cur = Math.min(cur, m.N - 1);
        show(fresh);
      })
      .catch(() => {
        if (mine !== token || (quiet && m)) return;
        state("Riwayat gagal dimuat.", true);
      });
  }

  function init() {
    box = document.getElementById("drawerHistory");
    tz = box.dataset.timezone || tz;
    redAfter = Number(box.dataset.redAfter) || redAfter;
    box.addEventListener("click", e => {
      if (e.target.closest("[data-retry]")) return load(false);
      const b = e.target.closest("button[data-k]");
      if (!b || !m) return;
      const group = b.parentElement.classList.contains("uh-seg") ? ".uh-seg" : ".uh-tape";
      pick(b.dataset.k);
      q(`${group} [data-k="${dev}"]`).focus();
    });
    box.addEventListener("change", e => {
      if (!e.target.matches("input[type=date]") || !e.target.value) return;
      date = e.target.value; cur = null; m = null; load(false);
    });
    new ResizeObserver(() => { if (m && q(".uh-chart") && box.clientWidth && box.clientWidth !== wide) { chart(false); tape(); } }).observe(box);
  }

  function open(id) {
    if (!box) init();
    close();
    oid = id; date = today(); dev = "R"; cur = null; m = null; wide = 0;
    box.innerHTML = `<div class="uh-head"><h3>Riwayat sambungan</h3><label>Tanggal <input type="date"></label></div><div class="uh-body"></div>`;
    const input = q("input");
    input.value = date; input.max = date; input.min = minusDays(date, 29);
    load(false);
    timer = setInterval(() => { if (date === today()) load(true); }, 60000);
  }

  function close() {
    clearInterval(timer); timer = null;
    token++; // responses still in flight are dropped
    oid = null;
  }

  window.UnitHistory = { open, close };
})();
