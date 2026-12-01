#requires -Version 5.1
<#
.SYNOPSIS
  安装 MacLike Core 到当前用户目录（无需管理员）。
.DESCRIPTION
  复制 dist\ 到 %LOCALAPPDATA%\MacLike\Core，创建开始菜单快捷方式。
  主题、日志、快照、组件下载都在 %LOCALAPPDATA%\MacLike 下，卸载时可选保留或清除。
.EXAMPLE
  .\install.ps1
#>
[CmdletBinding()]
param(
    [string]$Source = '',
    [switch]$NoShortcut
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Source)) {
    $candidate = Join-Path $PSScriptRoot 'dist'
    $Source = if (Test-Path -LiteralPath (Join-Path $candidate 'MacLikeCore.exe')) { $candidate } else { $PSScriptRoot }
}

$exeName = 'MacLikeCore.exe'
$sourceExe = Join-Path $Source $exeName
if (-not (Test-Path -LiteralPath $sourceExe)) {
    throw "找不到 $sourceExe。请先在 Core 目录运行 .\build.ps1。"
}

$target = Join-Path $env:LOCALAPPDATA 'MacLike\Core'
Write-Host "安装到：$target"

Get-Process MacLikeCore -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

if (Test-Path -LiteralPath $target) {
    Remove-Item -LiteralPath $target -Recurse -Force
}

New-Item -ItemType Directory -Path $target -Force | Out-Null
Copy-Item -Path (Join-Path $Source '*') -Destination $target -Recurse -Force

if (-not $NoShortcut) {
    $programs = [Environment]::GetFolderPath('Programs')
    $lnk = Join-Path $programs 'MacLike Core.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($lnk)
    $shortcut.TargetPath = Join-Path $target $exeName
    $shortcut.WorkingDirectory = $target
    $shortcut.IconLocation = (Join-Path $target $exeName) + ',0'
    $shortcut.Description = 'MacLike Core · Windows 的 macOS 化整合层'
    $shortcut.Save()
    Write-Host "开始菜单：$lnk"
}

Write-Host
Write-Host '安装完成。' -ForegroundColor Green
Write-Host "启动：$target\$exeName"
Write-Host ("命令行：" + (Join-Path $target 'maclike-cli.exe') + ' status')
Write-Host '卸载：.\uninstall.ps1（加 -PurgeData 可同时删除主题/日志/快照）'
