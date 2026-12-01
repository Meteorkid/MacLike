#requires -Version 5.1
<#
.SYNOPSIS
  构建、测试并发布 MacLike Core。
.DESCRIPTION
  默认发布框架依赖版（目标机需要 .NET 9 Desktop Runtime，体积小）。
  使用 -SelfContained 生成自带运行时版本（体积大，但不依赖目标机运行时）。
.EXAMPLE
  .\build.ps1
  .\build.ps1 -SelfContained
  .\build.ps1 -SigningKey .\release-private.pem -PublicKey .\release-public.pem -SigningKeyId release-2026
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$SelfContained,

    [switch]$NoTest,

    [string]$OutputRoot = (Join-Path $PSScriptRoot 'dist'),

    [string]$SigningKey = '',

    [string]$SigningKeyId = 'maclike-release',

    [string]$PublicKey = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$solution = Join-Path $root 'MacLike.Core.sln'
$appProject = Join-Path $root 'src\MacLike.Core.App\MacLike.Core.App.csproj'
$cliProject = Join-Path $root 'src\MacLike.Core.Cli\MacLike.Core.Cli.csproj'
$testProject = Join-Path $root 'tests\MacLike.Core.Tests\MacLike.Core.Tests.csproj'

function Invoke-DotNet {
    param([Parameter(Mandatory = $true)][string[]]$Command)

    & dotnet @Command
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Command -join ' ') 失败（exit $LASTEXITCODE）"
    }
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw '找不到 dotnet。请安装 .NET SDK 9：https://dotnet.microsoft.com/download'
}

if ($SigningKey -and -not $PublicKey) {
    throw '使用 -SigningKey 时必须同时提供 -PublicKey，签名后要用包外公钥回验。'
}

if ($PublicKey -and -not $SigningKey) {
    throw '使用 -PublicKey 时必须同时提供 -SigningKey；build 默认生成未签名包。'
}

Write-Host "== MacLike Core 构建 ==" -ForegroundColor Cyan
Write-Host "配置：$Configuration　自包含：$([bool]$SelfContained)"
Write-Host "输出：$OutputRoot"
Write-Host "签名：$(if ($SigningKey) { $SigningKeyId } else { '未提供私钥，生成未签名包' })"
Write-Host

Invoke-DotNet -Command @('build', $solution, '-c', $Configuration, '--verbosity', 'minimal')

if (-not $NoTest) {
    Write-Host
    Write-Host '== 单元测试 ==' -ForegroundColor Cyan
    Invoke-DotNet -Command @('test', $testProject, '-c', $Configuration, '--no-build', '--verbosity', 'minimal')
}

Write-Host
Write-Host '== 发布 ==' -ForegroundColor Cyan
if (Test-Path -LiteralPath $OutputRoot) {
    Remove-Item -LiteralPath $OutputRoot -Recurse -Force
}

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

$publishArgs = @('-c', $Configuration, '-o', $OutputRoot, '--no-build', '-v', 'minimal')
if ($SelfContained) {
    $publishArgs += @('--self-contained', 'true', '-r', 'win-x64')
}

Invoke-DotNet -Command (@('publish', $appProject) + $publishArgs)
Invoke-DotNet -Command (@('publish', $cliProject) + $publishArgs)

Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $OutputRoot -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $OutputRoot -Force -ErrorAction SilentlyContinue
Copy-Item -LiteralPath (Join-Path $root 'install.ps1') -Destination $OutputRoot -Force -ErrorAction SilentlyContinue
Copy-Item -LiteralPath (Join-Path $root 'uninstall.ps1') -Destination $OutputRoot -Force -ErrorAction SilentlyContinue

# 把包级 docs 一起发布，避免每次手动补架构/契约文档。
$docsSource = Join-Path (Split-Path -Parent $root) 'docs'
if (Test-Path -LiteralPath $docsSource) {
    Copy-Item -LiteralPath $docsSource -Destination $OutputRoot -Recurse -Force
}

# 让安装后的 Core 自带安装桥，不再依赖原始包目录。
$packageRoot = Split-Path -Parent $root
foreach ($file in @('MacLike.ps1', 'MacLike.cmd', 'manifest.json')) {
    $source = Join-Path $packageRoot $file
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination $OutputRoot -Force
    }
}

$appExe = Join-Path $OutputRoot 'MacLikeCore.exe'
$cliExe = Join-Path $OutputRoot 'maclike-cli.exe'
foreach ($exe in @($appExe, $cliExe)) {
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "发布产物缺失：$exe"
    }
}

Write-Host
Write-Host '== 发布完整性 ==' -ForegroundColor Cyan
& $cliExe release manifest $OutputRoot
if ($LASTEXITCODE -ne 0) {
    throw "生成 release.json 失败（exit $LASTEXITCODE）"
}

if ($SigningKey) {
    & $cliExe release sign $OutputRoot --key $SigningKey --key-id $SigningKeyId
    if ($LASTEXITCODE -ne 0) {
        throw "签名 release.json 失败（exit $LASTEXITCODE）"
    }
}

$verifyArgs = @('release', 'verify', $OutputRoot)
if ($PublicKey) {
    $verifyArgs += @('--pubkey', $PublicKey, '--require-signature')
}

& $cliExe @verifyArgs
if ($LASTEXITCODE -ne 0) {
    throw "release.json 校验失败（exit $LASTEXITCODE）"
}

$size = [math]::Round(((Get-ChildItem -LiteralPath $OutputRoot -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)

Write-Host
Write-Host "完成：$OutputRoot（$size MB）" -ForegroundColor Green
Write-Host "  MacLikeCore.exe  托盘应用"
Write-Host '  maclike-cli.exe  命令行'
Write-Host
Write-Host '运行：.\MacLikeCore.exe　或　.\maclike-cli.exe status'
Write-Host '安装：.\install.ps1'
