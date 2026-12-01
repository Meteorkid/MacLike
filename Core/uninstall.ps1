#requires -Version 5.1
<#
.SYNOPSIS
  卸载 MacLike Core。
.DESCRIPTION
  默认保留 %LOCALAPPDATA%\MacLike 下的主题、日志、快照和已下载组件；
  使用 -PurgeData 才会一并删除。
.EXAMPLE
  .\uninstall.ps1
  .\uninstall.ps1 -PurgeData
#>
[CmdletBinding()]
param(
    [switch]$PurgeData
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$target = Join-Path $env:LOCALAPPDATA 'MacLike\Core'
$data = Join-Path $env:LOCALAPPDATA 'MacLike'

Get-Process MacLikeCore -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

if (Test-Path -LiteralPath $target) {
    Remove-Item -LiteralPath $target -Recurse -Force
    Write-Host "已删除：$target"
}

$programs = [Environment]::GetFolderPath('Programs')
$startup = [Environment]::GetFolderPath('Startup')
foreach ($name in @('MacLike Core.lnk', 'MacLike - MacLike Core.lnk', 'MacLike - MacLike Core.cmd')) {
    foreach ($folder in @($programs, $startup)) {
        $path = Join-Path $folder $name
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Force
            Write-Host "已删除快捷方式：$path"
        }
    }
}

if ($PurgeData) {
    if (Test-Path -LiteralPath $data) {
        Remove-Item -LiteralPath $data -Recurse -Force
        Write-Host "已删除数据：$data"
    }
}
else {
    Write-Host "数据保留在：$data（主题、日志、快照、组件）"
}

Write-Host '卸载完成。' -ForegroundColor Green
