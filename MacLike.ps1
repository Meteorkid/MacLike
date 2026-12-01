#Requires -Version 5.1
<#
    MacLike for Windows — 轻量 macOS 化工具箱
    ------------------------------------------------------------
    双击 MacLike.cmd 进菜单，或命令行：
      powershell -ExecutionPolicy Bypass -File MacLike.ps1 core
      powershell -ExecutionPolicy Bypass -File MacLike.ps1 dock -Dock frostdock
      powershell -ExecutionPolicy Bypass -File MacLike.ps1 status
      powershell -ExecutionPolicy Bypass -File MacLike.ps1 restore -Force

    设计原则：能自动的自动装，不能自动的给出两步清单；所有改动可一键还原。
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('menu', 'core', 'dock', 'quicklook', 'wallpaper', 'cursor', 'flow', 'localsend', 'status', 'restore', 'list', 'help')]
    [string]$Action = 'menu',

    [ValidateSet('liquidock', 'muelle', 'frostdock', 'macwin', 'none')]
    [string]$Dock = 'liquidock',

    [switch]$Force,
    [switch]$Purge,
    [switch]$Hold,
    [switch]$NoElevate,
    [string]$ProxyUrl = '',
    [switch]$NoMirror
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
# Windows PowerShell 5.1 默认只开 TLS 1.0/1.1，GitHub 直连会失败
try {
    $tls = [Net.SecurityProtocolType]::Tls12
    if ([Enum]::GetNames([Net.SecurityProtocolType]) -contains 'Tls13') {
        $tls = $tls -bor [Net.SecurityProtocolType]::Tls13
    }
    [Net.ServicePointManager]::SecurityProtocol = $tls
} catch { }

$Root         = Split-Path -Parent $PSCommandPath
$ManifestPath = Join-Path $Root 'manifest.json'
$DownloadDir  = Join-Path $Root 'downloads'
$AppsDir      = Join-Path $Root 'apps'
$DocsDir      = Join-Path $Root 'docs'
$StartupDir   = [Environment]::GetFolderPath('Startup')
$Script:IsAdmin = $false

if (-not (Test-Path -LiteralPath $ManifestPath)) {
    Write-Host '找不到 manifest.json，安装包不完整。' -ForegroundColor Red
    exit 1
}
$Manifest = Get-Content -LiteralPath $ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json

# ---------------------------------------------------------------- 基础工具

function Write-Title([string]$text) {
    Write-Host ''
    Write-Host ('  ' + $text) -ForegroundColor Cyan
    Write-Host ('  ' + ('─' * 52)) -ForegroundColor DarkGray
}

function Write-Step([string]$text) { Write-Host ('  → ' + $text) -ForegroundColor Gray }
function Write-Ok([string]$text)   { Write-Host ('  ✓ ' + $text) -ForegroundColor Green }
function Write-Warn2([string]$text){ Write-Host ('  ! ' + $text) -ForegroundColor Yellow }
function Write-Bad([string]$text)  { Write-Host ('  × ' + $text) -ForegroundColor Red }

function Test-Admin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-Comp([string]$id) {
    $c = $Manifest.components | Where-Object { $_.id -eq $id } | Select-Object -First 1
    if (-not $c) { throw "manifest.json 里没有组件：$id" }
    return $c
}

function Expand-AppPath([string]$path) {
    if ([string]::IsNullOrWhiteSpace($path)) { return '' }
    $expanded = [Environment]::ExpandEnvironmentVariables($path)
    if ($expanded -match '^[A-Za-z]:\\' -or $expanded.StartsWith('\\')) { return $expanded }
    return (Join-Path $Root $expanded)
}

function Get-UninstallEntry([string]$pattern) {
    if ([string]::IsNullOrWhiteSpace($pattern)) { return $null }
    $keys = @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*'
    )
    foreach ($key in $keys) {
        $hit = Get-ItemProperty -Path $key -ErrorAction SilentlyContinue |
            Where-Object { $_.DisplayName -like $pattern } |
            Select-Object -First 1
        if ($hit) { return $hit }
    }
    return $null
}

