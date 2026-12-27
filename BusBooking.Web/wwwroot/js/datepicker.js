/* =============================================================================
   Bộ chọn ngày (date picker) tự viết — không phụ thuộc thư viện ngoài.
   Dùng cho ô "Ngày đi" ở trang chủ và thanh tìm kiếm.
   Markup do Views/Shared/_DatePicker.cshtml sinh ra:
     .dp > .dp-field (icon + .dp-value + .dp-quick) + input[type=hidden] + .dp-pop
   ============================================================================= */
(function () {
    'use strict';

    var TEN_THU = ['T2', 'T3', 'T4', 'T5', 'T6', 'T7', 'CN'];
    var TEN_THU_DAY = ['Thứ Hai', 'Thứ Ba', 'Thứ Tư', 'Thứ Năm', 'Thứ Sáu', 'Thứ Bảy', 'Chủ nhật'];

    function nhanNgay(d) {
        var thu = TEN_THU_DAY[(d.getDay() + 6) % 7];
        var ng = d.getDate(), th = d.getMonth() + 1;
        return thu + ', ' + (ng < 10 ? '0' + ng : ng) + '/' + (th < 10 ? '0' + th : th) + '/' + d.getFullYear();
    }

    function chuanHoa(d) {
        return new Date(d.getFullYear(), d.getMonth(), d.getDate());
    }

    function dinhDangHienThi(d) {
        return d.getDate() + ' Th' + (d.getMonth() + 1) + ', ' + d.getFullYear();
    }

    function veISO(d) {
        var m = d.getMonth() + 1, ng = d.getDate();
        return d.getFullYear() + '-' + (m < 10 ? '0' + m : m) + '-' + (ng < 10 ? '0' + ng : ng);
    }

    function taoNut(cls, html) {
        var b = document.createElement('button');
        b.type = 'button';
        b.className = cls;
        b.innerHTML = html;
        return b;
    }

    function init(root) {
        var input = root.querySelector('input[type="hidden"]');
        var nut = root.querySelector('.dp-value');
        var pop = root.querySelector('.dp-pop');
        if (!input || !nut || !pop) return;

        var homNay = chuanHoa(new Date());
        var chon = input.value ? chuanHoa(new Date(input.value + 'T00:00:00')) : homNay;
        var thang = new Date(chon.getFullYear(), chon.getMonth(), 1);
        var nutNgay = [];

        function capNhatNut() {
            nut.textContent = dinhDangHienThi(chon);
        }

        function chonNgay(d) {
            chon = chuanHoa(d);
            input.value = veISO(chon);
            thang = new Date(chon.getFullYear(), chon.getMonth(), 1);
            capNhatNut();
            dong();

            // Ô lọc ở trang tìm kiếm thì áp dụng ngay
            if (root.dataset.autosubmit === 'true' && input.form) input.form.submit();
        }

        function dong() {
            pop.hidden = true;
            nut.setAttribute('aria-expanded', 'false');
            if (document.activeElement && pop.contains(document.activeElement)) nut.focus();
        }

        function mo() {
            thang = new Date(chon.getFullYear(), chon.getMonth(), 1);
            veLich();
            pop.hidden = false;
            nut.setAttribute('aria-expanded', 'true');

            /* Đưa focus vào ngày đang chọn để bàn phím dùng được ngay. */
            var dich = null;
            for (var i = 0; i < nutNgay.length; i++) {
                if (nutNgay[i].dataset.ngay === veISO(chon)) { dich = nutNgay[i]; break; }
            }
            if (!dich) {
                for (var j = 0; j < nutNgay.length; j++) {
                    if (!nutNgay[j].disabled) { dich = nutNgay[j]; break; }
                }
            }
            if (dich) dich.focus();
        }

        function veLich() {
            pop.innerHTML = '';
            nutNgay = [];

            // Chọn nhanh (luôn có trong popover để màn hẹp vẫn dùng được)
            var nhanh = document.createElement('div');
            nhanh.className = 'dp-quickpop';
            [[0, 'Hôm nay'], [1, 'Ngày mai']].forEach(function (cap) {
                var b = taoNut('dp-pill', cap[1]);
                b.dataset.offset = String(cap[0]);
                b.addEventListener('click', function (e) {
                    e.stopPropagation();
                    var d = new Date(homNay);
                    d.setDate(d.getDate() + cap[0]);
                    chonNgay(d);
                });
                nhanh.appendChild(b);
            });
            pop.appendChild(nhanh);

            // Điều hướng tháng (phải nằm TRÊN hàng thứ)
            var nav = document.createElement('div');
            nav.className = 'dp-nav';

            var truoc = taoNut('dp-navbtn', '&#8592;');
            truoc.setAttribute('aria-label', 'Tháng trước');
            // Không cho lùi về tháng đã qua
            if (thang.getFullYear() === homNay.getFullYear() && thang.getMonth() === homNay.getMonth()) {
                truoc.disabled = true;
            }
            truoc.addEventListener('click', function () {
                thang = new Date(thang.getFullYear(), thang.getMonth() - 1, 1);
                veLich();
            });

            var tieuDe = document.createElement('b');
            tieuDe.textContent = 'Tháng ' + (thang.getMonth() + 1) + ' ' + thang.getFullYear();

            var sau = taoNut('dp-navbtn', '&#8594;');
            sau.setAttribute('aria-label', 'Tháng sau');
            sau.addEventListener('click', function () {
                thang = new Date(thang.getFullYear(), thang.getMonth() + 1, 1);
                veLich();
            });

            nav.appendChild(truoc);
            nav.appendChild(tieuDe);
            nav.appendChild(sau);
            pop.appendChild(nav);

            // Hàng thứ
            var hangThu = document.createElement('div');
            hangThu.className = 'dp-week';
            TEN_THU.forEach(function (t) {
                var s = document.createElement('span');
                s.textContent = t;
                hangThu.appendChild(s);
            });
            pop.appendChild(hangThu);

            // Lưới ngày
            var luoi = document.createElement('div');
            luoi.className = 'dp-grid';

            var dauTien = new Date(thang.getFullYear(), thang.getMonth(), 1);
            var lech = (dauTien.getDay() + 6) % 7;          // tuần bắt đầu từ thứ 2
            var soNgay = new Date(thang.getFullYear(), thang.getMonth() + 1, 0).getDate();

            for (var i = 0; i < lech; i++) {
                luoi.appendChild(document.createElement('span'));
            }

            for (var ng = 1; ng <= soNgay; ng++) {
                var ngay = new Date(thang.getFullYear(), thang.getMonth(), ng);
                var b = taoNut('dp-day', String(ng));

                /* Nhãn đầy đủ: chỉ "1" thì trình đọc màn hình không biết là ngày
                   nào, tháng nào, còn chọn được hay không. */
                b.dataset.ngay = veISO(ngay);
                var nhan = nhanNgay(ngay);
                if (ngay < homNay) nhan += ', đã qua';
                if (ngay.getTime() === homNay.getTime()) nhan += ', hôm nay';
                if (ngay.getTime() === chon.getTime()) nhan += ', đang chọn';
                b.setAttribute('aria-label', nhan);

                if (ngay.getTime() === homNay.getTime()) {
                    b.classList.add('is-today');
                    b.setAttribute('aria-current', 'date');
                }
                if (ngay.getTime() === chon.getTime()) b.classList.add('is-sel');

                if (ngay < homNay) {
                    b.disabled = true;
                    b.classList.add('is-past');
                } else {
                    b.addEventListener('click', (function (d) {
                        return function () { chonNgay(d); };
                    })(ngay));
                }

                nutNgay.push(b);
                luoi.appendChild(b);
            }

            pop.appendChild(luoi);
        }

        nut.addEventListener('click', function (e) {
            e.stopPropagation();
            if (pop.hidden) mo(); else dong();
        });

        // Nút nhanh: Hôm nay / Ngày mai
        Array.prototype.forEach.call(root.querySelectorAll('.dp-pill'), function (p) {
            p.addEventListener('click', function (e) {
                e.stopPropagation();
                var offset = parseInt(p.dataset.offset || '0', 10);
                var d = new Date(homNay);
                d.setDate(d.getDate() + offset);
                chonNgay(d);
            });
        });

        pop.addEventListener('click', function (e) { e.stopPropagation(); });

        /* Điều hướng lưới ngày bằng bàn phím: mũi tên đi từng ngày / từng tuần,
           Home-End nhảy đầu-cuối tháng. Nút chuyển tháng vẫn Tab tới được. */
        pop.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') { e.preventDefault(); dong(); return; }

            var ds = nutNgay.filter(function (b) { return !b.disabled; });
            var i = ds.indexOf(document.activeElement);
            if (i < 0) return;

            var buoc;
            if (e.key === 'ArrowRight') buoc = 1;
            else if (e.key === 'ArrowLeft') buoc = -1;
            else if (e.key === 'ArrowDown') buoc = 7;
            else if (e.key === 'ArrowUp') buoc = -7;
            else if (e.key === 'Home') { e.preventDefault(); ds[0].focus(); return; }
            else if (e.key === 'End') { e.preventDefault(); ds[ds.length - 1].focus(); return; }
            else return;

            e.preventDefault();
            var j = Math.min(Math.max(i + buoc, 0), ds.length - 1);
            ds[j].focus();
        });

        document.addEventListener('click', function () { if (!pop.hidden) dong(); });
        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape' && !pop.hidden) dong();
        });

        capNhatNut();
    }

    document.addEventListener('DOMContentLoaded', function () {
        Array.prototype.forEach.call(document.querySelectorAll('.dp'), init);
    });
})();
