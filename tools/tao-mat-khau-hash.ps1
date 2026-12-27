<#
.SYNOPSIS
    Sinh chuỗi băm mật khẩu cho BusBooking (tài khoản quản trị trong appsettings.json).

.DESCRIPTION
    Ứng dụng lưu mật khẩu dạng PBKDF2-SHA256:
        "{số vòng lặp}.{salt Base64}.{hash Base64}"
    Không có mật khẩu mặc định trong mã nguồn — phải tự sinh hash rồi dán vào
    appsettings.json (khóa Admin:MatKhauHash).

    Số vòng lặp 600.000 theo khuyến nghị OWASP 2023 cho PBKDF2-SHA256, khớp với
    PasswordHasher.cs của ứng dụng.

.EXAMPLE
    .\tao-mat-khau-hash.ps1
    Nhập mật khẩu khi được hỏi (không hiện lên màn hình).

.EXAMPLE
    .\tao-mat-khau-hash.ps1 -MatKhau "MatKhauMoi@2026"
#>
[CmdletBinding()]
param(
    [string]$MatKhau
)

$SoVongLap = 600000
$KichThuocSalt = 16
$KichThuocKhoa = 32

if ([string]::IsNullOrWhiteSpace($MatKhau)) {
    $secure = Read-Host -AsSecureString "Nhập mật khẩu quản trị"
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        $MatKhau = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

if ($MatKhau.Length -lt 8) {
    Write-Error "Mật khẩu phải từ 8 ký tự trở lên."
    exit 1
}

# Salt ngẫu nhiên 16 byte cho mỗi lần sinh -> cùng mật khẩu vẫn ra hash khác nhau
$salt = New-Object byte[] $KichThuocSalt
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($salt)
}
finally {
    $rng.Dispose()
}

$pbkdf2 = New-Object System.Security.Cryptography.Rfc2898DeriveBytes(
    $MatKhau, $salt, $SoVongLap, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
try {
    $khoa = $pbkdf2.GetBytes($KichThuocKhoa)
}
finally {
    $pbkdf2.Dispose()
}

$hash = "{0}.{1}.{2}" -f $SoVongLap,
                        [Convert]::ToBase64String($salt),
                        [Convert]::ToBase64String($khoa)

Write-Host ""
Write-Host "Dán dòng dưới vào appsettings.json, mục Admin:MatKhauHash:" -ForegroundColor Cyan
Write-Host ""
Write-Host $hash -ForegroundColor Yellow
Write-Host ""
Write-Host "  `"Admin`": {" -ForegroundColor DarkGray
Write-Host "    `"TenDangNhap`": `"admin`"," -ForegroundColor DarkGray
Write-Host "    `"MatKhauHash`": `"$hash`"" -ForegroundColor DarkGray
Write-Host "  }" -ForegroundColor DarkGray
Write-Host ""
