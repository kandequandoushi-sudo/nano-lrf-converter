# 贡献指南

感谢愿意帮忙改进这个工具。提 Issue 前请先确认已读过 [使用说明](docs/使用说明.txt) 和 [开发指南](docs/开发指南.md)。

## 报告问题

请在 Issue 里一并提供：

- 系统版本、显卡型号与驱动版本
- 使用的 ffmpeg 版本（`ffmpeg -version` 首行）
- `设置.ini` 内容
- 完整的转换日志（界面日志区可复制），以及 `错误日志.txt`
- 涉及相机时说明占位槽来源（哪台 NANO、槽名）

## 本地开发

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\fetch-deps.ps1   # 首次执行
powershell -ExecutionPolicy Bypass -File .\build.ps1              # 编译并组装 dist
```

`dist\` 就是可运行目录，改完代码重新执行 `build.ps1` 即可覆盖。

## 代码约定

- 使用 **C# 5 语法**：没有字符串插值、`?.`、`nameof`、`using var`。目标是让系统自带 `csc.exe`（.NET Framework 4.x）直接编译，不引入额外 SDK。
- 源文件为 **UTF-8 无 BOM**；编译参数固定带 `/codepage:65001`，新增文件请保持同一编码。
- 界面文案、日志、注释用中文，与现有风格一致。
- 不改运行期目录约定：`ffmpeg.exe`、`python\`、`工具脚本\`、`模板\`、`背景.jpg`、`使用说明.txt` 都在 exe 同级。
- 不改 `scripts/inject_dji.py` 中 `fsid` 的路径格式（`/mnt/media_rw/emulated/DCIM/DJI_001/<文件名>`）。

## 提交前自测

准备 1 段 60 秒带音频的测试片和至少 1 个占位槽，然后：

```powershell
cd dist
.\NanoLrfConverter.exe --auto --out ".\输出_测试" "测试_60秒.mp4"

# 输出应为一对同名 .LRF + .MP4
.\ffmpeg.exe -hide_banner -v error -i ".\输出_测试\xxx.LRF" -f null -        # exit 0
.\python\python.exe .\工具脚本\check_output.py ".\输出_测试\xxx.LRF" ".\输出_测试\xxx.MP4"
```

`check_output.py` 应输出 `uid match: True`、`base match: True`、`ext LRF/MP4: True`。

改 GPU 相关代码时，请分别测 CPU 与 GPU 两条路径，并确认 GPU 失败能回退 CPU。

## 提交信息

```
feat: 支持 xxx
fix: 修复 xxx
docs: 更新 xxx
build: 调整打包脚本
```

## 不要提交的内容

- FFmpeg / Python 运行时、编译产物（`.gitignore` 已覆盖，`vendor\`、`dist\`、`release\` 均不入库）
- 相机原厂占位文件、用户视频、转换输出
- 个人路径、账号信息

## 许可证

提交代码即表示同意以 GPL-3.0 授权本项目。
