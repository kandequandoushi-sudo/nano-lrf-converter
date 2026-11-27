# DJI NANO LRF 转换器

把普通 MP4 转成 **DJI Osmo Nano** 相册能播放的 `.LRF`，并自动生成配套的原厂 `.MP4`。纯本地运行的 Windows 绿色工具，支持批量和 GPU 加速。

![界面预览](docs/images/界面预览.png)

> **仓库定位**：本仓库只存放源码、脚本和文档，不附带 FFmpeg、Python 运行时以及相机原厂占位文件。发布版压缩包（Release）已内置全部运行时，解压即可离线使用。

---

## 这个工具解决什么问题

Osmo Nano 的相册并不扫描文件夹，而是读取相机自己的媒体数据库。实测新增文件（新文件名、新 `©uid`、新 `fsid`、配套原厂 HEVC MP4）在相册里不显示，只有覆盖数据库里已存在的条目才会被识别。

所以工具采用 **占位槽替换**：

1. 先在相机上录若干段 2～3 秒的原厂视频，每段就是一个「占位槽」；
2. 把每对 `xxx.LRF + xxx.MP4` 复制进程序的 `模板` 文件夹；
3. 转换时，第 N 个视频对应第 N 个槽，输出沿用槽的文件名，写回相机就替换掉占位视频。

一个槽只能放一个视频，想放 50 个就准备 50 个槽。槽可以长期复用。

---

## 功能特性

- **替换模式转换**：输出文件名 = 占位槽名，批量转换互不覆盖
- **DJI 元数据注入**：`djmd` 数据轨 + `udta`（`©uid`、`fsid`、`btec`、`Xtra`、缩略图），LRF 与配套 MP4 的 `©uid`/`fsid` 成对匹配
- **GPU 加速（可选）**：自动检测 NVENC → AMF → QSV，失败自动回退 CPU 且任务不中断
- **三档画质**：流畅 540p / 均衡 720p / 清晰 720p
- **批量挂机**：拖入几十个文件排队转换，转换期间阻止系统睡眠
- **半透明壁纸界面**：浅色玻璃卡片 + 自绘半透明列表，`背景.jpg` 可换可删
- **绿色便携**：不安装、不写注册表、不联网，整个文件夹可整体复制

---

## 快速开始

### 方式一：下载发布版（推荐，离线可用）

1. 到 [Releases](../../releases) 下载 `NanoLrfConverter-v2.2-win64.zip`；
2. 解压到任意目录，**不要只把 exe 拖出来**，必须保留整个文件夹结构；
3. 双击 `NanoLrfConverter.exe`；
4. 首次使用先按《使用说明》第二节准备占位槽。

发布包内已包含 FFmpeg（gyan.dev essentials 构建，含 libx264 / nvenc / amf / qsv）、Python 3.11.9 embeddable 和全部脚本，**不需要联网、不需要安装任何运行库**。

### 方式二：从源码构建

环境要求：

- Windows 10 / 11 x64
- .NET Framework 4.x（系统自带 `csc.exe`，用于编译 C#）
- PowerShell 7（或 Windows PowerShell 5.1）

