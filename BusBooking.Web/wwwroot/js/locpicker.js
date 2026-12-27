/* =============================================================================
   Bộ chọn điểm đi / điểm đến (location picker) — tự viết, không thư viện ngoài.
   Markup do Views/Home/Index.cshtml sinh ra:
     .loc-picker
       .loc-side[data-side=di|den]  (icon + label + .loc-value)
       .loc-swap
       input[type=hidden][name=maBenDi|maBenDen]
       .loc-pop
       #locData (danh sách bến: data-ma / data-ten / data-tinh / data-kv)
   ============================================================================= */
(function () {
    'use strict';

    var PIN = '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" ' +
        'stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' +
        '<path d="M12 21.7C17.3 17 20 13 20 10a8 8 0 1 0-16 0c0 3 2.7 7 8 11.7z"/>' +
        '<circle cx="12" cy="10" r="2.6"/></svg>';

    function init() {
        var root = document.getElementById('locPicker');
        var pop = document.getElementById('locPop');
        var data = document.getElementById('locData');
        if (!root || !pop || !data) return;

        var sides = {
            di: {
                el: root.querySelector('[data-side="di"]'),
                text: document.getElementById('locDiText'),
                input: document.getElementById('maBenDi'),
                placeholder: 'Chọn điểm đi'
            },
            den: {
                el: root.querySelector('[data-side="den"]'),
                text: document.getElementById('locDenText'),
                input: document.getElementById('maBenDen'),
                placeholder: 'Chọn điểm đến'
            }
        };

        // ---- Dữ liệu bến ----
        var items = Array.prototype.map.call(data.children, function (s) {
            return {
                ma: s.dataset.ma,
                ten: s.dataset.ten,
                tinh: s.dataset.tinh
            };
        });

        var dangMo = null;

        function tim(ma) {
            for (var i = 0; i < items.length; i++) {
                if (items[i].ma === ma) return items[i];
            }
            return null;
        }

        // ---- Hiển thị ----
        function veText(side) {
            var s = sides[side];
            var it = tim(s.input.value);
            s.text.textContent = it ? it.ten : s.placeholder;
            s.el.classList.toggle('has-value', !!it);
        }

        function datGiaTri(side, ma) {
            sides[side].input.value = ma || '';
            veText(side);
        }

        function danhDau(side) {
            Object.keys(sides).forEach(function (k) {
                sides[k].el.classList.toggle('is-active', k === side);
            });
        }

        // ---- Vẽ danh sách ----
        /* Mỗi dòng là role="option" (KHÔNG phải <button>): popup khai báo
           role="listbox" nên con của nó phải là option, nếu không trình đọc màn
           hình đọc "listbox" rồi một loạt nút không tên. Điều hướng bằng phím
           mũi tên, chọn bằng Enter/Space, đóng bằng Escape và trả focus về ô. */
        var demOption = 0;

        function dsOption() {
            return Array.prototype.slice.call(pop.querySelectorAll('[role="option"]'));
        }

        function veDanhSach() {
            pop.innerHTML = '';

            var head = document.createElement('div');
            head.className = 'loc-pop-head';
            head.id = 'locPopHead';
            head.textContent = 'Địa điểm phổ biến';
            pop.appendChild(head);

            var ds = items;

            ds.forEach(function (it) {
                var row = document.createElement('div');
                row.id = 'loc-opt-' + (++demOption);
                row.className = 'loc-row';
                row.setAttribute('role', 'option');
                row.tabIndex = -1;
                row.dataset.ma = it.ma;

                var dangChon = it.ma === sides[dangMo].input.value;
                row.setAttribute('aria-selected', dangChon ? 'true' : 'false');
                if (dangChon) row.classList.add('is-sel');

                row.innerHTML = '<span class="loc-row-ico">' + PIN + '</span>' +
                    '<span class="loc-row-ten">' + it.ten + '</span>' +
                    '<span class="loc-row-tinh">' + it.tinh + '</span>';

                row.addEventListener('click', function (e) {
                    e.stopPropagation();
                    chon(dangMo, it.ma);
                });
                pop.appendChild(row);
            });

            pop.setAttribute('aria-labelledby', 'locPopHead');
        }

        function focusOption(i) {
            var ds = dsOption();
            if (!ds.length) return;
            if (i < 0) i = ds.length - 1;
            if (i >= ds.length) i = 0;
            ds[i].focus();
        }

        // ---- Chọn một bến ----
        function chon(side, ma) {
            var other = side === 'di' ? 'den' : 'di';

            // Trùng với đầu còn lại -> hoán đổi, tránh chọn trùng
            if (sides[other].input.value === ma && ma) {
                var cu = sides[side].input.value;
                datGiaTri(other, cu);
            }

            datGiaTri(side, ma);
            dong(true);
        }

        // ---- Mở / đóng ----
        // Đặt popup ngay dưới chân khung vừa bấm, không vượt khỏi màn hình
        function datViTri(side) {
            var rootRect = root.getBoundingClientRect();
            var boxRect = sides[side].el.getBoundingClientRect();
            var left = boxRect.left - rootRect.left;
            var rong = pop.offsetWidth;
            var gioiHan = document.documentElement.clientWidth - 16 - rootRect.left - rong;

            if (left > gioiHan) left = gioiHan;
            if (left < 0) left = 0;
            pop.style.left = Math.round(left) + 'px';
        }

        function mo(side) {
            dangMo = side;
            danhDau(side);
            veDanhSach();
            pop.hidden = false;
            datViTri(side);
            sides[side].el.setAttribute('aria-expanded', 'true');
            pop.scrollTop = 0;

            /* Đưa focus vào option đang chọn (hoặc option đầu) để bàn phím dùng
               được ngay sau khi mở, không phải Tab thêm lần nữa. */
            var dangChon = pop.querySelector('[role="option"][aria-selected="true"]');
            var ds = dsOption();
            if (dangChon) dangChon.focus();
            else if (ds.length) ds[0].focus();
        }

        /* traFocus: đóng xong trả focus về ô vừa mở (dùng khi chọn / Escape).
           Bỏ trống khi đóng do bấm ra ngoài — lúc đó focus đã ở chỗ khác. */
        function dong(traFocus) {
            var ve = traFocus && dangMo ? sides[dangMo].el : null;
            pop.hidden = true;
            dangMo = null;
            danhDau(null);
            Object.keys(sides).forEach(function (k) {
                sides[k].el.setAttribute('aria-expanded', 'false');
            });
            if (ve) ve.focus();
        }

        // ---- Bàn phím trong danh sách ----
        pop.addEventListener('keydown', function (e) {
            var ds = dsOption();
            var i = ds.indexOf(document.activeElement);

            switch (e.key) {
                case 'ArrowDown': e.preventDefault(); focusOption(i + 1); break;
                case 'ArrowUp': e.preventDefault(); focusOption(i - 1); break;
                case 'Home': e.preventDefault(); focusOption(0); break;
                case 'End': e.preventDefault(); focusOption(ds.length - 1); break;
                case 'Enter':
                case ' ':
                    if (i >= 0) { e.preventDefault(); ds[i].click(); }
                    break;
                case 'Escape': e.preventDefault(); dong(true); break;
                case 'Tab': dong(false); break;
            }
        });

        window.addEventListener('resize', function () {
            if (dangMo) datViTri(dangMo);
        });

        Object.keys(sides).forEach(function (k) {
            var s = sides[k];
            s.el.addEventListener('click', function (e) {
                e.stopPropagation();
                if (dangMo === k) { dong(); return; }
                mo(k);
            });
            s.el.addEventListener('keydown', function (e) {
                if (e.key === 'Enter' || e.key === ' ') {
                    e.preventDefault();
                    if (dangMo === k) dong(true); else mo(k);
                } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                    // Mở luôn khi bấm mũi tên xuống, như combobox chuẩn
                    e.preventDefault();
                    mo(k);
                }
            });
        });

        // Đổi chiều
        var swap = document.getElementById('locSwap');
        if (swap) {
            swap.addEventListener('click', function (e) {
                e.stopPropagation();
                var a = sides.di.input.value;
                datGiaTri('di', sides.den.input.value);
                datGiaTri('den', a);
            });
        }

        // Đóng khi bấm ra ngoài
        pop.addEventListener('click', function (e) { e.stopPropagation(); });
        document.addEventListener('click', function () { if (dangMo) dong(); });
        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape' && dangMo) dong(true);
        });

        // ---- Kiểm tra trước khi gửi form ----
        var form = root.closest('form');
        if (form) {
            form.addEventListener('submit', function (e) {
                var thieu = !sides.di.input.value ? 'di'
                    : !sides.den.input.value ? 'den' : null;
                if (!thieu) return;

                e.preventDefault();
                Object.keys(sides).forEach(function (k) {
                    sides[k].el.classList.toggle('is-invalid', k === thieu);
                });
                mo(thieu);
            });
        }

        // Bỏ viền lỗi khi đã chọn
        Object.keys(sides).forEach(function (k) {
            sides[k].el.addEventListener('click', function () {
                sides[k].el.classList.remove('is-invalid');
            });
        });

        veText('di');
        veText('den');
    }

    document.addEventListener('DOMContentLoaded', init);
})();
