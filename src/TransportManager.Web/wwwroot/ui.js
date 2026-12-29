// Tiện ích giao diện: phím tắt và lưới (đổi độ rộng, kéo thả cột).
window.tmUi = {
    // ---------- Phím tắt: Alt + phím (theo KeyboardEvent.code, không phụ thuộc bộ gõ) ----------
    _keys: { KeyM: "menu", BracketLeft: "collapse", BracketRight: "expand", KeyT: "theme", Slash: "help" },
    shortcuts(ref) {
        this.unshortcuts();
        this._onKey = e => {
            if (!e.altKey || e.ctrlKey || e.metaKey || e.repeat) return;
            const name = this._keys[e.code];
            if (!name) return;
            e.preventDefault();
            ref.invokeMethodAsync("OnShortcut", name);
        };
        document.addEventListener("keydown", this._onKey);
    },
    unshortcuts() {
        if (this._onKey) document.removeEventListener("keydown", this._onKey);
        this._onKey = null;
    },

    // ---------- Lưới ----------
    // Kéo tay nắm ở mép phải tiêu đề cột để đổi độ rộng. Lần kéo đầu cố định độ rộng mọi cột
    // (table-layout: fixed) rồi báo về .NET để lưu.
    initGrid(table, ref) {
        if (!table || table._tm) return;
        table._tm = { ref };
        const cols = () => [...table.querySelectorAll("thead th[data-col]")];
        const fit = widths => { table.style.width = Object.values(widths).reduce((a, b) => a + b, 0) + "px"; };

        table.addEventListener("mousedown", e => {
            const handle = e.target.closest(".col-resize");
            if (!handle || e.button !== 0) return;
            e.preventDefault();
            e.stopPropagation();
            const th = handle.closest("th");
            const widths = {};
            cols().forEach(c => widths[c.dataset.col] = Math.round(c.getBoundingClientRect().width));
            table.classList.add("fixed");
            cols().forEach(c => c.style.width = widths[c.dataset.col] + "px");
            fit(widths);
            const key = th.dataset.col, startX = e.clientX, startW = widths[key];
            table._tm.resizing = true;
            document.body.classList.add("col-resizing");
            const move = ev => {
                const w = Math.max(48, Math.round(startW + ev.clientX - startX));
                widths[key] = w;
                th.style.width = w + "px";
                fit(widths);
            };
            const up = () => {
                document.removeEventListener("mousemove", move);
                document.removeEventListener("mouseup", up);
                document.body.classList.remove("col-resizing");
                setTimeout(() => table._tm.resizing = false, 0);
                ref.invokeMethodAsync("OnResized", widths);
            };
            document.addEventListener("mousemove", move);
            document.addEventListener("mouseup", up);
        });
        // Firefox chỉ cho kéo khi có dữ liệu kéo; không kéo cột khi đang đổi độ rộng
        table.addEventListener("dragstart", e => {
            const th = e.target.closest && e.target.closest("th[data-col]");
            if (!th) return;
            if (table._tm.resizing) { e.preventDefault(); return; }
            e.dataTransfer.effectAllowed = "move";
            e.dataTransfer.setData("text/plain", th.dataset.col);
        });
        // Bấm vào tay nắm không tính là bấm vào dòng / tiêu đề
        table.addEventListener("click", e => { if (e.target.closest(".col-resize")) e.stopPropagation(); }, true);
    },
    disposeGrid(table) { if (table) table._tm = null; }
};

