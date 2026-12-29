function Publish-Files($client, $key, $sitePath, $marker, [switch]$Full) {
    $last = if ($key -eq 'admin') { 'index.html' } else { 'web.config' }
    $entry = Join-Path $sitePath $last
    if (!(Test-Path -LiteralPath $entry -PathType Leaf)) { throw "Pacote inválido: $key." }

    $manifest = "$marker/sha256-v1.config"
    $exists = $client.FileExists($manifest)
    $previous = @{}
    if ($exists -and !$Full -and !($key -ne 'admin' -and $client.FileExists('/app_offline.htm'))) {
        [byte[]]$bytes = $null
        if (!$client.DownloadBytes([ref]$bytes, $manifest)) { throw "Falha ao ler manifesto: $key." }
        $previous = ConvertFrom-Json -InputObject ([Text.Encoding]::UTF8.GetString($bytes)) -AsHashtable
        if ($previous -isnot [System.Collections.IDictionary]) { throw "Manifesto inválido: $key." }
    }

    $current = @{}
    $files = Get-ChildItem -LiteralPath $sitePath -File -Recurse -Force |
        Where-Object { $_.Extension -ne '.pdb' -and $_.FullName -notmatch '[\\/]\.well-known[\\/]' -and $_.Name -ne 'app_offline.htm' } |
        Sort-Object { $_.FullName -eq $entry }
    $changes = @(foreach ($file in $files) {
        $remote = '/' + [IO.Path]::GetRelativePath($sitePath, $file.FullName).Replace('\','/')
        $current[$remote] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        if ($previous[$remote] -ne $current[$remote]) {
            [pscustomobject]@{ File = $file; Remote = $remote }
        }
    })
    Write-Host "FTPS: $key - $($changes.Count) de $($current.Count) arquivos para enviar."
    if (!$changes.Count -and $previous.Count -eq $current.Count) { return }

    # Uma falha após a primeira escrita deve forçar o reenvio completo, inclusive em rollback.
    $pause = $key -ne 'admin' -and $changes.Count -gt 0
    if ($pause) {
        $message = [IO.File]::ReadAllBytes("$PSScriptRoot\app_offline.htm")
    }
    if ($exists) { $client.DeleteFile($manifest) }
    if ($pause) {
        if ($client.UploadBytes($message, '/app_offline.htm', 'OverwriteInPlace') -ne 'Success') {
            throw "Não foi possível pausar $key."
        }
        Write-Host "IIS: manutenção iniciada em $key."
        Start-Sleep -Seconds 10
    }
    foreach ($change in $changes) {
        if ($client.UploadFile($change.File.FullName, $change.Remote, 'OverwriteInPlace', $true) -ne 'Success' -or
            $client.GetFileSize($change.Remote) -ne $change.File.Length) {
            throw "Transferência incompleta: $key$($change.Remote)."
        }
    }
    if ($pause) {
        $client.DeleteFile('/app_offline.htm')
        Write-Host "IIS: manutenção removida em $key."
    }
    $data = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $current -Compress))
    $temp = "$marker/sha256-pending.config"
    if ($client.UploadBytes($data, $temp, 'OverwriteInPlace') -ne 'Success' -or
        $client.GetFileSize($temp) -ne $data.Length -or !$client.MoveFile($temp, $manifest)) {
        throw "Falha ao gravar manifesto: $key."
    }
}
