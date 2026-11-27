# 准备运行期依赖：FFmpeg 与 Python embeddable
#
# 在线（首次需要联网，约 100 MB）：
#   powershell -ExecutionPolicy Bypass -File .\tools\fetch-deps.ps1
#
# 离线（把两个 zip 放进 vendor\ 后执行；也可用 -FfmpegZip / -PythonZip 指定路径）：
#   powershell -ExecutionPolicy Bypass -File .\tools\fetch-deps.ps1 -Offline
#
# 产物：
#   vendor\runtime\ffmpeg.exe
#   vendor\runtime\python\        （python.exe + 标准库 + LICENSE.txt）

[CmdletBinding()]
param(
    [switch]$Offline,
    [string]$FfmpegZip,
    [string]$PythonZip,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

$Root     = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$Vendor   = Join-Path $Root "vendor"
$Runtime  = Join-Path $Vendor "runtime"

$FfmpegUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip"
$PythonUrl = "https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip"

function Write-Step($text) { Write-Host ""; Write-Host "== $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "   $text" -ForegroundColor Green }
function Write-Warn2($text){ Write-Host "   $text" -ForegroundColor Yellow }

New-Item -ItemType Directory -Force -Path $Vendor | Out-Null
New-Item -ItemType Directory -Force -Path $Runtime | Out-Null

$ffmpegExe = Join-Path $Runtime "ffmpeg.exe"
$pythonExe = Join-Path $Runtime "python\python.exe"

if (-not $Force -and (Test-Path -LiteralPath $ffmpegExe) -and (Test-Path -LiteralPath $pythonExe)) {
    Write-Host "运行时已存在，跳过。需要重新装配请加 -Force。" -ForegroundColor Green
    Write-Host "  $ffmpegExe"
    Write-Host "  $pythonExe"
    exit 0
}

# ---------- 取 zip ----------

function Resolve-Zip([string]$explicit, [string]$pattern, [string]$url, [string]$label) {
    if ($explicit) {
        if (-not (Test-Path -LiteralPath $explicit)) { throw "找不到指定的包：$explicit" }
        Write-Ok "$label 使用本地包：$explicit"
        return (Resolve-Path -LiteralPath $explicit).Path
    }

    $found = Get-ChildItem -LiteralPath $Vendor -Filter $pattern -File | Sort-Object Name -Descending | Select-Object -First 1
    if ($found) {
        Write-Ok "$label 使用 vendor 缓存：$($found.Name)"
        return $found.FullName
    }

    if ($Offline) {
        throw "离线模式缺少 $label 压缩包。请把匹配 $pattern 的文件放进 vendor\，或用参数指定路径。"
    }

    $dest = Join-Path $Vendor ([IO.Path]::GetFileName(([Uri]$url).AbsolutePath))
    Write-Host "   下载 $label：$url" -ForegroundColor DarkGray
    Invoke-WebRequest -Uri $url -OutFile $dest -TimeoutSec 600 -UseBasicParsing
    Write-Ok "$label 已下载：$(Split-Path -Leaf $dest)  ($([math]::Round((Get-Item $dest).Length/1MB,1)) MB)"
    return $dest
}

# ---------- 解压 ----------

function Expand-Zip($zip, [string]$target) {
    $tmp = Join-Path $Vendor ("_tmp_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $tmp)
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
        Move-Item -LiteralPath $tmp -Destination $target
    } finally {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

# ---------- FFmpeg ----------

Write-Step "FFmpeg"

$ffZip = Resolve-Zip $FfmpegZip "ffmpeg*.zip" $FfmpegUrl "FFmpeg"

$ffStaging = Join-Path $Vendor "_ffmpeg"
Expand-Zip $ffZip $ffStaging

$ffSrc = Get-ChildItem -LiteralPath $ffStaging -Recurse -Filter "ffmpeg.exe" -File |
         Where-Object { $_.DirectoryName -match "\\bin$" } |
         Select-Object -First 1
if (-not $ffSrc) {
    throw "在 $ffZip 中找不到 bin\ffmpeg.exe，请确认下载的是含可执行文件的 essentials 包。"
}
Copy-Item -LiteralPath $ffSrc.FullName -Destination $ffmpegExe -Force
Remove-Item -LiteralPath $ffStaging -Recurse -Force

# 版本信息（留档，方便排查）
$ffVer = & $ffmpegExe -hide_banner -version 2>$null | Select-Object -First 1
Write-Ok $ffVer

# 检查四个编码器
$encOut = & $ffmpegExe -hide_banner -encoders 2>$null | Out-String
$missing = @()
foreach ($name in @("libx264", "h264_nvenc", "h264_amf", "h264_qsv")) {
    if ($encOut -notmatch [regex]::Escape($name)) { $missing += $name }
}
if ($missing.Count -gt 0) {
    Write-Warn2 "警告：该 FFmpeg 缺少编码器 $($missing -join ', ')"
    Write-Warn2 "GPU 分支会全部回退 CPU；建议换用 gyan.dev 的 essentials 包（含 nvenc/amf/qsv）。"
} else {
    Write-Ok "编码器齐全：libx264 / h264_nvenc / h264_amf / h264_qsv"
}

# ---------- Python ----------

Write-Step "Python embeddable"

$pyZip = Resolve-Zip $PythonZip "python-3.11*.zip" $PythonUrl "Python 3.11.9 embeddable"
Expand-Zip $pyZip (Join-Path $Runtime "python")

$pyVer = & $pythonExe -c "import sys;print(sys.version.split()[0])"
Write-Ok "python $pyVer"

# inject_dji.py 只用标准库，这里验证一下能正常导入
& $pythonExe -c "import struct,json,hashlib,sqlite3;print('stdlib ok')" | Out-Null
Write-Ok "标准库可用（struct / json / hashlib / sqlite3）"

# ---------- 完成 ----------

Write-Step "完成"
Write-Host "  $ffmpegExe"
Write-Host "  $pythonExe"
Write-Host ""
Write-Host "下一步：powershell -ExecutionPolicy Bypass -File .\build.ps1" -ForegroundColor DarkGray