// Firefox chỉ bắt đầu kéo khi có dữ liệu kéo: phần tử có data-dnd (widget trang tổng quan)
document.addEventListener("dragstart", e => {
    const el = e.target && e.target.closest && e.target.closest("[data-dnd]");
    if (el && e.dataTransfer && !e.dataTransfer.types.length) { e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", el.dataset.dnd); }
});

// ---------- Song ngữ: khi <html lang="en">, dịch chữ giao diện theo /i18n/en.json ----------
// Chỉ dịch câu khớp đúng từ điển hoặc mẫu câu (dữ liệu người dùng nhập như tên khách, địa chỉ giữ nguyên).
// Đổi nodeValue của chính nút chữ (không thay nút) nên Blazor vẫn cập nhật bình thường.
window.tmI18n = {
    exact: null, patterns: [],
    skipTags: new Set(["SCRIPT", "STYLE", "TEXTAREA", "CODE", "PRE", "KBD"]),
    attrs: ["placeholder", "title", "aria-label"],

    async start() {
        try {
            const r = await fetch("/i18n/en.json", { cache: "no-cache" });
            const j = await r.json();
            this.exact = new Map(Object.entries(j.exact));
            // tiêu đề nhóm viết hoa (KINH DOANH, ĐỘI XE...): tra theo chữ hoa
            this.upper = new Map([...this.exact].map(([k, v]) => [k.toLocaleUpperCase("vi"), v.toLocaleUpperCase("en")]));
            this.patterns = j.patterns.map(([re, rep]) => [new RegExp(re), rep]);
        } catch (e) { console.warn("Không tải được từ điển tiếng Anh", e); return; }
        this.walk(document.body);
        this.doc();
        new MutationObserver(ms => {
            for (const m of ms) {
                if (m.type === "characterData") this.text(m.target);
                else if (m.type === "attributes") this.attr(m.target, m.attributeName);
                else m.addedNodes.forEach(n => this.walk(n));
            }
            this.doc();
        }).observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: this.attrs });
        // ô chọn (MudSelect) hiện giá trị đã chọn trong input chỉ đọc: Blazor đặt thuộc tính value, không có sự kiện để bắt
        setInterval(() => document.querySelectorAll(".mud-select input[readonly], .mud-picker input[readonly]").forEach(i => {
            const v = this.tr(i.value); if (v !== null && v !== i.value) i.value = v;
        }), 300);
    },

    tr(s) {
        if (!s || !this.exact) return null;
        const t = s.trim();
        if (!t) return null;
        // câu không dấu (Kinh doanh) và tiêu đề viết hoa (ĐỘI XE) vẫn tra từ điển; mẫu câu chỉ áp cho câu có dấu tiếng Việt
        let v = this.exact.get(t) ?? this.upper.get(t);
        if (v === undefined) {
            if (!/[À-ỹĐđ]/.test(t)) return null;
            for (const [re, rep] of this.patterns) {
                const m = t.match(re);
                if (m) { v = rep.replace(/\{(t?)(\d)\}/g, (_, tr, i) => tr ? (this.exact.get(m[+i]) ?? this.tr(m[+i]) ?? m[+i]) : m[+i]); break; }
            }
        }
        return v === undefined ? null : s.replace(t, v);
    },

    skip(el) { return !el || this.skipTags.has(el.tagName) || el.closest(".no-i18n, [contenteditable]"); },
    text(n) { if (this.skip(n.parentElement)) return; const v = this.tr(n.nodeValue); if (v !== null && v !== n.nodeValue) n.nodeValue = v; },
    attr(el, a) { if (!el.getAttribute || el.closest(".no-i18n")) return; const o = el.getAttribute(a); const v = this.tr(o); if (v !== null && v !== o) el.setAttribute(a, v); },
    walk(root) {
        if (root.nodeType === Node.TEXT_NODE) { this.text(root); return; }
        if (root.nodeType !== Node.ELEMENT_NODE || this.skip(root)) return;
        this.attrs.forEach(a => root.hasAttribute(a) && this.attr(root, a));
        const w = document.createTreeWalker(root, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);
        for (let n = w.nextNode(); n; n = w.nextNode()) {
            if (n.nodeType === Node.TEXT_NODE) this.text(n);
            else this.attrs.forEach(a => n.hasAttribute(a) && this.attr(n, a));
        }
    },
    doc() { const v = this.tr(document.title); if (v !== null && v !== document.title) document.title = v; }
};
if (document.documentElement.lang === "en") {
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", () => tmI18n.start()); else tmI18n.start();
}
