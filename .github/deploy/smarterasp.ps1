param([switch]$PrepareOnly)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = $env:RUNNER_TEMP
$paths = [ordered]@{ api = "$root\api"; admin = "$root\admin\browser"; mvc = "$root\mvc" }

$required = @('VIW_DOMAIN','FTPS_HOST','VIW_DATABASE','VIW_MIGRATIONS_DATABASE')
foreach ($key in $paths.Keys) {
    $prefix = 'FTPS_' + $key.ToUpperInvariant()
    $required += "${prefix}_USER","${prefix}_PASSWORD"
}
if ($env:ADMIN_BOOTSTRAP_ENABLED -and $env:ADMIN_BOOTSTRAP_ENABLED -notin 'true','false') {
    throw 'ADMIN_BOOTSTRAP_ENABLED deve ser true ou false.'
}
$bootstrap = $env:ADMIN_BOOTSTRAP_ENABLED -eq 'true'
if ($bootstrap) { $required += 'ADMIN_BOOTSTRAP_EMAIL','ADMIN_BOOTSTRAP_PASSWORD' }
if ($env:MEDIA_DRIVER -and $env:MEDIA_DRIVER -cnotin 'Local','R2') { throw 'Media__Driver deve ser Local ou R2.' }
if ($env:MEDIA_DRIVER -ceq 'R2') {
    $required += 'MEDIA_BUCKET','MEDIA_R2_ENDPOINT','MEDIA_ACCESS_KEY_ID','MEDIA_SECRET_ACCESS_KEY'
}
if ($env:VIW_GOOGLE_CLIENT_ID -or $env:VIW_GOOGLE_CLIENT_SECRET) {
    $required += 'VIW_GOOGLE_CLIENT_ID','VIW_GOOGLE_CLIENT_SECRET','VIW_VISITS_KEY'
}
if ($env:UPSTASH_REDIS_REST_URL -or $env:UPSTASH_REDIS_REST_TOKEN) {
    $required += 'UPSTASH_REDIS_REST_URL','UPSTASH_REDIS_REST_TOKEN'
    if ($env:UPSTASH_REDIS_REST_URL -notmatch '^https://[a-z0-9-]+\.upstash\.io/?$') {
        throw 'UPSTASH_REDIS_REST_URL deve ser a origem HTTPS do banco Upstash.'
    }
}
$grafana = $env:GRAFANA_OTLP_ENDPOINT -or $env:GRAFANA_OTLP_INSTANCE_ID -or $env:GRAFANA_OTLP_TOKEN
if ($grafana) {
    $required += 'GRAFANA_OTLP_ENDPOINT','GRAFANA_OTLP_INSTANCE_ID','GRAFANA_OTLP_TOKEN'
    if ($env:GRAFANA_OTLP_ENDPOINT -notmatch '^https://otlp-gateway-[a-z0-9-]+\.grafana\.net/otlp/?$') {
        throw 'GRAFANA_OTLP_ENDPOINT deve ser https://otlp-gateway-REGIAO.grafana.net/otlp.'
    }
    if ($env:GRAFANA_OTLP_INSTANCE_ID -notmatch '^\d+$') { throw 'GRAFANA_OTLP_INSTANCE_ID deve ser numérico.' }
}
foreach ($key in $required) {
    if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($key))) { throw "Configure $key." }
}
if ($env:VIW_REDIS) {
    $endpoint = $env:VIW_REDIS.Split(',')[0]
    if ($endpoint -notmatch '^[a-z0-9-]+\.upstash\.io:\d+$' -or
        $env:VIW_REDIS -notmatch ',ssl=true(,|$)' -or $env:VIW_REDIS -notmatch ',password=[^,]+') {
        throw 'Confira VIW_REDIS: use host:porta,user=default,password=SENHA,ssl=True.'
    }
    if ($env:UPSTASH_REDIS_REST_URL -and $endpoint.Split(':')[0] -ne ([uri]$env:UPSTASH_REDIS_REST_URL).Host) {
        throw 'TCP e REST devem apontar para o mesmo banco Upstash.'
    }
}
if ($env:VIW_VISITS_KEY -and $env:VIW_VISITS_KEY.Length -lt 32) { throw 'VIW_VISITS_KEY exige pelo menos 32 caracteres.' }
if ($env:VIW_MONITORING_API_KEY -and ($env:VIW_MONITORING_API_KEY.Length -lt 32 -or $env:VIW_MONITORING_API_KEY.Length -gt 512)) {
    throw 'VIW_MONITORING_API_KEY exige entre 32 e 512 caracteres.'
}
if ($env:VIW_DOMAIN -cnotmatch '^[a-z0-9-]+(\.[a-z0-9-]+)+$' -or $env:FTPS_HOST -notmatch '^[a-z0-9-]+(\.[a-z0-9-]+)+$') {
    throw 'Informe somente os nomes DNS em VIW_DOMAIN e FTPS_HOST.'
}
if (($env:FTPS_API_USER,$env:FTPS_ADMIN_USER,$env:FTPS_MVC_USER | Sort-Object -Unique).Count -ne 3) {
    throw 'Use uma conta FTPS restrita e distinta por aplicação.'
}
$public = "https://$env:VIW_DOMAIN"
$api = "https://api.$env:VIW_DOMAIN"
$admin = "https://admin.$env:VIW_DOMAIN"

