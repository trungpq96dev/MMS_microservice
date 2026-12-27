# Tao khoa RSA ky JWT cho Docker. Khong ghi de khoa dang co, vi doi khoa la moi token chet.
$path = Join-Path $PSScriptRoot '..\secrets\jwt-key.pem'
if (Test-Path $path) { Write-Host "Da co $path"; return }
New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null
$openssl = (Get-Command openssl -ErrorAction SilentlyContinue).Source
if (-not $openssl) { $openssl = 'C:\Program Files\Git\usr\bin\openssl.exe' }
& $openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out $path
if ($LASTEXITCODE -ne 0) { throw 'Khong tao duoc khoa.' }
Write-Host "Da tao $path"
