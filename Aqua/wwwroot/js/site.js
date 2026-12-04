/* =====================================================================
   AQUA — front-end behaviour (plain JavaScript, no framework)
   ===================================================================== */
(function () {
    'use strict';

    var $ = function (sel, root) { return (root || document).querySelector(sel); };
    var $$ = function (sel, root) { return Array.prototype.slice.call((root || document).querySelectorAll(sel)); };

    function icons() { if (window.lucide) window.lucide.createIcons(); }

    function escapeHtml(s) {
        return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }

    /* ---------------- Toasts (dark pill, top-right) ---------------- */
    function toast(message, isError) {
        var box = $('#toasts');
        if (!box || !message) return;
        var el = document.createElement('div');
        el.className = 'toast' + (isError ? ' is-error' : '');
        el.setAttribute('role', 'status');
        el.innerHTML = '<i data-lucide="' + (isError ? 'x-circle' : 'check-circle-2') + '"></i><span>' + escapeHtml(message) + '</span>';
        box.appendChild(el);
        icons();
        setTimeout(function () {
            el.classList.add('is-leaving');
            setTimeout(function () { el.remove(); }, 220);
        }, 4000);
    }
    window.aquaToast = toast;

    /* ---------------- Sidebar: pin, drawer ---------------- */
    function initSidebar() {
        var shell = $('#shell');
        if (!shell) return;
        var pinBtn = $('[data-sidebar-pin]');
        var KEY = 'aqua.sidebarPinned';

        function setPinned(on) {
            shell.classList.toggle('is-pinned', on);
            document.documentElement.classList.remove('pin-early');
            if (pinBtn) {
                pinBtn.setAttribute('aria-pressed', on ? 'true' : 'false');
                pinBtn.title = on ? 'Unpin sidebar' : 'Pin sidebar';
                pinBtn.innerHTML = '<i data-lucide="' + (on ? 'pin-off' : 'pin') + '"></i>';
                icons();
            }
            try { localStorage.setItem(KEY, on ? '1' : '0'); } catch (e) { }
        }

        var pinned = false;
        try { pinned = localStorage.getItem(KEY) === '1'; } catch (e) { }
        setPinned(pinned);
        if (pinBtn) pinBtn.addEventListener('click', function () { setPinned(!shell.classList.contains('is-pinned')); });

        $$('[data-drawer-open]').forEach(function (b) {
            b.addEventListener('click', function () { shell.classList.add('drawer-open'); });
        });
        $$('[data-drawer-close]').forEach(function (b) {
            b.addEventListener('click', function () { shell.classList.remove('drawer-open'); });
        });
        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') shell.classList.remove('drawer-open');
        });
    }

    /* ---------------- User menu ---------------- */
    function initUserMenu() {
        var btn = $('[data-usermenu]');
        if (!btn) return;
        var drop = btn.parentElement.querySelector('.user-drop');
        function close() { drop.hidden = true; btn.setAttribute('aria-expanded', 'false'); }
        btn.addEventListener('click', function (e) {
            e.stopPropagation();
            drop.hidden = !drop.hidden;
            btn.setAttribute('aria-expanded', drop.hidden ? 'false' : 'true');
        });
        document.addEventListener('click', function (e) { if (!drop.contains(e.target)) close(); });
        document.addEventListener('keydown', function (e) { if (e.key === 'Escape') close(); });
    }

    /* ---------------- Header live search ---------------- */
    function initSearch() {
        var wrap = $('[data-search]');
        if (!wrap) return;
        var input = $('input', wrap);
        var drop = $('.search-drop', wrap);
        var url = wrap.getAttribute('data-search-url');
        var allUrl = wrap.getAttribute('data-all-url');
        var timer = null, active = -1;

        function close() { drop.hidden = true; active = -1; }
        function allLink(q) { return allUrl + '?Search=' + encodeURIComponent(q); }

        function render(items, q) {
            var html = '';
            if (!items.length) {
                html = '<div class="search-empty">No projects match “' + escapeHtml(q) + '”.</div>';
            } else {
                items.forEach(function (p) {
                    html += '<a class="search-item" role="option" href="' + escapeHtml(p.url) + '">' +
                        '<code>' + escapeHtml(p.reference) + '</code>' +
                        '<span class="si-main"><span class="si-title">' + escapeHtml(p.title) + '</span>' +
                        '<span class="si-sub">' + escapeHtml(p.organization) + '</span></span>' +
                        '<span class="badge has-dot tone-' + escapeHtml(p.tone) + '">' + escapeHtml(p.status) + '</span></a>';
                });
            }
            html += '<a class="search-all" href="' + allLink(q) + '">View all results</a>';
            drop.innerHTML = html;
            drop.hidden = false;
            active = -1;
        }

        input.addEventListener('input', function () {
            var q = input.value.trim();
            clearTimeout(timer);
            if (q.length < 2) { close(); return; }
            drop.innerHTML = '<div class="search-empty">Searching…</div>';
            drop.hidden = false;
            timer = setTimeout(function () {
                fetch(url + '?q=' + encodeURIComponent(q), { headers: { 'Accept': 'application/json' } })
                    .then(function (r) { if (!r.ok) throw new Error(); return r.json(); })
                    .then(function (items) { if (input.value.trim() === q) render(items, q); })
                    .catch(function () { drop.innerHTML = '<div class="search-empty">Search is unavailable right now.</div>'; });
            }, 220);
        });

        input.addEventListener('keydown', function (e) {
            var links = $$('a', drop);
            if (e.key === 'Escape') { close(); input.blur(); return; }
            if (e.key === 'Enter') {
                e.preventDefault();
                if (active >= 0 && links[active]) window.location = links[active].href;
                else if (input.value.trim()) window.location = allLink(input.value.trim());
                return;
            }
            if (drop.hidden || !links.length) return;
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                e.preventDefault();
                active = e.key === 'ArrowDown' ? Math.min(active + 1, links.length - 1) : Math.max(active - 1, 0);
                links.forEach(function (l, i) { l.classList.toggle('is-active', i === active); });
            }
        });

        document.addEventListener('click', function (e) { if (!wrap.contains(e.target)) close(); });
    }

    /* ---------------- Modals (native <dialog>) ---------------- */
    function initModals() {
        // Open: <button data-modal-open="dialogId" data-set-x="value">
        document.addEventListener('click', function (e) {
            var opener = e.target.closest('[data-modal-open]');
            if (opener) {
                var dlg = document.getElementById(opener.getAttribute('data-modal-open'));
                if (!dlg) return;
                e.preventDefault();
                // Copy data-fill-* values into fields with matching data-fill name
                Array.prototype.forEach.call(opener.attributes, function (a) {
                    if (a.name.indexOf('data-fill-') === 0) {
                        var key = a.name.substring(10);
                        $$('[data-fill="' + key + '"]', dlg).forEach(function (t) {
                            if ('value' in t && t.tagName !== 'SPAN' && t.tagName !== 'STRONG' && t.tagName !== 'H2') t.value = a.value;
                            else t.textContent = a.value;
                        });
                    }
                });
                // Tone of the confirm button (approve / reject)
                var tone = opener.getAttribute('data-confirm-class');
                var ok = $('[data-confirm-btn]', dlg);
                if (tone && ok) ok.className = 'btn ' + tone;
                dlg.dispatchEvent(new CustomEvent('aqua:open', { detail: opener }));
                dlg.showModal();
                var first = $('textarea, input[type=search], select, input:not([type=hidden])', dlg);
                if (first) first.focus();
                return;
            }
            var closer = e.target.closest('[data-modal-close]');
            if (closer) {
                var d = closer.closest('dialog');
                if (d) d.close();
            }
        });

        // Click on the dark backdrop closes the dialog
        $$('dialog.modal').forEach(function (dlg) {
            dlg.addEventListener('click', function (e) { if (e.target === dlg) dlg.close(); });
        });

        // Destructive confirm: <form data-confirm="Delete document “x.pdf”?">
        var confirmDlg = $('#confirmDialog');
        var pendingForm = null;
        document.addEventListener('submit', function (e) {
            var form = e.target;
            if (!form.hasAttribute('data-confirm') || form.dataset.confirmed === '1' || !confirmDlg) return;
            e.preventDefault();
            pendingForm = form;
            $('#confirmMessage').textContent = form.getAttribute('data-confirm');
            $('#confirmTitle').textContent = form.getAttribute('data-confirm-title') || 'Please confirm';
            $('#confirmOk').textContent = form.getAttribute('data-confirm-ok') || 'Confirm';
            $('#confirmWarn').hidden = form.hasAttribute('data-confirm-reversible');
            confirmDlg.showModal();
            $('#confirmOk').focus();
        }, true);
        if (confirmDlg) {
            $('#confirmOk').addEventListener('click', function () {
                if (!pendingForm) return;
                pendingForm.dataset.confirmed = '1';
                confirmDlg.close();
                pendingForm.submit();
            });
        }
    }

    /* ---------------- Count-up numbers ---------------- */
    function initCountUp() {
        var els = $$('[data-count]');
        if (!els.length) return;
        function run(el) {
            var target = parseInt(el.getAttribute('data-count'), 10) || 0;
            if (target === 0) { el.textContent = '0'; return; }
            var start = null, duration = 900;
            function step(ts) {
                if (!start) start = ts;
                var p = Math.min((ts - start) / duration, 1);
                var eased = 1 - Math.pow(1 - p, 3);
                el.textContent = Math.round(target * eased).toLocaleString('en-US');
                if (p < 1) requestAnimationFrame(step);
            }
            requestAnimationFrame(step);
        }
        if (!('IntersectionObserver' in window)) return;
        var io = new IntersectionObserver(function (entries) {
            entries.forEach(function (en) {
                if (en.isIntersecting) { run(en.target); io.unobserve(en.target); }
            });
        }, { threshold: .3 });
        els.forEach(function (el) { el.textContent = '0'; io.observe(el); });
    }

    /* ---------------- Tables: sort, quick filter, group filter, pagination ---------------- */
    function initTables() {
        $$('table[data-table]').forEach(function (table) {
            var tbody = table.tBodies[0];
            if (!tbody) return;
            var pageSize = parseInt(table.getAttribute('data-page-size'), 10) || 10;
            var rows = $$('tr[data-row]', tbody);
            var emptyRow = $('tr[data-empty]', tbody);
            var page = 1, sortIdx = -1, sortDir = 1, text = '', group = '';

            // Pager after the table wrapper
            var host = table.closest('.table-wrap') || table;
            var pager = document.createElement('div');
            pager.className = 'pager';
            host.parentNode.insertBefore(pager, host.nextSibling);

            function cellValue(row, idx) {
                var cell = row.cells[idx];
                if (!cell) return '';
                return cell.getAttribute('data-value') || cell.textContent.trim().toLowerCase();
            }

            function visibleRows() {
                return rows.filter(function (r) {
                    var okText = !text || r.textContent.toLowerCase().indexOf(text) >= 0;
                    var okGroup = !group || (' ' + (r.getAttribute('data-groups') || '') + ' ').indexOf(' ' + group + ' ') >= 0;
                    return okText && okGroup;
                });
            }

            function render() {
                var list = visibleRows();
                if (sortIdx >= 0) {
                    list.sort(function (a, b) {
                        var x = cellValue(a, sortIdx), y = cellValue(b, sortIdx);
                        var nx = parseFloat(x), ny = parseFloat(y);
                        if (!isNaN(nx) && !isNaN(ny) && /^-?[\d.]+$/.test(x) && /^-?[\d.]+$/.test(y)) return (nx - ny) * sortDir;
                        return x.localeCompare(y) * sortDir;
                    });
                    list.forEach(function (r) { tbody.appendChild(r); });
                }
                var pages = Math.max(1, Math.ceil(list.length / pageSize));
                if (page > pages) page = pages;
                rows.forEach(function (r) { r.hidden = true; r.classList.add('is-paged-out'); });
                list.slice((page - 1) * pageSize, page * pageSize).forEach(function (r) { r.hidden = false; r.classList.remove('is-paged-out'); });
                if (emptyRow) emptyRow.hidden = list.length > 0;

                pager.innerHTML =
                    '<span>Page <span class="mono">' + page + '</span> of <span class="mono">' + pages + '</span> · <span class="mono">' + list.length + '</span> records</span>' +
                    '<span class="pager-btns">' +
                    '<button type="button" class="btn btn-secondary btn-sm" data-p="prev"' + (page <= 1 ? ' disabled' : '') + '>Previous</button>' +
                    '<button type="button" class="btn btn-secondary btn-sm" data-p="next"' + (page >= pages ? ' disabled' : '') + '>Next</button></span>';

                var counter = document.querySelector('[data-count-for="' + table.id + '"]');
                if (counter) counter.textContent = list.length;
            }

            pager.addEventListener('click', function (e) {
                var b = e.target.closest('[data-p]');
                if (!b) return;
                page += b.getAttribute('data-p') === 'next' ? 1 : -1;
                render();
            });

            // Sortable headers ▲ ▼ ⇅
            $$('th[data-sort]', table).forEach(function (th) {
                var ind = document.createElement('span');
                ind.className = 'sort-ind';
                ind.textContent = '⇅';
                th.appendChild(ind);
                th.setAttribute('tabindex', '0');
                th.setAttribute('aria-sort', 'none');
                function sort() {
                    var idx = th.cellIndex;
                    sortDir = sortIdx === idx ? -sortDir : 1;
                    sortIdx = idx;
                    $$('th[data-sort]', table).forEach(function (o) {
                        o.querySelector('.sort-ind').textContent = '⇅';
                        o.setAttribute('aria-sort', 'none');
                    });
                    ind.textContent = sortDir === 1 ? '▲' : '▼';
                    th.setAttribute('aria-sort', sortDir === 1 ? 'ascending' : 'descending');
                    render();
                }
                th.addEventListener('click', sort);
                th.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); sort(); } });
            });

            // Quick text filter: <input data-table-filter="tableId">
            $$('[data-table-filter="' + table.id + '"]').forEach(function (inp) {
                inp.addEventListener('input', function () { text = inp.value.trim().toLowerCase(); page = 1; render(); });
            });

            // Group filter tiles / chips: <button data-table-group="tableId" data-group="approved">
            $$('[data-table-group="' + table.id + '"]').forEach(function (btn) {
                btn.addEventListener('click', function () {
                    group = btn.getAttribute('data-group') || '';
                    $$('[data-table-group="' + table.id + '"]').forEach(function (o) {
                        o.classList.toggle('active', o === btn);
                        o.setAttribute('aria-pressed', o === btn ? 'true' : 'false');
                    });
                    page = 1;
                    render();
                });
            });

            render();
        });
    }

    /* ---------------- Collapsible panels ---------------- */
    function initCollapsibles() {
        $$('[data-collapse]').forEach(function (btn) {
            btn.addEventListener('click', function () {
                var card = btn.closest('.card');
                var collapsed = card.classList.toggle('is-collapsed');
                btn.setAttribute('aria-expanded', collapsed ? 'false' : 'true');
            });
        });
    }

    /* ---------------- Forms: file names, drop zones, char counters, password toggle ---------------- */
    function initForms() {
        document.addEventListener('change', function (e) {
            if (e.target.matches('input[type=file]')) showFiles(e.target);
        });

        function showFiles(input) {
            var holder = input.closest('.field, form');
            var list = holder ? holder.querySelector('.selected-files') : null;
            if (!list) return;
            var names = Array.prototype.map.call(input.files, function (f) { return f.name; });
            list.textContent = names.length ? 'Selected: ' + names.join(', ') : '';
        }

        $$('.dropzone').forEach(function (zone) {
            var input = $('input[type=file]', zone);
            ['dragenter', 'dragover'].forEach(function (ev) {
                zone.addEventListener(ev, function (e) { e.preventDefault(); zone.classList.add('is-over'); });
            });
            ['dragleave', 'drop'].forEach(function (ev) {
                zone.addEventListener(ev, function () { zone.classList.remove('is-over'); });
            });
            zone.addEventListener('drop', function (e) {
                e.preventDefault();
                if (!input || !e.dataTransfer.files.length) return;
                input.files = e.dataTransfer.files;
                showFiles(input);
            });
        });

        $$('textarea[maxlength]').forEach(function (ta) {
            if (ta.hasAttribute('data-no-count')) return;
            var max = ta.getAttribute('maxlength');
            var c = document.createElement('div');
            c.className = 'char-count';
            ta.insertAdjacentElement('afterend', c);
            function upd() { c.textContent = ta.value.length + ' / ' + max; }
            ta.addEventListener('input', upd);
            upd();
        });

        $$('[data-password-toggle]').forEach(function (btn) {
            btn.addEventListener('click', function () {
                var input = btn.parentElement.querySelector('input');
                var show = input.type === 'password';
                input.type = show ? 'text' : 'password';
                btn.setAttribute('aria-label', show ? 'Hide password' : 'Show password');
                btn.innerHTML = '<i data-lucide="' + (show ? 'eye-off' : 'eye') + '"></i>';
                icons();
            });
        });

        // Segmented buttons / language switch: just mark active
        $$('[data-seg]').forEach(function (group) {
            group.addEventListener('click', function (e) {
                var b = e.target.closest('button');
                if (!b) return;
                $$('button', group).forEach(function (o) { o.classList.toggle('active', o === b); o.setAttribute('aria-pressed', o === b); });
                group.dispatchEvent(new CustomEvent('seg-change', { detail: b.getAttribute('data-value') }));
            });
        });
    }

    /* ---------------- Landing slideshow (6 s, arrows) ---------------- */
    function initSlides() {
        var slides = $$('.slide');
        if (slides.length < 2) return;
        var i = 0, timer;
        function show(n) {
            slides[i].classList.remove('active');
            i = (n + slides.length) % slides.length;
            slides[i].classList.add('active');
        }
        function restart() { clearInterval(timer); timer = setInterval(function () { show(i + 1); }, 6000); }
        var prev = $('.slide-arrow.prev'), next = $('.slide-arrow.next');
        if (prev) prev.addEventListener('click', function () { show(i - 1); restart(); });
        if (next) next.addEventListener('click', function () { show(i + 1); restart(); });
        restart();
    }

    /* ---------------- Decision modal (internal / final, reason required) ---------------- */
    function initDecisionModal() {
        var dlg = $('#decisionDialog');
        if (!dlg) return;
        var form = $('[data-decision-form]', dlg);
        var reason = $('[data-reason]', dlg);
        var submit = $('[data-decision-submit]', dlg);
        var icon = $('[data-decision-icon]', dlg);
        var explain = $('[data-decision-explain]', dlg);
        var reasons = $('[data-decision-reasons]', dlg);

        dlg.addEventListener('aqua:open', function (e) {
            var o = e.detail;
            var approve = o.getAttribute('data-fill-decision') === 'approve';
            var level = o.getAttribute('data-fill-level') || 'Decision';
            form.setAttribute('action', o.getAttribute('data-decision-url'));
            reason.value = '';
            submit.disabled = true;
            submit.className = 'btn ' + (approve ? 'btn-approve' : 'btn-reject');
            submit.textContent = (approve ? 'Approve' : 'Reject') + (level.indexOf('Final') === 0 ? ' — final' : ' — internal');
            icon.className = 'icon-tile ' + (approve ? 'tone-success' : 'tone-danger');
            explain.textContent = level.indexOf('Final') === 0
                ? 'This is the final decision. It changes the project status and notifies the company.'
                : 'This is an internal decision. It does not approve the project — the Division Manager makes the final call.';
            var tpl = o.getAttribute('data-reasons') ? document.getElementById(o.getAttribute('data-reasons')) : null;
            reasons.innerHTML = tpl ? tpl.innerHTML : '';
            icons();
        });
        reason.addEventListener('input', function () { submit.disabled = reason.value.trim().length === 0; });
    }

    /* ---------------- Reviewer picker (max 2, search, current assignees) ---------------- */
    function initPickers() {
        $$('[data-picker]').forEach(function (picker) {
            var scope = picker.closest('form') || document;
            var max = parseInt(picker.getAttribute('data-max'), 10) || 2;
            var boxes = $$('input[type=checkbox]', picker);
            var count = $('[data-picker-count]', scope);
            var submit = $('[data-picker-submit]', scope);
            var search = $('[data-picker-search]', scope);

            function update() {
                var n = boxes.filter(function (b) { return b.checked; }).length;
                boxes.forEach(function (b) { b.disabled = !b.checked && n >= max; });
                if (count) count.textContent = n + ' of ' + max + ' selected';
                if (submit) submit.disabled = n === 0;
            }
            boxes.forEach(function (b) { b.addEventListener('change', update); });
            if (search) search.addEventListener('input', function () {
                var t = search.value.trim().toLowerCase();
                $$('[data-picker-item]', picker).forEach(function (it) {
                    it.hidden = t && it.getAttribute('data-name').indexOf(t) < 0;
                });
            });

            // When opened from a row: pre-tick the current reviewers
            var dlg = picker.closest('dialog');
            if (dlg) dlg.addEventListener('aqua:open', function (e) {
                var current = (e.detail.getAttribute('data-current') || '').split(',').filter(Boolean);
                boxes.forEach(function (b) {
                    var isCur = current.indexOf(b.value) >= 0;
                    b.checked = isCur;
                    var item = b.closest('[data-picker-item]');
                    item.classList.toggle('is-current', isCur);
                    var badge = $('[data-current-badge]', item);
                    if (badge) badge.hidden = !isCur;
                });
                if (search) { search.value = ''; $$('[data-picker-item]', picker).forEach(function (it) { it.hidden = false; }); }
                update();
            });
            update();
        });
    }

    /* ---------------- Province -> District -> Sector ---------------- */
    function initLocation() {
        var province = $('[data-province]');
        var district = $('[data-district]');
        var sectorList = $('#sectorOptions');
        if (!province || !district) return;
        var districts = JSON.parse(province.getAttribute('data-districts') || '{}');
        var sectors = JSON.parse(province.getAttribute('data-sectors') || '{}');

        function fillDistricts(keep) {
            var list = districts[province.value] || [];
            var current = keep ? district.getAttribute('data-value') : '';
            district.innerHTML = '<option value="">' + (list.length ? 'Select a district' : 'Select a province first') + '</option>' +
                list.map(function (d) { return '<option' + (d === current ? ' selected' : '') + '>' + escapeHtml(d) + '</option>'; }).join('');
            district.disabled = !list.length;
            fillSectors();
        }
        function fillSectors() {
            if (!sectorList) return;
            sectorList.innerHTML = (sectors[district.value] || []).map(function (s) { return '<option value="' + escapeHtml(s) + '">'; }).join('');
        }
        province.addEventListener('change', function () { fillDistricts(false); });
        district.addEventListener('change', fillSectors);
        fillDistricts(true);
    }

    /* ---------------- Messages: scroll, search, poll every 8 s ---------------- */
    function initChat() {
        var body = $('[data-chat-body]');
        var search = $('[data-thread-search]');
        if (search) search.addEventListener('input', function () {
            var t = search.value.trim().toLowerCase();
            $$('.thread').forEach(function (th) { th.hidden = t && th.textContent.toLowerCase().indexOf(t) < 0; });
        });
        if (!body) return;
        body.scrollTop = body.scrollHeight;

        var composer = $('[data-composer] textarea');
        if (composer) composer.addEventListener('keydown', function (e) {
            if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); if (composer.value.trim()) composer.form.requestSubmit(); }
        });

        var url = body.getAttribute('data-poll-url');
        if (!url) return;
        setInterval(function () {
            var last = body.getAttribute('data-last-id') || '0';
            fetch(url + '&afterId=' + last, { headers: { 'Accept': 'application/json' } })
                .then(function (r) { return r.ok ? r.json() : []; })
                .then(function (list) {
                    if (!list.length) return;
                    list.forEach(function (m) {
                        var div = document.createElement('div');
                        div.className = 'bubble' + (m.mine ? ' mine' : '');
                        div.innerHTML = escapeHtml(m.body) + '<span class="b-time">' + escapeHtml(m.time) + '</span>';
                        body.appendChild(div);
                        body.setAttribute('data-last-id', m.id);
                    });
                    body.scrollTop = body.scrollHeight;
                })
                .catch(function () { });
        }, 8000);
    }

    /* ---------------- Settings forms: "unsaved changes" dot ---------------- */
    function initDirtyForms() {
        $$('form[data-dirty-watch]').forEach(function (form) {
            var bar = $('.save-bar', form);
            var dirty = false;
            form.addEventListener('input', function () { dirty = true; if (bar) bar.classList.add('is-dirty'); });
            form.addEventListener('change', function () { dirty = true; if (bar) bar.classList.add('is-dirty'); });
            form.addEventListener('submit', function () { dirty = false; });
            window.addEventListener('beforeunload', function (e) { if (dirty) { e.preventDefault(); e.returnValue = ''; } });
        });
    }

    /* ---------------- Appearance: colour swatches ---------------- */
    function initSwatches() {
        var color = $('[data-color-input]');
        var hex = $('[data-color-hex]');
        if (!color || !hex) return;
        function set(v) {
            color.value = v; hex.value = v;
            $$('.swatch-btn').forEach(function (b) { b.classList.toggle('active', b.getAttribute('data-color') === v); });
            $$('[data-preview-accent]').forEach(function (el) { el.style.background = v; });
            hex.dispatchEvent(new Event('change', { bubbles: true }));
        }
        $$('.swatch-btn').forEach(function (b) { b.addEventListener('click', function () { set(b.getAttribute('data-color')); }); });
        color.addEventListener('input', function () { set(color.value); });
        hex.addEventListener('input', function () { if (/^#[0-9a-fA-F]{6}$/.test(hex.value)) { color.value = hex.value; $$('[data-preview-accent]').forEach(function (el) { el.style.background = hex.value; }); } });
    }

    /* ---------------- Start ---------------- */
    document.addEventListener('DOMContentLoaded', function () {
        icons();
        initSidebar();
        initUserMenu();
        initSearch();
        initModals();
        initCountUp();
        initTables();
        initCollapsibles();
        initForms();
        initSlides();
        initDecisionModal();
        initPickers();
        initLocation();
        initChat();
        initDirtyForms();
        initSwatches();

        var box = $('#toasts');
        if (box) {
            toast(box.getAttribute('data-success'));
            toast(box.getAttribute('data-error'), true);
        }
    });
})();