function Set-IisEnvironment($path, $settings) {
    [xml]$xml = Get-Content -LiteralPath $path -Raw
    $hostNode = $xml.SelectSingleNode('//aspNetCore')
    $variables = $hostNode.AppendChild($xml.CreateElement('environmentVariables'))
    foreach ($key in $settings.Keys) {
        if ([string]::IsNullOrWhiteSpace($settings[$key])) { continue }
        $item = $variables.AppendChild($xml.CreateElement('environmentVariable'))
        $item.SetAttribute('name', $key)
        $item.SetAttribute('value', $settings[$key])
    }
    $xml.Save($path)
}

$apiSettings = @{
    ConnectionStrings__ViwDatabase = $env:VIW_DATABASE
    Admin__Origin = $admin
    Site__PublicBaseUrl = "$public/"
    Visits__Key = $env:VIW_VISITS_KEY
    Monitoring__ApiKey = $env:VIW_MONITORING_API_KEY
    Media__Driver = $env:MEDIA_DRIVER
}
if ($env:MEDIA_DRIVER -ceq 'R2') {
    $apiSettings.Media__Bucket = $env:MEDIA_BUCKET
    $apiSettings.Media__R2Endpoint = $env:MEDIA_R2_ENDPOINT
    $apiSettings.Media__AccessKeyId = $env:MEDIA_ACCESS_KEY_ID
    $apiSettings.Media__SecretAccessKey = $env:MEDIA_SECRET_ACCESS_KEY
}
if ($grafana) {
    $credentials = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("$($env:GRAFANA_OTLP_INSTANCE_ID):$($env:GRAFANA_OTLP_TOKEN)"))
    Write-Output "::add-mask::$credentials"
    $apiSettings.OTEL_EXPORTER_OTLP_ENDPOINT = $env:GRAFANA_OTLP_ENDPOINT.TrimEnd('/')
    $apiSettings.OTEL_EXPORTER_OTLP_PROTOCOL = 'http/protobuf'
    $apiSettings.OTEL_EXPORTER_OTLP_HEADERS = "Authorization=Basic $credentials"
}
Set-IisEnvironment "$root\api\web.config" $apiSettings
Set-IisEnvironment "$root\mvc\web.config" @{
    ViwApi__BaseUrl = "$api/"
    ConnectionStrings__Redis = $env:VIW_REDIS
    UPSTASH_REDIS_REST_URL = $env:UPSTASH_REDIS_REST_URL
    UPSTASH_REDIS_REST_TOKEN = $env:UPSTASH_REDIS_REST_TOKEN
    Site__PublicBaseUrl = "$public/"
    Visits__Key = $env:VIW_VISITS_KEY
    Media__Driver = $env:MEDIA_DRIVER
    Google__ClientId = $env:VIW_GOOGLE_CLIENT_ID
    Google__ClientSecret = $env:VIW_GOOGLE_CLIENT_SECRET
    Instagram__AccessToken = $env:VIW_INSTAGRAM_ACCESS_TOKEN
}
$index = "$root\admin\browser\index.html"
$html = (Get-Content $index -Raw) -replace '<meta name="viw-api" content(="")?>', "<meta name=`"viw-api`" content=`"$api`">"
if (!$html.Contains('<base href="/">') -or !$html.Contains("content=`"$api`"")) { throw 'Build do Admin inválido.' }
Set-Content $index $html -Encoding utf8
Copy-Item "$PSScriptRoot\admin.web.config" "$root\admin\browser\web.config"
if ($PrepareOnly) { return }

Add-Type -Path "$root\tools\FluentFTP\lib\net8.0\FluentFTP.dll"

function Sync-Site($key, [switch]$Preflight) {
    $prefix = 'FTPS_' + $key.ToUpperInvariant()
    $client = [FluentFTP.FtpClient]::new($env:FTPS_HOST,
        [Environment]::GetEnvironmentVariable("${prefix}_USER"),
        [Environment]::GetEnvironmentVariable("${prefix}_PASSWORD"), 21)
    $client.Config.EncryptionMode = 'Explicit'
    $client.Config.DataConnectionEncryption = $true
    $client.Config.DataConnectionType = 'AutoPassive'
    $client.Config.ValidateAnyCertificate = $false
    try {
        Write-Host "FTPS: $key (pré-validação: $Preflight)"
        $client.Connect()
        $marker = "/viw-target-$key"
        if (!$client.IsEncrypted -or !$client.DirectoryExists($marker)) {
            throw "Destino FTPS inválido para $key. Confira a raiz da conta e a pasta $marker."
        }
        if ($Preflight) {
            $probe = "$marker/$([guid]::NewGuid()).txt"
            if ($client.UploadBytes([byte[]](1,2,3), $probe, 'NoCheck') -ne 'Success') {
                throw "Falha na escrita FTPS de $key."
            }
            try {
                if ($client.GetFileSize($probe) -ne 3) { throw "Falha na verificação FTPS de $key." }
            } finally {
                $client.DeleteFile($probe)
            }
            return
        }

        $sitePath = $paths[$key]
        $last = if ($key -eq 'admin') { 'index.html' } else { 'web.config' }
        $files = Get-ChildItem -LiteralPath $sitePath -File -Recurse -Force |
            Where-Object { $_.Extension -ne '.pdb' -and $_.FullName -notmatch '[\\/]\.well-known[\\/]' -and $_.Name -ne 'app_offline.htm' } |
            Sort-Object { $_.FullName -eq (Join-Path $sitePath $last) }
        if (!(Test-Path -LiteralPath (Join-Path $sitePath $last) -PathType Leaf)) { throw "Pacote inválido: $key." }
        if ($key -ne 'admin') {
            $message = [Text.Encoding]::UTF8.GetBytes('Atualização em andamento.')
            if ($client.UploadBytes($message, '/app_offline.htm', 'OverwriteInPlace') -ne 'Success') {
                throw "Não foi possível pausar $key."
            }
            Start-Sleep -Seconds 10
        }
        foreach ($file in $files) {
            $remote = '/' + [IO.Path]::GetRelativePath($sitePath, $file.FullName).Replace('\','/')
            if ($client.UploadFile($file.FullName, $remote, 'OverwriteInPlace', $true) -ne 'Success' -or
                $client.GetFileSize($remote) -ne $file.Length) {
                throw "Transferência incompleta: $key$remote."
            }
        }
        # Não iniciar uma aplicação .NET parcialmente atualizada.
        if ($key -ne 'admin') { $client.DeleteFile('/app_offline.htm') }
    } finally {
        $client.Dispose()
    }
}

foreach ($key in $paths.Keys) { Sync-Site $key -Preflight }
Push-Location "$PSScriptRoot\..\..\backend"
try {
    $env:ConnectionStrings__ViwDatabase = $env:VIW_MIGRATIONS_DATABASE
    dotnet ef database update --project src\Viw.Infrastructure --context ViwDbContext --configuration Release --no-build
    dotnet ef database update --project src\Viw.WebApi --context AdminIdentityDbContext --configuration Release --no-build
    if ($bootstrap) {
        $env:ConnectionStrings__ViwDatabase = $env:VIW_DATABASE
        $env:Admin__BootstrapEmail = $env:ADMIN_BOOTSTRAP_EMAIL
        $env:Admin__BootstrapPassword = $env:ADMIN_BOOTSTRAP_PASSWORD
        dotnet "$root\api\Viw.WebApi.dll" --bootstrap-admin --skip-existing
    }
} finally {
    $env:ConnectionStrings__ViwDatabase = $null
    $env:Admin__BootstrapEmail = $null
    $env:Admin__BootstrapPassword = $null
    Pop-Location
}

Sync-Site api
Invoke-WebRequest "$api/health/ready" -MaximumRetryCount 3 -RetryIntervalSec 5 | Out-Null
$csrf = Invoke-WebRequest "$api/api/admin/session/csrf" -Headers @{ Origin = $admin }
if ($csrf.Headers['Access-Control-Allow-Origin'] -notcontains $admin -or
    $csrf.Headers['Access-Control-Allow-Credentials'] -notcontains 'true' -or
    !($csrf.Content | ConvertFrom-Json).token) { throw 'Falha na validação CORS/CSRF.' }
Sync-Site admin
if (!(Invoke-WebRequest "$admin/players").Content.Contains("content=`"$api`"")) { throw 'Admin não aponta para a API.' }
Sync-Site mvc
Invoke-WebRequest "$public/health/live" -MaximumRetryCount 3 -RetryIntervalSec 5 | Out-Null
