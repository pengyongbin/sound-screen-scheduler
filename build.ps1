#requires -version 5.1
<#
    一键构建：图标 -> 主程序 -> 安装程序，产物统一落到 dist/。
    用法： powershell -ExecutionPolicy Bypass -File build.ps1
    可选： -SkipIcons 复用已有 res/ 图标
#>
[CmdletBinding()]
param(
    [switch]$SkipIcons
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$dist = Join-Path $root 'dist'

function Step([string]$message)
{
    Write-Host ('==> ' + $message)
}

$csproj = Get-Content -LiteralPath (Join-Path $root 'src/App/SoundScreenScheduler.csproj') -Raw
$version = [regex]::Match($csproj, '<Version>([^<]+)</Version>').Groups[1].Value
if (-not $version) { throw '没能从 csproj 里读到版本号' }

if (-not $SkipIcons) {
    Step '生成图标'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools/make-icon.ps1')
    if ($LASTEXITCODE -ne 0) { throw '图标生成失败' }
}

Step '编译主程序 (net48 WPF)'
& dotnet build (Join-Path $root 'src/App/SoundScreenScheduler.csproj') -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw '主程序编译失败' }

New-Item -ItemType Directory -Path $dist -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'src/App/bin/Release/net48/SoundScreenScheduler.exe') `
          -Destination (Join-Path $dist 'SoundScreenScheduler.exe') -Force

Step '编译安装程序'
& dotnet build (Join-Path $root 'src/Setup/SoundScreenScheduler-Setup.csproj') -c Release --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw '安装程序编译失败' }

Get-ChildItem -LiteralPath $dist -Filter 'SoundScreenScheduler-Setup-*.exe' | Remove-Item -Force
$setupName = 'SoundScreenScheduler-Setup-' + $version + '.exe'
Copy-Item -LiteralPath (Join-Path $root 'src/Setup/bin/Release/net48/SoundScreenScheduler-Setup.exe') `
          -Destination (Join-Path $dist $setupName) -Force

Step ('构建完成 v' + $version)
Get-ChildItem -LiteralPath $dist |
    Select-Object Name, @{ Name = 'KB'; Expression = { [math]::Round($_.Length / 1KB, 1) } } |
    Format-Table -AutoSize
