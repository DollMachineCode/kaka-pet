# 构建 KakaPet.exe
# 需要 .NET Framework 4.8（Windows 10/11 自带）

$ErrorActionPreference = 'Stop'

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) { throw "找不到 csc.exe，请安装 .NET Framework 4.x" }

$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

$res = @()
Get-ChildItem "assets\sheet_*.png" | ForEach-Object { $res += "/resource:assets\$($_.Name),$($_.Name)" }
Get-ChildItem "assets\snd\*.mp3" | ForEach-Object { $res += "/resource:assets\snd\$($_.Name),snd.$($_.Name)" }

$cargs = @(
    "/nologo", "/target:winexe", "/optimize+", "/codepage:65001",
    "/out:KakaPet.exe", "/win32manifest:src\app.manifest",
    "/r:System.dll", "/r:System.Core.dll", "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll",
    "src\KakaPet.cs", "src\AnimTable.cs"
) + $res

& $csc $cargs
$code = $LASTEXITCODE
Pop-Location

if ($code -ne 0) { throw "编译失败: $code" }
"SOK  $((Get-Item (Join-Path $root 'KakaPet.exe')).Length / 1MB) MB"
