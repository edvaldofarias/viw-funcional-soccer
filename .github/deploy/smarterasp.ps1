param([switch]$PrepareOnly)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = $env:RUNNER_TEMP
$msdeploy = "$env:ProgramFiles\IIS\Microsoft Web Deploy V3\msdeploy.exe"
$sites = [ordered]@{ api = $env:API_SITE; admin = $env:ADMIN_SITE; mvc = $env:MVC_SITE }
$paths = @{ api = "$root\api"; admin = "$root\admin\browser"; mvc = "$root\mvc" }

$required = @('VIW_DOMAIN','WEBDEPLOY_HOST','WEBDEPLOY_USER','WEBDEPLOY_PASSWORD','VIW_DATABASE','VIW_MIGRATIONS_DATABASE')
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
foreach ($key in $required) {
    if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($key))) { throw "Configure $key." }
}
if ($env:VIW_VISITS_KEY -and $env:VIW_VISITS_KEY.Length -lt 32) { throw 'VIW_VISITS_KEY exige pelo menos 32 caracteres.' }
if ($env:VIW_MONITORING_API_KEY -and ($env:VIW_MONITORING_API_KEY.Length -lt 32 -or $env:VIW_MONITORING_API_KEY.Length -gt 512)) {
    throw 'VIW_MONITORING_API_KEY exige entre 32 e 512 caracteres.'
}
if ($env:VIW_DOMAIN -cnotmatch '^[a-z0-9-]+(\.[a-z0-9-]+)+$' -or $env:WEBDEPLOY_HOST -notmatch '^[a-z0-9-]+(\.[a-z0-9-]+)+$') {
    throw 'Informe somente os nomes DNS em VIW_DOMAIN e WEBDEPLOY_HOST.'
}
if (($sites.Values | Sort-Object -Unique).Count -ne 3) { throw 'Use três sites IIS distintos.' }
foreach ($site in $sites.Values) {
    if ($site -notmatch '^[a-z0-9_-]+$') { throw 'Nome de site IIS inválido.' }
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
Set-IisEnvironment "$root\api\web.config" $apiSettings
Set-IisEnvironment "$root\mvc\web.config" @{
    ViwApi__BaseUrl = "$api/"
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

function Sync-Site($key, [switch]$Preview) {
    $site = $sites[$key]
    $endpoint = "https://$($env:WEBDEPLOY_HOST):8172/MsDeploy.axd?site=$site"
    $destination = "-dest:contentPath=$site,computerName='$endpoint',userName='$env:WEBDEPLOY_USER',password='$env:WEBDEPLOY_PASSWORD',authType=Basic"
    $options = @('-verb:sync', "-source:contentPath=$($paths[$key])", $destination, '-useChecksum',
        '-enableRule:DoNotDeleteRule', '-skip:objectName=filePath,absolutePath=\.pdb$')
    if ($key -ne 'admin') { $options += '-enableRule:AppOffline' }
    if ($Preview) { $options += '-whatif' }
    & $msdeploy @options
}

foreach ($key in $sites.Keys) { Sync-Site $key -Preview }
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
