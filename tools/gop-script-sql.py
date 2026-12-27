"""
Gộp toàn bộ script CSDL (01..24) thành một tệp duy nhất để deploy lên hosting.

Vì sao cần: các script gốc đều có `USE BusBooking;` và 01_schema.sql có
`CREATE DATABASE BusBooking`. Trên hosting dùng chung, database được tạo bằng
bảng điều khiển và tên có tiền tố (vd `db_a1b2c3_busbooking`), tài khoản SQL
không có quyền CREATE DATABASE. Script gộp này bỏ hai thứ đó đi để chỉ cần
chọn đúng database rồi chạy.

Cách dùng:
    python tools/gop-script-sql.py
    -> sinh ra 01-database/00_deploy_all.sql (UTF-8 BOM)

Sửa lẻ một file 01..23 rồi chạy lại script này để cập nhật bản gộp.
"""
import io
import os

THU_MUC = os.path.join(os.path.dirname(__file__), "..", "01-database")
THU_MUC = os.path.abspath(THU_MUC)
DAU_RA = os.path.join(THU_MUC, "00_deploy_all.sql")

HEADER = """/* =============================================================================
   BusBooking - TOÀN BỘ SCRIPT CSDL GỘP LẠI ĐỂ DEPLOY
   -----------------------------------------------------------------------------
   Dùng khi đưa lên hosting (SmarterASP.NET, Azure, VPS...):
     1. Tạo database TRƯỚC bằng bảng điều khiển của hosting.
     2. Mở database đó bằng SSMS / công cụ SQL web của hosting.
     3. Chạy DUY NHẤT tệp này. Script chạy trong database đang chọn,
        KHÔNG tạo database và KHÔNG có lệnh USE.

   Thứ tự: 01 lược đồ -> 02 dữ liệu mẫu -> 03..24 các bản vá.

   CHẠY MỘT LẦN trên CSDL trắng. Chạy lại lần hai sẽ báo "There is already an
   object named ..." / "index already exists" / trùng khóa ở phần dữ liệu mẫu —
   KHÔNG làm hỏng dữ liệu nhưng rất ồn. Muốn nạp lại sạch thì tạo CSDL mới rồi
   chạy lại, đừng chạy đè.

   Tệp này được sinh tự động. Đừng sửa trực tiếp - sửa file 01..24 rồi chạy:
       python tools/gop-script-sql.py
   ============================================================================= */
SET NOCOUNT ON;
GO
"""


def doc_va_loc(duong_dan: str) -> str:
    """Đọc một script, bỏ `USE BusBooking` và khối CREATE DATABASE."""
    lines = io.open(duong_dan, encoding="utf-8").read().splitlines()
    giu = []
    i = 0

    while i < len(lines):
        dong = lines[i]

        if dong.strip().startswith("USE BusBooking"):
            i += 1
            continue

        if dong.strip().startswith("IF DB_ID(N'BusBooking') IS NULL"):
            i += 1
            while i < len(lines) and not lines[i].strip().startswith("GO"):
                i += 1
            i += 1  # bỏ luôn dòng GO
            continue

        giu.append(dong)
        i += 1

    return "\n".join(giu).rstrip()


def main() -> None:
    files = sorted(
        f for f in os.listdir(THU_MUC)
        if f[:2].isdigit() and f.endswith(".sql") and f[:2] != "00"
    )

    if not files:
        raise SystemExit("Không tìm thấy script 01..23 trong " + THU_MUC)

    phan = [HEADER]

    for f in files:
        phan.append(f"\n/* ================= {f} ================= */\n")
        phan.append(f"PRINT N'>>> {f}';\nGO\n")
        phan.append(doc_va_loc(os.path.join(THU_MUC, f)))
        phan.append("\nGO\n")

    # utf-8-sig: thêm BOM để SSMS/sqlcmd nhận đúng UTF-8 (tiếng Việt)
    io.open(DAU_RA, "w", encoding="utf-8-sig").write("\n".join(phan))

    print(f"Đã ghi {DAU_RA} ({os.path.getsize(DAU_RA):,} bytes, {len(files)} script)")


if __name__ == "__main__":
    main()
