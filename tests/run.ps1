#requires -version 5.1
<#
    逻辑自检：把 Services/Native 源码和 LogicCheck.cs 一起编成临时 exe 跑一遍。
    覆盖配置读写、时间窗（含跨夜）、生效日、下一次事件推算，不碰真实音频与屏幕。
    用法： powershell -ExecutionPolicy Bypass -File tests/run.ps1
#>
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "找不到 .NET Framework 编译器：$csc" }

$outDir = Join-Path $root 'build'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$out = Join-Path $outDir 'LogicCheck.exe'

$sources = @(Join-Path $PSScriptRoot 'LogicCheck.cs')
$sources += Get-ChildItem -LiteralPath (Join-Path $root 'src/App/Services') -Filter '*.cs' | ForEach-Object { $_.FullName }
$sources += Get-ChildItem -LiteralPath (Join-Path $root 'src/App/Native') -Filter '*.cs' | ForEach-Object { $_.FullName }

& $csc /nologo "/out:$out" /target:exe /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Core.dll $sources
if (-not (Test-Path -LiteralPath $out)) { throw '逻辑自检编译失败' }

& $out
$code = $LASTEXITCODE
if ($code -ne 0) { throw "逻辑自检未通过（退出码 $code）" }
