# WwanDesk — 独立实现

本目录是全新实现，不复用参考项目的源文件、程序集或项目结构。参考项目只作为 Windows WWAN/MBN 能力和目标硬件兼容性研究对象。

## 目标平台
- Windows 11 ARM64 优先，同时支持 Windows x64
- 首要兼容目标：Dell DW5932e-eSIM / Qualcomm Snapdragon X62
- 中国电信 5G SA 环境作为重点验证场景

## 当前实现
- 独立 WPF 短信管理界面、收件箱、已发送列表和写短信窗口
- 独立 MBN COM 适配层：枚举 WWAN 接口、读取 PDU 短信、异步发送、删除设备存储短信
- 独立 GSM-7 / UCS-2 SMS-SUBMIT 编码，支持多段短信拼接头
- 独立 SMS-DELIVER 解码、拼接短信重组
- 本机用户目录下的 JSON 消息存储，带原子写入和备份
- ARM64 / x64 GitHub Actions 发布

## 状态说明
代码已经通过至少一轮 Windows ARM64 和 x64 CI 发布编译（早期传输层与 PDU 编解码快照）。界面、存储和删除功能随后继续扩展，正在对最新提交重新执行构建验证。

**CI 编译通过不代表调制解调器运行时已验证。** 新程序尚未在 Dell DW5932e-eSIM 实机完成短信收发、删除、长短信和重复回调验证，因此当前构建产物仅用于开发测试，不应当视为正式可用版本。

## 编译
```powershell
dotnet publish .\Independent\WwanDesk\WwanDesk.csproj -c Release -r win-arm64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish\win-arm64
```
