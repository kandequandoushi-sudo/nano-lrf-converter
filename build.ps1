# 编译 C# 源码，组装可运行的 dist 目录，并打包 release\*.zip
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File .\build.ps1
#   powershell -ExecutionPolicy Bypass -File .\build.ps1 -Version 2.3
#   powershell -ExecutionPolicy Bypass -File .\build.ps1 -SkipPackage
#
# 前置：先运行 tools\fetch-deps.ps1 准备好 vendor\runtime\
#
# 运行期目录约定（程序从 exe 同级读取，不要改动）：
#   ffmpeg.exe  python\  工具脚本\  模板\  背景.jpg  使用说明.txt

[CmdletBinding()]
param(
    [string]$Version = "2.2",
    [string]$ExeName = "NanoLrfConverter.exe",
    [switch]$SkipPackage
)

$ErrorActionPreference = "Stop"

$Root     = Split-Path -Parent $MyInvocation.MyCommand.Path
$Src      = Join-Path $Root "src"
$Dist     = Join-Path $Root "dist"
$Release  = Join-Path $Root "release"
$Runtime  = Join-Path $Root "vendor\runtime"
$Scripts  = Join-Path $Root "scripts"
$Docs     = Join-Path $Root "docs"
$Assets   = Join-Path $Root "assets"
$Licenses = Join-Path $Root "licenses"
$Templates = Join-Path $Root "templates"

function Write-Step($text) { Write-Host ""; Write-Host "== $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "   $text" -ForegroundColor Green }
function Write-Warn2($text){ Write-Host "   $text" -ForegroundColor Yellow }

function Assert-Path($path, $hint) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "缺少 $path`n$hint"
    }
}

# ---------- 0. 环境检查 ----------

Write-Step "检查环境"

Assert-Path (Join-Path $Src "MainForm.cs") "源码不完整"
Assert-Path (Join-Path $Src "Program.cs")  "源码不完整"

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path -LiteralPath $csc)) {
    throw "找不到 csc.exe，需要 .NET Framework 4.x（Windows 自带）。"
}
Write-Ok "编译器：$csc"

$ffmpeg = Join-Path $Runtime "ffmpeg.exe"
$pythonDir = Join-Path $Runtime "python"
if (-not (Test-Path -LiteralPath $ffmpeg) -or -not (Test-Path -LiteralPath (Join-Path $pythonDir "python.exe"))) {
    throw "vendor\runtime 不完整。`n请先运行：powershell -ExecutionPolicy Bypass -File .\tools\fetch-deps.ps1"
}
Write-Ok "运行时：vendor\runtime\ffmpeg.exe + vendor\runtime\python\"

# ---------- 1. 清理输出目录 ----------

Write-Step "清理 dist / release"

foreach ($dir in @($Dist, $Release)) {
    if (Test-Path -LiteralPath $dir) {
        # 只允许删除仓库内的输出目录，避免误删
        $full = (Resolve-Path -LiteralPath $dir).Path
        if (-not $full.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase)) {
            throw "拒绝删除仓库之外的路径：$full"
        }
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
    New-Item -ItemType Directory -Path $dir | Out-Null
}

# ---------- 2. 编译 ----------

Write-Step "编译源码"

$exePath = Join-Path $Dist $ExeName
$args2 = @(
    "/nologo"
    "/target:winexe"
    "/platform:anycpu"
    "/optimize+"
    "/codepage:65001"
    "/utf8output"
    "/win32icon:$($Src)\app.ico"
    "/win32manifest:$($Src)\app.manifest"
    "/r:System.dll"
    "/r:System.Core.dll"
    "/r:System.Drawing.dll"
    "/r:System.Windows.Forms.dll"
    "/out:$exePath"
    "$($Src)\Program.cs"
    "$($Src)\MainForm.cs"
)

& $csc @args2
if ($LASTEXITCODE -ne 0) { throw "编译失败，csc 退出码 $LASTEXITCODE" }

if (-not (Test-Path -LiteralPath $exePath)) { throw "编译后未生成 $exePath" }
$exeSize = (Get-Item -LiteralPath $exePath).Length
Write-Ok "$ExeName  ($([math]::Round($exeSize/1KB,1)) KB)"

# ---------- 3. 组装 dist ----------

Write-Step "组装 dist 目录"

# 3.1 FFmpeg
Copy-Item -LiteralPath $ffmpeg -Destination (Join-Path $Dist "ffmpeg.exe")
Write-Ok "ffmpeg.exe"

