# Downloads the public job list from kamuilan.sbb.gov.tr and posts it to the RoTam API.
$ErrorActionPreference = 'Stop'
$home_ = Join-Path $env:LOCALAPPDATA 'RoTam'
$log = Join-Path $home_ 'kamu-ilan.log'
$api = 'https://rotam-api-2zr2.onrender.com/api/v1/ingest/kamu-ilan'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Write-Log([string]$text) {
    $lines = @(if (Test-Path $log) { Get-Content $log -Tail 200 }) + "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $text"
    Set-Content -Path $log -Value $lines -Encoding UTF8
}

for ($try = 1; $try -le 3; $try++) {
    try {
        $secure = Get-Content (Join-Path $home_ 'ingest.key') | ConvertTo-SecureString
        $key = (New-Object Net.NetworkCredential('', $secure)).Password
        $web = New-Object Net.WebClient
        $web.Headers['User-Agent'] = 'RoTamKariyerBot/1.0'
        $page = $web.DownloadData('https://kamuilan.sbb.gov.tr/')
        $web.Headers['X-Ingest-Key'] = $key
        $web.Headers['Content-Type'] = 'text/html; charset=utf-8'
        $answer = [Text.Encoding]::UTF8.GetString($web.UploadData($api, 'POST', $page))
        Write-Log "OK $answer"
        exit 0
    }
    catch {
        Write-Log "ERROR attempt $try : $($_.Exception.Message)"
        if ($try -lt 3) { Start-Sleep -Seconds 60 }
    }
}
exit 1