function Test-Installed($c) {
    $exe = Expand-AppPath $c.exe
    if ($exe -and (Test-Path -LiteralPath $exe)) { return $true }

    $dir = Expand-AppPath $c.dir
    if ($dir -and (Test-Path -LiteralPath $dir)) {
        if ($c.kind -eq 'manual-zip') { return $true }
        $anyExe = Get-ChildItem -LiteralPath $dir -Recurse -File -Filter '*.exe' -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($anyExe) { return $true }
    }

    if ($c.display) {
        $entry = Get-UninstallEntry $c.display
        if ($entry) { return $true }
    }

    if ($c.proc) {
        $proc = Get-Process -Name $c.proc -ErrorAction SilentlyContinue
        if ($proc) { return $true }
    }
    return $false
}

function Invoke-SelfElevated([string]$act, [string]$dockArg, [switch]$forceArg) {
    $hostName = 'powershell.exe'
    if ($PSVersionTable.PSEdition -eq 'Core') { $hostName = 'pwsh.exe' }
    $exe = Join-Path $PSHOME $hostName
    if (-not (Test-Path -LiteralPath $exe)) {
        $exe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    }
    $argLine = "-NoLogo -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" $act -Hold"
    if ($dockArg) { $argLine += " -Dock $dockArg" }
    if ($forceArg) { $argLine += ' -Force' }
    if ($ProxyUrl) { $argLine += " -ProxyUrl `"$ProxyUrl`"" }
    if ($NoMirror) { $argLine += ' -NoMirror' }
    try {
        Start-Process -FilePath $exe -ArgumentList $argLine -Verb RunAs -Wait | Out-Null
        return $true
    } catch {
        Write-Bad '提权被取消，这一步需要管理员权限。'
        return $false
    }
}

function Assert-Admin([string]$act, [string]$dockArg, [switch]$forceArg) {
    if ($Script:IsAdmin) { return $true }
    if ($NoElevate) {
        Write-Warn2 '当前不是管理员，继续尝试（可能失败）。'
        return $true
    }
    Write-Step '需要管理员权限，正在以管理员身份重新打开这一步…'
    Invoke-SelfElevated -act $act -dockArg $dockArg -forceArg:$forceArg | Out-Null
    return $false
}

# ---------------------------------------------------------------- 下载与安装

function Invoke-Download([string]$url, [string]$outFile) {
    $params = @{
        Uri             = $url
        OutFile         = $outFile
        UseBasicParsing = $true
        TimeoutSec      = 600
    }
    if ($ProxyUrl) { $params['Proxy'] = $ProxyUrl }
    Invoke-WebRequest @params
}

function Get-Package($c) {
    if (-not (Test-Path -LiteralPath $DownloadDir)) {
        New-Item -ItemType Directory -Path $DownloadDir -Force | Out-Null
    }
    $file = Join-Path $DownloadDir $c.file
    if (Test-Path -LiteralPath $file) {
        Write-Step "使用已缓存安装包 $($c.file)"
        return $file
    }
    $tmp = "$file.part"
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force }

    $candidates = @()
    $candidates += @{ Label = '直连 GitHub'; Url = $c.url }
    if (-not $NoMirror -and $Manifest.mirrors) {
        foreach ($m in $Manifest.mirrors) {
            $candidates += @{ Label = "镜像 $m"; Url = ($m + $c.url) }
        }
    }

    foreach ($cand in $candidates) {
        Write-Step ("下载 {0}（约 {1} MB）· {2}" -f $c.name, $c.size_mb, $cand.Label)
        try {
            Invoke-Download -url $cand.Url -outFile $tmp
            if ((Test-Path -LiteralPath $tmp) -and (Get-Item -LiteralPath $tmp).Length -gt 0) { break }
            throw '文件为空'
        } catch {
            Write-Warn2 ("失败：{0}" -f $_.Exception.Message)
            if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
        }
    }

    if (-not (Test-Path -LiteralPath $tmp)) {
        throw "下载失败：$($c.url)`n可以挂代理后重试：MacLike.ps1 ... -ProxyUrl http://127.0.0.1:7897"
    }

    Move-Item -LiteralPath $tmp -Destination $file -Force
    Unblock-File -LiteralPath $file -ErrorAction SilentlyContinue
    $mb = (Get-Item -LiteralPath $file).Length / 1MB
    if ($c.size_mb -gt 0 -and $mb -lt ($c.size_mb * 0.5)) {
        Write-Warn2 ("体积偏小：{0:N1} MB，预期约 {1} MB，可能下载不完整" -f $mb, $c.size_mb)
    }
    Write-Ok ("已下载 {0:N1} MB" -f $mb)
    return $file
}

