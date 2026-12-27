using BusBooking.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BusBooking.Web.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<BenXe> BenXes => Set<BenXe>();
    public DbSet<TuyenXe> TuyenXes => Set<TuyenXe>();
    public DbSet<NhaXe> NhaXes => Set<NhaXe>();
    public DbSet<Xe> Xes => Set<Xe>();
    public DbSet<Ghe> Ghes => Set<Ghe>();
    public DbSet<ChuyenXe> ChuyenXes => Set<ChuyenXe>();
    public DbSet<ChuyenXeGhe> ChuyenXeGhes => Set<ChuyenXeGhe>();
    public DbSet<KhachHang> KhachHangs => Set<KhachHang>();
    public DbSet<DatCho> DatChos => Set<DatCho>();
    public DbSet<Ve> Ves => Set<Ve>();
    public DbSet<ThanhToan> ThanhToans => Set<ThanhToan>();
    public DbSet<CauHinh> CauHinhs => Set<CauHinh>();
    public DbSet<PhieuGiamGia> MaGiamGias => Set<PhieuGiamGia>();
    public DbSet<DiemThuong> DiemThuongs => Set<DiemThuong>();
    public DbSet<DanhGia> DanhGias => Set<DanhGia>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<NhanVien> NhanViens => Set<NhanVien>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        /* Cấu hình TƯỜNG MINH mọi quan hệ.
           Không dựa vào quy ước tên (convention) vì tên cột đang dùng tiền tố Việt
           (MaXe, MaChuyen...) trong khi navigation lại là Xe, Chuyen — EF sẽ tự
           sinh shadow property "XeMaXe", "ChuyenMaChuyen" và câu SQL sẽ sai. */

        // ---- Tuyến ----
        b.Entity<TuyenXe>().HasOne(x => x.BenDi).WithMany()
            .HasForeignKey(x => x.MaBenDi).OnDelete(DeleteBehavior.Restrict);

        b.Entity<TuyenXe>().HasOne(x => x.BenDen).WithMany()
            .HasForeignKey(x => x.MaBenDen).OnDelete(DeleteBehavior.Restrict);

        // ---- Xe ----
        b.Entity<Ghe>().HasOne(x => x.Xe).WithMany(x => x.DsGhe)
            .HasForeignKey(x => x.MaXe).OnDelete(DeleteBehavior.Restrict);

        b.Entity<Xe>().HasOne(x => x.NhaXe).WithMany(n => n.DsXe)
            .HasForeignKey(x => x.MaNhaXe).OnDelete(DeleteBehavior.Restrict);

        // ---- Chuyến ----
        b.Entity<ChuyenXe>().HasOne(x => x.Tuyen).WithMany(t => t.DsChuyen)
            .HasForeignKey(x => x.MaTuyen).OnDelete(DeleteBehavior.Restrict);

        b.Entity<ChuyenXe>().HasOne(x => x.Xe).WithMany()
            .HasForeignKey(x => x.MaXe).OnDelete(DeleteBehavior.Restrict);

        // ---- Tồn kho ghế ----
        b.Entity<ChuyenXeGhe>().HasOne(x => x.Chuyen).WithMany(c => c.DsGhe)
            .HasForeignKey(x => x.MaChuyen).OnDelete(DeleteBehavior.Restrict);

        b.Entity<ChuyenXeGhe>().HasOne(x => x.Ghe).WithMany()
            .HasForeignKey(x => x.MaGhe).OnDelete(DeleteBehavior.Restrict);

        b.Entity<ChuyenXeGhe>().HasIndex(x => new { x.MaChuyen, x.MaGhe }).IsUnique();

        // ---- Đơn hàng ----
        b.Entity<DatCho>().HasOne(x => x.KhachHang).WithMany()
            .HasForeignKey(x => x.MaKhachHang).OnDelete(DeleteBehavior.Restrict);

        b.Entity<DatCho>().HasOne(x => x.Chuyen).WithMany()
            .HasForeignKey(x => x.MaChuyen).OnDelete(DeleteBehavior.Restrict);

        // ---- Vé ----
        b.Entity<Ve>().HasOne(x => x.DatCho).WithMany(d => d.DsVe)
            .HasForeignKey(x => x.MaDatCho).OnDelete(DeleteBehavior.Restrict);

        b.Entity<Ve>().HasOne(x => x.Chuyen).WithMany()
            .HasForeignKey(x => x.MaChuyen).OnDelete(DeleteBehavior.Restrict);

        b.Entity<Ve>().HasOne(x => x.Ghe).WithMany()
            .HasForeignKey(x => x.MaGhe).OnDelete(DeleteBehavior.Restrict);

        // ---- Thanh toán ----
        b.Entity<ThanhToan>().HasOne(x => x.DatCho).WithMany(d => d.DsThanhToan)
            .HasForeignKey(x => x.MaDatCho).OnDelete(DeleteBehavior.Restrict);

        // ---- Mã giảm giá ----
        b.Entity<DatCho>().HasOne(x => x.MaGiamGiaNavigation).WithMany()
            .HasForeignKey(x => x.MaGiamGia).OnDelete(DeleteBehavior.Restrict);

        // ---- Sổ điểm thưởng ----
        b.Entity<DiemThuong>().HasOne<KhachHang>().WithMany()
            .HasForeignKey(x => x.MaKhachHang).OnDelete(DeleteBehavior.Restrict);

        b.Entity<DiemThuong>().HasOne<DatCho>().WithMany()
            .HasForeignKey(x => x.MaDatCho).OnDelete(DeleteBehavior.Restrict);

        b.Entity<DiemThuong>().HasOne(x => x.MaGiamGiaNavigation).WithMany()
            .HasForeignKey(x => x.MaGiamGia).OnDelete(DeleteBehavior.Restrict);

        // ---- Đánh giá chuyến đi ----
        b.Entity<DanhGia>().HasOne(x => x.KhachHang).WithMany()
            .HasForeignKey(x => x.MaKhachHang).OnDelete(DeleteBehavior.Restrict);

        b.Entity<DanhGia>().HasOne(x => x.NhaXe).WithMany()
            .HasForeignKey(x => x.MaNhaXe).OnDelete(DeleteBehavior.Restrict);

        b.Entity<DanhGia>().HasOne(x => x.DatCho).WithMany()
            .HasForeignKey(x => x.MaDatCho).OnDelete(DeleteBehavior.Restrict);

        // MaVeDienTu do DB sinh bằng NEWID(); nếu không khai báo, EF sẽ gửi Guid.Empty
        // cho mọi dòng -> vi phạm UQ_Ve_MaVeDienTu ngay khi đặt từ 2 ghế trở lên.
        b.Entity<Ve>().Property(x => x.MaVeDienTu)
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        /* Các bảng CÓ TRIGGER phải khai báo HasTrigger.
           Nếu không, EF dùng mệnh đề OUTPUT để lấy giá trị IDENTITY/RowVersion và
           SQL Server sẽ từ chối: "The target table of the DML statement cannot have
           any enabled triggers if the statement contains an OUTPUT clause". */
        b.Entity<ChuyenXe>().ToTable(t => t.HasTrigger("TR_ChuyenXe_SinhGhe"));
        b.Entity<Ve>().ToTable(t => t.HasTrigger("TR_Ve_ChanDatTrungGhe"));
        b.Entity<ThanhToan>().ToTable(t => t.HasTrigger("TR_ThanhToan_CapNhatDonHang"));

        // Tiền VND - không bao giờ dùng float/double
        foreach (var p in b.Model.GetEntityTypes()
                     .SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            p.SetColumnType("decimal(18,0)");
        }
    }
}
