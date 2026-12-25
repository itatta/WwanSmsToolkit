# WwanDesk — 独立实现

此目录是全新实现，不复用参考仓库的源文件、程序集或项目结构。参考项目仅用于理解 Windows WWAN/MBN 能力边界和目标设备的兼容性要求。

## 目标
- Windows 11 ARM64 优先，兼容 Windows x64
- Dell DW5932e-eSIM / Qualcomm X62 作为首要兼容性目标
- 独立的 WPF 界面、数据层、短信传输层和 PDU 编解码器
- 首版聚焦短信收发、收件箱/已发送、长短信和本地持久化

## 当前状态
0.1.0 是可编译的界面与项目骨架。**尚未接入 WWAN 短信传输，不能当作可用短信客户端。** 下一阶段实现独立 Windows MBN COM 适配层，再接入短信读写、PDU 编解码与数据库。

## Build
```powershell
dotnet publish .\Independent\WwanDesk\WwanDesk.csproj -c Release -r win-arm64 --self-contained false -p:PublishSingleFile=true -o publish\win-arm64
```