function Add-StartupShortcut([string]$label, [string]$target, [string]$workDir) {
    try {
        if (-not (Test-Path -LiteralPath $StartupDir)) { return }
        $lnk = Join-Path $StartupDir ("MacLike - $label.lnk")
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($lnk)
        $shortcut.TargetPath = $target
        if ($workDir) { $shortcut.WorkingDirectory = $workDir }
        $shortcut.WindowStyle = 7
        $shortcut.Description = 'MacLike 开机自启'
        $shortcut.Save()
        Write-Ok "已加入开机启动：$label"
    } catch {
        Write-Warn2 "开机启动没设上（不影响手动使用）：$($_.Exception.Message)"
    }
}

function Remove-StartupShortcuts {
    $count = 0
    Get-ChildItem -LiteralPath $StartupDir -Filter 'MacLike - *.lnk' -ErrorAction SilentlyContinue | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
        $count++
    }
    if ($count -gt 0) { Write-Ok "已移除 $count 个开机启动项" }
}

function Install-Installer($c) {
    if (Test-Installed $c) { Write-Ok "$($c.name) 已安装，跳过"; return }
    $file = Get-Package $c
    $silent = @()
    if ($c.silent) { $silent = @($c.silent) }

    if ($silent.Count -gt 0) {
        Write-Step "静默安装 $($c.name)…"
        $p = Start-Process -FilePath $file -ArgumentList $silent -Wait -PassThru
        Start-Sleep -Seconds 3
        if (Test-Installed $c) { Write-Ok "$($c.name) 安装完成"; return }
        Write-Warn2 "静默安装未生效（退出码 $($p.ExitCode)），改用图形向导"
    }

    Write-Step "打开 $($c.name) 安装向导，请按提示点下一步"
    Start-Process -FilePath $file -Wait
    if (Test-Installed $c) { Write-Ok "$($c.name) 安装完成" } else { Write-Warn2 "没检测到 $($c.name)，可能被取消" }
}

