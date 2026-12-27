/* =============================================================================
   Carousel ngang dùng chung cho 3 mục ở trang chủ:
   "Tuyến đường phổ biến", "Bến xe khách" và "Nhà xe đồng hành".
   Markup:
     .carousel[data-carousel]
        button.car-btn.car-prev
        .car-track  (phần tử con là các thẻ)
        button.car-btn.car-next
   Cuộn bằng scroll-snap của CSS, JS chỉ lo nút trái/phải + trạng thái disabled.
   ============================================================================= */
(function () {
    'use strict';

    function init(root) {
        var track = root.querySelector('.car-track');
        var prev = root.querySelector('.car-prev');
        var next = root.querySelector('.car-next');
        if (!track || !prev || !next) return;

        // Người bật "giảm chuyển động" thì nhảy thẳng, không cuộn mượt
        var giamChuyenDong = window.matchMedia
            && window.matchMedia('(prefers-reduced-motion: reduce)').matches;

        function capNhat() {
            var max = track.scrollWidth - track.clientWidth;
            var khongCuon = max <= 2;

            prev.disabled = khongCuon || track.scrollLeft <= 2;
            next.disabled = khongCuon || track.scrollLeft >= max - 2;
            root.classList.toggle('car-single', khongCuon);
        }

        function di(huong) {
            track.scrollBy({
                left: huong * track.clientWidth,
                behavior: giamChuyenDong ? 'auto' : 'smooth'
            });
        }

        prev.addEventListener('click', function () { di(-1); });
        next.addEventListener('click', function () { di(1); });
        track.addEventListener('scroll', capNhat, { passive: true });

        // Ảnh tải xong có thể đổi chiều cao -> đo lại
        track.addEventListener('load', capNhat, true);

        var hen = null;
        window.addEventListener('resize', function () {
            clearTimeout(hen);
            hen = setTimeout(capNhat, 150);
        });

        capNhat();
    }

    document.addEventListener('DOMContentLoaded', function () {
        Array.prototype.forEach.call(
            document.querySelectorAll('[data-carousel]'), init);
    });
})();
