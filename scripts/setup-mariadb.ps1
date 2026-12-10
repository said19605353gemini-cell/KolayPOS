param(
    [string]$TargetDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "MariaDB")
)

$ErrorActionPreference = 'Stop'
$url = "https://archive.mariadb.org/mariadb-11.8.10/winx64-packages/mariadb-11.8.10-winx64.zip"
$expectedSha256 = "05d04b46763ea3dc9111bfc82dc061e0a158c682a73d31ba34b13f2653c88d17"

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("kolaypos_mdb_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
$zipPath = Join-Path $tempRoot "mariadb-11.8.10-winx64.zip"
$extractPath = Join-Path $tempRoot "extract"

try {
    New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null
    Write-Host "MariaDB 11.8.10 Portable indiriliyor..."
    curl.exe -L -sS -o $zipPath $url
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $zipPath)) {
        throw "MariaDB ZIP indirilemedi."
    }

    $actualHash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $expectedSha256) {
        throw "SHA-256 dogrulamasi basarisiz: $actualHash"
    }

    Write-Host "Arsiv cikariliyor..."
    Expand-Archive -Path $zipPath -DestinationPath $extractPath -Force
    $src = Join-Path $extractPath "mariadb-11.8.10-winx64"

    if (Test-Path $TargetDir) {
        Remove-Item $TargetDir -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path "$TargetDir\bin", "$TargetDir\share", "$TargetDir\lib\plugin" | Out-Null

    Copy-Item "$src\bin\mariadbd.exe", "$src\bin\mysqld.exe", "$src\bin\mariadb-install-db.exe", "$src\bin\mariadb-admin.exe", "$src\bin\mariadb.exe", "$src\bin\mariadb-dump.exe", "$src\bin\mariadb-check.exe", "$src\bin\*.dll" "$TargetDir\bin\"
    Copy-Item "$src\share\english", "$src\share\charsets" "$TargetDir\share\" -Recurse
    Copy-Item "$src\share\*.sql" "$TargetDir\share\"
    Copy-Item "$src\lib\libmariadb.dll" "$TargetDir\lib\"
    Copy-Item "$src\lib\plugin\*.dll" "$TargetDir\lib\plugin\"
    Remove-Item "$TargetDir\lib\plugin\ha_rocksdb.dll", "$TargetDir\lib\plugin\ha_connect.dll", "$TargetDir\lib\plugin\ha_spider.dll", "$TargetDir\lib\plugin\ha_sphinx.dll", "$TargetDir\lib\plugin\ha_federated*.dll" -ErrorAction SilentlyContinue
    Copy-Item "$src\COPYING", "$src\THIRDPARTY" "$TargetDir\" -ErrorAction SilentlyContinue

    Write-Host "MariaDB Portable hazir: $TargetDir"
}
finally {
    if (Test-Path $tempRoot) {
        Remove-Item $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