# 3.2 Python embeddable（整个目录，保留 LICENSE.txt）
Copy-Item -LiteralPath $pythonDir -Destination (Join-Path $Dist "python") -Recurse
Write-Ok "python\"

# 3.3 Python 脚本 -> 工具脚本\（程序里硬编码该目录名）
$toolDir = Join-Path $Dist "工具脚本"
New-Item -ItemType Directory -Path $toolDir | Out-Null
Get-ChildItem -LiteralPath $Scripts -Filter "*.py" | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $toolDir $_.Name)
}
Write-Ok "工具脚本\*.py"

# 3.4 占位槽目录（只放说明，原厂文件不入库）
$tplDir = Join-Path $Dist "模板"
New-Item -ItemType Directory -Path $tplDir | Out-Null
Copy-Item -LiteralPath (Join-Path $Templates "说明.txt") -Destination (Join-Path $tplDir "说明.txt")
Write-Ok "模板\说明.txt"

# 3.5 壁纸与文档
Copy-Item -LiteralPath (Join-Path $Assets "背景.jpg") -Destination (Join-Path $Dist "背景.jpg")
Write-Ok "背景.jpg"

foreach ($doc in @("使用说明.txt", "快速开始.txt")) {
    $p = Join-Path $Docs $doc
    if (Test-Path -LiteralPath $p) {
        Copy-Item -LiteralPath $p -Destination (Join-Path $Dist $doc)
        Write-Ok $doc
    } else {
        Write-Warn2 "缺少 docs\$doc，跳过"
    }
}

# 3.6 许可证
Copy-Item -LiteralPath (Join-Path $Root "LICENSE") -Destination (Join-Path $Dist "LICENSE")
Copy-Item -LiteralPath (Join-Path $Licenses "FFmpeg-GPLv3.txt") -Destination (Join-Path $Dist "FFmpeg-GPLv3-许可证.txt")
Write-Ok "LICENSE / FFmpeg-GPLv3-许可证.txt"

# python\LICENSE.txt 已在 embeddable 包里；若被裁剪则补一份
$pyLicense = Join-Path $Dist "python\LICENSE.txt"
if (-not (Test-Path -LiteralPath $pyLicense)) {
    Copy-Item -LiteralPath (Join-Path $Licenses "Python.txt") -Destination $pyLicense
}

# 3.7 输出目录（程序默认输出到此，也可由用户另选）
New-Item -ItemType Directory -Path (Join-Path $Dist "输出") | Out-Null

# ---------- 4. 校验 ----------

Write-Step "校验 dist"

$checkItems = @(
    $ExeName, "ffmpeg.exe", "python\python.exe", "工具脚本\inject_dji.py",
    "模板\说明.txt", "背景.jpg", "使用说明.txt", "LICENSE"
)
foreach ($rel in $checkItems) {
    $p = Join-Path $Dist $rel
    if (-not (Test-Path -LiteralPath $p)) { throw "dist 缺少 $rel" }
}
Write-Ok "目录结构完整"

# 快速自检：编码器与 Python
$enc = & (Join-Path $Dist "ffmpeg.exe") -hide_banner -encoders 2>$null | Out-String
$haveAll = $true
foreach ($name in @("libx264", "h264_nvenc", "h264_amf", "h264_qsv")) {
    if ($enc -notmatch [regex]::Escape($name)) {
        Write-Warn2 "ffmpeg 缺少编码器：$name（对应 GPU 分支将回退 CPU）"
        $haveAll = $false
    }
}
if ($haveAll) { Write-Ok "ffmpeg 编码器齐全（libx264 / nvenc / amf / qsv）" }

$pyVer = & (Join-Path $Dist "python\python.exe") -c "import sys;print(sys.version.split()[0])"
Write-Ok "python $pyVer"

# ---------- 5. 打包 ----------

if ($SkipPackage) {
    Write-Step "跳过打包（-SkipPackage）"
    Write-Host "dist: $Dist"
    exit 0
}

Write-Step "打包 release"

$zipName = "NanoLrfConverter-v$Version-win64.zip"
$zipPath = Join-Path $Release $zipName

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $Dist, $zipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)

$zipSize = (Get-Item -LiteralPath $zipPath).Length
Write-Ok "$zipName  ($([math]::Round($zipSize/1MB,1)) MB)"

Write-Host ""
Write-Host "构建完成：" -ForegroundColor Green
Write-Host "  绿色目录  $Dist"
Write-Host "  发布压缩包 $zipPath"
Write-Host ""
Write-Host "上传 GitHub Releases 时，直接拖这个 zip 即可；解压后离线可运行。" -ForegroundColor DarkGray
