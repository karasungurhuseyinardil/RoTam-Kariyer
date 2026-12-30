<#
Canlı veritabanının yedeğini bu bilgisayara alır. Bağlantı adresi gizli sorulur; ekrana, dosyaya veya komut satırına yazılmaz.
Supabase > Connect > Session pooler adresi kullanılır.
#>
param(
    [string]$Folder = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'RoTam Yedek'),
    [securestring]$ConnectionUri
)
$ErrorActionPreference = 'Stop'
$keepDays = 90

$bin = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\pg_dump.exe' -ErrorAction SilentlyContinue |
    Sort-Object { [int]($_.Directory.Parent.Name -replace '\D') } -Descending | Select-Object -First 1
if (-not $bin) { throw 'pg_dump bulunamadı. PostgreSQL istemci araçlarını kur.' }

if (-not $ConnectionUri) { $ConnectionUri = Read-Host 'Supabase Session pooler adresi (yazdığın görünmez)' -AsSecureString }
$plain = [Net.NetworkCredential]::new('', $ConnectionUri).Password.Trim()
if ($plain -notmatch '^postgres(ql)?://(?<user>[^:/@]+):(?<pass>.+)@(?<host>[^:/@?]+)(:(?<port>\d+))?/(?<db>[^?]+)') {
    throw 'Adres postgresql://KULLANICI:PAROLA@SUNUCU:5432/postgres biçiminde olmalı.'
}
$part = $Matches
$names = 'PGHOST', 'PGPORT', 'PGUSER', 'PGPASSWORD', 'PGDATABASE', 'PGSSLMODE'
$file = Join-Path $Folder ('rotam-{0:yyyyMMdd-HHmmss}.dump' -f (Get-Date))
$partial = $file + '.eksik'
try {
    New-Item -ItemType Directory -Force $Folder | Out-Null
    $env:PGHOST = $part.host
    $env:PGPORT = if ($part.port -and $part.port -ne '6543') { $part.port } else { '5432' }
    $env:PGUSER = [Uri]::UnescapeDataString($part.user)
    $env:PGPASSWORD = [Uri]::UnescapeDataString($part.pass)
    $env:PGDATABASE = $part.db
    $env:PGSSLMODE = if ($part.host -in 'localhost', '127.0.0.1') { 'prefer' } else { 'require' }

    # RoTam tabloları public, hangfire ve jobhub şemalarındadır; Supabase'in kendi şemaları alınmaz.
    Write-Host 'Yedek alınıyor...'
    & $bin.FullName --format=custom --no-owner --no-privileges --schema=public --schema=hangfire --schema=jobhub --file=$partial
    if ($LASTEXITCODE -ne 0) { throw "pg_dump başarısız (kod $LASTEXITCODE)." }

    $list = & (Join-Path $bin.DirectoryName 'pg_restore.exe') --list $partial
    if ($LASTEXITCODE -ne 0) { throw 'Yedek dosyası okunamadı.' }
    $tables = @($list | Select-String ' TABLE DATA ')
    foreach ($needed in 'AspNetUsers', 'Payments', 'Subscriptions') {
        if (-not ($tables -match " $needed ")) { throw "Yedekte $needed tablosu yok." }
    }
    Move-Item $partial $file

    # Yalnızca bu betiğin adlandırdığı eski yedekler silinir.
    Get-ChildItem $Folder -Filter 'rotam-????????-??????.dump' | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$keepDays) } | Remove-Item
    Write-Host ("Yedek tamam: {0} ({1:N1} MB, {2} tablo)" -f $file, ((Get-Item $file).Length / 1MB), $tables.Count)
}
finally {
    $names | ForEach-Object { Remove-Item "Env:$_" -ErrorAction SilentlyContinue }
    if (Test-Path $partial) { Remove-Item $partial }
}
