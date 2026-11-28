# 瑞星小狮子 卡卡 · 桌面宠物（Windows 复刻）

把 2000 年代国产杀毒软件里那只小狮子，重做成一个 Windows 桌面宠物。

单文件 exe，6 MB，不装运行库以外的东西，双击就上桌面。

![screenshot](docs/screenshot.png)

## 是什么

瑞星杀毒软件自带一个桌面助手，形象是只金色小狮子，2004 年正式定名「卡卡」。它会在屏幕角落待着，时不时打个呼噜、吃口西瓜、拿把刀比划两下，属于一代人的开机记忆。

这个项目把它拆出来单独做成了桌宠：

- **29 个动作、564 帧**，逐帧播放，80ms 一帧
- **7 段原版音效**：开心、傲慢、吃西瓜、睡觉打呼噜、炸弹、剪子、退出
- 原生 Win32 分层窗口做逐像素透明，透明区域鼠标直接穿透
- 全部素材嵌进 exe，没有外部依赖目录

## 怎么用

| 操作 | 效果 |
| --- | --- |
| 左键单击 | 随机来一段动作 |
| 双击 | 冲你做鬼脸 |
| 右键 | 菜单：指定动作 / 大小 / 声音 / 开机自启 / 退出 |
| 按住拖动 | 它会蹬腿挣扎 |
| 拖到屏幕顶 | 挂在那儿，头顶贴屏幕上沿，腿在底下踢 |
| 拖到屏幕右边 | 钻进屏幕边缘，只露半边 |
| 托盘图标 | 双击吃西瓜，右键同一份菜单 |

大小四档（75% / 100% / 125% / 150%），位置、大小、声音开关都记在 `%APPDATA%\KakaPet\config.ini`。

## 构建

只需要 .NET Framework 4.8 自带的 csc，不用 Visual Studio：

```powershell
.\tools\build.ps1
```

或者手动：

```powershell
csc /target:winexe /out:KakaPet.exe /win32manifest:app.manifest `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    src\KakaPet.cs src\AnimTable.cs `
    (assets\sheet_*.png | % { "/resource:assets\$($_.Name),$($_.Name)" })
```

`src/AnimTable.cs` 是动作名和帧数的对照表，由 `tools/build_assets.py` 生成。

## 素材

原始帧来自 macOS 版 [HsiangAng/Kaka](https://github.com/HsiangHo/Kaka) 项目，那个项目从瑞星安装目录里提取了小狮子的全部动画。

原始素材是 2006 年以后那版 3D 渲染风格。这里做了平面化处理（`tools/style_v2.py`）：2 倍放大后中值去噪、9 色中位切分把渐变压成色块、加暗色描边、缩回原尺寸，让它接近 2003 年那版 2D 卡通的味道。

早期的瑞星小狮子是微软 Agent 的 2D 角色（`RsAgent.acs`），那套文件在公网上已经找不到了。

## 版权

**代码**：MIT，见 LICENSE。

**角色形象与素材**：瑞星小狮子（卡卡）的著作权属于北京瑞星信息技术股份有限公司。本仓库里的逐帧图像是从公开的第三方提取项目二次获得的，仅供学习、研究和怀旧，不得商用。

如果你是要把它放到哪里跑着玩，随意。如果瑞星方面有异议，删掉就是。