```powershell
git clone https://github.com/kandequandoushi-sudo/nano-lrf-converter.git
cd nano-lrf-converter

# 1. 准备运行时（首次需要联网，约 100 MB）
powershell -ExecutionPolicy Bypass -File .\tools\fetch-deps.ps1

# 2. 编译 + 组装 dist + 打包发布 zip
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

产物：

- `dist\` —— 可直接双击运行的绿色目录
- `release\NanoLrfConverter-v2.2-win64.zip` —— 可上传到 GitHub Releases 的压缩包

**完全离线构建**：把 `ffmpeg-release-essentials.zip` 和 `python-3.11.9-embed-amd64.zip` 放进 `vendor\`，然后执行

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\fetch-deps.ps1 -Offline
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

`fetch-deps.ps1` 在线模式下拉取 gyan.dev 的**当前** essentials 构建，版本可能新于本项目实测的 6.1.1；脚本会检查四个编码器，缺失时给出警告。想与实测版本完全一致，就把 `ffmpeg-6.1.1-essentials_build.zip` 放进 `vendor\`（脚本优先用本地缓存）。

---

## 使用流程

1. **准备槽**：相机录 N 段 2～3 秒视频 → 导出 `DCIM\DJI_001` 里每对 LRF+MP4 → 放进 `模板\`；
2. **转换**：拖入待转 MP4 → 选输出目录 → 开始转换（可几十个一起）；
3. **回写相机**：把输出目录里每对 `.LRF + .MP4` 覆盖回 `DCIM\DJI_001` 的同名文件 → 安全弹出 → 相机重启 → 相册播放。

详细步骤见 [使用说明](docs/使用说明.txt)，最短上手见 [快速开始](docs/快速开始.txt)。

命令行批量模式：

```powershell
.\NanoLrfConverter.exe --auto --out ".\输出" "视频1.mp4" "视频2.mp4"
```

---

## GPU 加速

默认关闭，使用 CPU（libx264），最稳。勾选「GPU 加速（失败自动回退 CPU）」后，点击开始时才检测：

| 顺序 | 编码器 | 硬件 | 输出规格 |
|---|---|---|---|
| 1 | `h264_nvenc` | NVIDIA 独显 | H.264 High **4.1** |
| 2 | `h264_amf` | AMD 独显 / APU | H.264 High **4.1** |
| 3 | `h264_qsv` | Intel 核显 | H.264 High **4.1** |
| 回退 | `libx264` | CPU | H.264 High **5.2** |

检测用 8 帧 720p 实际编码验证，参数与正式编码完全一致；检测不到或编码失败都自动走 CPU，并在状态栏与日志里说明原因。

已实测：NVIDIA RTX 3060 Laptop（驱动 555.97）、Intel UHD Graphics（驱动 31.0.101.5333）、AMD Radeon 核显（v2.1 测试机）。测试数据见 [测试报告](docs/测试报告.md)。

---

## 输出规格

| 项目 | CPU | GPU |
|---|---|---|
| 容器 | MP4，扩展名 `.LRF` | 同左 |
| 视频 | H.264 High 5.2 | H.264 High 4.1 |
| 分辨率 | 高 720（1280×720 / 960×720，竖屏按比例） | 同左 |
| 像素格式 | yuv420p | yuv420p（QSV 编码前 nv12） |
| 帧率 | 保持源帧率，高于 30 降到 30 | 同左 |
| B 帧 / 关键帧 | 0 / 每 1 秒 | 同左 |
| 码率 | CRF 22，上限 4 Mbps | 目标 1.8 Mbps，上限 4 Mbps |
| 音频 | AAC-LC 48 kHz 立体声 128 kbps | 同左 |
| DJI 元数据 | djmd + udta（©uid/fsid/btec/Xtra/缩略图） | 同左 |
| 配套 MP4 | 该槽的原厂 HEVC 文件原样复制 | 同左 |

---

## 目录结构

```
nano-lrf-converter/
├─ src/                    C# 源码（WinForms，C# 5 语法）
│  ├─ Program.cs           入口、命令行参数、全局异常
│  ├─ MainForm.cs          界面与全部转换逻辑
│  ├─ app.manifest         DPI / 兼容性清单
│  └─ app.ico              程序图标
├─ scripts/                运行期 Python 脚本
│  ├─ inject_dji.py        写入 djmd / udta / ©uid / fsid
│  ├─ patch_mp4_udta.py    改配套 MP4 的 ©uid / fsid（新增模式用，当前一般不走）
│  └─ check_output.py      校验 LRF 与 MP4 的 UID/fsid 是否成对
├─ assets/背景.jpg          默认半透明壁纸
├─ docs/                   使用说明、快速开始、开发指南、测试报告、发布指南
├─ licenses/               FFmpeg(GPLv3) 与 Python(PSF) 许可证原文
├─ templates/              占位槽说明（不含原厂文件）
├─ tools/fetch-deps.ps1    下载或离线装配 FFmpeg / Python
├─ build.ps1               编译 + 组装 dist + 打包 release
└─ .github/workflows/      发布工作流（手动触发或打 tag）
```

构建后的 `dist\` 才是程序实际运行的布局（`ffmpeg.exe`、`python\`、`工具脚本\`、`模板\` 都在 exe 同级目录）。

---

## 已知限制

- **相册时长显示异常**：相册进度按占位视频的 2～3 秒显示（如 `00:03/00:04`），实际播放走 LRF，画面正常。
- **只能替换**：无法让相册新增条目，新视频必须有对应的占位槽。
- **换相机需重新准备槽**：另一台 NANO 的数据库里没有旧槽条目，必须换成新相机录的占位文件。
- **GPU 输出的相机实测**：NVENC / QSV 输出在电脑上完整解码通过，规格与 CPU 输出一致，但尚未做 NANO 实机试播。
- **无数字签名**：首次运行会出现 SmartScreen 提示，点「更多信息 → 仍要运行」。
- 界面文案为中文，暂未做多语言。

---

## 常见问题

**为什么不能直接把视频丢进相机？**
相册只认数据库里已有的条目，新增文件不会显示。

**提示「占位槽不足」？**
视频数量多于槽数量。多录几段占位视频并放进 `模板\`，重启程序。

**相册里没有出现？**
确认覆盖的是机身内置存储的 `DCIM\DJI_001`（不是 microSD），且 LRF 与 MP4 两个都覆盖、名字完全一致。

**GPU 检测不到？**
更新显卡驱动；笔记本在 Windows 图形设置里把程序设为「高性能」；远程桌面环境通常拿不到 NVENC/QSV。

**GPU 输出比 CPU 大？**
正常。GPU 用 1.8 Mbps 目标码率，CPU 用 CRF 按画面复杂度分配。

---

## 参与贡献

欢迎提交 Issue 和 PR。改动源码前请先读 [开发指南](docs/开发指南.md)，注意以下几点：

- 源码是 **C# 5 语法**（系统自带 `csc` 编译，不支持字符串插值、`?.`、`nameof`）；
- 编译时显式指定 `/codepage:65001`，源文件是无 BOM 的 UTF-8；
- 不要改 `inject_dji.py` 里的 fsid 路径格式；
- 不要把转换产物写进 `模板\`；
- 修改后请用 60 秒测试片跑一遍 `scripts/check_output.py`。

---

## 许可证

Copyright (C) 2026 kandequandoushi-sudo

本项目以 **GNU General Public License v3.0** 发布，全文见 [LICENSE](LICENSE)。

运行时打包的第三方组件：

- **FFmpeg**（GPLv3，发布包内为 gyan.dev essentials 构建，含 libx264 / nvenc / amf / qsv），源码见 <https://ffmpeg.org/>，许可证原文见 [licenses/FFmpeg-GPLv3.txt](licenses/FFmpeg-GPLv3.txt)
- **Python 3.11.9** embeddable（PSF License），<https://www.python.org/>，许可证原文见 [licenses/Python.txt](licenses/Python.txt)

相机原厂 LRF/MP4 占位文件属于设备生成的用户素材，不随本仓库分发。

---

## 免责声明

本工具会覆盖相机里的占位视频，请在操作前备份 `DCIM\DJI_001`。作者不对数据丢失、设备异常或由此产生的任何后果承担责任。仅用于转换自己拍摄的素材，请遵守当地法律与平台规则。