function Install-Msi($c) {
    if (Test-Installed $c) { Write-Ok "$($c.name) 已安装，跳过"; return }
    $file = Get-Package $c
    Write-Step "静默安装 $($c.name)（msiexec）…"
    $msiexec = Join-Path $env:SystemRoot 'System32\msiexec.exe'
    $p = Start-Process -FilePath $msiexec -ArgumentList @('/i', "`"$file`"", '/qn', '/norestart') -Wait -PassThru
    Start-Sleep -Seconds 3
    if (Test-Installed $c) { Write-Ok "$($c.name) 安装完成" } else { Write-Bad "安装返回码 $($p.ExitCode)，请手动跑一次 $file" }
}

function Install-Zip($c) {
    $file = Get-Package $c
    $destDir = Join-Path $AppsDir $c.id
    if (Test-Path -LiteralPath $destDir) { Remove-Item -LiteralPath $destDir -Recurse -Force }
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    Write-Step "解压到 apps\$($c.id)"
    Expand-Archive -LiteralPath $file -DestinationPath $destDir -Force

    $entries = @(Get-ChildItem -LiteralPath $destDir -Force)
    if ($entries.Count -eq 1 -and $entries[0].PSIsContainer) {
        $inner = $entries[0].FullName
        Get-ChildItem -LiteralPath $inner -Force | ForEach-Object {
            Move-Item -LiteralPath $_.FullName -Destination $destDir -Force
        }
        Remove-Item -LiteralPath $inner -Recurse -Force -ErrorAction SilentlyContinue
    }

    $exeName = $c.exe_name
    if (-not $exeName) { $exeName = '*.exe' }
    $found = Get-ChildItem -LiteralPath $destDir -Recurse -File -Filter $exeName -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if (-not $found) {
        Write-Warn2 "没找到主程序（$exeName），请打开 apps\$($c.id) 手动运行"
        return
    }
    Write-Ok "已就位：$($found.Name)"
    if ($c.startup) { Add-StartupShortcut -label $c.name -target $found.FullName -workDir $found.DirectoryName }
    Start-Process -FilePath $found.FullName -WorkingDirectory $found.DirectoryName
    Write-Ok "$($c.name) 已启动"
}

function Install-Portable($c) {
    $file = Get-Package $c
    $destDir = Join-Path $AppsDir $c.id
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    $destName = $c.dest_name
    if (-not $destName) { $destName = Split-Path $file -Leaf }
    $dest = Join-Path $destDir $destName
    Copy-Item -LiteralPath $file -Destination $dest -Force
    Write-Ok "已复制到 apps\$($c.id)\$destName"
    if ($c.startup) { Add-StartupShortcut -label $c.name -target $dest -workDir $destDir }
    Start-Process -FilePath $dest -WorkingDirectory $destDir
    Write-Ok "$($c.name) 已启动"
}

function Install-ManualZip($c) {
    $file = Get-Package $c
    $destDir = Join-Path $AppsDir $c.id
    if (Test-Path -LiteralPath $destDir) { Remove-Item -LiteralPath $destDir -Recurse -Force }
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    Write-Step "解压到 apps\$($c.id)"
    Expand-Archive -LiteralPath $file -DestinationPath $destDir -Force

    $target = Get-ChildItem -LiteralPath $destDir -Recurse -Directory -Filter '*Sierra*' -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if (-not $target) {
        $inf = Get-ChildItem -LiteralPath $destDir -Recurse -File -Filter 'install.inf' -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($inf) { $target = $inf.Directory }
    }
    if (-not $target) { $target = Get-Item -LiteralPath $destDir }

    Write-Ok "已解压，正在打开光标文件夹"
    Start-Process -FilePath 'explorer.exe' -ArgumentList "`"$($target.FullName)`""
    Write-Host ''
    Write-Host '    接下来三步（Windows 不允许静默换光标方案）：' -ForegroundColor Yellow
    Write-Host '    1. 在打开的文件夹里，右键 install.inf → 选「安装」' -ForegroundColor Gray
    Write-Host '    2. 打开 设置 → 蓝牙和其他设备 → 鼠标 → 其他鼠标设置 → 指针' -ForegroundColor Gray
    Write-Host '    3. 方案里选带 macOS 的那一项 → 应用' -ForegroundColor Gray
}

function Install-Component($c) {
    switch ($c.kind) {
        'installer'   { Install-Installer $c }
        'msi'         { Install-Msi $c }
        'zip'         { Install-Zip $c }
        'portable'    { Install-Portable $c }
        'manual-zip'  { Install-ManualZip $c }
        default       { Write-Warn2 "未知安装类型：$($c.kind)" }
    }
}

# ---------------------------------------------------------------- 动作

function Show-ModChecklist {
    Write-Host ''
    Write-Host '  装完 Windhawk 后，在它窗口里点「Explore mods」，按名字搜这三个（必装）：' -ForegroundColor Cyan
    Write-Host '    1. Mac Island & Dock          ← 顶部菜单栏 + Dock，一步到位' -ForegroundColor White
    Write-Host '    2. MacOS Minimize Animation   ← 精灵最小化，mac 的灵魂' -ForegroundColor White
    Write-Host '    3. Mac-style Text Navigation ← Ctrl+方向=行首尾，Alt+方向=按词跳' -ForegroundColor White
    Write-Host ''
    Write-Host '  可选：macOS magnifying cursor / Volu macOS Volume HUD / Taskbar on top' -ForegroundColor DarkGray
    Write-Host '  详细说明和链接：docs\windhawk-mods.md' -ForegroundColor DarkGray
}

function Install-Core {
    Write-Title '核心包 · Windhawk + AltSnap（约 11 MB）'
    if (-not (Assert-Admin 'core' '')) { return }

    $build = 0
    try { $build = [int](Get-CimInstance Win32_OperatingSystem).BuildNumber } catch { }
    if ($build -gt 0 -and $build -lt 22000) {
        Write-Warn2 '当前系统低于 Windows 11，Mac Island & Dock 这类任务栏模组用不了，只能装 AltSnap 等外围件。'
    }

    $wh = Get-Comp 'windhawk'
    Install-Component $wh
    $whExe = Expand-AppPath $wh.exe
    if (Test-Path -LiteralPath $whExe) {
        Start-Process -FilePath $whExe
        Write-Ok 'Windhawk 已打开，接着按下面清单装模组'
    } else {
        Write-Warn2 '没找到 Windhawk 主程序，请手动打开开始菜单里的 Windhawk'
    }

    $as = Get-Comp 'altsnap'
    Install-Component $as

    Show-ModChecklist
}

function Install-Dock([string]$which) {
    Write-Title "Dock · $which"
    switch ($which) {
        'liquidock' {
            Install-Component (Get-Comp 'liquidock')
            Write-Host '  提示：LiquiDock 首次运行会在屏幕底部出现，右键托盘图标可改位置和大小。' -ForegroundColor DarkGray
        }
        'muelle' {
            Install-Component (Get-Comp 'muelle')
            Write-Host '  提示：Muelle 会接管任务栏并自带顶部菜单栏，记得把 Windhawk 的 Mac Island & Dock 关掉，两个只能留一个。' -ForegroundColor DarkGray
        }
        'frostdock' {
            Install-Component (Get-Comp 'frostdock')
            Write-Host '  提示：FrostDock 自带顶栏和搜索，装完建议把 Windhawk 的 Mac Island & Dock 关掉，避免两个 Dock 打架。' -ForegroundColor DarkGray
        }
        'macwin' {
            Install-Component (Get-Comp 'macwin')
            Write-Host '  提示：MacWin 是向导式安装，装完在它自己的设置里挑「Dock / 圆角 / 动画」。' -ForegroundColor DarkGray
        }
        'none' { Write-Step '跳过 Dock，使用 Windhawk 模组自带的 Dock。' }
    }
}

function Install-QuickLook {
    Write-Title 'QuickLook · 空格键预览（约 90 MB）'
    if (-not (Assert-Admin 'quicklook' '')) { return }
    Install-Component (Get-Comp 'quicklook')
    $exe = Expand-AppPath (Get-Comp 'quicklook').exe
    if (Test-Path -LiteralPath $exe) {
        Start-Process -FilePath $exe
        Write-Ok 'QuickLook 已在托盘运行，选中文件按空格试试'
    }
}

function Install-Wallpaper {
    Write-Title 'WinDynamicDesktop · 动态壁纸（约 72 MB）'
    Install-Component (Get-Comp 'wallpaper')
    Write-Host '  提示：第一次打开会问你位置和主题，选 Mojave / Monterey 即可。' -ForegroundColor DarkGray
}

function Install-Flow {
    Write-Title 'Flow Launcher · Spotlight 式搜索（约 97 MB）'
    Install-Component (Get-Comp 'flow')
    Write-Host '  提示：默认 Alt+Space 呼出，位置和 mac 的 Cmd+Space 一样；第一次会问你用哪套热键。' -ForegroundColor DarkGray
}

function Install-LocalSend {
    Write-Title 'LocalSend · 隔空投送（约 25 MB）'
    Install-Component (Get-Comp 'localsend')
    Write-Host '  提示：手机装同名 App，同一 Wi-Fi 下自动发现，传文件不用再插线。' -ForegroundColor DarkGray
}

function Install-Cursors {
    Write-Title 'macOS 光标（约 10 MB）'
    Install-Component (Get-Comp 'cursors')
}

function Show-Status {
    Write-Title '当前状态'
    $os = Get-CimInstance Win32_OperatingSystem
    $adminText = '否'
    if ((Test-Admin)) { $adminText = '是' }
    Write-Host ("  系统    {0}  build {1}" -f $os.Caption, $os.BuildNumber) -ForegroundColor Gray
    Write-Host ("  管理员  {0}" -f $adminText) -ForegroundColor Gray
    Write-Host ("  目录    {0}" -f $Root) -ForegroundColor Gray
    Write-Host ''

    foreach ($c in $Manifest.components) {
        $installed = Test-Installed $c
        if ($installed) {
            Write-Host ("  ✓ {0,-18} {1}" -f $c.name, $c.desc) -ForegroundColor Green
        } else {
            Write-Host ("  · {0,-18} 未安装" -f $c.name) -ForegroundColor DarkGray
        }
    }

    $modsDir = Join-Path $env:LOCALAPPDATA 'Windhawk\Mods'
    if (Test-Path -LiteralPath $modsDir) {
        $modCount = @(Get-ChildItem -LiteralPath $modsDir -Directory -ErrorAction SilentlyContinue).Count
        Write-Host ''
        Write-Host ("  Windhawk 已装模组：{0} 个（{1}）" -f $modCount, $modsDir) -ForegroundColor Gray
    }
}

function Show-List {
    Write-Title '组件清单'
    foreach ($c in $Manifest.components) {
        Write-Host ("  [{0}] {1}  ({2} MB, {3})" -f $c.group, $c.name, $c.size_mb, $c.license) -ForegroundColor White
        Write-Host ("        {0}" -f $c.desc) -ForegroundColor DarkGray
        Write-Host ("        {0}" -f $c.repo) -ForegroundColor DarkGray
    }
    Write-Host ''
    Write-Host '  下载缓存都在 downloads\，可随时删；apps\ 里是解压后的绿色版。' -ForegroundColor DarkGray
}

function Uninstall-App([string]$pattern, [string]$label) {
    $entry = Get-UninstallEntry $pattern
    if (-not $entry) { return }
    Write-Step "卸载 $label…"
    $s = $entry.UninstallString
    $msiexec = Join-Path $env:SystemRoot 'System32\msiexec.exe'
    if ($s -match '\{([0-9A-Fa-f\-]{36})\}') {
        Start-Process -FilePath $msiexec -ArgumentList @('/x', $Matches[1], '/qn', '/norestart') -Wait
        Write-Ok "$label 已卸载"
        return
    }
    if ($s -match '^"([^"]+)"') {
        $exe = $Matches[1]
        if (-not (Test-Path -LiteralPath $exe)) { Write-Warn2 "$label 卸载器找不到，请在「应用和功能」里手动卸载"; return }
        $argLine = '/SILENT /NORESTART'
        if ((Split-Path -Leaf $exe) -eq 'uninstall.exe') { $argLine = '/S' }
        Start-Process -FilePath $exe -ArgumentList $argLine -Wait
        Write-Ok "$label 已卸载"
        return
    }
    if ($entry.QuietUninstallString) {
        Start-Process -FilePath 'cmd.exe' -ArgumentList '/c', $entry.QuietUninstallString -Wait -WindowStyle Hidden
        Write-Ok "$label 已卸载"
        return
    }
    Write-Warn2 "$label 需要手动在「应用和功能」里卸载"
}

function Invoke-Restore {
    Write-Title '一键还原'
    if (-not (Test-Admin)) {
        if (-not (Assert-Admin 'restore' '')) { return }
    }
    if (-not $Force) {
        Write-Host '  将停止 MacLike 装的所有程序，删除开机启动项和 apps\ 目录，' -ForegroundColor Yellow
        Write-Host '  并卸载 QuickLook / Windhawk（它们的设置会一起没）。' -ForegroundColor Yellow
        $answer = Read-Host '  继续？(y/N)'
        if ($answer -notmatch '^[yY]') { Write-Step '已取消'; return }
    }

    $procs = @('AltSnap', 'liqui*', 'FrostDock', 'QuickLook', 'WinDynamicDesktop', 'MacWin', 'Muelle', 'Flow.Launcher', 'LocalSend', 'windhawk')
    foreach ($p in $procs) {
        Get-Process -Name $p -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    }
    Write-Ok '已停止相关进程'

    Remove-StartupShortcuts

    Uninstall-App 'QuickLook*' 'QuickLook'
    Uninstall-App 'Windhawk*' 'Windhawk'
    Uninstall-App 'Flow Launcher*' 'Flow Launcher'
    Uninstall-App 'Muelle*' 'Muelle'

    if (Test-Path -LiteralPath $AppsDir) {
        Remove-Item -LiteralPath $AppsDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Ok '已删除 apps\ 下的绿色版程序'
    }
    if ($Purge -and (Test-Path -LiteralPath $DownloadDir)) {
        Remove-Item -LiteralPath $DownloadDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Ok '已清空 downloads\ 缓存'
    }

    Write-Host ''
    Write-Host '  还剩下的手工项（MacLike 不代劳）：' -ForegroundColor Yellow
    Write-Host '   · MacWin：在「应用和功能」里卸载' -ForegroundColor Gray
    Write-Host '   · 光标：设置 → 鼠标 → 指针方案，换回 Windows 默认' -ForegroundColor Gray
    Write-Host '   · 主题补丁（如果你自己装过）：用 UltraUXThemePatcher 还原' -ForegroundColor Gray
}

function Show-Help {
    Write-Title '用法'
    Write-Host '  双击 MacLike.cmd 打开菜单，或用命令行：' -ForegroundColor Gray
    Write-Host '    MacLike.ps1 core                 装核心包（Windhawk + AltSnap）' -ForegroundColor White
    Write-Host '    MacLike.ps1 dock -Dock muelle     装 Dock（liquidock/muelle/frostdock/macwin/none）' -ForegroundColor White
    Write-Host '    MacLike.ps1 quicklook            装空格预览' -ForegroundColor White
    Write-Host '    MacLike.ps1 wallpaper            装动态壁纸' -ForegroundColor White
    Write-Host '    MacLike.ps1 cursor               装 macOS 光标' -ForegroundColor White
    Write-Host '    MacLike.ps1 flow                 装 Spotlight 式搜索' -ForegroundColor White
    Write-Host '    MacLike.ps1 localsend            装隔空投送' -ForegroundColor White
    Write-Host '    MacLike.ps1 status               看当前装了什么' -ForegroundColor White
    Write-Host '    MacLike.ps1 restore -Force       一键还原' -ForegroundColor White
    Write-Host '    MacLike.ps1 list                 列出全部组件' -ForegroundColor White
}

function Show-DockMenu {
    Write-Title '选择 Dock'
    Write-Host '   1  LiquiDock    1 MB    纯液态玻璃 Dock，最轻'
    Write-Host '   2  Muelle       4 MB    玻璃 Dock + 菜单栏 + 精灵，最像 mac'
    Write-Host '   3  MacWin     4.5 MB    成套动画、圆角、小组件'
    Write-Host '   4  FrostDock   71 MB    Dock + 顶栏 + 快速搜索'
    Write-Host '   0  返回'
    Write-Host ''
    $sub = Read-Host '   选择'
    switch ($sub.Trim()) {
        '1' { Install-Dock 'liquidock' }
        '2' { Install-Dock 'muelle' }
        '3' { Install-Dock 'macwin' }
        '4' { Install-Dock 'frostdock' }
        '0' { }
        default { Write-Warn2 '没这个选项' }
    }
}

function Show-Menu {
    while ($true) {
        Clear-Host
        Write-Host ''
        Write-Host '   MacLike  ·  把 Windows 调成 macOS 手感' -ForegroundColor Cyan
        Write-Host '   ────────────────────────────────────────────' -ForegroundColor DarkGray
        Write-Host '   1  核心包      Windhawk + AltSnap        11 MB'
        Write-Host '   2  Dock        （四个里挑一个）'
        Write-Host '   3  空格预览    QuickLook                 90 MB'
        Write-Host '   4  动态壁纸    WinDynamicDesktop         72 MB'
        Write-Host '   5  macOS 光标  （手动 3 步）              10 MB'
        Write-Host '   6  Spotlight   Flow Launcher             97 MB'
        Write-Host '   7  隔空投送    LocalSend                 25 MB'
        Write-Host '   8  查看状态'
        Write-Host '   9  一键还原'
        Write-Host '   L  组件清单        H  用法'
        Write-Host '   0  退出'
        Write-Host ''

        $choice = Read-Host '   选择'
        Write-Host ''
        try {
            switch ($choice.Trim().ToUpper()) {
                '1' { Install-Core }
                '2' { Show-DockMenu }
                '3' { Install-QuickLook }
                '4' { Install-Wallpaper }
                '5' { Install-Cursors }
                '6' { Install-Flow }
                '7' { Install-LocalSend }
                '8' { Show-Status }
                '9' { Invoke-Restore }
                'L' { Show-List }
                'H' { Show-Help }
                '0' { return }
                default { Write-Warn2 '没这个选项' }
            }
        } catch {
            Write-Bad $_.Exception.Message
        }
        Write-Host ''
        Read-Host '   按回车回到菜单' | Out-Null
    }
}

# ---------------------------------------------------------------- 入口

$Script:IsAdmin = Test-Admin

try {
    switch ($Action) {
        'menu'      { Show-Menu }
        'core'      { Install-Core }
        'dock'      { Install-Dock $Dock }
        'quicklook' { Install-QuickLook }
        'wallpaper' { Install-Wallpaper }
        'cursor'    { Install-Cursors }
        'flow'      { Install-Flow }
        'localsend' { Install-LocalSend }
        'status'    { Show-Status }
        'restore'   { Invoke-Restore }
        'list'      { Show-List }
        'help'      { Show-Help }
        default     { Show-Help }
    }
} catch {
    Write-Bad $_.Exception.Message
    if ($_.InvocationInfo) { Write-Host ('    ' + $_.InvocationInfo.PositionMessage) -ForegroundColor DarkGray }
    exit 1
}

if ($Hold) {
    Write-Host ''
    Read-Host '按回车关闭窗口' | Out-Null
}
