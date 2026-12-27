/* BusBooking - tương tác dùng chung */
(function () {
    // Đổ bóng header khi cuộn
    var header = document.querySelector('.site-header');
    if (header) {
        var onScroll = function () {
            header.style.boxShadow = window.scrollY > 8
                ? '0 6px 20px rgba(15,23,42,.07)'
                : 'none';
        };
        window.addEventListener('scroll', onScroll, { passive: true });
        onScroll();
    }

    // Menu mobile: nút hamburger mở/đóng drawer của .main-nav (<= 820px)
    var toggle = document.getElementById('navToggle');
    var nav = document.getElementById('mainNav');
    if (toggle && nav) {
        var datMenu = function (mo) {
            nav.classList.toggle('is-open', mo);
            toggle.setAttribute('aria-expanded', mo ? 'true' : 'false');
            toggle.setAttribute('aria-label', mo ? 'Đóng menu' : 'Mở menu');
        };
        var dangMo = function () { return nav.classList.contains('is-open'); };

        toggle.addEventListener('click', function (e) {
            e.stopPropagation();
            datMenu(!dangMo());
        });

        // Bấm ra ngoài thì đóng
        document.addEventListener('click', function (e) {
            if (!dangMo()) return;
            if (nav.contains(e.target) || toggle.contains(e.target)) return;
            datMenu(false);
        });

        // Escape đóng và trả focus về nút
        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape' && dangMo()) {
                datMenu(false);
                toggle.focus();
            }
        });

        // Quay lại desktop thì dọn trạng thái
        window.addEventListener('resize', function () {
            if (window.innerWidth > 820 && dangMo()) datMenu(false);
        });
    }

    // Định dạng tiền VND
    window.dinhDangTien = function (n) {
        return Number(n).toLocaleString('vi-VN') + ' đ';
    };

    /* Sau khi server trả về form có lỗi, đưa focus về ô sai ĐẦU TIÊN.
       Banner role="alert" đã đọc lỗi rồi, nhưng người dùng bàn phím / screen
       reader vẫn phải nhảy đúng vào ô cần sửa thay vì tự dò cả form.
       Chỉ chạy khi có ít nhất một ô aria-invalid="true" — tức là server vừa
       render lại form lỗi, không phải lần ghé trang bình thường. */
    var oSai = document.querySelector('[aria-invalid="true"]');
    if (oSai && !oSai.disabled && !oSai.readOnly) {
        // Đợi layout xong để scrollIntoView không bị nhảy khi ảnh/font còn đang về
        window.addEventListener('load', function () {
            oSai.focus({ preventScroll: true });
            oSai.scrollIntoView({ block: 'center', behavior: 'auto' });
        });
    }
})();
