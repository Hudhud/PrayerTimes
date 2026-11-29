[CmdletBinding(DefaultParameterSetName = 'Production')]
param(
    [string] $PublishPath = './publish',
    [switch] $CheckOnly,
    [Parameter(Mandatory, ParameterSetName = 'Staging')]
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9.-]*$')]
    [string] $StagingSite,
    [Parameter(Mandatory, ParameterSetName = 'Staging')]
    [uri] $StagingEndpoint
)

$ErrorActionPreference = 'Stop'
$site = 'salahtimes.dk'
$endpointBase = 'https://nt38.unoeuro.com:8172/MsDeploy.axd'
if ($PSCmdlet.ParameterSetName -eq 'Staging') {
    if ($StagingSite -eq $site) {
        throw 'A staging deployment requires a separate site.'
    }
    if (!$StagingEndpoint.IsAbsoluteUri -or $StagingEndpoint.Scheme -ne 'https' -or
        $StagingEndpoint.AbsolutePath -ne '/MsDeploy.axd' -or
        $StagingEndpoint.UserInfo -or $StagingEndpoint.Query -or $StagingEndpoint.Fragment) {
        throw 'Use the staging provider HTTPS MsDeploy.axd endpoint without credentials, query or fragment.'
    }
    $site = $StagingSite
    $endpointBase = $StagingEndpoint.AbsoluteUri
}
$endpoint = "${endpointBase}?site=$site"
$msdeploy = Join-Path ${env:ProgramFiles(x86)} 'IIS/Microsoft Web Deploy V3/msdeploy.exe'

if (-not (Test-Path -LiteralPath $msdeploy -PathType Leaf)) {
    throw 'Web Deploy is missing from the Windows runner.'
}

$response = Invoke-WebRequest -Uri $endpoint -Method Head -SkipHttpErrorCheck -MaximumRedirection 0 -TimeoutSec 20
if ($response.StatusCode -notin 200, 401, 405) {
    throw "The Web Deploy endpoint returned unexpected HTTP status $($response.StatusCode)."
}
Write-Host "Web Deploy endpoint passed TLS validation (HTTP $($response.StatusCode))."

if ($CheckOnly) {
    return
}

if ([string]::IsNullOrEmpty($env:WEB_DEPLOY_PASSWORD)) {
    throw 'WEB_DEPLOY_PASSWORD is required to deploy.'
}

$contentPath = (Resolve-Path -LiteralPath $PublishPath).Path
$connection = "computerName=$endpoint,username=$site,password=$env:WEB_DEPLOY_PASSWORD,AuthType='Basic'"
$syncArguments = @(
    '-verb:sync'
    "-source:contentPath=$contentPath"
    "-dest:contentPath=$site,$connection"
    '-enableRule:DoNotDeleteRule'
)

function Invoke-WebDeploy {
    param([string] $Operation, [string[]] $Arguments)

    Write-Host $Operation
    & $msdeploy @Arguments
    if ($LASTEXITCODE -ne 0) {
        $message = "$Operation failed with Web Deploy exit code $LASTEXITCODE."
        Write-Warning $message
        throw $message
    }
}

function Set-ApplicationPool {
    param([ValidateSet('StopAppPool', 'StartAppPool')][string] $Mode)

    Invoke-WebDeploy $Mode @(
        '-verb:sync'
        '-source:recycleApp'
        "-dest:recycleApp=$site,recycleMode=$Mode,$connection"
    )
}

Invoke-WebDeploy 'Preview package sync' ($syncArguments + '-whatif')
try {
    Set-ApplicationPool 'StopAppPool'
    Invoke-WebDeploy 'Sync package' $syncArguments
}
finally {
    Set-ApplicationPool 'StartAppPool'
}
