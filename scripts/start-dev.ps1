# Chay ca he thong tren may dev: can SQL Server Express (.\SQLEXPRESS) va Redis, khong can Docker.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
dotnet build "$root\MMS.Microservices.slnx" -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build loi.' }
$env:ASPNETCORE_ENVIRONMENT = 'Development'
foreach ($p in 'Services\Identity\MMS.Identity.Api', 'Services\MasterData\MMS.MasterData.Api',
    'Services\Requisition\MMS.Requisition.Api', 'Services\Warehouse\MMS.Warehouse.Api',
    'Services\Procurement\MMS.Procurement.Api', 'Gateway\MMS.Gateway') {
    Start-Process dotnet -ArgumentList 'run', '--no-build', '--no-launch-profile' -WorkingDirectory "$root\src\$p"
}
$web = "$root\frontend\mms-web"
if (-not (Test-Path "$web\node_modules")) { npm --prefix $web ci }
Start-Process cmd -ArgumentList '/k', 'npm start' -WorkingDirectory $web
Write-Host 'Web: http://localhost:4200   Gateway: http://localhost:5100'
