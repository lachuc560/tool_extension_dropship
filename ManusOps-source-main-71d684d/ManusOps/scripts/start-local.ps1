# Run after the initial .env, npm install and dotnet restore setup.
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$frontendRoot = Join-Path $projectRoot 'frontend'
$logRoot = Join-Path $projectRoot 'logs'
$runId = Get-Date -Format 'yyyyMMdd-HHmmss-fff'

function Test-ApiReady {
    try {
        $health = Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:5080/health' -TimeoutSec 3
        if ($health.StatusCode -ne 200 -or $health.Content.Trim() -ne 'Healthy') { return $false }
        $info = Invoke-RestMethod -Uri 'http://localhost:5080/' -Headers @{ Accept = 'application/json' } -TimeoutSec 3
        return $info.name -eq 'eBay Manager API'
    } catch { return $false }
}

function Test-WebReady {
    try {
        $page = Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:5173/' -TimeoutSec 3
        return $page.StatusCode -eq 200 -and $page.Content.Contains('<title>eBay Manager</title>') -and $page.Content.Contains('/src/main.tsx')
    } catch { return $false }
}

function Test-CsvStudioReady {
    try {
        $health = Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:8790/health' -TimeoutSec 3
        return $health.StatusCode -eq 200
    } catch { return $false }
}

function Test-LocalPort([int] $Port) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $pending = $client.BeginConnect('localhost', $Port, $null, $null)
        if (-not $pending.AsyncWaitHandle.WaitOne(1000)) { return $false }
        $client.EndConnect($pending)
        return $true
    } catch { return $false }
    finally { $client.Dispose() }
}

function Start-LoggedProcess([string] $FilePath, [string[]] $Arguments, [string] $Directory, [string] $Name) {
    $stdout = Join-Path $logRoot "$runId-$Name.log"
    $stderr = Join-Path $logRoot "$runId-$Name-error.log"
    $child = Start-Process -FilePath $FilePath -ArgumentList $Arguments -WorkingDirectory $Directory `
        -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    # Keep the native handle so Windows PowerShell can read ExitCode after exit.
    $null = $child.Handle
    return $child
}

function Wait-Command($Process, [string] $Name, [int] $Seconds) {
    if (-not $Process.WaitForExit($Seconds * 1000)) {
        throw "$Name qua thoi gian cho. Kiem tra tien trinh va log trong: $logRoot"
    }
    $Process.Refresh()
    if ($Process.ExitCode -ne 0) {
        throw "$Name that bai (ma $($Process.ExitCode)). Xem log trong: $logRoot"
    }
}

function Wait-Ready($Process, [scriptblock] $Check, [string] $Name) {
    $deadline = [DateTime]::UtcNow.AddSeconds(120)
    while ([DateTime]::UtcNow -lt $deadline) {
        if (& $Check) { return }
        $Process.Refresh()
        if ($Process.HasExited) { throw "$Name da dung. Xem log trong: $logRoot" }
        Start-Sleep -Seconds 2
    }
    throw "$Name chua san sang sau 120 giay. Xem log trong: $logRoot"
}

try {
    $docker = (Get-Command docker.exe -ErrorAction Stop).Source
    $dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
    $node = (Get-Command node.exe -ErrorAction Stop).Source
    $envPath = Join-Path $projectRoot '.env'
    $vitePath = Join-Path $frontendRoot 'node_modules\vite\bin\vite.js'
    if (-not (Test-Path -LiteralPath $envPath)) { throw "Thieu .env tai: $projectRoot" }
    if (-not (Test-Path -LiteralPath $vitePath)) { throw "Thieu thu vien frontend. Chay npm.cmd ci trong: $frontendRoot" }
    New-Item -ItemType Directory -Path $logRoot -Force | Out-Null

    Write-Host 'Dang khoi dong PostgreSQL va Redis (Docker Desktop can dang chay)...'
    $infra = Start-LoggedProcess $docker @('compose', 'up', '-d', '--wait', '--wait-timeout', '120') $projectRoot 'docker'
    Wait-Command $infra 'Docker Compose' 180

    if (Test-ApiReady) {
        Write-Host 'API da chay va hoat dong tot.'
    } else {
        if (Test-LocalPort 5080) { throw 'Cong 5080 dang duoc su dung nhung API chua Healthy. Kiem tra dich vu dang chay truoc khi thu lai.' }
        Write-Host 'Dang build API...'
        $build = Start-LoggedProcess $dotnet @('build', 'src/EbayManager.Api/EbayManager.Api.csproj', '--no-restore', '--nologo') $projectRoot 'build'
        Wait-Command $build 'Build API' 180
        $dllPath = Join-Path $projectRoot 'src\EbayManager.Api\bin\Debug\net10.0\EbayManager.Api.dll'
        if (-not (Test-Path -LiteralPath $dllPath)) { throw "Khong tim thay API sau khi build: $dllPath" }
        $env:ASPNETCORE_ENVIRONMENT = 'Development'
        $env:DOTNET_ENVIRONMENT = 'Development'
        $env:ASPNETCORE_URLS = 'http://localhost:5080'
        $api = Start-LoggedProcess $dotnet @(('"{0}"' -f $dllPath)) $projectRoot 'api'
        Wait-Ready $api { Test-ApiReady } 'API'
    }

    $csvStudioScript = Join-Path $projectRoot 'tools\csv-studio\scripts\studio-server.mjs'
    if (Test-Path -LiteralPath $csvStudioScript) {
        if (Test-CsvStudioReady) {
            Write-Host 'Tool lay du lieu (CSV Studio) da chay.'
        } else {
            if (Test-LocalPort 8790) { throw 'Cong 8790 dang duoc su dung nhung CSV Studio chua san sang.' }
            Write-Host 'Dang khoi dong Tool lay du lieu (CSV Studio)...'
            $studio = Start-LoggedProcess $node @(('"{0}"' -f $csvStudioScript)) (Join-Path $projectRoot 'tools\csv-studio') 'csv-studio'
            Wait-Ready $studio { Test-CsvStudioReady } 'CSV Studio'
        }
    }

    if (Test-WebReady) {
        Write-Host 'Giao dien da chay.'
    } else {
        if (Test-LocalPort 5173) { throw 'Cong 5173 dang duoc su dung boi dich vu khac hoac frontend chua san sang.' }
        Write-Host 'Dang khoi dong giao dien...'
        $web = Start-LoggedProcess $node @(('"{0}"' -f $vitePath)) $frontendRoot 'frontend'
        Wait-Ready $web { Test-WebReady } 'Frontend'
    }

    Write-Host ''
    Write-Host 'ManusOps da san sang: http://127.0.0.1:5173'
    Write-Host 'Kiem tra API: http://localhost:5080/health'
    Write-Host "Tai khoan dang nhap: xem SEED_ADMIN_EMAIL va SEED_ADMIN_PASSWORD trong $envPath"
    Write-Host "Log: $logRoot"
    Write-Host 'Co the dong cua so nay; ung dung tiep tuc chay nen.'
    exit 0
} catch {
    Write-Host "LOI: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
